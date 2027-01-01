using AwAUI;
using AwAUI.Platform;
using AwAUI.UI;
using XTools.Core.Manifest;
using XTools.Core.Plugins;
using XTools.Core.Store;
using XTools.Core.Settings;
using XTools.Desktop.Views.Dialogs;
using XTools.Localization;
using XTools.ViewModels;

namespace XTools.Desktop;

internal sealed class DesktopDialogs(LauncherApplication app, Window launcher,
    Func<Window?> preferences, AwAUI.Graphics.Bitmap? icon)
{
    private readonly Dictionary<string, Window> _childWindows = new(StringComparer.Ordinal);
    internal Window? LastModalWindow { get; private set; }
    internal Window this[string key] => _childWindows[key];

    internal void ApplyTheme(AppSettings options)
    {
        foreach (var window in _childWindows.Values)
            if (window.IsVisible) DesktopTheme.Apply(window, options);
    }

    private void ShowOwned(string key, Func<Window> create)
    {
        if (_childWindows.TryGetValue(key, out var existing) && !existing.IsClosed)
        {
            if (!existing.IsVisible) existing.Show();
            DesktopTheme.Apply(existing, app.Settings.Snapshot());
            existing.BringToFront();
            existing.Activate();
            return;
        }

        var owner = preferences() is { IsVisible: true } settings ? settings : launcher is { IsVisible: true } ? launcher : null;
        var window = create();
        _childWindows[key] = window;
        window.Closed += _ =>
        {
            if (_childWindows.GetValueOrDefault(key) == window) _childWindows.Remove(key);
        };
        if (owner is not null) window.Show(owner);
        else window.Show();
        DesktopTheme.Apply(window, app.Settings.Snapshot());
        window.Activate();
    }

    private async Task<object?> ShowModalResultAsync(Window window, Window? owner = null)
    {
        LastModalWindow = window;
        window.Closed += _ =>
        {
            if (LastModalWindow == window) LastModalWindow = null;
        };
        owner ??= preferences() is { IsVisible: true } settings ? settings : null;
        if (owner is { IsVisible: true })
        {
            var task = window.ShowDialogAsync(owner);
            DesktopTheme.Apply(window, app.Settings.Snapshot());
            await task;
            return window.DialogResult;
        }
        var completion = new TaskCompletionSource<object?>(TaskCreationOptions.RunContinuationsAsynchronously);
        window.Closed += _ => completion.TrySetResult(window.DialogResult);
        window.Show();
        DesktopTheme.Apply(window, app.Settings.Snapshot());
        return await completion.Task;
    }

    private Window DialogWindow(string title, Size size, double minWidth, double minHeight, Node content, bool resizable = false, bool mica = false) =>
        new(new WindowOptions
        {
            Title = title, Icon = icon, Size = size, MinWidth = minWidth, MinHeight = minHeight,
            Resizable = resizable, Decorations = WindowDecorations.ExtendClientArea,
            ShowInTaskbar = false, StartupLocation = WindowStartupLocation.CenterOwner,
            Backdrop = mica ? WindowBackdrop.Mica : WindowBackdrop.None,
        }) { Content = content };

    internal async Task<bool> ConfirmAsync(string title, string message, string? confirmText = null,
        Window? owner = null, bool alert = false, bool destructive = false)
    {
        var view = new ConfirmDialogView
        {
            Title = title, Message = message,
            ConfirmText = confirmText ?? Strings.common_ok.CurrentValue,
            CancelText = alert ? null : Strings.common_cancel.CurrentValue,
            Destructive = destructive,
        };
        var window = DialogWindow(title, new Size(480, 230), 400, 200, view);
        return await ShowModalResultAsync(window, owner) is true;
    }

    internal async Task<bool> ShowInstallLocalDialogAsync(PluginInstallPreview preview, string folder, Window? owner = null)
    {
        var view = preview.IsValid
            ? new InstallConfirmDialogView
            {
                Heading = Strings.store_confirm_title.CurrentValue,
                Name = preview.Name ?? "", VersionText = "v" + preview.Version, Source = folder,
                TagsText = string.Join("  ·  ", preview.Tags), ConfirmText = Strings.common_install.CurrentValue,
            }
            : new InstallConfirmDialogView
            {
                Heading = Strings.extensions_install_title.CurrentValue,
                IsError = true, ErrorText = string.Join(Environment.NewLine, preview.Errors),
                Source = folder, ConfirmText = Strings.common_close.CurrentValue,
            };
        var window = DialogWindow(view.Heading, new Size(492, preview.IsValid ? 452 : 320), 440, 280, view);
        return await ShowModalResultAsync(window, owner) is true;
    }

    internal async Task<bool> ShowInstallStoreDialogAsync(StoreItemViewModel item, StoreVersion? release, string source, string? downgradeFrom, Window? owner = null)
    {
        var name = release is null ? item.Name : ManifestLocalization.ResolveName(release.Name, release.Locales);
        var tags = release is null ? item.Info.GetTags() : ManifestLocalization.ResolveTags(release.Tags, release.Locales);
        var version = release is null ? item.VersionText : "v" + release.Version;
        if (downgradeFrom is not null) version = $"v{downgradeFrom}  →  {version}";
        var view = new InstallConfirmDialogView
        {
            Heading = downgradeFrom is not null ? Strings.store_downgrade_title.CurrentValue
                : release is not null && item.CompareToInstalled(release) == 0 ? Strings.store_reinstall_title.CurrentValue
                : Strings.store_update_title.CurrentValue,
            Name = name, VersionText = version, Source = source, TagsText = string.Join("  ·  ", tags),
            Author = release is null ? item.Info.Author : release.Author,
            ConfirmText = release is null ? item.ButtonText : item.VersionAction(release), Icon = item.Image,
        };
        var window = DialogWindow(view.Heading, new Size(492, 488), 440, 300, view);
        return await ShowModalResultAsync(window, owner) is true;
    }

    internal async Task<StoreVersion?> ShowVersionsDialogAsync(StoreItemViewModel item, IReadOnlyList<StoreVersion> versions, Window? owner = null)
    {
        var view = new VersionsDialogView { Item = item, Versions = versions };
        var height = versions.Count switch { 1 => 330, 2 => 410, _ => 500 };
        var window = DialogWindow($"{item.Name} · {Strings.store_versions.CurrentValue}", new Size(584, height), 400, 300, view);
        return await ShowModalResultAsync(window, owner) as StoreVersion;
    }

    internal void OpenPluginDetailsWindow(PluginRowViewModel row) =>
        ShowOwned("details:" + row.Info.Id, () => DialogWindow(
            string.Format(Strings.details_title.CurrentValue, row.Name), new Size(760, 700), 600, 520,
            new PluginDetailsView { App = app, Row = row }, resizable: true, mica: true));

    internal void OpenPluginSettingsWindow(PluginRowViewModel row) =>
        ShowOwned("settings:" + row.Info.Id, () => DialogWindow(
            string.Format(Strings.plugin_settings_title.CurrentValue, row.Name), new Size(600, 680), 440, 340,
            new PluginSettingsWindowView { App = app, Row = row }, resizable: true));

    internal string? OpenReadmeWindow(string title, string directory)
    {
        if (!PluginReadme.TryRead(directory, out var markdown, out _, out var error))
            return error ?? Strings.readme_missing.CurrentValue;
        ShowOwned("readme:" + Path.GetFullPath(directory), () => DialogWindow(
            title + Strings.readme_title_suffix.CurrentValue, new Size(760, 600), 560, 400,
            new ReadmeWindowView { Heading = title, Markdown = markdown, BaseDirectory = directory }, resizable: true));
        return null;
    }

    internal void CloseAll()
    {
        foreach (var window in _childWindows.Values.ToArray())
            if (!window.IsClosed) window.Close();
        _childWindows.Clear();
    }
}
