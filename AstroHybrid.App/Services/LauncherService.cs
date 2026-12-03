using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using AstroHybrid.App.Models;
using AstroHybrid.App.Views;

namespace AstroHybrid.App.Services
{
    public class LauncherService
    {
        private readonly string _rootDirectory;
        private readonly SettingsManager _settingsManager;
		
		private void ApplyControllerPrompts(AppSettings settings)
		{
			var archivePath = Path.Combine(_rootDirectory, "Build", "RunHybrid", "app0.zar");
			ZArchiveReader? archive = null;

			try
			{
				Func<string, byte[]?>? reader = null;

				if (File.Exists(archivePath))
				{
					reader = guest =>
					{
						archive ??= ZArchiveReader.Open(archivePath);
						return archive.Entries.TryGetValue(guest, out var entry)
							? archive.ReadEntry(entry, CancellationToken.None)
							: null;
					};
				}

				ControllerPrompts.Sync(
					_rootDirectory,
					settings.ControllerPrompts,
					reader,
					new[] { settings.GameDumpPath },
					AppendDebugLog);
			}
			catch (Exception ex)
			{
				AppendDebugLog($"controller prompts skipped: {ex.Message}");
			}
			finally
			{
				archive?.Dispose();
			}
		}
		
		internal static void AddDisplayEnvironment(
			Dictionary<string, string> env,
			AppSettings settings)
		{
			if (settings.Size >= 0 &&
				settings.Size < AppSettings.ResolutionPresets.Length)
			{
				settings.ResolutionSize(out int width, out int height);

				env["KYTY_GPU_WIDTH"] = width.ToString();
				env["KYTY_GPU_HEIGHT"] = height.ToString();
			}

			settings.WindowSizeRequest(out int windowWidth, out int windowHeight);

			env[WindowSizeOptions.WidthVariable] = windowWidth.ToString();
			env[WindowSizeOptions.HeightVariable] = windowHeight.ToString();

			env["KYTY_GPU_FULLSCREEN"] = settings.Fullscreen ? "1" : "0";
		}

        public LauncherService(string rootDirectory)
        {
            _rootDirectory = rootDirectory;
            _settingsManager = new SettingsManager(rootDirectory);
        }

