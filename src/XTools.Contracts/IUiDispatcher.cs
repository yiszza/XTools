namespace XTools.Contracts;

/// <summary>
/// 宿主 UI 线程调度器。插件在后台线程完成工作后，通过它把界面操作切回 UI 线程。
/// 契约只暴露这三个能力，宿主可以用 Avalonia、WPF 或测试用的同步实现。
/// Host UI thread dispatcher. Plugins marshal UI work back to the UI thread through it after finishing background work.
/// The contract exposes only these three members; the host may implement it with Avalonia, WPF, or a synchronous implementation for tests.
/// </summary>
public interface IUiDispatcher
{
    /// <summary>
    /// 当前线程是否就是 UI 线程。
    /// Whether the calling thread is the UI thread.
    /// </summary>
    /// <returns>
    /// 是 UI 线程时为 <see langword="true"/>。
    /// <see langword="true"/> when the calling thread is the UI thread.
    /// </returns>
    bool CheckAccess();

    /// <summary>
    /// 把操作投递到 UI 线程，不等待完成。
    /// Queues the action onto the UI thread without waiting for it to finish.
    /// </summary>
    /// <param name="action">
    /// 要执行的操作。
    /// The action to run.
    /// </param>
    void Post(Action action);

    /// <summary>
    /// 把操作投递到 UI 线程并等待完成。
    /// Queues the action onto the UI thread and waits for it to finish.
    /// </summary>
    /// <param name="action">
    /// 要执行的操作。
    /// The action to run.
    /// </param>
    /// <returns>
    /// 表示执行完成的任务。
    /// A task that completes when the action has run.
    /// </returns>
    Task InvokeAsync(Action action);
}
