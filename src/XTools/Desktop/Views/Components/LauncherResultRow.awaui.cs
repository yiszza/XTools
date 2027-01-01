namespace XTools.Desktop.Views.Components;

public partial class LauncherResultRow
{
    private ComponentRefresh? _refresh;

    private bool IsCalculation => Row.GroupEntry is { PluginId: "builtin", CommandId: "calc" }
        && Row.ItemId == "result";

    private bool IsClipboard => Row.GroupEntry is { PluginId: "builtin", CommandId: "clipboard" };
    private bool IsClearHistory => IsClipboard && Row.ItemId == "__clear_clipboard_history__";
    private bool CanCopy => IsClipboard && !IsClearHistory && Row.ItemId is not ("empty" or "unavailable");

    private string? NativeGlyph => Row.GroupEntry.PluginId != "builtin" ? null
        : (Row.GroupEntry.CommandId, Row.Emoji) switch
        {
            ("calc", _) => "\uE8EF",
            ("clipboard", "📋") when Row.Title.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
                || Row.Title.StartsWith("http://", StringComparison.OrdinalIgnoreCase) => "\uE71B",
            ("clipboard", "📋") => "\uE77F",
            ("clipboard", "🖼") => "\uEB9F",
            ("clipboard", "📁") => "\uE8B7",
            ("clipboard", "🗑") => "\uE74D",
            _ => null,
        };

    private string RowClass => (IsClearHistory ? "xt-result-item is-destructive" : "xt-result-item")
        + (Row.IsSelected ? " is-selected" : Row.IsHovered ? " is-hovered" : "");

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