        private void AppendDebugLog(string message)
        {
            try
            {
                var logPath = Path.Combine(_rootDirectory, "Logs", "astrohybrid-debug.log");
                Directory.CreateDirectory(Path.GetDirectoryName(logPath)!);
                File.AppendAllText(logPath, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {message}\n");
            }
            catch { }
        }

        public async Task<int> LaunchGameAsync(AppSettings settings, HardwareInfo? hardware = null)
        {
            var batPath = Path.Combine(_rootDirectory, "Run-AstroHybrid.bat");
            if (!File.Exists(batPath))
            {
                throw new FileNotFoundException("Run-AstroHybrid.bat not found", batPath);
            }

            var runHybridPath = Path.Combine(_rootDirectory, "Build", "RunHybrid");
            if (!File.Exists(Path.Combine(runHybridPath, "AstroBot.exe")))
            {
                throw new FileNotFoundException("AstroBot.exe not found in RunHybrid", runHybridPath);
            }

            // Auto-heal any 01.007.000 AstroBot-NonRT*.exe created by v1.2.15-1.2.22 with the shifted .ahpat header.
            Patch0107.RepairCorruptedHeaderIfNeeded(runHybridPath);

            // Save settings before launch
            settings.LastLaunched = DateTime.Now;
            _settingsManager.Save(settings);

            // Build environment variables from settings
            var launchSettings = new SettingsManager(_rootDirectory).Load();
            var selectedGpuName = hardware?.SelectedGpu?.Name;
            var envVars = await Task.Run(() => BuildEnvironmentVariables(launchSettings, selectedGpuName, hardware?.SelectedGpu?.Vendor));

            if (await Task.Run(() => ShaderPrep.Needed(runHybridPath, envVars, ReadLaunchEnvironment(envVars))))
            {
                bool proceed = true;
                var app = Application.Current;
                if (app?.Dispatcher != null)
                {
                    proceed = app.Dispatcher.Invoke(() => ShaderPrepWindow.PrepareBeforePlay(this, envVars));
                }
                if (!proceed) return 0;
            }

            var psi = new ProcessStartInfo
            {
                FileName = "cmd.exe",
                Arguments = $"/c \"{batPath}\"",
                WorkingDirectory = _rootDirectory,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };

            foreach (var kvp in envVars)
            {
                psi.EnvironmentVariables[kvp.Key] = kvp.Value;
            }

            using var process = new Process { StartInfo = psi, EnableRaisingEvents = true };

            var tcs = new TaskCompletionSource<int>();

            process.Exited += (sender, e) =>
            {
                tcs.SetResult(process.ExitCode);
            };

            process.OutputDataReceived += (sender, e) =>
            {
                if (!string.IsNullOrEmpty(e.Data))
                {
                    System.Diagnostics.Debug.WriteLine($"[OUT] {e.Data}");
                }
            };

            process.ErrorDataReceived += (sender, e) =>
            {
                if (!string.IsNullOrEmpty(e.Data))
                {
                    System.Diagnostics.Debug.WriteLine($"[ERR] {e.Data}");
                }
            };

            process.Start();
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();

            return await tcs.Task;
        }

        public async Task<ShaderPrep.Result> PrepareShadersAsync(Dictionary<string, string> variables, IProgress<string>? status, CancellationToken ct)
        {
            var runHybridPath = Path.Combine(_rootDirectory, "Build", "RunHybrid");
            var exePath = ShaderPrep.ExecutablePath(runHybridPath, variables);
            var lists = ShaderPrep.ListSettings(runHybridPath);
            if (exePath == null || lists.Count == 0)
                return ShaderPrep.Result.NoList;

            // One helper run per list (the shipped list, then a hybrid-recorded one, ShaderPrep.ListSettings); the
            // program and driver caches build up across the runs. The marker is written once every list is prepared.
            // A failed run (the helper can end before it saves its caches) does not skip the next list: each
            // run saves its own caches. Without the marker the next start prepares again.
            var prepared = 0;
            var failed = false;
            for (var pass = 0; pass < lists.Count; pass++)
            {
                var passStatus = lists.Count == 1 || status == null ? status : new PassProgress(status, pass + 1, lists.Count);
                var result = await RunShaderPrepPassAsync(runHybridPath, exePath, lists[pass], variables, passStatus, ct);
                if (result == ShaderPrep.Result.Cancelled) return result;
                if (result == ShaderPrep.Result.Failed) failed = true;
                else if (result == ShaderPrep.Result.Done) prepared++;
                else AppendDebugLog($"Shader preparation: {lists[pass]} is not a usable pipeline list for this game; skipped.");
            }
            if (failed) return ShaderPrep.Result.Failed;
            if (prepared == 0) return ShaderPrep.Result.NoList;
            ShaderPrep.MarkDone(runHybridPath, variables);
            return ShaderPrep.Result.Done;
        }

        // "(2 of 2)" after each step of a preparation pass, reported synchronously.
        private sealed class PassProgress : IProgress<string>
        {
            private readonly IProgress<string> _inner;
            private readonly int _pass;
            private readonly int _passes;
            public PassProgress(IProgress<string> inner, int pass, int passes) { _inner = inner; _pass = pass; _passes = passes; }
            public void Report(string value) => _inner.Report($"{value} ({_pass} of {_passes})");
        }

        // One run of the preparation helper for the list KYTY_PIPELINE_LIST names.
        private async Task<ShaderPrep.Result> RunShaderPrepPassAsync(string runHybridPath, string exePath, string listSetting,
            Dictionary<string, string> variables, IProgress<string>? status, CancellationToken ct)
        {
            var psi = new ProcessStartInfo
            {
                FileName = exePath,
                WorkingDirectory = runHybridPath,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            // Prepare with the environment the game starts with, so precompiled shaders and pipelines
            // match the gameplay SPIR-V codegen (issue #254): Kyty keys its program cache on every KYTY_*
            // codegen switch, including defaults that only Run-AstroHybrid.bat sets.
            var launchEnvironment = await Task.Run(() => ReadLaunchEnvironment(variables));
            if (launchEnvironment != null)
            {
                foreach (var kvp in launchEnvironment)
                {
                    psi.EnvironmentVariables[kvp.Key] = kvp.Value;
                }
            }
            else
            {
                AppendDebugLog("Shader preparation: could not read the environment of Run-AstroHybrid.bat; using u59-preset.json and the launcher settings.");
                ApplyPresetEnvironment(psi, runHybridPath, variables);
            }
            psi.EnvironmentVariables["APS5_GPU_ENGINE"] = "kyty";
            psi.EnvironmentVariables["KYTY_GPU_HOST_MODULE"] = "astrohybrid_host.dll";
            psi.EnvironmentVariables["KYTY_HANG_WATCHDOG"] = "0";
            psi.EnvironmentVariables["KYTY_PIPELINE_LIST"] = listSetting;
            psi.EnvironmentVariables["KYTY_PIPELINE_LIST_CROSS"] = "1";
            psi.EnvironmentVariables["KYTY_PIPELINE_LIST_PREPARE"] = "1";
            psi.EnvironmentVariables["ASTROHYBRID_CACHE_TITLE_ID"] = "PPSA21567";

            using var process = new Process { StartInfo = psi, EnableRaisingEvents = true };
            var sawDone = false;
            var sawNoList = false;
            process.OutputDataReceived += (s, e) =>
            {
                if (string.IsNullOrEmpty(e.Data)) return;
                var step = ShaderPrep.Step(e.Data);
                if (step != null) status?.Report(step);
                if (ShaderPrep.IsDone(e.Data)) sawDone = true;
                if (ShaderPrep.IsNoList(e.Data)) sawNoList = true;
            };
            process.ErrorDataReceived += (s, e) => { };

            if (!process.Start()) return ShaderPrep.Result.Failed;
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();

            using (ct.Register(() => { try { if (!process.HasExited) process.Kill(); } catch { } }))
            {
                await Task.Run(() => process.WaitForExit());
            }
            if (ct.IsCancellationRequested) return ShaderPrep.Result.Cancelled;
            if (sawNoList) return ShaderPrep.Result.NoList;
            if (sawDone)
            {
                // The helper prints its done line only after every pipeline is compiled and saved, so the
                // cache is complete even when the process then fails during teardown (seen: 0xC0000409).
                if (process.ExitCode != 0)
                    AppendDebugLog($"Shader preparation finished but the helper exited with {process.ExitCode} while closing; cache kept.");
                return ShaderPrep.Result.Done;
            }
            AppendDebugLog($"Shader preparation of {listSetting} did not complete (exit {process.ExitCode}, done={sawDone}).");
            return ShaderPrep.Result.Failed;
        }

        // The environment Run-AstroHybrid.bat starts the game with: its defaults and u59-preset.cmd applied
        // over these variables (ShaderPrep.PrintEnvironmentVariable). Null when the batch file is missing,
        // fails or takes longer than 15 s. cmd /u writes "set" as UTF-16, so paths keep every character.
        internal Dictionary<string, string>? ReadLaunchEnvironment(IReadOnlyDictionary<string, string> variables)
        {
            var batPath = Path.Combine(_rootDirectory, "Run-AstroHybrid.bat");
            try
            {
                // A batch file without the print switch (older or edited) would start the game instead.
                if (!File.Exists(batPath) || !File.ReadAllText(batPath).Contains(ShaderPrep.PrintEnvironmentVariable))
                    return null;
                var psi = new ProcessStartInfo
                {
                    FileName = "cmd.exe",
                    Arguments = $"/u /c \"{batPath}\"",
                    WorkingDirectory = _rootDirectory,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    StandardOutputEncoding = System.Text.Encoding.Unicode
                };
                foreach (var kvp in variables)
                {
                    psi.EnvironmentVariables[kvp.Key] = kvp.Value;
                }
                psi.EnvironmentVariables[ShaderPrep.PrintEnvironmentVariable] = "1";
                using var process = new Process { StartInfo = psi };
                if (!process.Start()) return null;
                process.ErrorDataReceived += (s, e) => { };
                process.BeginErrorReadLine();
                var output = process.StandardOutput.ReadToEndAsync();
                if (!output.Wait(TimeSpan.FromSeconds(15)) || !process.WaitForExit(15000))
                {
                    try { process.Kill(); } catch { }
                    return null;
                }
                if (process.ExitCode != 0) return null;
                var environment = ShaderPrep.ParseEnvironment(output.Result.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None));
                // The batch file sets KYTY_GPU_HOST_MODULE before it prints: without it the print ran too early.
                return environment.ContainsKey("KYTY_GPU_HOST_MODULE") ? environment : null;
            }
            catch
            {
                return null;
            }
        }

        // Fallback when the batch file's environment cannot be read: the runtime preset (u59-preset.json,
        // the source of u59-preset.cmd), the path aliases and the launcher's variables.
        private static void ApplyPresetEnvironment(ProcessStartInfo psi, string runHybridPath, IReadOnlyDictionary<string, string> variables)
        {
            var presetPath = Path.Combine(runHybridPath, "u59-preset.json");
            if (File.Exists(presetPath))
            {
                try
                {
                    var preset = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(presetPath));
                    if (preset != null)
                    {
                        foreach (var kvp in preset)
                        {
                            if (!psi.EnvironmentVariables.ContainsKey(kvp.Key))
                                psi.EnvironmentVariables[kvp.Key] = kvp.Value;
                        }
                    }
                }
                catch { }
            }
            var aliasesPath = Path.Combine(runHybridPath, "app0-aliases.txt");
            if (!psi.EnvironmentVariables.ContainsKey("APS5_PATH_ALIASES") && File.Exists(aliasesPath))
            {
                try
                {
                    var aliases = File.ReadAllText(aliasesPath).Trim();
                    if (!string.IsNullOrEmpty(aliases)) psi.EnvironmentVariables["APS5_PATH_ALIASES"] = aliases;
                }
                catch { }
            }
            foreach (var kvp in variables)
            {
                psi.EnvironmentVariables[kvp.Key] = kvp.Value;
            }
        }

