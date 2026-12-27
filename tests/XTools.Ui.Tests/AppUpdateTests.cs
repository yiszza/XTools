using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using ProMarkdown.Controls;
using Velopack;
using Velopack.Exceptions;
using Velopack.Locators;
using Velopack.Sources;
using XTools.Core;
using XTools.Localization;
using XTools.Platform;
using XTools.ViewModels;
using XTools.Views.Settings;
using Xunit;

namespace XTools.Ui.Tests;

public sealed class AppUpdateTests
{
    [AvaloniaFact]
    public void UnpackagedBuildShowsSetupHintAndHostVersion()
    {
        var about = new AboutPageViewModel(new AppPaths());
        var page = new AboutPage(about);
        Assert.False(page.FindControl<Expander>("NotesPanel")!.IsVisible);
        Assert.False(about.CanUpdate);
        Assert.False(about.UpdateCommand.CanExecute(null));
        Assert.Equal(Strings.update_setup.CurrentValue, about.UpdateStatus);
        Assert.Equal(typeof(App).Assembly.GetName().Version!.ToString(3), about.Version);
        Assert.Equal(AppInfo.HostSemVer.ToString(), about.Version);
    }

    [AvaloniaFact]
    public async Task UserControlsEachStepAndCanResumeAfterClosingSettings()
    {
        var updates = new FakeUpdates();
        var about = new AboutPageViewModel(new AppPaths(), updates);
        var page = new AboutPage(about);
        Assert.False(about.HasReleaseNotes);
        Assert.Equal(0, updates.Checks);
        await about.UpdateCommand.ExecuteAsync(null);
        Assert.Equal(Strings.update_download.CurrentValue, about.UpdateAction);
        Assert.Null(updates.PendingRelease);
        Assert.True(page.FindControl<Expander>("NotesPanel")!.IsVisible);
        Assert.Equal("## 修复", page.FindControl<MarkdownTextBlock>("NotesViewer")!.Markdown);
        await about.UpdateCommand.ExecuteAsync(null);
        Assert.Equal(Strings.update_restart.CurrentValue, about.UpdateAction);
        Assert.False(updates.Restarted);
        var reopened = new AboutPageViewModel(new AppPaths(), updates);
        Assert.Equal("## 修复", reopened.ReleaseNotes);
        await reopened.UpdateCommand.ExecuteAsync(null);
        Assert.True(updates.Restarted);
        Assert.Equal(1, updates.Checks);
    }

    [AvaloniaFact]
    public async Task NetworkFailureCancellationAndRetryDoNotTriggerRestart()
    {
        var updates = new FakeUpdates { Offline = true, DelayDownload = true };
        var about = new AboutPageViewModel(new AppPaths(), updates);
        await about.UpdateCommand.ExecuteAsync(null);
        Assert.Contains("offline", about.UpdateStatus);
        updates.Offline = false;
        await about.UpdateCommand.ExecuteAsync(null);
        var download = about.UpdateCommand.ExecuteAsync(null);
        Assert.True(about.IsDownloading);
        Assert.True(about.UpdateCommand.CanExecute(null));
        await about.UpdateCommand.ExecuteAsync(null);
        await download;
        Assert.False(about.IsDownloading);
        Assert.Equal(Strings.update_download.CurrentValue, about.UpdateAction);
        updates.DelayDownload = false;
        await about.UpdateCommand.ExecuteAsync(null);
        Assert.Equal("0.1.1", updates.PendingRelease?.Version);
        Assert.False(updates.Restarted);
    }

    [Fact]
    public async Task LocalFeedRejectsCorruptionAndOlderVersionsAndStagesNewerPackage()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var feed = root.CreateSubdirectory("feed");
            var cache = root.CreateSubdirectory("packages");
            const string id = "XTools.Desktop";
            const string fileName = "XTools.Desktop-0.1.1-full.nupkg";
            var path = Path.Combine(feed.FullName, fileName);
            using (var zip = ZipFile.Open(path, ZipArchiveMode.Create))
            {
                using var writer = new StreamWriter(zip.CreateEntry(id + ".nuspec").Open());
                writer.Write("<package><metadata><id>XTools.Desktop</id><version>0.1.1</version>" +
                             "<releaseNotes>## 修复</releaseNotes><channel>win</channel><authors>XTools</authors><description>Test</description></metadata></package>");
            }

            var bytes = File.ReadAllBytes(path);
            var asset = new
            {
                PackageId = id, Version = "0.1.1", Type = "Full", FileName = fileName,
                NotesMarkdown = "## 修复", Size = bytes.Length, SHA256 = Convert.ToHexString(SHA256.HashData(bytes)),
            };
            File.WriteAllText(Path.Combine(feed.FullName, "releases.win.json"), JsonSerializer.Serialize(new { Assets = new[] { asset } }));
            TestVelopackLocator Locator(string version) =>
                new(id, version, cache.FullName, root.FullName, root.FullName, "Update.exe", "win");
            AppUpdates Create(string version) => new(new UpdateManager(new SimpleFileSource(feed), locator: Locator(version)));

            Assert.Null(await Create("0.1.1").CheckAsync());
            Assert.Null(await Create("0.1.2").CheckAsync());
            var locator = Locator("0.1.0");
            var fallback = new UpdateManager(new SimpleFileSource(feed), locator: locator);
            var updates = new AppUpdates(new RateLimitedManager(feed, locator), fallback);
            Assert.Equal(new AppRelease("0.1.1", "## 修复"), await updates.CheckAsync());
            File.WriteAllBytes(path, new byte[bytes.Length]);
            await Assert.ThrowsAsync<ChecksumFailedException>(() => updates.DownloadAsync(_ => { }, TestContext.Current.CancellationToken));
            Assert.Null(updates.PendingRelease);
            File.WriteAllBytes(path, bytes);
            await updates.DownloadAsync(_ => { }, TestContext.Current.CancellationToken);
            Assert.Equal(new AppRelease("0.1.1", "## 修复"), Create("0.1.0").PendingRelease);
        }
        finally
        {
            root.Delete(true);
        }
    }

    private sealed class RateLimitedManager(DirectoryInfo feed, IVelopackLocator locator)
        : UpdateManager(new SimpleFileSource(feed), locator: locator)
    {
        public override Task<UpdateInfo?> CheckForUpdatesAsync() =>
            throw new HttpRequestException("rate limited", null, HttpStatusCode.Forbidden);
    }

    private sealed class FakeUpdates : IAppUpdates
    {
        public bool Offline { get; set; }
        public bool DelayDownload { get; set; }
        public bool Restarted { get; private set; }
        public AppRelease? PendingRelease { get; private set; }
        public int Checks { get; private set; }

        public Task<AppRelease?> CheckAsync()
        {
            Checks++;
            if (Offline)
            {
                throw new HttpRequestException("offline");
            }

            return Task.FromResult<AppRelease?>(new AppRelease("0.1.1", "## 修复"));
        }

        public async Task DownloadAsync(Action<int> progress, CancellationToken cancellationToken)
        {
            if (DelayDownload)
            {
                await Task.Delay(Timeout.Infinite, cancellationToken);
            }

            PendingRelease = new AppRelease("0.1.1", "## 修复");
        }

        public Task RestartAsync()
        {
            Restarted = true;
            return Task.CompletedTask;
        }
    }
}
