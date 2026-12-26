using System.Diagnostics;
using System.Runtime;
using System.Runtime.InteropServices;

namespace XTools.Platform;

/// <summary>
/// 进程内存快照，单位 MB。
/// A process memory snapshot, in MB.
/// </summary>
/// <param name="WorkingSetMb">
/// 总工作集。
/// The total working set.
/// </param>
/// <param name="PrivateWorkingSetMb">
/// 专用工作集（任务管理器显示值）。
/// The private working set (the value Task Manager shows).
/// </param>
/// <param name="PrivateBytesMb">
/// 提交内存（Private Bytes）。
/// Committed memory (private bytes).
/// </param>
/// <param name="GcHeapMb">
/// 托管堆大小。
/// The managed heap size.
/// </param>
/// <param name="GcCommittedMb">
/// GC 已提交内存。
/// The GC committed memory.
/// </param>
/// <param name="ThreadCount">
/// 线程数。
/// The thread count.
/// </param>
/// <param name="PrivateWorkingSetAvailable">
/// 系统是否成功读到非零的专用工作集。
/// Whether a non-zero private working set was read.
/// </param>
/// <param name="PrivateWorkingSetError">
/// 读取失败时的 Win32 错误码；成功为 0。
/// The Win32 error code when the read fails; 0 on success.
/// </param>
public sealed record MemorySnapshot(
    double WorkingSetMb,
    double PrivateWorkingSetMb,
    double PrivateBytesMb,
    double GcHeapMb,
    double GcCommittedMb,
    int ThreadCount,
    bool PrivateWorkingSetAvailable,
    int PrivateWorkingSetError,
    long PageFaults = 0)
{
    /// <summary>
    /// 格式化为一行报告文本。
    /// Formats the snapshot as a single report line.
    /// </summary>
    /// <param name="label">
    /// 阶段名称。
    /// The phase label.
    /// </param>
    /// <returns>
    /// 报告行。
    /// The report line.
    /// </returns>
    public string Format(string label)
    {
        var privateWs = PrivateWorkingSetAvailable
            ? $"{PrivateWorkingSetMb,6:F1}"
            : PrivateWorkingSetError == 0 ? " 不支持" : $"err{PrivateWorkingSetError}";
        return $"{label,-22} 工作集 {WorkingSetMb,7:F1} MB | 专用工作集 {privateWs} MB | 提交 {PrivateBytesMb,7:F1} MB | GC 堆 {GcHeapMb,6:F1} MB | GC 提交 {GcCommittedMb,6:F1} MB | 线程 {ThreadCount,3} | 页错误 {PageFaults}";
    }
}

/// <summary>
/// 内存诊断与显式回收工具。
/// 不在运行时周期性调用 <c>EmptyWorkingSet</c> 或强制完整 GC（那是拿页面换出换任务管理器数字，
/// 代价是首次呼出的换页延迟）；隐藏 60 秒后单次回收，诊断探针也可显式请求一次。
/// Utility for memory diagnostics and explicit trimming.
/// It never calls <c>EmptyWorkingSet</c> or forces a full GC periodically (that trades pages out for
/// a nicer Task Manager readout at the cost of a paging delay on the first show); one trim runs 60
/// seconds after hiding, and diagnostic probes can request one explicitly.
/// </summary>
public sealed class MemoryOptimizer : IDisposable
{
    /// <summary>
    /// 隐藏后多久做一次空闲回收；只做一次，不做周期回收。
    /// Delay before a single idle trim after the window is hidden; it runs once, not periodically.
    /// </summary>
    public const int IdleTrimDelayMilliseconds = 60_000;

    /// <summary>
    /// 空闲回收策略的文本说明；运行时不再设置工作集配额。
    /// Text describing the idle trim policy; no working set quota is set at runtime.
    /// </summary>
    public static string QuotaStatus => "隐藏 60 秒后单次回收，不做周期回收";

    private readonly System.Threading.Timer _idleTimer;
    private volatile bool _windowVisible;