        public async Task<int> LaunchGameWithDlssAsync(AppSettings settings, HardwareInfo? hardware = null)
        {
            var batPath = Path.Combine(_rootDirectory, "Run-AstroHybrid-DLSS.bat");
            if (!File.Exists(batPath))
            {
                throw new FileNotFoundException("Run-AstroHybrid-DLSS.bat not found", batPath);
            }

            var runHybridPath = Path.Combine(_rootDirectory, "Build", "RunHybrid");
            if (!File.Exists(Path.Combine(runHybridPath, "AstroBot.exe")))
            {
                throw new FileNotFoundException("AstroBot.exe not found in RunHybrid", runHybridPath);
            }

            // Auto-heal any 01.007.000 AstroBot-NonRT*.exe created by v1.2.15-1.2.22 with the shifted .ahpat header.
            Patch0107.RepairCorruptedHeaderIfNeeded(runHybridPath);

            settings.LastLaunched = DateTime.Now;
            _settingsManager.Save(settings);

            var launchSettings = new SettingsManager(_rootDirectory).Load();
            var selectedGpuName = hardware?.SelectedGpu?.Name;
            var envVars = await Task.Run(() => BuildEnvironmentVariables(launchSettings, selectedGpuName, hardware?.SelectedGpu?.Vendor));
            // DLSS-specific overrides
            envVars["ASTROHYBRID_DLSS"] = "1";
            envVars["ASTROHYBRID_CUDA_HOLE"] = "1";

            var psi = new ProcessStartInfo
            {
                FileName = "cmd.exe",
                Arguments = $"/c \"{batPath}\"",
                WorkingDirectory = _rootDirectory,
                UseShellExecute = false,
                CreateNoWindow = true
            };

            foreach (var kvp in envVars)
            {
                psi.EnvironmentVariables[kvp.Key] = kvp.Value;
            }

            using var process = new Process { StartInfo = psi, EnableRaisingEvents = true };

            var tcs = new TaskCompletionSource<int>();

            process.Exited += (sender, e) =>
            {
                tcs.SetResult(process.ExitCode);
            };

            process.Start();

            return await tcs.Task;
        }

