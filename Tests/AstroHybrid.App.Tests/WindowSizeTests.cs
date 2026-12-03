using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using AstroHybrid.App.Models;
using AstroHybrid.App.Services;
using Xunit;

namespace AstroHybrid.App.Tests
{
    public sealed class WindowSizeTests
    {
        private static readonly int[] Heights = { 360, 540, 720, 900, 1080, 1440, 2160 };

        [Fact]
        public void SixteenByNinePresetsMatchTheDocumentedList()
        {
            var labels = WindowSizeOptions.Labels(1920, 1080);

            Assert.Equal(new[]
            {
                "Automatic (fit to screen)", "640 x 360", "960 x 540", "1280 x 720", "1600 x 900",
                "1920 x 1080", "2560 x 1440", "3840 x 2160",
            }, labels);
        }

        [Theory]
        [InlineData(1920, 1080, 16, 9)]
        [InlineData(2560, 1080, 64, 27)]
        [InlineData(3440, 1440, 43, 18)]
        [InlineData(3840, 1080, 32, 9)]
        [InlineData(5120, 1440, 32, 9)]
        public void EveryChoiceKeepsTheShapeOfTheResolution(int resolutionWidth, int resolutionHeight, int shapeWidth, int shapeHeight)
        {
            for (int index = 1; index < WindowSizeOptions.Count; index++)
            {
                WindowSizeOptions.SizeFor(index, resolutionWidth, resolutionHeight, out int width, out int height);

                Assert.Equal(Heights[index - 1], height);
                Assert.True(Math.Abs((long)width * shapeHeight - (long)height * shapeWidth) <= shapeHeight,
                    $"{width}x{height} is not {shapeWidth}:{shapeHeight}");
            }
        }

        [Fact]
        public void UltrawideAndSuperUltrawideHaveSmallChoicesForAFullHdMonitor()
        {
            WindowSizeOptions.SizeFor(3, 2560, 1080, out int ultraWidth, out int ultraHeight);
            WindowSizeOptions.SizeFor(2, 3840, 1080, out int superWidth, out int superHeight);

            Assert.Equal((1707, 720), (ultraWidth, ultraHeight));
            Assert.Equal((1920, 540), (superWidth, superHeight));
            Assert.Contains("(21:9)", WindowSizeOptions.Label(3, 2560, 1080));
            Assert.Contains("(32:9)", WindowSizeOptions.Label(2, 3840, 1080));
            Assert.DoesNotContain("(", WindowSizeOptions.Label(3, 1920, 1080));
        }

        [Theory]
        [InlineData(-1)]
        [InlineData(8)]
        [InlineData(99)]
        [InlineData(int.MinValue)]
        [InlineData(int.MaxValue)]
        public void InvalidValuesReadAsAutomatic(int value)
        {
            Assert.Equal(WindowSizeOptions.Automatic, WindowSizeOptions.Normalize(value));
            WindowSizeOptions.RuntimeSize(value, 1920, 1080, out int width, out int height);
            Assert.Equal((0, 0), (width, height));

            var settings = new AppSettings { WindowSize = value };
            settings.Sanitize();
            Assert.Equal(WindowSizeOptions.Automatic, settings.WindowSize);
        }

        [Fact]
        public void UnusableResolutionFallsBackToSixteenByNine()
        {
            WindowSizeOptions.SizeFor(3, 0, 0, out int width, out int height);

            Assert.Equal((1280, 720), (width, height));
        }

        [Fact]
        public void SettingsWithoutWindowSizeReadAsAutomatic()
        {
            var old = JsonSerializer.Deserialize<AppSettings>("{\"size\":4,\"fullscreen\":false,\"ultrawide\":true}");

            Assert.NotNull(old);
            Assert.Equal(WindowSizeOptions.Automatic, old!.WindowSize);
            Assert.Equal(4, old.Size);
        }

        [Fact]
        public void WindowSizeIsSavedAndRead()
        {
            var settings = new AppSettings { Size = 2, WindowSize = 3 };

            var json = JsonSerializer.Serialize(settings);
            var back = JsonSerializer.Deserialize<AppSettings>(json)!;

            Assert.Contains("\"windowSize\":3", json);
            Assert.Equal(3, back.WindowSize);
        }

