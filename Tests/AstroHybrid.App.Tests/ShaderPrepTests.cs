using System;
using System.Collections.Generic;
using System.IO;
using AstroHybrid.App.Services;
using Xunit;

namespace AstroHybrid.App.Tests
{
    public sealed class ShaderPrepTests : IDisposable
    {
        private readonly string _root = Path.Combine(Path.GetTempPath(), "astrohybrid-shader-test-" + Guid.NewGuid().ToString("N"));

        public ShaderPrepTests()
        {
            Directory.CreateDirectory(Path.Combine(_root, "PipelineLists"));
            File.WriteAllText(ShaderPrep.ListPath(_root), "list");
            File.WriteAllText(Path.Combine(_root, "AstroBot.exe"), "standard");
            File.WriteAllText(Path.Combine(_root, "AstroBot-NonRT-SoftAssert.exe"), "nonrt");
        }

        private static Dictionary<string, string> Variables(string gpu = "GPU-A", string exe = "AstroBot.exe") =>
            new Dictionary<string, string>
            {
                ["ANYPS5_GPU"] = gpu,
                ["ASTROHYBRID_EXE"] = exe,
                ["ASTROHYBRID_SHADER_PREP"] = "1",
                ["ASTROHYBRID_SHADER_LIST"] = "1",
                ["ASTROHYBRID_SHADER_CACHE"] = "1"
            };

        [Fact]
        public void SelectedExecutableAndGpuInvalidateMarker()
        {
            var settings = Variables();
            Assert.Equal(Path.Combine(_root, "AstroBot.exe"), ShaderPrep.ExecutablePath(_root, settings));
            Assert.True(ShaderPrep.Needed(_root, settings));
            ShaderPrep.MarkDone(_root, settings);
            Assert.False(ShaderPrep.Needed(_root, settings));
            Assert.True(ShaderPrep.Needed(_root, Variables("GPU-B")));
            Assert.True(ShaderPrep.Needed(_root, Variables(exe: "AstroBot-NonRT-SoftAssert.exe")));
            File.AppendAllText(Path.Combine(_root, "AstroBot.exe"), "changed");
            Assert.True(ShaderPrep.Needed(_root, settings));
        }

        [Fact]
        public void DisabledCacheAndMissingSelectedExecutableSkipPreparation()
        {
            var settings = Variables();
            settings["ASTROHYBRID_SHADER_CACHE"] = "0";
            Assert.False(ShaderPrep.Needed(_root, settings));
            settings["ASTROHYBRID_SHADER_CACHE"] = "1";
            settings["ASTROHYBRID_EXE"] = "missing.exe";
            Assert.Null(ShaderPrep.ExecutablePath(_root, settings));
            Assert.False(ShaderPrep.Needed(_root, settings));
        }

        private static Dictionary<string, string> LaunchEnvironment() =>
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["KYTY_UNIFORM_BUFFERS"] = "1",
                ["KYTY_SUBMIT_MIN_INTERVAL_US"] = "500",
                ["KYTY_GPU_WIDTH"] = "1920",
                ["KYTY_GPU_HEIGHT"] = "1080",
                ["KYTY_GPU_PRESENT_MODE"] = "Immediate",
                ["KYTY_CP_PRIORITY"] = "2",
                ["ASTROHYBRID_FPS_LIMIT"] = "60",
                ["Path"] = @"C:\Windows"
            };

        [Fact]
        public void CodegenSwitchesInvalidateMarkerButPresentationSettingsDoNot()
        {
            var settings = Variables();
            var prepared = LaunchEnvironment();
            ShaderPrep.MarkDone(_root, settings, prepared);
            Assert.False(ShaderPrep.Needed(_root, settings, LaunchEnvironment()));

            // Window, presentation, priority and launcher-only settings keep the prepared caches.
            var presentation = LaunchEnvironment();
            presentation["KYTY_GPU_WIDTH"] = "3440";
            presentation["KYTY_GPU_HEIGHT"] = "1440";
            presentation["KYTY_GPU_PRESENT_MODE"] = "Mailbox";
            presentation["KYTY_GPU_FULLSCREEN"] = "1";
            presentation["KYTY_CP_PRIORITY"] = "1";
            presentation["KYTY_SUBMIT_WAIT_BEFORE_SIGNAL"] = "1";
            presentation["ASTROHYBRID_FPS_LIMIT"] = "120";
            presentation["Path"] = @"C:\Other";
            Assert.False(ShaderPrep.Needed(_root, settings, presentation));

            // A codegen switch the game would start with, new or changed, needs another preparation.
            var added = LaunchEnvironment();
            added["KYTY_BRANCHLESS_LOADS"] = "1";
            Assert.True(ShaderPrep.Needed(_root, settings, added));
            var changed = LaunchEnvironment();
            changed["KYTY_UNIFORM_BUFFERS"] = "0";
            Assert.True(ShaderPrep.Needed(_root, settings, changed));
            var removed = LaunchEnvironment();
            removed.Remove("KYTY_UNIFORM_BUFFERS");
            Assert.True(ShaderPrep.Needed(_root, settings, removed));
        }