        public async Task<int> LaunchGameWithFrameGenAsync(AppSettings settings, HardwareInfo? hardware = null)
        {
            var batPath = Path.Combine(_rootDirectory, "Run-AstroHybrid-FG.bat");
            if (!File.Exists(batPath))
            {
                throw new FileNotFoundException("Run-AstroHybrid-FG.bat not found", batPath);
            }

            var runHybridPath = Path.Combine(_rootDirectory, "Build", "RunHybrid");
            if (!File.Exists(Path.Combine(runHybridPath, "AstroBot.exe")))
            {
                throw new FileNotFoundException("AstroBot.exe not found in RunHybrid", runHybridPath);
            }

            // Auto-heal any 01.007.000 AstroBot-NonRT*.exe created by v1.2.15-1.2.22 with the shifted .ahpat header.
            Patch0107.RepairCorruptedHeaderIfNeeded(runHybridPath);

            settings.LastLaunched = DateTime.Now;
            _settingsManager.Save(settings);

            var launchSettings = new SettingsManager(_rootDirectory).Load();
            var selectedGpuName = hardware?.SelectedGpu?.Name;
            var envVars = await Task.Run(() => BuildEnvironmentVariables(launchSettings, selectedGpuName, hardware?.SelectedGpu?.Vendor));
            // Frame Gen specific overrides
            envVars["ASTROHYBRID_DLSSG"] = DlssFrameGenRuntimeAvailable(_rootDirectory) ? "1" : "0";
            envVars["ASTROHYBRID_CUDA_HOLE"] = "1";
            envVars["ASTROHYBRID_DLSS"] = "1";

            var psi = new ProcessStartInfo
            {
                FileName = "cmd.exe",
                Arguments = $"/c \"{batPath}\"",
                WorkingDirectory = _rootDirectory,
                UseShellExecute = false,
                CreateNoWindow = true
            };

            foreach (var kvp in envVars)
            {
                psi.EnvironmentVariables[kvp.Key] = kvp.Value;
            }

            using var process = new Process { StartInfo = psi, EnableRaisingEvents = true };

            var tcs = new TaskCompletionSource<int>();

            process.Exited += (sender, e) =>
            {
                tcs.SetResult(process.ExitCode);
            };

            process.Start();

            return await tcs.Task;
        }

