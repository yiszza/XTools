using Avalonia.Controls;
using Avalonia.Interactivity;
using XTools.Core;
using XTools.Core.Manifest;
using XTools.Core.Plugins;
using XTools.Core.Store;
using XTools.Localization;
using XTools.ViewModels;

namespace XTools.Views.Settings;

internal partial class PluginInstallWindow : Window
{
    public PluginInstallWindow(PluginInstallPreview preview, string folder)
    {
        InitializeComponent();
        if (!preview.IsValid)
        {
            Title = Heading.Text = Strings.extensions_install_title.CurrentValue;
            Summary.IsVisible = Warning.IsVisible = Confirm.IsVisible = false;
            Errors.IsVisible = true;
            ErrorText.Text = string.Join(Environment.NewLine, preview.Errors);
            SourceText.Text = folder;
            Origin.Margin = new Avalonia.Thickness(0, 0, 0, 18);
            Cancel.Content = Strings.common_close.CurrentValue;
            return;
        }
        SetDetails(preview.Name, preview.Version, preview.Tags, folder, null);
        Fallback.Text = "\uE8B7";
    }

    public PluginInstallWindow(StoreItemViewModel item, StoreVersion? release, string source)
    {
        InitializeComponent();
        var name = release is null ? item.Name : ManifestLocalization.ResolveName(release.Name, release.Locales);
        var tags = release is null ? item.Info.GetTags() : ManifestLocalization.ResolveTags(release.Tags, release.Locales);
        SetDetails(name, release?.Version ?? item.Info.Version, tags, source, release is null ? item.Info.Author : release.Author);
        PluginIcon.Source = item.Image;
        Fallback.IsVisible = !item.HasImage;
        Confirm.Content = release is null ? item.ButtonText : item.VersionAction(release);

        if (item.InstalledVersion is { } installed)
        {
            if (release is not null && SemVer.TryParse(installed, out var current) &&
                SemVer.TryParse(release.Version, out var target) && target < current)
                DowngradeFrom = installed;

            Title = Heading.Text = DowngradeFrom is null
                ? Strings.store_update_title.CurrentValue : Strings.store_downgrade_title.CurrentValue;
            VersionText.Text = $"v{installed}  →  {VersionText.Text}";
        }
    }

    public string? DowngradeFrom { get; }

    private void SetDetails(string? name, string? version, IReadOnlyList<string> tags, string source, string? author)
    {
        Title = Heading.Text = Strings.store_confirm_title.CurrentValue;
        Confirm.Content = Strings.common_install.CurrentValue;
        PluginName.Text = name;
        Author.Text = author;
        Author.IsVisible = !string.IsNullOrWhiteSpace(author);
        VersionText.Text = "v" + version;
        Tags.IsVisible = tags.Count > 0;
        Tags.Text = string.Join("  ·  ", tags);
        SourceText.Text = source;
        Opened += (_, _) => Cancel.Focus();
    }

    private void OnConfirm(object? sender, RoutedEventArgs e) => Close(true);
    private void OnCancel(object? sender, RoutedEventArgs e) => Close(false);
}
