using System.Globalization;
using Avalonia.Controls;
using Avalonia.Interactivity;
using XTools.Core;
using XTools.Core.Store;
using XTools.Localization;
using XTools.ViewModels;

namespace XTools.Views.Settings;

internal sealed class ReleaseRow(StoreItemViewModel item, StoreVersion release)
{
    public StoreVersion Release => release;
    public string VersionText => "v" + release.Version;
    public string Action => item.VersionAction(release);
    public bool Selectable => release.Compatible &&
        !(SemVer.TryParse(item.InstalledVersion, out var current) &&
          SemVer.TryParse(release.Version, out var target) && current == target);
    public bool Recommended => release.Compatible && release.Version == item.Info.Version &&
        (item.CanInstall || !Selectable);
    public bool Primary => Recommended && Selectable && item.CanInstall;
    public string Notes => string.IsNullOrWhiteSpace(release.Changelog)
        ? Strings.store_no_changes.CurrentValue : release.Changelog.Trim();
    public bool HasDate => !string.IsNullOrWhiteSpace(release.PublishedAt);
    public string? Date => DateTimeOffset.TryParse(release.PublishedAt, CultureInfo.InvariantCulture,
        DateTimeStyles.None, out var date) ? date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : release.PublishedAt;
    public bool HasRequirement => SemVer.TryParse(release.MinHostVersion, out var minimum) && minimum > AppInfo.HostSemVer;
    public string Requirement => string.Format(Strings.store_requires_host.CurrentValue, release.MinHostVersion);
}

internal partial class PluginVersionsWindow : Window
{
    public PluginVersionsWindow(StoreItemViewModel item, IReadOnlyList<StoreVersion> versions)
    {
        InitializeComponent();
        if (versions.Count < 3)
            Height = versions.Count == 1 ? 300 : 384;
        Title = $"{item.Name} · {Strings.store_versions.CurrentValue}";
        DataContext = item;
        Releases.ItemsSource = versions.Select(version => new ReleaseRow(item, version)).ToArray();
    }

    private void OnDismiss(object? sender, RoutedEventArgs e) => Close();

    private void OnSelect(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: ReleaseRow { Selectable: true } row })
            Close(row.Release);
    }
}