        [Fact]
        public void SettingsFileKeepsTheResolutionIndexAndAddsOneKey()
        {
            var folder = Path.Combine(Path.GetTempPath(), "astrohybrid-window-size-" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(Path.Combine(folder, "Build"));
                File.WriteAllText(Path.Combine(folder, "Build", "astrohybrid-settings.json"), "{\"size\":5,\"ultrawide\":true,\"fullscreen\":false}");
                var manager = new SettingsManager(folder);

                var loaded = manager.Load();
                loaded.Sanitize();
                loaded.WindowSize = 2;
                manager.Save(loaded);
                var reloaded = new SettingsManager(folder).Load();

                Assert.Equal(5, reloaded.Size);
                Assert.True(reloaded.Ultrawide);
                Assert.Equal(2, reloaded.WindowSize);
            }
            finally
            {
                if (Directory.Exists(folder) && Path.GetFullPath(folder).StartsWith(Path.GetFullPath(Path.GetTempPath()), StringComparison.OrdinalIgnoreCase))
                    Directory.Delete(folder, true);
            }
        }

        [Theory]
        [InlineData(2, false, 1920, 1080)]
        [InlineData(0, false, 1280, 720)]
        [InlineData(4, true, 2560, 1080)]
        [InlineData(5, true, 3440, 1440)]
        [InlineData(6, true, 5120, 1440)]
        [InlineData(3, true, 3440, 1440)]
        public void ResolutionSizeIsTheOutputTheRuntimeReceives(int size, bool ultrawide, int width, int height)
        {
            var settings = new AppSettings { Size = size, Ultrawide = ultrawide };

            settings.ResolutionSize(out int actualWidth, out int actualHeight);

            Assert.Equal((width, height), (actualWidth, actualHeight));
        }

        [Fact]
        public void ChangingTheWindowSizeNeverChangesTheResolutionOrRendering()
        {
            var reference = Environment(new AppSettings { Size = 4, Ultrawide = true, Fullscreen = false, WindowSize = 0 });

            for (int index = 1; index < WindowSizeOptions.Count; index++)
            {
                var env = Environment(new AppSettings { Size = 4, Ultrawide = true, Fullscreen = false, WindowSize = index });

                Assert.Equal(reference["KYTY_GPU_WIDTH"], env["KYTY_GPU_WIDTH"]);
                Assert.Equal(reference["KYTY_GPU_HEIGHT"], env["KYTY_GPU_HEIGHT"]);
                Assert.Equal(reference["KYTY_GPU_FULLSCREEN"], env["KYTY_GPU_FULLSCREEN"]);
                Assert.Equal(5, env.Count);
                Assert.NotEqual("0", env[WindowSizeOptions.WidthVariable]);
            }
        }

        [Fact]
        public void AutomaticWritesZeroSoNoInheritedValueSurvives()
        {
            var env = Environment(new AppSettings { Size = 2, WindowSize = 0 });

            Assert.Equal("0", env[WindowSizeOptions.WidthVariable]);
            Assert.Equal("0", env[WindowSizeOptions.HeightVariable]);
            Assert.Equal("1920", env["KYTY_GPU_WIDTH"]);
        }

        [Fact]
        public void FullHdMonitorChoicesAreSmallerThanTheDesktop()
        {
            var env = Environment(new AppSettings { Size = 2, WindowSize = 3 });

            Assert.Equal("1280", env[WindowSizeOptions.WidthVariable]);
            Assert.Equal("720", env[WindowSizeOptions.HeightVariable]);
            Assert.Equal("1920", env["KYTY_GPU_WIDTH"]);
            Assert.Equal("1080", env["KYTY_GPU_HEIGHT"]);
        }