    /// <summary>
    /// 额外裁决是否允许空闲回收（例如设置窗口打开时返回 false）。
    /// Extra veto on idle trimming, for example returning false while the settings window is open.
    /// </summary>
    public Func<bool>? ShouldTrim { get; set; }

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
        if (_windowVisible || ShouldTrim?.Invoke() == false)
        {
            return;
        }

        try
        {
            TrimIdle();
        }
        catch (Exception)
        {
            // 内存回收失败不影响启动器功能。
            // A failed memory trim does not affect launcher functionality.
        }
    }

    /// <summary>
    /// 启动完成后做一次阻塞式托管堆整理：字体回退会短暂加载大块 glyf 表，
    /// 其中部分对象很快变成垃圾；不做周期 GC，只在启动稳定后回收这一次。
    /// Performs one blocking managed heap compaction after startup settles: font fallback briefly loads
    /// large glyf tables, some of whose objects quickly become garbage. No periodic GC is scheduled.
    /// </summary>
    public static void TrimManagedHeapOnce()
    {
        GCSettings.LargeObjectHeapCompactionMode = GCLargeObjectHeapCompactionMode.CompactOnce;
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true, compacting: true);
    }

    /// <summary>
    /// 压缩托管堆并回收工作集；供空闲回收与诊断探针使用。
    /// Compacts the managed heap and trims the working set; used by idle trimming and diagnostic probes.
    /// </summary>
    public static void TrimIdle()
    {
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true, compacting: true);
        GC.WaitForPendingFinalizers();
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true, compacting: true);

        using var process = Process.GetCurrentProcess();
        try
        {
            EmptyWorkingSet(process.Handle);
        }
        catch (Exception)
        {
            // 忽略：不支持时仍保留 GC 整理的效果。
            // Ignored: the GC compaction still takes effect when this call is unsupported.
        }
    }

    /// <summary>
    /// 采集当前进程内存快照。
    /// Captures a memory snapshot of the current process.
    /// </summary>
    /// <returns>
    /// 内存快照。
    /// The memory snapshot.
    /// </returns>
    public static MemorySnapshot Capture()
    {
        using var process = Process.GetCurrentProcess();
        var gc = GC.GetGCMemoryInfo();
        var privateWorkingSet = 0d;
        var available = false;
        var error = 0;
        long pageFaults = 0;
        var counters = new ProcessMemoryCountersEx2
        {
            Cb = (uint)Marshal.SizeOf<ProcessMemoryCountersEx2>(),
        };
        if (GetProcessMemoryInfo(process.Handle, ref counters, counters.Cb))
        {
            privateWorkingSet = (double)counters.PrivateWorkingSetSize / 1048576d;
            available = privateWorkingSet > 0;
            pageFaults = counters.PageFaultCount;
        }
        else
        {
            error = Marshal.GetLastWin32Error();
        }

        return new MemorySnapshot(
            process.WorkingSet64 / 1048576d,
            privateWorkingSet,
            process.PrivateMemorySize64 / 1048576d,
            gc.HeapSizeBytes / 1048576d,
            gc.TotalCommittedBytes / 1048576d,
            process.Threads.Count,
            available,
            error,
            pageFaults);
    }

    /// <inheritdoc />
    public void Dispose() => _idleTimer.Dispose();

    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessMemoryCountersEx2
    {
        public uint Cb;
        public uint PageFaultCount;
        public nint PeakWorkingSetSize;
        public nint WorkingSetSize;
        public nint QuotaPeakPagedPoolUsage;
        public nint QuotaPagedPoolUsage;
        public nint QuotaPeakNonPagedPoolUsage;
        public nint QuotaNonPagedPoolUsage;
        public nint PagefileUsage;
        public nint PeakPagefileUsage;
        public nint PrivateUsage;
        public nint PrivateWorkingSetSize;
    }

    [DllImport("kernel32.dll", EntryPoint = "K32GetProcessMemoryInfo", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetProcessMemoryInfo(
        nint processHandle,
        ref ProcessMemoryCountersEx2 counters,
        uint size);

    [DllImport("psapi.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EmptyWorkingSet(nint processHandle);
}
