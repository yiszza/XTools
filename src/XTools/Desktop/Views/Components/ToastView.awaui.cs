using XTools.ViewModels;

namespace XTools.Desktop.Views.Components;

public partial class ToastView
{
    private CancellationTokenSource? _lifetime;
    private string ToastClass => $"xt-toast is-{Message.Severity.ToString().ToLowerInvariant()}";
    private string Glyph => Message.Severity switch
    {
        ToastSeverity.Success => "\uE930",
        ToastSeverity.Warning => "\uE7BA",
        ToastSeverity.Error => "\uEA39",
        _ => "\uE946",
    };

    protected override void OnMount()
    {
        base.OnMount();
        _lifetime = new();
        _ = HideAfterDelayAsync(_lifetime.Token);
    }

    protected override void OnUnmount()
    {
        _lifetime?.Cancel();
        _lifetime?.Dispose();
        _lifetime = null;
        base.OnUnmount();
    }

    private async Task HideAfterDelayAsync(CancellationToken token)
    {
        var delay = Message.Severity switch
        {
            ToastSeverity.Error => 8000,
            ToastSeverity.Warning => 6000,
            _ => 3000,
        };
        try { await Task.Delay(delay, token); }
        catch (OperationCanceledException) { return; }
        if (!token.IsCancellationRequested && IsMounted) Close();
    }

    private void Close() => Dismiss(Message);
}
