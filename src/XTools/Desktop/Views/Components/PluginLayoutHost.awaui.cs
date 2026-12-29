using AwAUI.UI;
using XTools.Contracts;

namespace XTools.Desktop.Views.Components;

public partial class PluginLayoutHost
{
    private ILayout? _subscribedLayout;
    private ComponentRefresh? _refresh;
    private TaskCompletionSource? _detached;

    internal static async Task WaitForDetachAsync(Task detached, Window? window)
    {
        if (detached.IsCompleted) return;
        if (window is not null)
        {
            // An inactive window may receive no more frames. Leave the current render pass
            // before driving a frame, and skip it if the regular frame already detached us.
            await Task.Yield();
            if (!detached.IsCompleted && !window.IsClosed) window.Host?.RunFrame();
        }
        await detached.WaitAsync(TimeSpan.FromSeconds(2));
    }

    protected override void OnMount()
    {
        base.OnMount();
        _refresh = new ComponentRefresh(Invalidate);
        Observe(Layout);
        if (TrackDetach is { } track)
        {
            _detached = new(TaskCreationOptions.RunContinuationsAsynchronously);
            track(_detached.Task);
        }
    }

    protected override void OnUnmount()
    {
        _refresh?.Dispose();
        Observe(null);
        _refresh = null;
        Layout = null;
        base.OnUnmount();
        _detached?.TrySetResult();
        _detached = null;
    }

    // Event accessors are plugin code. A faulty accessor must not break the render pass
    // or prevent the owner from observing detachment.
    private void Observe(ILayout? next)
    {
        if (_refresh is not { } refresh || ReferenceEquals(_subscribedLayout, next)) return;
        var previous = _subscribedLayout;
        _subscribedLayout = next;
        if (previous is not null)
        {
            try { previous.LayoutInvalidated -= refresh.Request; }
            catch (Exception ex) { OnFailure?.Invoke(previous, "unsubscribe", ex); }
        }
        if (next is not null)
        {
            try { next.LayoutInvalidated += refresh.Request; }
            catch (Exception ex) { OnFailure?.Invoke(next, "subscribe", ex); }
        }
    }

    private Node RenderCurrentNode()
    {
        Observe(Layout);
        if (Layout is not { } layout) return new Div();
        try { return layout.BuildNode() ?? new Div(); }
        catch (Exception ex)
        {
            OnFailure?.Invoke(layout, "render", ex);
            return new Div();
        }
    }
}
