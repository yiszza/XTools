using XTools.ViewModels;

namespace XTools.Desktop.Views.Components;

public partial class IconView
{
    private ComponentRefresh? _refresh;

    private IconCarrierViewModel _item = null!;

    private void SetItem(IconCarrierViewModel value)
    {
        if (ReferenceEquals(_item, value)) return;
        _item = value;
        _refresh?.Observe(value, AffectsIcon);
    }

    protected override void OnMount()
    {
        base.OnMount();
        _refresh = new ComponentRefresh(Invalidate);
        _refresh.Observe(Item, AffectsIcon);
    }

    protected override void OnUnmount()
    {
        _refresh?.Dispose();
        _refresh = null;
        base.OnUnmount();
    }

    private static bool AffectsIcon(string? name) =>
        name is nameof(Item.Image) or nameof(Item.Emoji) or nameof(Item.Glyph);
}
