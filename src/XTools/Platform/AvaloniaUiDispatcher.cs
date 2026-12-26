using Avalonia.Threading;
using XTools.Contracts;

namespace XTools.Platform;

/// <summary>
/// 把 Avalonia 的 UI 线程调度器适配为契约中的 <see cref="IUiDispatcher"/>。
/// Adapts the Avalonia UI thread dispatcher to the <see cref="IUiDispatcher"/> contract.
/// </summary>
public sealed class AvaloniaUiDispatcher : IUiDispatcher
{
    /// <summary>
    /// 共享实例。
    /// The shared instance.
    /// </summary>
    public static AvaloniaUiDispatcher Instance { get; } = new();

    private AvaloniaUiDispatcher()
    {
    }

    /// <inheritdoc />
    public bool CheckAccess() => Dispatcher.UIThread.CheckAccess();

    /// <inheritdoc />
    public void Post(Action action) => Dispatcher.UIThread.Post(action);

    /// <inheritdoc />
    public Task InvokeAsync(Action action) => Dispatcher.UIThread.InvokeAsync(action).GetTask();
}
