using Microsoft.Win32;

using XTools.Localization;

namespace XTools.Platform;

/// <summary>
/// 单实例。第二次启动只唤醒已有实例，不保留新进程。
/// Single instance. A second launch only signals the existing instance and does not keep a new process.
/// </summary>
public sealed class SingleInstance : IDisposable
{
    private readonly Mutex _mutex;
    private readonly EventWaitHandle _showEvent;
    private RegisteredWaitHandle? _wait;
    private bool _disposed;

    /// <summary>
    /// 创建单实例守卫。
    /// Creates the single-instance guard.
    /// </summary>
    /// <param name="mutexName">
    /// 互斥体名称。
    /// The mutex name.
    /// </param>
    /// <param name="eventName">
    /// 唤醒事件名称。
    /// The wake-up event name.
    /// </param>
    public SingleInstance(string mutexName, string eventName)
    {
        _mutex = new Mutex(initiallyOwned: true, mutexName, out var createdNew);
        IsFirstInstance = createdNew;
        _showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, eventName);
    }

    /// <summary>
    /// 是否为第一个实例。
    /// Whether this is the first instance.
    /// </summary>
    public bool IsFirstInstance { get; }

    /// <summary>
    /// 开始监听其他实例的唤醒信号。
    /// Starts listening for wake-up signals from other instances.
    /// </summary>
    /// <param name="onShow">
    /// 收到信号时的回调。
    /// The callback invoked when a signal arrives.
    /// </param>
    public void StartListening(Action onShow)
    {
        if (!IsFirstInstance)
        {
            return;
        }

        _wait = ThreadPool.RegisterWaitForSingleObject(
            _showEvent,
            (_, _) => onShow(),
            null,
            Timeout.Infinite,
            executeOnlyOnce: false);
    }

    /// <summary>
    /// 通知已有实例显示主窗口。
    /// Signals the existing instance to show its main window.
    /// </summary>
    public void SignalFirstInstance()
    {
        if (!IsFirstInstance)
        {
            _showEvent.Set();
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _wait?.Unregister(null);
        _showEvent.Dispose();

        if (IsFirstInstance)
        {
            try
            {
                _mutex.ReleaseMutex();
            }
            catch (ApplicationException)
            {
            }
        }

        _mutex.Dispose();
    }
}

/// <summary>
/// 开机自动启动注册（当前用户）。
/// Registers launch-at-startup for the current user.
/// </summary>
public static class StartupRegistration
{
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "XTools";

    // The root stub stays at the path previously used by install-host.ps1.
    internal static string LaunchPath
    {
        get
        {
            var exe = Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "XTools.exe");
            var current = new DirectoryInfo(AppContext.BaseDirectory);
            if (current.Name.Equals("current", StringComparison.OrdinalIgnoreCase) &&
                current.Parent is { } parent && File.Exists(Path.Combine(current.FullName, "sq.version")) &&
                File.Exists(Path.Combine(parent.FullName, "Update.exe")))
            {
                var stub = Path.Combine(parent.FullName, "XTools.exe");
                if (File.Exists(stub))
                {
                    return stub;
                }
            }

            return exe;
        }
    }

    internal static void RemoveForThisInstall()
    {
        if (IsEnabled(LaunchPath))
        {
            SetEnabled(false, LaunchPath, out _);
        }
    }

    /// <summary>
    /// 查询是否已登记开机启动。
    /// Checks whether launch-at-startup is registered.
    /// </summary>
    /// <param name="executablePath">
    /// 当前可执行文件路径。
    /// The current executable path.
    /// </param>
    /// <returns>
    /// 已登记时为 <see langword="true"/>。
    /// <see langword="true"/> when registered.
    /// </returns>
    public static bool IsEnabled(string executablePath)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: false);
            var value = key?.GetValue(ValueName) as string;
            return !string.IsNullOrEmpty(value) &&
                   string.Equals(value.Trim('"'), executablePath, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException)
        {
            return false;
        }
    }

    /// <summary>
    /// 设置或取消开机启动。
    /// Enables or disables launch-at-startup.
    /// </summary>
    /// <param name="enabled">
    /// 是否启用。
    /// Whether to enable it.
    /// </param>
    /// <param name="executablePath">
    /// 当前可执行文件路径。
    /// The current executable path.
    /// </param>
    /// <param name="error">
    /// 失败原因。
    /// The failure reason.
    /// </param>
    /// <returns>
    /// 成功时为 <see langword="true"/>。
    /// <see langword="true"/> on success.
    /// </returns>
    public static bool SetEnabled(bool enabled, string executablePath, out string? error)
    {
        error = null;
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKeyPath, writable: true);
            if (key is null)
            {
                error = Strings.startup_registry_failed.CurrentValue;
                return false;
            }

            if (enabled)
            {
                key.SetValue(ValueName, $"\"{executablePath}\"", RegistryValueKind.String);
            }
            else
            {
                key.DeleteValue(ValueName, throwOnMissingValue: false);
            }

            return true;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException)
        {
            error = ex.Message;
            return false;
        }
    }
}
