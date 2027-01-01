using AwAUI.UI;

namespace XTools.Desktop.Views.Components;

public partial class HotkeyRecorder
{
    private readonly Ref<Element> _hint = new();

    protected override void OnMount()
    {
        base.OnMount();
        Root?.RequestAfterLayout(() =>
        {
            if (!IsMounted || _hint.Current is not { } hint || Scroll.Element is not { } page) return;
            var viewport = page.GetBoundingClientRect();
            var bounds = hint.GetBoundingClientRect();
            // Leave room below the recorder for validation feedback, even on a partially visible row.
            var delta = bounds.Top < viewport.Top
                ? bounds.Top - viewport.Top - 12
                : Math.Max(0, bounds.Bottom - viewport.Bottom + 104);
            if (delta != 0)
                _ = Scroll.ScrollTo(0, Scroll.OffsetY + delta, ScrollAnimation.Instant);
        });
    }
}