        [Fact]
        public void SwitchDigestIgnoresNameCaseAndOrder()
        {
            var upper = new Dictionary<string, string> { ["KYTY_UNIFORM_BUFFERS"] = "1", ["KYTY_NATIVE_FMINMAX"] = "1" };
            var lower = new Dictionary<string, string> { ["kyty_native_fminmax"] = "1", ["kyty_uniform_buffers"] = "1" };
            Assert.Equal(ShaderPrep.SwitchDigest(upper), ShaderPrep.SwitchDigest(lower));
            Assert.NotEqual(ShaderPrep.SwitchDigest(upper), ShaderPrep.SwitchDigest(new Dictionary<string, string> { ["KYTY_UNIFORM_BUFFERS"] = "1" }));
        }

        [Fact]
        public void ParseEnvironmentReadsSetOutput()
        {
            var environment = ShaderPrep.ParseEnvironment(new[]
            {
                @"=C:=C:\Games", "Path=C:\\Windows", "KYTY_LOOP_GUARD_SHADERS=a=b", "", "not a variable",
                ShaderPrep.PrintEnvironmentVariable + "=1", "kyty_gpu_width=2560"
            });
            Assert.Equal(@"C:\Windows", environment["PATH"]);
            Assert.Equal("a=b", environment["KYTY_LOOP_GUARD_SHADERS"]);
            Assert.Equal("2560", environment["KYTY_GPU_WIDTH"]);
            Assert.False(environment.ContainsKey(ShaderPrep.PrintEnvironmentVariable));
            Assert.Equal(3, environment.Count);
        }

        // The shipped Run-AstroHybrid.bat, run in print mode from an install folder with a non-ASCII name:
        // its defaults and u59-preset.cmd apply under the launcher's variables, and the game does not start.
        [Fact]
        public void LaunchEnvironmentComesFromTheBatchFileWithoutStartingTheGame()
        {
            var install = Path.Combine(_root, "Instalación Ñ 游戏");
            var runHybrid = Path.Combine(install, "Build", "RunHybrid");
            Directory.CreateDirectory(runHybrid);
            File.Copy(Path.Combine(RepositoryRoot(), "Run-AstroHybrid.bat"), Path.Combine(install, "Run-AstroHybrid.bat"));
            File.WriteAllText(Path.Combine(runHybrid, "AstroBot.exe"), "not a program");
            File.WriteAllText(Path.Combine(runHybrid, "u59-preset.cmd"),
                "@rem test preset\r\nif not defined KYTY_UNIFORM_BUFFERS set \"KYTY_UNIFORM_BUFFERS=1\"\r\n" +
                "if not defined KYTY_GPU_WIDTH set \"KYTY_GPU_WIDTH=640\"\r\n");
            File.WriteAllText(Path.Combine(runHybrid, "app0-aliases.txt"), "/app0/data=D:\\Dump\\data\r\n");

            var launcher = new LauncherService(install);
            var environment = launcher.ReadLaunchEnvironment(new Dictionary<string, string>
            {
                ["KYTY_GPU_WIDTH"] = "2560",
                ["ASTROHYBRID_FPS_LIMIT"] = "60"
            });

            Assert.NotNull(environment);
            Assert.Equal("2560", environment!["KYTY_GPU_WIDTH"]);           // launcher over preset and defaults
            Assert.Equal("1", environment["KYTY_UNIFORM_BUFFERS"]);         // u59-preset.cmd
            Assert.Equal("500", environment["KYTY_SUBMIT_MIN_INTERVAL_US"]); // batch file default
            Assert.Equal("PPSA21567", environment["ASTROHYBRID_CACHE_TITLE_ID"]);
            Assert.Equal("astrohybrid_host.dll", environment["KYTY_GPU_HOST_MODULE"]);
            Assert.Equal("AstroBot.exe", environment["ASTROHYBRID_EXE"]);
            Assert.Equal("/app0/data=D:\\Dump\\data", environment["APS5_PATH_ALIASES"]);
            Assert.Equal(install + Path.DirectorySeparatorChar, environment["ROOT"]);
            Assert.False(environment.ContainsKey(ShaderPrep.PrintEnvironmentVariable));
            Assert.False(Directory.Exists(Path.Combine(install, "Logs")));   // returned before the game start
        }

        [Fact]
        public void BatchFileWithoutPrintSwitchIsNotRun()
        {
            var install = Path.Combine(_root, "old");
            Directory.CreateDirectory(install);
            var started = Path.Combine(install, "started.txt");
            File.WriteAllText(Path.Combine(install, "Run-AstroHybrid.bat"), "@echo off\r\necho started> \"%~dp0started.txt\"\r\nset\r\n");
            Assert.Null(new LauncherService(install).ReadLaunchEnvironment(new Dictionary<string, string>()));
            Assert.False(File.Exists(started));
        }

        private static string RepositoryRoot()
        {
            for (var directory = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory); directory != null; directory = directory.Parent)
            {
                if (File.Exists(Path.Combine(directory.FullName, "Run-AstroHybrid.bat")) &&
                    Directory.Exists(Path.Combine(directory.FullName, "AstroHybrid.App")))
                    return directory.FullName;
            }
            throw new DirectoryNotFoundException("Repository root with Run-AstroHybrid.bat not found");
        }

        public void Dispose() => Directory.Delete(_root, recursive: true);
    }
}