        internal Dictionary<string, string> BuildEnvironmentVariables(AppSettings settings, string? selectedGpuName, string? selectedGpuVendor)
        {
            ApplyControllerPrompts(settings);

            var env = new Dictionary<string, string>();

            // Graphics card (issue #24): an explicit choice names the card, for kyty_gpu.dll (Kyty patch
            // 0047) and the AnyPS5 renderer. A name, not an index: this list comes from Windows, whose
            // order need not be Vulkan's. An automatic choice passes the selected GPU (discrete preferred)
            // to ensure the renderer picks the right card on dual-GPU laptops (issue #206).
            if (selectedGpuName != null)
            {
                env["ANYPS5_GPU"] = GpuMatchToken(selectedGpuName);
            }

            // Lighting/renderer selection
            // What this game build supports (GameSetup); no file = the original 01.019.000 install.
            var runHybrid = Path.Combine(_rootDirectory, "Build", "RunHybrid");
            var features = GameFeatures.Load(runHybrid);
            // Prefer the soft-assert variant so a command-buffer overflow follows the
            // engine's failure path instead of crashing in command_buffer_writer (issue #25).
            bool useUltrawide = settings.Ultrawide || settings.IsUltrawideSize;
            bool useSuperUltrawide = settings.IsSuperUltrawideSize;
            var candidates = useUltrawide && useSuperUltrawide
                ? (settings.Lighting == 0
                    ? new[] { "AstroBot-NonRT-SuperUltrawide-SoftAssert.exe", "AstroBot-NonRT-SuperUltrawide.exe", "AstroBot-SuperUltrawide.exe", "AstroBot-NonRT-SoftAssert.exe", "AstroBot-NonRT.exe", "AstroBot.exe" }
                    : new[] { "AstroBot-SuperUltrawide.exe", "AstroBot.exe" })
                : useUltrawide
                ? (settings.Lighting == 0
                    ? new[] { "AstroBot-NonRT-Ultrawide-SoftAssert.exe", "AstroBot-NonRT-Ultrawide.exe", "AstroBot-Ultrawide.exe", "AstroBot-NonRT-SoftAssert.exe", "AstroBot-NonRT.exe", "AstroBot.exe" }
                    : new[] { "AstroBot-Ultrawide.exe", "AstroBot.exe" })
                : (settings.Lighting == 0
                    ? new[] { "AstroBot-NonRT-SoftAssert.exe", "AstroBot-NonRT.exe", "AstroBot.exe" }
                    : new[] { "AstroBot.exe" });

            if (!File.Exists(Path.Combine(runHybrid, candidates[0])))
                new GameSetup(_rootDirectory).EnsureVariantExecutables();

            // Bigger worker command buffers (#159): an install set up by 1.1.0 - 1.2.5 has 8 MiB, which
            // ran out in booster_construction. Raised to 16 MiB once per executable; a failure here only
            // keeps the old size, it never stops the game from starting.
            try
            {
                var setup = new GameSetup(_rootDirectory);
                foreach (var candidate in candidates.Concat(new[] { "AstroBot.exe" }).Distinct())
                {
                    setup.UpgradeCommandBufferTable(candidate);
                    setup.UpgradeHavokContactShapeGuard(candidate);
                    // Undo the old controller patch in run-time copies created by earlier releases.
                    setup.SetFixed1080pCap(candidate, false);
                }
            }
            catch (Exception ex)
            {
                AppendDebugLog($"command buffer upgrade skipped: {ex.Message}");
            }

            if (settings.Lighting >= 0 && settings.Lighting <= 1)
            {
                string chosen = "AstroBot.exe";
                foreach (var candidate in candidates)
                {
                    if (File.Exists(Path.Combine(runHybrid, candidate)))
                    {
                        chosen = candidate;
                        break;
                    }
                }
                env["ASTROHYBRID_EXE"] = chosen;
            }

            if (settings.Fixed4K || settings.Fixed1080p)
            {
                var source = env.TryGetValue("ASTROHYBRID_EXE", out string chosen) ? chosen : "AstroBot.exe";
                string path = Path.Combine(runHybrid, source);
                env["ASTROHYBRID_EXE"] = settings.Fixed4K
                    ? RenderResolutionPatcher.CreateScaled4KVariant(path, settings.RenderScalePercent)
                    : RenderResolutionPatcher.CreateFixed1080pVariant(path);
            }

            // FPS limit
            var fpsValues = new[] { "30", "35", "45", "50", "55", "60", "unlimited" };
            if (settings.Fps >= 0 && settings.Fps < fpsValues.Length)
            {
                env["ASTROHYBRID_FPS_LIMIT"] = fpsValues[settings.Fps];
            }

            AddDisplayEnvironment(env, settings);

            // Scaling of the game's 3840x2160 picture to a smaller window or screen (Kyty
            // presentFilterPolicy.h). Always written, so a value inherited from the environment never
            // overrides the launcher's choice.
            env["ASTROHYBRID_PRESENT_FILTER"] = settings.PresentFilterMode;

            // Game speed
            // Real-time game speed when enabled and supported by this game version.
            env["ASTROHYBRID_GAME_SPEED"] = (settings.RealSpeed && (features == null || features.RealTimeSpeed)) ? "1" : "0";
            if (features != null && features.GameStepAddress != 0)
                env["ASTROHYBRID_GAME_STEP_ADDR"] = "0x" + features.GameStepAddress.ToString("x");
            var speedValues = new[] { "100", "95", "90", "85", "80", "75" };
            if (settings.Speed >= 0 && settings.Speed < speedValues.Length)
            {
                env["ASTROHYBRID_GAME_SPEED_PERCENT"] = speedValues[settings.Speed];
            }

            // Performance overlay
            var overlayValues = new[] { "", "fps", "compact", "full" };
            if (settings.Overlay >= 0 && settings.Overlay < overlayValues.Length)
            {
                env["ASTROHYBRID_OVERLAY"] = overlayValues[settings.Overlay];
            }

            // Gameplay cheats: saved values are the session defaults; F10 only changes this session.
            if (!string.IsNullOrWhiteSpace(settings.GameTitleId))
                env["ASTROHYBRID_GAME_TITLE_ID"] = settings.GameTitleId!;
            if (!string.IsNullOrWhiteSpace(settings.GameVersion))
                env["ASTROHYBRID_GAME_VERSION"] = settings.GameVersion!;
            env[CheatCatalog.Get(CheatId.JumpHeight).EnvironmentVariable] =
                CheatCatalog.SavedText(CheatId.JumpHeight, CheatCatalog.Sanitize(CheatId.JumpHeight, settings.CheatJumpHeight));
            env[CheatCatalog.Get(CheatId.InfiniteGlide).EnvironmentVariable] =
                CheatCatalog.SavedText(CheatId.InfiniteGlide, CheatCatalog.Sanitize(CheatId.InfiniteGlide, settings.CheatInfiniteGlide));
            env[CheatCatalog.Get(CheatId.InfiniteHealth).EnvironmentVariable] =
                CheatCatalog.SavedText(CheatId.InfiniteHealth, CheatCatalog.Sanitize(CheatId.InfiniteHealth, settings.CheatInfiniteHealth));
            env[CheatCatalog.Get(CheatId.MovementSpeed).EnvironmentVariable] =
                CheatCatalog.SavedText(CheatId.MovementSpeed, CheatCatalog.Sanitize(CheatId.MovementSpeed, settings.CheatMovementSpeed));
            env[CheatCatalog.Get(CheatId.CoinMultiplier).EnvironmentVariable] =
                CheatCatalog.SavedText(CheatId.CoinMultiplier, CheatCatalog.Sanitize(CheatId.CoinMultiplier, settings.CheatCoinMultiplier));

            // NVIDIA options, as AstroBotLauncher.cs: DLSS and frame generation need the CUDA address
            // window and the NVIDIA runtime files next to the game.
            bool dlssFrameGen = settings.FrameGenMode != 0 && DlssFrameGenRuntimeAvailable(_rootDirectory);
            if (settings.FrameGenMode != 0)
            {
                env["ASTROHYBRID_DLSSG"] = dlssFrameGen ? "1" : "0";
                if (!dlssFrameGen)
                    AppendDebugLog("DLSS Frame Generation runtime incomplete. Using the configured game FPS limit.");
            }
            if (settings.Upscale == 1 || dlssFrameGen)
            {
                env["ASTROHYBRID_CUDA_HOLE"] = "1";
                env["ASTROHYBRID_DLSS_PATH"] = Path.Combine(_rootDirectory, "Build", "RunHybrid");
            }
            // AMD FSR (AMD FSR SDK 2.4 runtime next to the game): the renderer picks FSR 4 where the card
            // supports it, else FSR 3.1, else FSR 2.
            if (settings.Upscale == 2)
            {
                env["ASTROHYBRID_FSR"] = "1";
                env["ASTROHYBRID_FSR_PATH"] = Path.Combine(_rootDirectory, "Build", "RunHybrid");
            }
            // Intel XeSS Super Resolution (XeSS SDK libxess.dll next to the game): any GPU with DP4a, on
            // Intel Arc through its XMX engines; no CUDA window. The renderer keeps the game's own
            // upscaling while XeSS builds its shaders and whenever it cannot start.
            if (settings.Upscale == 3)
            {
                var xessFolder = XessFolder(_rootDirectory);
                env["ASTROHYBRID_XESS"] = xessFolder != null ? "1" : "0";
                if (xessFolder != null)
                    env["ASTROHYBRID_XESS_PATH"] = xessFolder;
            }
            if (settings.Upscale == 1)
            {
                env["ASTROHYBRID_DLSS"] = "1";
                var dlssQuality = new[] { "quality", "balanced", "performance", "dlaa" };
                if (settings.DlssQuality > 0 && settings.DlssQuality < dlssQuality.Length)
                    env["ASTROHYBRID_DLSS_QUALITY"] = dlssQuality[settings.DlssQuality];
            }

            // AMD FSR frame generation (2x, any graphics card; the same AMD FSR SDK 2.4 loader plus
            // amd_fidelityfx_framegeneration_vk.dll next to the game). It works with any upscaler and is the
            // other frame generator: off while NVIDIA frame generation is on. The game's own FPS limit stays
            // as set; the screen shows twice that. Always written, so a value inherited from the environment
            // never overrides the launcher's choice.
            bool fsrFrameGen = settings.FsrFrameGen && settings.FrameGenMode == 0 && FsrFrameGenRuntimeAvailable(_rootDirectory);
            env["ASTROHYBRID_FSRFG"] = fsrFrameGen ? "1" : "0";
            if (fsrFrameGen)
                env["ASTROHYBRID_FSR_PATH"] = Path.Combine(_rootDirectory, "Build", "RunHybrid");

            // Frame generation plan (AstroBotLauncher.FrameGenPlan): the game is never capped below 30.
            // Auto with a target starts at 2x with the game capped at half the target and lets the game
            // raise the multiplier; fixed modes cap the game at target / multiplier; no lock = uncapped.
            if (dlssFrameGen)
            {
                var targetValues = new[] { 0, 50, 60, 90, 120, 144, 165 };
                int goal = settings.FrameGenTarget >= 0 && settings.FrameGenTarget < targetValues.Length
                    ? targetValues[settings.FrameGenTarget] : 60;
                int mult = settings.FrameGenMode == 1 ? 2 : Math.Min(Math.Max(settings.FrameGenMode, 2), 4);
                int limit = goal == 0 ? 0 : Math.Max(30, goal / mult);
                env["ASTROHYBRID_DLSSG_FRAMES"] = (mult - 1).ToString();
                if (settings.FrameGenMode == 1 && goal != 0)
                {
                    env["ASTROHYBRID_DLSSG_TARGET"] = goal.ToString();
                    env["ASTROHYBRID_DLSSG_MAX_FRAMES"] = "3";
                }
                env["ASTROHYBRID_FPS_LIMIT"] = limit == 0 ? "unlimited" : limit.ToString();
            }

            // NVIDIA Reflex
            if (settings.LowLatency)
            {
                env["ASTROHYBRID_LOW_LATENCY"] = "1";
            }

            // Controller settings
            var padValues = new[] { "auto", "ps", "xbox", "switch", "generic" };
            if (settings.Controller >= 0 && settings.Controller < padValues.Length)
            {
                env["ASTROHYBRID_PAD_PREFER"] = padValues[settings.Controller];
            }
            // Keyboard & Mouse: the keyboard is player 1 and pads are ignored; the mouse turns the camera.
            if (settings.Controller == KeyBindings.KeyboardControllerIndex)
            {
                env["KYTY_HOST_INPUT_ONLY"] = "1";
                env["ASTROHYBRID_MOUSE_CAMERA"] = "1";
            }
            // Key bindings in every mode (the keyboard also works next to a pad). Relative: the game runs in
            // Build\RunHybrid (Run-AstroHybrid.bat), and Kyty opens the name with the narrow C runtime.
            try
            {
                KeyBindings.WriteFile(Path.Combine(_rootDirectory, "Build", "RunHybrid"), settings);
                env["ASTROHYBRID_KEYMAP"] = KeyBindings.FileName;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                // Without the file Kyty keeps its built-in keyboard layout.
            }
            // Button prompts with the bound keys: Kyty swaps them in when the keyboard or mouse was used
            // last (always in Keyboard & Mouse mode) and gives the game's back after pad input.
            ZArchiveReader? archive = null;
            try
            {
                // The player's own textures: from the setup's app0 folder, else from its app0.zar (read only).
                byte[]? ReadGameFile(string guestPath)
                {
                    var loose = Path.Combine(runHybrid, "app0", guestPath.Replace('/', Path.DirectorySeparatorChar));
                    if (File.Exists(loose)) return File.ReadAllBytes(loose);
                    var archivePath = Path.Combine(runHybrid, "app0.zar");
                    if (!File.Exists(archivePath)) return null;
                    archive ??= ZArchiveReader.Open(archivePath);
                    return archive.Entries.TryGetValue(guestPath, out var entry) ? archive.ReadEntry(entry, CancellationToken.None) : null;
                }
                if (KeyboardPrompts.WriteTable(runHybrid, ReadGameFile, KeyBindings.Effective(settings), AppendDebugLog) > 0)
                {
                    env["ASTROHYBRID_PROMPTS"] = KeyboardPrompts.FileName;
                    env["ASTROHYBRID_PROMPTS_MODE"] = settings.Controller == KeyBindings.KeyboardControllerIndex ? "keyboard" : "auto";
                }
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is InvalidDataException)
            {
                AppendDebugLog($"button prompts skipped: {ex.Message}");
            }
            finally
            {
                archive?.Dispose();
            }

            // Vibration strength in percent (0-200); the Switch boost follows it instead of being a flat
            // 96 of 255, which made low strengths louder than the setting itself (#36).
            int rumblePercent = settings.EffectiveRumblePercent;
            env["ASTROHYBRID_RUMBLE_SCALE"] = rumblePercent.ToString();
            env["ASTROHYBRID_RUMBLE_SWITCH_FLOOR"] = RumbleSetting.SwitchFloor(rumblePercent, settings.SwitchBoost).ToString();

            // Window title
            env["ASTROHYBRID_WINDOW_TITLE"] = "Astro Bot";

            // Game language (AnyPS5 console language number); Auto maps the Windows display language.
            int language = settings.Language >= 0 && settings.Language <= 30 ? settings.Language : WindowsLanguage();
            env["ANYPS5_LANGUAGE"] = language.ToString();

            // VSync: Vulkan MAILBOX presentation (the default is immediate presentation): no tearing, and the
            // newest frame replaces a queued one instead of the game waiting on the display. FIFO made the game
            // wait for refreshes of high-refresh monitors (60/40 fps swings at 144 Hz, CPU and GPU idle); the
            // renderer falls back to FIFO when a driver offers no mailbox mode. It also applies with DLSS Frame
            // Generation: the generated frames go through the same swapchain (#15).
            if (settings.VSync) env["KYTY_GPU_PRESENT_MODE"] = "Mailbox";

            // Advanced page: the variables Run-AstroHybrid.bat reads (it keeps its defaults when unset).
            if (settings.HangWatchdog) env["ASTROHYBRID_HANG_WATCHDOG"] = "1";
            if (!settings.ShaderCache) env["ASTROHYBRID_SHADER_CACHE"] = "0";
            if (!settings.DrawPrepTuning) env["ASTROHYBRID_DRAW_PREP_TUNING"] = "0";
            if (settings.Priority == "normal" || settings.Priority == "abovenormal" || settings.Priority == "high")
                env["ASTROHYBRID_PRIORITY"] = settings.Priority;
            if (settings.CpPriority == 1 || settings.CpPriority == 2) env["KYTY_CP_PRIORITY"] = settings.CpPriority.ToString();
            env["ASTROHYBRID_PAD_MOTION"] = settings.MotionControls ? "1" : "0";
            // Right-stick tilt on Xbox/generic pads: toggle instead of hold, and its strength (#146).
            if (settings.TiltToggle) env["ASTROHYBRID_TILT_TOGGLE"] = "1";
            env["ASTROHYBRID_TILT_STRENGTH"] = Math.Max(25, Math.Min(200, settings.TiltStrength)).ToString();
            // DualSense adaptive triggers: resistance and vibration in percent, 0 = off (#160).
            env["ASTROHYBRID_TRIGGER_STRENGTH"] = Math.Max(0, Math.Min(100, settings.TriggerStrength)).ToString();
            // DualSense speaker off: the controller speaker's sounds are dropped, wired or Bluetooth (#143).
            env["ASTROHYBRID_DS_SPEAKER_VOLUME"] = Math.Max(0, Math.Min(100, settings.DualSenseSpeakerVolume)).ToString(System.Globalization.CultureInfo.InvariantCulture);
            if (!settings.DualSenseSpeaker)
            {
                env["ASTROHYBRID_DS_SPEAKER"] = "0";
                env["ASTROHYBRID_DS_WIRELESS_SPEAKER"] = "0";
            }
            if (!settings.TriggerState) env["APS5_PAD_TRIGGER_STATE"] = "0";
            if (settings.SkipIntro) env["ASTROHYBRID_SKIP_INTRO"] = "1";
            foreach (var pair in Trophies.TrophyNotificationOptions.Environment(settings.TrophyNotifications, settings.TrophyNotificationPosition,
                         settings.TrophyNotificationDuration, settings.TrophyNotificationSize, settings.TrophyNotificationSound, settings.TrophyNotificationVolume))
                env[pair.Key] = pair.Value;
            env["KYTY_SUBMIT_WAIT_BEFORE_SIGNAL"] = settings.EffectiveAsyncVulkanStaging(selectedGpuVendor) ? "1" : "0";

            // Cloth/blanket/bubble stability (#30, #35): the commit epoch fast path only for read-only
            // bindings (writable ones stay on the full check), plus the buffer range fixes.
            env["ASTROHYBRID_COMMIT_EPOCH_FASTPATH"] = "read";
            env["KYTY_BUFFER_RANGE_FIXES"] = "1";
            env["APS5_SAVEDATA_TRANSFER_FALLBACK"] = "1";

            return env;
        }

