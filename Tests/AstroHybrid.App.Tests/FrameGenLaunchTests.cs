using System;
using System.IO;
using AstroHybrid.App.Models;
using AstroHybrid.App.Services;
using Xunit;

namespace AstroHybrid.App.Tests
{
    public sealed class FrameGenLaunchTests : IDisposable
    {
        private readonly string _root = Path.Combine(Path.GetTempPath(), "astrohybrid-fg-" + Guid.NewGuid().ToString("N"));

        [Theory]
        [InlineData(null)]
        [InlineData("sl.interposer.dll")]
        [InlineData("sl.common.dll")]
        [InlineData("sl.dlss_g.dll")]
        [InlineData("sl.reflex.dll")]
        [InlineData("sl.pcl.dll")]
        [InlineData("nvngx_dlssg.dll")]
        public void UnavailableFrameGenerationUsesTheConfiguredGameLimit(string? missing)
        {
            if (missing != null) StageRuntime(missing);
            var settings = new AppSettings { Fps = 5, Upscale = 1, FrameGenMode = 4, FrameGenTarget = 4, LowLatency = true };
            var env = new LauncherService(_root).BuildEnvironmentVariables(settings, null, "NVIDIA");

            Assert.Equal("60", env["ASTROHYBRID_FPS_LIMIT"]);
            Assert.Equal("0", env["ASTROHYBRID_DLSSG"]);
            Assert.Equal("1", env["ASTROHYBRID_DLSS"]);
            Assert.Equal("1", env["ASTROHYBRID_LOW_LATENCY"]);
            Assert.False(env.ContainsKey("ASTROHYBRID_DLSSG_FRAMES"));
            Assert.False(env.ContainsKey("ASTROHYBRID_DLSSG_TARGET"));
        }

        [Theory]
        [InlineData(4, 4, "30", "3", null)]
        [InlineData(1, 5, "72", "1", "144")]
        [InlineData(2, 0, "unlimited", "1", null)]
        public void InstalledFrameGenerationUsesThePresentationPlan(int mode, int target, string gameLimit,
            string generated, string? screenTarget)
        {
            StageRuntime();
            var settings = new AppSettings { Fps = 5, Upscale = 1, FrameGenMode = mode, FrameGenTarget = target };
            var env = new LauncherService(_root).BuildEnvironmentVariables(settings, null, "NVIDIA");

            Assert.Equal("1", env["ASTROHYBRID_DLSSG"]);
            Assert.Equal("1", env["ASTROHYBRID_CUDA_HOLE"]);
            Assert.Equal(gameLimit, env["ASTROHYBRID_FPS_LIMIT"]);
            Assert.Equal(generated, env["ASTROHYBRID_DLSSG_FRAMES"]);
            env.TryGetValue("ASTROHYBRID_DLSSG_TARGET", out var actualTarget);
            Assert.Equal(screenTarget, actualTarget);
        }

        private void StageRuntime(string? missing = null)
        {
            var folder = Path.Combine(_root, "Build", "RunHybrid");
            Directory.CreateDirectory(folder);
            foreach (var file in new[] { "sl.interposer.dll", "sl.common.dll", "sl.dlss_g.dll",
                "sl.reflex.dll", "sl.pcl.dll", "nvngx_dlssg.dll" })
            {
                if (file != missing) File.WriteAllText(Path.Combine(folder, file), "");
            }
        }

        public void Dispose()
        {
            if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
        }
    }
}
