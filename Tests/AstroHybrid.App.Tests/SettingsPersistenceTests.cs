using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using AstroHybrid.App.Services;
using Xunit;

namespace AstroHybrid.App.Tests
{
    public sealed class SettingsPersistenceTests : IDisposable
    {
        private readonly string _root = Path.Combine(Path.GetTempPath(), "AstroHybrid-Settings-" + Guid.NewGuid());

        [Fact]
        public async Task UpdateCheckKeepsGraphicsChangesMadeDuringTheRequest()
        {
            var settingsManager = new SettingsManager(_root);
            var settings = settingsManager.Load();
            settingsManager.Save(settings);
            using var handler = new DelayedReleases();
            using var client = new HttpClient(handler);
            var updater = new UpdateService(_root, settingsManager, client);
            var check = updater.CheckForUpdatesAsync();
            Assert.False(check.IsCompleted);

            settings.Size = 3;
            settings.UpscaleAuto = false;
            settings.Upscale = 0;
            settingsManager.Save(settings);

            handler.Respond();
            var state = await check;
            Assert.Null(state.ErrorMessage);

            var saved = new SettingsManager(_root).Load();
            Assert.Equal(3, saved.Size);
            Assert.False(saved.UpscaleAuto);
            Assert.Equal(0, saved.Upscale);
            Assert.Equal(state.LastCheckTime, saved.LastUpdateCheck);
        }

        [Fact]
        public void IgnoringAndClearingAnUpdateKeepsLaterGraphicsChanges()
        {
            var settingsManager = new SettingsManager(_root);
            using var client = new HttpClient();
            var updater = new UpdateService(_root, settingsManager, client);
            updater.IgnoreVersion("9.0.0");
            Assert.Equal("9.0.0", new SettingsManager(_root).Load().IgnoredUpdateVersion);

            var settings = settingsManager.Load();
            settings.Fullscreen = false;
            settings.Fixed1080p = true;
            settingsManager.Save(settings);

            updater.ClearIgnoredVersion();
            var saved = new SettingsManager(_root).Load();
            Assert.Null(saved.IgnoredUpdateVersion);
            Assert.False(saved.Fullscreen);
            Assert.True(saved.Fixed1080p);
        }

        public void Dispose()
        {
            if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
        }

        private sealed class DelayedReleases : HttpMessageHandler
        {
            private readonly TaskCompletionSource<HttpResponseMessage> _response =
                new(TaskCreationOptions.RunContinuationsAsynchronously);

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken) => _response.Task;

            public void Respond() =>
                _response.SetResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("[]") });
        }
    }
}
