using System;
using System.IO;
using AstroHybrid.App.Models;
using AstroHybrid.App.Services;
using Xunit;

namespace AstroHybrid.App.Tests
{
    // The Downscaling choice (ASTROHYBRID_PRESENT_FILTER): its values, sanitising and persistence.
    public sealed class PresentFilterSettingsTests : IDisposable
    {
        private readonly string _root = Path.Combine(Path.GetTempPath(), "astrohybrid-present-filter-" + Guid.NewGuid().ToString("N"));

        public void Dispose()
        {
            if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
        }

        [Fact]
        public void DefaultIsArea()
        {
            var settings = new AppSettings();
            Assert.Equal(0, settings.PresentFilter);
            Assert.Equal("area", settings.PresentFilterMode);
        }

        [Theory]
        [InlineData(0, "area")]
        [InlineData(1, "bilinear")]
        [InlineData(2, "box")]
        [InlineData(3, "area")]  // out of range: the default, before and after Sanitize
        [InlineData(-1, "area")]
        public void IndexMapsToTheRendererValue(int index, string expected)
        {
            var settings = new AppSettings { PresentFilter = index };
            Assert.Equal(expected, settings.PresentFilterMode);
            settings.Sanitize();
            Assert.Equal(expected, settings.PresentFilterMode);
            Assert.InRange(settings.PresentFilter, 0, AppSettings.PresentFilterValues.Length - 1);
        }

        [Fact]
        public void ChoiceSurvivesSaveAndLoad()
        {
            new SettingsManager(_root).Save(new AppSettings { PresentFilter = 2 });
            var loaded = new SettingsManager(_root).Load();
            Assert.Equal(2, loaded.PresentFilter);
            Assert.Equal("box", loaded.PresentFilterMode);
            Assert.Contains("\"presentFilter\": 2", File.ReadAllText(new SettingsManager(_root).GetSettingsPath()));
        }

        [Fact]
        public void SettingsFromEarlierVersionsKeepTheirValuesAndGetTheDefault()
        {
            var path = new SettingsManager(_root).GetSettingsPath();
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, "{ \"size\": 3, \"fullscreen\": false, \"overlay\": 2 }");
            var loaded = new SettingsManager(_root).Load();
            Assert.Equal(3, loaded.Size);
            Assert.False(loaded.Fullscreen);
            Assert.Equal(2, loaded.Overlay);
            Assert.Equal("area", loaded.PresentFilterMode);
        }
    }
}