        // Vulkan Frame Generation loads Streamline, DLSS-G, Reflex and PC Latency from the game directory.
        private static bool DlssFrameGenRuntimeAvailable(string rootDirectory)
        {
            var folder = Path.Combine(rootDirectory, "Build", "RunHybrid");
            return File.Exists(Path.Combine(folder, "sl.interposer.dll")) &&
                   File.Exists(Path.Combine(folder, "sl.common.dll")) &&
                   File.Exists(Path.Combine(folder, "sl.dlss_g.dll")) &&
                   File.Exists(Path.Combine(folder, "sl.reflex.dll")) &&
                   File.Exists(Path.Combine(folder, "sl.pcl.dll")) &&
                   File.Exists(Path.Combine(folder, "nvngx_dlssg.dll"));
        }

        // AMD's FSR frame generation runtime next to the game (the loader the FSR upscaler uses as well, and
        // the frame generation DLL): the FSR frame generation option is offered only with both.
        public static bool FsrFrameGenRuntimeAvailable(string rootDirectory)
        {
            var folder = Path.Combine(rootDirectory, "Build", "RunHybrid");
            return File.Exists(Path.Combine(folder, "amd_fidelityfx_loader_vk.dll")) &&
                   File.Exists(Path.Combine(folder, "amd_fidelityfx_framegeneration_vk.dll"));
        }

