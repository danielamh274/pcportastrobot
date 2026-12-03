using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using AstroHybrid.App.Models;
using AstroHybrid.App.Services;
using AstroHybrid.Tests;
using Xunit;

namespace AstroHybrid.App.Tests
{
    public sealed class RenderResolutionPatcherTests : IDisposable
    {
        private readonly string _root = Path.Combine(Path.GetTempPath(), "AstroHybrid-Resolution-" + Guid.NewGuid());
        private readonly string _runtime;

        public RenderResolutionPatcherTests()
        {
            _runtime = Path.Combine(_root, "Build", "RunHybrid");
            Directory.CreateDirectory(_runtime);
        }

        [Fact]
        public void FixedLaunchUsesEveryTierAndKeepsOriginalAndTemporalOutput()
        {
            var (original, patched) = RenderResolutionFixture.Create();
            string source = Path.Combine(_runtime, "AstroBot.exe");
            File.WriteAllBytes(source, original);
            DateTime sourceStamp = File.GetLastWriteTimeUtc(source);

            var fixedLaunch = LaunchEnvironment(fixed1080p: true);
            Assert.Equal("AstroBot-Fixed1080p.exe", fixedLaunch["ASTROHYBRID_EXE"]);
            string destination = Path.Combine(_runtime, fixedLaunch["ASTROHYBRID_EXE"]);
            Assert.Equal(patched, File.ReadAllBytes(destination));
            Assert.Equal(original, File.ReadAllBytes(source));
            Assert.Equal(sourceStamp, File.GetLastWriteTimeUtc(destination));

            Assert.Equal("AstroBot-Fixed1080p.exe", LaunchEnvironment(fixed1080p: true)["ASTROHYBRID_EXE"]);
            Assert.Equal(patched, File.ReadAllBytes(destination));
            Assert.Equal(sourceStamp, File.GetLastWriteTimeUtc(destination));

            var dynamicLaunch = LaunchEnvironment(fixed1080p: false);
            Assert.Equal("AstroBot.exe", dynamicLaunch["ASTROHYBRID_EXE"]);
            Assert.Equal(dynamicLaunch["KYTY_GPU_WIDTH"], fixedLaunch["KYTY_GPU_WIDTH"]);
            Assert.Equal(dynamicLaunch["KYTY_GPU_HEIGHT"], fixedLaunch["KYTY_GPU_HEIGHT"]);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(4)]
        public void UnsupportedInputLeavesOriginalAndExistingVariantIntact(int tableCount)
        {
            var (original, _) = RenderResolutionFixture.Create(tableCount);
            string source = Path.Combine(_runtime, "AstroBot.exe");
            string destination = Path.Combine(_runtime, "AstroBot-Fixed1080p.exe");
            File.WriteAllBytes(source, original);
            File.WriteAllText(destination, "previous variant");

            var error = Assert.Throws<InvalidDataException>(() => RenderResolutionPatcher.CreateFixed1080pVariant(source));
            Assert.Contains("tier width tables", error.Message);
            Assert.Equal(original, File.ReadAllBytes(source));
            Assert.Equal("previous variant", File.ReadAllText(destination));
            Assert.Equal(2, Directory.GetFiles(_runtime).Length);
        }

        [Fact]
        public void Fixed4KLaunchSelectsTheActualTierAndPreservesThePresentationRequest()
        {
            var (stock, _) = RenderResolutionFixture.Create();
            var originalSelector = Parse("80B8D58A30000074108B80B093300039C80F846FFDFFFFEB0E8B83F023000039C8");
            var patchedSelector = Parse("80B8D58A300000EB108B80B093300039C80F846FFDFFFFEB0EB8040000009039C8");
            string source = Path.Combine(_runtime, "AstroBot.exe");
            File.WriteAllBytes(source, Combine(stock, originalSelector));

            var environment = LaunchEnvironment(fixed1080p: false, fixed4K: true);
            Assert.Equal("AstroBot-Fixed4K.exe", environment["ASTROHYBRID_EXE"]);
            Assert.Equal(Combine(stock, patchedSelector), File.ReadAllBytes(Path.Combine(_runtime, environment["ASTROHYBRID_EXE"])));
            Assert.Equal(Combine(stock, originalSelector), File.ReadAllBytes(source));
            Assert.Equal("2560", environment["KYTY_GPU_WIDTH"]);
            Assert.Equal("1440", environment["KYTY_GPU_HEIGHT"]);

            File.WriteAllBytes(source, Combine(Combine(stock, originalSelector), originalSelector));
            Assert.Throws<InvalidDataException>(() => RenderResolutionPatcher.CreateFixed4KVariant(source));
        }

        [Theory]
        [InlineData(50, 1920, 1080)]
        [InlineData(60, 2304, 1296)]
        [InlineData(67, 2560, 1440)]
        [InlineData(100, 3840, 2160)]
        public void ScaleUsesAlignedSixteenByNineDimensions(int percent, int width, int height)
        {
            Assert.Equal((width, height), RenderResolutionPatcher.Scaled4KRenderSize(percent));
        }

        [Fact]
        public void Scaled4KLaunchPatchesSceneSizesAndThe4KSelectorTogether()
        {
            var (stock, scaled) = RenderResolutionFixture.Create(patchedWidth: 2304, patchedHeight: 1296);
            var selector = Parse("80B8D58A30000074108B80B093300039C80F846FFDFFFFEB0E8B83F023000039C8");
            var fixedSelector = Parse("80B8D58A300000EB108B80B093300039C80F846FFDFFFFEB0EB8040000009039C8");
            string source = Path.Combine(_runtime, "AstroBot.exe");
            File.WriteAllBytes(source, Combine(stock, selector));
            var environment = LaunchEnvironment(fixed1080p: false, fixed4K: true, percent: 60);
            Assert.Equal("AstroBot-Fixed4K.exe", environment["ASTROHYBRID_EXE"]);
            Assert.Equal(Combine(scaled, fixedSelector), File.ReadAllBytes(Path.Combine(_runtime, environment["ASTROHYBRID_EXE"])));
            Assert.Equal(Combine(stock, selector), File.ReadAllBytes(source));
            Assert.Throws<InvalidDataException>(() => RenderResolutionPatcher.CreateScaled4KVariant(source, 49));
            Assert.Throws<InvalidDataException>(() => RenderResolutionPatcher.CreateScaled4KVariant(source, 101));
        }

        private static byte[] Parse(string hex)
        {
            var bytes = new byte[hex.Length / 2];
            for (int i = 0; i < bytes.Length; i++)
                bytes[i] = Convert.ToByte(hex.Substring(i * 2, 2), 16);
            return bytes;
        }

        private static byte[] Combine(byte[] first, byte[] second)
        {
            var bytes = new byte[first.Length + second.Length];
            Buffer.BlockCopy(first, 0, bytes, 0, first.Length);
            Buffer.BlockCopy(second, 0, bytes, first.Length, second.Length);
            return bytes;
        }

        private Dictionary<string, string> LaunchEnvironment(bool fixed1080p, bool fixed4K = false, int percent = 100)
        {
            var settings = new AppSettings
                { Lighting = 1, Size = 3, Fixed1080p = fixed1080p, Fixed4K = fixed4K, RenderScalePercent = percent };
            var method = typeof(LauncherService).GetMethod("BuildEnvironmentVariables", BindingFlags.Instance | BindingFlags.NonPublic);
            return (Dictionary<string, string>)method!.Invoke(new LauncherService(_root), new object?[] { settings, null, null })!;
        }

        public void Dispose() => Directory.Delete(_root, recursive: true);
    }
}
