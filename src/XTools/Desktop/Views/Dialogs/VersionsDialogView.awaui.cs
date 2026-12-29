using XTools.Platform;
using System.Globalization;
using AwAUI.UI;
using XTools.Core;
using XTools.Core.Store;
using XTools.Localization;
using XTools.ViewModels;

namespace XTools.Desktop.Views.Dialogs;

public partial class VersionsDialogView
{
    private sealed record ReleaseRow(StoreVersion Release, string VersionText, string Action, bool Selectable, bool Recommended, bool Primary, string Notes, string? Date, bool HasRequirement, string Requirement)
    {
        public static ReleaseRow Create(StoreItemViewModel item, StoreVersion release)
        {
            var selectable = release.Compatible && !(SemVer.TryParse(item.InstalledVersion, out var cur) && SemVer.TryParse(release.Version, out var tgt) && cur == tgt);
            var recommended = release.Compatible && release.Version == item.Info.Version && (item.CanInstall || !selectable);
            var date = DateTimeOffset.TryParse(release.PublishedAt, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : release.PublishedAt;
            var hasReq = SemVer.TryParse(release.MinHostVersion, out var min) && min > AppInfo.HostSemVer;
            return new ReleaseRow(release, "v" + release.Version, item.VersionAction(release), selectable, recommended, recommended && selectable && item.CanInstall,
                string.IsNullOrWhiteSpace(release.Changelog) ? Strings.store_no_changes.CurrentValue : release.Changelog.Trim(),
                string.IsNullOrWhiteSpace(release.PublishedAt) ? null : date, hasReq, string.Format(Strings.store_requires_host.CurrentValue, release.MinHostVersion));
        }
    }

    private IEnumerable<ReleaseRow> Rows => Versions.Select(v => ReleaseRow.Create(Item, v));

    private void CloseWindow() => HostWindow?.Close();
    private void Select(ReleaseRow row) { if (row.Selectable) HostWindow?.Close(row.Release); }
    private void OnKeyDown(KeyEvent e) { if (e.Key == "Escape") { e.PreventDefault(); CloseWindow(); } }
}
