using XTools.Contracts;

namespace XTools.Platform;

/// <summary>测试或非窗口环境使用的调度器：优先投递到当前 SynchronizationContext。</summary>
public sealed class ImmediateUiDispatcher : IUiDispatcher
{
    public static ImmediateUiDispatcher Instance { get; } = new();
    private ImmediateUiDispatcher() { }
    public bool CheckAccess() => SynchronizationContext.Current is null;
    public void Post(Action action)
    {
        if (SynchronizationContext.Current is { } context) context.Post(_ => action(), null);
        else action();
    }
    public Task InvokeAsync(Action action) { action(); return Task.CompletedTask; }
}
