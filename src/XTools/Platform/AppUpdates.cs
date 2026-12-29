using System.Net;
using Velopack;
using Velopack.Sources;

namespace XTools.Platform;

internal sealed record AppRelease(string Version, string? Notes)
{
    public static AppRelease? FromAsset(VelopackAsset? asset) =>
        asset == null ? null : new(asset.Version.ToString(), asset.NotesMarkdown?.Trim());
}

internal interface IAppUpdates
{
    AppRelease? PendingRelease { get; }
    Task<AppRelease?> CheckAsync();
    Task DownloadAsync(Action<int> progress, CancellationToken cancellationToken);
    Task RestartAsync();
}

internal sealed class AppUpdates(UpdateManager primary, UpdateManager? latestRelease = null) : IAppUpdates
{
    private const string PackageId = "XTools.Desktop";
    private const string Repository = "https://github.com/yiszza/XTools";
    private UpdateManager _manager = primary;
    private UpdateInfo? _available;

    public static AppUpdates? Create()
    {
        if (!File.Exists(Path.Combine(AppContext.BaseDirectory, "sq.version")))
        {
            return null;
        }

        var source = new GithubSource(Repository, null, prerelease: false);
        var manager = new UpdateManager(source);
        return manager.IsInstalled && !manager.IsPortable && manager.AppId == PackageId
            ? new AppUpdates(manager, new UpdateManager(Repository + "/releases/latest/download/"))
            : null;
    }

    public AppRelease? PendingRelease => AppRelease.FromAsset(_manager.UpdatePendingRestart);

    public async Task<AppRelease?> CheckAsync()
    {
        UpdateInfo? update;
        try
        {
            update = await _manager.CheckForUpdatesAsync().ConfigureAwait(false);
        }
        catch (HttpRequestException ex) when (latestRelease != null && _manager != latestRelease &&
            ex.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests)
        {
            // Public release assets remain available when GitHub limits anonymous REST API requests.
            _manager = latestRelease;
            update = await latestRelease.CheckForUpdatesAsync().ConfigureAwait(false);
        }

        if (update != null && (update.IsDowngrade || update.TargetFullRelease.PackageId != PackageId))
        {
            throw new InvalidDataException("Unexpected XTools release.");
        }

        _available = update;
        return AppRelease.FromAsset(update?.TargetFullRelease);
    }

    public Task DownloadAsync(Action<int> progress, CancellationToken cancellationToken) =>
        _manager.DownloadUpdatesAsync(_available ?? throw new InvalidOperationException(), progress, cancellationToken);

    public Task RestartAsync()
    {
        var desktop = AwAUI.UI.Application.Current as Desktop.LauncherApplication;
        if (desktop is null) throw new InvalidOperationException();
        var pending = _manager.UpdatePendingRestart ?? throw new FileNotFoundException();
        // Let the existing shutdown path flush settings, clipboard and plugins before replacing current.
        _manager.WaitExitThenApplyUpdates(pending, restart: true);
        desktop.Quit();
        return Task.CompletedTask;
    }
}
