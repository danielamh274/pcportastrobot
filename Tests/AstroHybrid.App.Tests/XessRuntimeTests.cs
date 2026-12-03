using System;
using System.IO;
using AstroHybrid.App.Models;
using AstroHybrid.App.Services;
using Xunit;

namespace AstroHybrid.App.Tests
{
    public sealed class XessRuntimeTests
    {
        [Theory]
        [InlineData(false, false)]
        [InlineData(true, false)]
        [InlineData(false, true)]
        [InlineData(true, true)]
        public void UsesInstalledRuntimeForRecommendation(bool inRoot, bool inRunHybrid)
        {
            var root = Path.Combine(Path.GetTempPath(), "astrohybrid-xess-" + Guid.NewGuid().ToString("N"));
            var runHybrid = Path.Combine(root, "Build", "RunHybrid");
            Directory.CreateDirectory(runHybrid);
            try
            {
                if (inRoot) File.WriteAllText(Path.Combine(root, "libxess.dll"), "");
                if (inRunHybrid) File.WriteAllText(Path.Combine(runHybrid, "libxess.dll"), "");
                var folder = LauncherService.XessFolder(root);
                var expectedFolder = inRunHybrid ? runHybrid : inRoot ? root : null;
                Assert.Equal(expectedFolder, folder);

                var gpu = new GpuAdapter { Vendor = "Intel", SupportsXess = true, IsDiscrete = true };
                var hardware = new HardwareInfo { Gpus = { gpu } };
                Assert.Equal(expectedFolder == null ? 0 : 3,
                    HardwareDetector.RecommendUpscaler(hardware, 2, xessInstalled: folder != null));

                gpu.SupportsXess = false;
                Assert.Equal(0, HardwareDetector.RecommendUpscaler(hardware, 2, xessInstalled: folder != null));
            }
            finally
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }
}