        // Where libxess.dll is: next to the game (Build\RunHybrid, where the release puts it), else the
        // install folder next to AstroHybrid.exe (where a player drops the XeSS SDK's DLL by hand).
        public static string? XessFolder(string rootDirectory)
        {
            var runHybrid = Path.Combine(rootDirectory, "Build", "RunHybrid");
            if (File.Exists(Path.Combine(runHybrid, "libxess.dll"))) return runHybrid;
            if (File.Exists(Path.Combine(rootDirectory, "libxess.dll"))) return rootDirectory;
            return null;
        }

        // The renderer selects a card by name (ANYPS5_GPU, a case-insensitive substring of the Vulkan
        // device name). The model token is used instead of the full Windows name so it still matches
        // the shorter name Vulkan reports ("NVIDIA GeForce RTX 4050 Laptop GPU" -> "RTX 4050").
        public static string GpuMatchToken(string name)
        {
            var match = Regex.Match(name, @"(?:RTX|GTX)\s*\d{3,4}(?:\s*(?:Ti|SUPER))?", RegexOptions.IgnoreCase);
            if (match.Success) return match.Value;
            // "Intel(R) Arc(TM) B390 GPU" -> "Arc(TM) B390", "Intel(R) Arc(TM) A770 Graphics" -> "Arc(TM) A770".
            match = Regex.Match(name, @"Arc(?:\(TM\))?\s*(?:Pro\s*)?[AB]?\d{2,3}[MVT]?\b", RegexOptions.IgnoreCase);
            if (match.Success) return match.Value;
            match = Regex.Match(name, @"(?:UHD|Iris(?:\s*Xe)?|HD)\s*Graphics(?:\s*\d{3})?", RegexOptions.IgnoreCase);
            if (match.Success) return match.Value;
            match = Regex.Match(name, @"RX\s*\d{4}(?:\s*XT)?", RegexOptions.IgnoreCase);
            if (match.Success) return match.Value;
            return name;
        }

