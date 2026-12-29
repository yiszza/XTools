namespace XTools.Desktop.Views.Components;

public partial class LauncherResultRow
{
    private ComponentRefresh? _refresh;

    private string RowClass => Row.IsSelected ? "xt-result-item is-selected"
        : Row.IsHovered ? "xt-result-item is-hovered" : "xt-result-item";

    // LauncherView keys this component by the model instance for its entire lifetime.
    protected override void OnMount()
    {
        base.OnMount();
        _refresh = new ComponentRefresh(Invalidate);
        _refresh.Observe(Row);
    }

    protected override void OnUnmount()
    {
        _refresh?.Dispose();
        _refresh = null;
        Row.IsHovered = false;
        base.OnUnmount();
    }

    private void Hover(bool hovered) => Row.IsHovered = hovered;
}
