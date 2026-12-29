using System.Diagnostics;
using System.Runtime.InteropServices;

namespace XTools.Platform;

/// <summary>
/// 启动器连续隐藏 60 秒后回收一次托管堆与工作集。
/// Trims the heap and working set once after the launcher stays hidden for 60 seconds.
/// </summary>
public sealed class MemoryOptimizer : IDisposable
{
    /// <summary>
    /// 隐藏后多久做一次空闲回收；只做一次，不做周期回收。
    /// Delay before a single idle trim after the window is hidden; it runs once, not periodically.
    /// </summary>
    private const int IdleTrimDelayMilliseconds = 60_000;

    private readonly System.Threading.Timer _idleTimer;
    private volatile bool _windowVisible;

    /// <summary>
    /// 创建内存优化器。
    /// Creates the memory optimizer.
    /// </summary>
    public MemoryOptimizer()
    {
        _idleTimer = new System.Threading.Timer(
            static state => ((MemoryOptimizer)state!).OnIdleTimer(),
            this,
            Timeout.Infinite,
            Timeout.Infinite);
    }

    /// <summary>
    /// 窗口显示；取消待执行的空闲回收。
    /// Called when the window is shown; cancels any pending idle trim.
    /// </summary>
    public void OnWindowShown()
    {
        _windowVisible = true;
        _idleTimer.Change(Timeout.Infinite, Timeout.Infinite);
    }

    /// <summary>
    /// 窗口隐藏；60 秒后做一次 GC + 工作集回收，之后不再周期执行。
    /// Called when the window is hidden; runs one GC plus working set trim after 60 seconds and never repeats.
    /// </summary>
    public void OnWindowHidden()
    {
        _windowVisible = false;
        _idleTimer.Change(IdleTrimDelayMilliseconds, Timeout.Infinite);
    }

    private void OnIdleTimer()
    {
        if (_windowVisible)
        {
            return;
        }

        try
        {
            GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true, compacting: true);
            GC.WaitForPendingFinalizers();
            if (_windowVisible) return;

            GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true, compacting: true);
            using var process = Process.GetCurrentProcess();
            EmptyWorkingSet(process.Handle);
        }
        catch (Exception)
        {
            // 内存回收失败不影响启动器功能。
            // A failed memory trim does not affect launcher functionality.
        }
    }

    /// <inheritdoc />
    public void Dispose() => _idleTimer.Dispose();

    [DllImport("psapi.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EmptyWorkingSet(nint processHandle);
}
