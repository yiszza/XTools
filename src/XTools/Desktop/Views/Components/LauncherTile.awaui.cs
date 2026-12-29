using XTools.ViewModels;

namespace XTools.Desktop.Views.Components;

public partial class LauncherTile
{
    private ComponentRefresh? _refresh;

    private string TileClass
    {
        get
        {
            var tile = Item is TopItemViewModel ? "xt-tile xt-cmd-tile" : "xt-tile";
            return Item.IsSelected ? tile + " is-selected" : Item.IsHovered ? tile + " is-hovered" : tile;
        }
    }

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
