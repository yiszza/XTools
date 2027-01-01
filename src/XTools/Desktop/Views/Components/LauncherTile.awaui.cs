using XTools.Localization;
using XTools.ViewModels;

namespace XTools.Desktop.Views.Components;

public partial class LauncherTile
{
    private ComponentRefresh? _refresh;

    private bool IsWebSearch => Item is CommandStripItemViewModel
        { Entry.PluginId: "builtin", Entry.CommandId: "websearch" };

    private string? Detail => IsWebSearch ? Strings.search_web_hint.CurrentValue
        : (Item as CommandStripItemViewModel)?.Entry.Description;

    private string AccessibleTitle => (Item as QuickAppItemViewModel)?.AccessibleTitle ?? Title;

    // 短名称在常规网格里有足够空间，避免悬停提示遮挡相邻入口。
    // Short labels fit the regular grid. A duplicate tooltip would cover neighbouring tiles.
    private string? ToolTipContent => !Compact && Root?.ViewportSize.Width >= 560 &&
        Title.Length <= 7 && Item is not QuickAppItemViewModel { TileDetail: not null }
            ? null : AccessibleTitle;

    private string TileClass => Item.IsSelected ? "xt-tile is-selected"
        : Item.IsHovered ? "xt-tile is-hovered" : "xt-tile";

    // LauncherView keys this component by the model instance for its entire lifetime.
    protected override void OnMount()
    {
        base.OnMount();
        _refresh = new ComponentRefresh(Invalidate);
        _refresh.Observe(Item);
    }

    protected override void OnUnmount()
    {
        _refresh?.Dispose();
        _refresh = null;
        Item.IsHovered = false;
        base.OnUnmount();
    }

    private void Hover(bool hovered) => Item.IsHovered = hovered;
}