        // The console language number for the Windows display language; English (United States) when unknown.
        public static int WindowsLanguage()
        {
            var culture = System.Globalization.CultureInfo.CurrentUICulture;
            string name = culture.Name, two = culture.TwoLetterISOLanguageName;
            switch (name)
            {
                case "pt-BR": return 17;
                case "en-GB": return 18;
                case "fr-CA": return 22;
                case "zh-TW": case "zh-HK": case "zh-MO": return 10;
            }
            if (two == "es") return name == "es-ES" ? 3 : 20;
            if (two == "zh") return 11;
            switch (two)
            {
                case "ja": return 0;
                case "en": return 1;
                case "fr": return 2;
                case "de": return 4;
                case "it": return 5;
                case "nl": return 6;
                case "pt": return 7;
                case "ru": return 8;
                case "ko": return 9;
                case "fi": return 12;
                case "sv": return 13;
                case "da": return 14;
                case "nb": case "nn": case "no": return 15;
                case "pl": return 16;
                case "tr": return 19;
                case "ar": return 21;
                case "cs": return 23;
                case "hu": return 24;
                case "el": return 25;
                case "ro": return 26;
                case "th": return 27;
                case "vi": return 28;
                case "id": return 29;
                case "uk": return 30;
                default: return 1;
            }
        }

        public bool IsGameRunning()
        {
            return GameProcesses().Length > 0;
        }

        public void KillGameProcesses()
        {
            foreach (var proc in GameProcesses())
            {
                try { proc.Kill(); } catch { }
            }
        }

        private static Process[] GameProcesses()
        {
            var names = new[]
            {
                "AstroBot",
                "AstroBot-NonRT",
                "AstroBot-NonRT-SoftAssert",
                "AstroBot-Ultrawide",
                "AstroBot-NonRT-Ultrawide",
                "AstroBot-NonRT-Ultrawide-SoftAssert",
                "AstroBot-SuperUltrawide",
                "AstroBot-NonRT-SuperUltrawide",
                "AstroBot-NonRT-SuperUltrawide-SoftAssert"
            };
            var list = new List<Process>();
            foreach (var name in names)
            {
                list.AddRange(Process.GetProcessesByName(name));
            }
            return list.ToArray();
        }
    }
}
