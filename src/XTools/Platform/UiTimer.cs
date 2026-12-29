using XTools.Contracts;

namespace XTools.Platform;

/// <summary>Post at most one outstanding tick. Restarts invalidate already queued ticks.</summary>
internal sealed class UiTimer(IUiDispatcher dispatcher, int milliseconds) : IDisposable
{
    private CancellationTokenSource? _active;
    public event EventHandler? Tick;

    public void Start()
    {
        Stop();
        _active = new();
        _ = RunAsync(_active.Token);
    }

    private async Task RunAsync(CancellationToken token)
    {
        try
        {
            while (!token.IsCancellationRequested)
            {
                await Task.Delay(milliseconds, token).ConfigureAwait(false);
                await dispatcher.InvokeAsync(() =>
                {
                    if (!token.IsCancellationRequested) Tick?.Invoke(this, EventArgs.Empty);
                }).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
    }

    public void Stop()
    {
        _active?.Cancel();
        _active?.Dispose();
        _active = null;
    }

    public void Dispose() => Stop();
}