        [Fact]
        public void FullscreenDoesNotDropTheSavedWindowSize()
        {
            var windowed = Environment(new AppSettings { Size = 2, Fullscreen = false, WindowSize = 3 });
            var fullscreen = Environment(new AppSettings { Size = 2, Fullscreen = true, WindowSize = 3 });

            Assert.Equal("1", fullscreen["KYTY_GPU_FULLSCREEN"]);
            Assert.Equal(windowed[WindowSizeOptions.WidthVariable], fullscreen[WindowSizeOptions.WidthVariable]);
            Assert.Equal(windowed[WindowSizeOptions.HeightVariable], fullscreen[WindowSizeOptions.HeightVariable]);
        }

        [Fact]
        public void UltrawideChoiceNeverSelectsAnotherExecutableByItself()
        {
            var settings = new AppSettings { Size = 2, Ultrawide = false, WindowSize = 4 };
            bool ultrawide = settings.Ultrawide;
            int size = settings.Size;

            settings.Sanitize();

            Assert.Equal(ultrawide, settings.Ultrawide);
            Assert.Equal(size, settings.Size);
        }

        [Fact]
        public void BothLaunchersShareTheOptionsAndTheEnvironmentNames()
        {
            var root = FindRepositoryRoot();
            var avaloniaProject = File.ReadAllText(Path.Combine(root, "AstroHybrid.App.Avalonia", "AstroHybrid.App.Avalonia.csproj"));
            var backend = File.ReadAllText(Path.Combine(root, "AstroHybrid.App.Avalonia", "Services", "Backend.cs"));
            var view = File.ReadAllText(Path.Combine(root, "AstroHybrid.App.Avalonia", "Views", "GraphicsView.axaml.cs"));

            Assert.Contains(@"..\AstroHybrid.App\Models\WindowSizeOptions.cs", avaloniaProject);
            Assert.Contains("WindowSizeOptions.WidthVariable", backend);
            Assert.Contains("WindowSizeOptions.HeightVariable", backend);
            Assert.Contains("WindowSizeOptions.Labels(_settings.Width, _settings.Height)", view);
            Assert.Equal("KYTY_GPU_WINDOW_WIDTH", WindowSizeOptions.WidthVariable);
            Assert.Equal("KYTY_GPU_WINDOW_HEIGHT", WindowSizeOptions.HeightVariable);
        }

        [Fact]
        public void LinuxResolutionsGiveTheSameWindowSizesAsTheWindowsOnes()
        {
            var root = FindRepositoryRoot();
            var view = File.ReadAllText(Path.Combine(root, "AstroHybrid.App.Avalonia", "Views", "GraphicsView.axaml.cs"));
            var block = Regex.Match(view, @"UltrawideResolutions\s*=\s*\{(?<list>.*?)\};", RegexOptions.Singleline).Groups["list"].Value;
            var linux = Regex.Matches(block, @"\((?<w>\d+),\s*(?<h>\d+)\)")
                .Cast<Match>().Select(m => (int.Parse(m.Groups["w"].Value), int.Parse(m.Groups["h"].Value))).ToList();

            Assert.NotEmpty(linux);
            var windows = AppSettings.ResolutionPresets.Select(p => (p.Width, p.Height)).ToList();
            foreach (var (width, height) in linux)
            {
                Assert.Contains((width, height), windows);
                var linuxLabels = WindowSizeOptions.Labels(width, height);
                var settings = new AppSettings { Size = windows.IndexOf((width, height)), Ultrawide = AppSettings.GetAspectRatio(windows.IndexOf((width, height))) != 16 };
                settings.ResolutionSize(out int w, out int h);
                Assert.Equal(linuxLabels, WindowSizeOptions.Labels(w, h));
            }
        }

        private static Dictionary<string, string> Environment(AppSettings settings)
        {
            var env = new Dictionary<string, string>();
            LauncherService.AddDisplayEnvironment(env, settings);
            return env;
        }

        private static string FindRepositoryRoot()
        {
            var directory = new DirectoryInfo(AppContext.BaseDirectory);
            while (directory != null && !File.Exists(Path.Combine(directory.FullName, "AstroHybrid.App.Avalonia", "AstroHybrid.App.Avalonia.csproj")))
                directory = directory.Parent;
            Assert.NotNull(directory);
            return directory!.FullName;
        }
    }
}
