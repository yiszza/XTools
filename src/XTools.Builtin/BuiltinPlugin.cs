using System.Text;
using XTools.Contracts;
using XTools.Core.Apps;
using XTools.Core.Clipboard;
using XTools.Core.Search;
using XTools.Localization;

namespace XTools.Builtin;

/// <summary>
/// 内置扩展入口：应用、计算器、网页搜索、剪贴板历史与设置。
/// Built-in plugin entry: apps, calculator, web search, clipboard history, and settings.
/// </summary>
public sealed class BuiltinPlugin : IPlugin
{
    private readonly Action? _openSettings;
    private readonly IClipboardHistoryAccessor? _clipboardHistory;
    private AppIndex? _apps;
    private IPluginContext? _context;

    /// <summary>
    /// 创建内置扩展。
    /// Creates the built-in plugin.
    /// </summary>
    /// <param name="openSettings">
    /// 打开设置窗口的回调，由宿主提供。
    /// Callback that opens the settings window, supplied by the host.
    /// </param>
    /// <param name="clipboardHistory">
    /// 剪贴板历史访问器，由宿主提供。
    /// The clipboard history accessor supplied by the host.
    /// </param>
    public BuiltinPlugin(Action? openSettings = null, IClipboardHistoryAccessor? clipboardHistory = null)
    {
        _openSettings = openSettings;
        _clipboardHistory = clipboardHistory;
    }

    /// <inheritdoc />
    public Task InitializeAsync(IPluginContext context, CancellationToken cancellationToken)
    {
        _context = context;
        _apps = new AppIndex(context.Log);
        _apps.StartPeriodicRefresh(TimeSpan.FromMinutes(10));

        // 首次扫描可能较慢，放到后台线程，避免阻塞扩展初始化（5 秒超时）。
        // The first scan can be slow, so run it on a background thread to stay within the five-second plugin init timeout.
        var apps = _apps;
        _ = Task.Run(apps.Refresh);
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public IReadOnlyDictionary<string, ICommandHandler> GetHandlers()
    {
        var context = _context ?? throw new InvalidOperationException("内置扩展尚未初始化。");
        var apps = _apps ?? throw new InvalidOperationException("应用索引尚未建立。");

        return new Dictionary<string, ICommandHandler>(StringComparer.Ordinal)
        {
            ["apps"] = new AppsHandler(apps, context),
            ["calc"] = new CalculatorHandler(),
            ["websearch"] = new WebSearchHandler(),
            ["clipboard"] = new ClipboardHistoryHandler(_clipboardHistory),
            ["settings"] = new SettingsHandler(_openSettings),
        };
    }

    /// <inheritdoc />
    public ValueTask DisposeAsync()
    {
        _apps?.Dispose();
        _apps = null;
        return ValueTask.CompletedTask;
    }
}

/// <summary>
/// 开始菜单与桌面上的一个应用入口。
/// One app entry found in the Start menu or on the desktop.
/// </summary>
internal sealed class AppEntry
{
    public AppEntry(string name, string launchPath)
    {
        var indexed = IndexedText.Build(name);
        Name = name;
        Raw = indexed.Raw;
        FullPinyin = indexed.Full;
        Initials = indexed.Initials;
        LaunchPath = launchPath;
        UsageKey = "usage:" + launchPath;
    }

    public string Id => LaunchPath;

    public string Name { get; }

    public string Raw { get; }

    public string LaunchPath { get; }

    public string UsageKey { get; }

    public required string TargetPath { get; init; }

    public required string IconPath { get; init; }

    public string FullPinyin { get; }

    public string Initials { get; }
}

/// <summary>
/// 应用索引：扫描开始菜单与桌面快捷方式，解析 .lnk，每 10 分钟刷新。
/// App index: scans Start menu and desktop shortcuts, resolves .lnk files, and refreshes every ten minutes.
/// </summary>
internal sealed class AppIndex : IDisposable
{
    private readonly IPluginLogger _log;
    private readonly TaskCompletionSource _firstScan = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private volatile IReadOnlyList<AppEntry> _entries = [];
    private Timer? _timer;
    private int _refreshing;

    public AppIndex(IPluginLogger log)
    {
        _log = log;
    }

    public IReadOnlyList<AppEntry> Entries => _entries;

    /// <summary>
    /// 等待首次扫描完成；用于启动后立刻输入时仍能返回应用结果。
    /// Waits for the first scan so queries issued right after startup still return app results.
    /// </summary>
    public Task WaitForFirstScanAsync() => _firstScan.Task;

    public void StartPeriodicRefresh(TimeSpan interval)
    {
        _timer = new Timer(_ => Refresh(), null, interval, interval);
    }

    public void Refresh()
    {
        if (Interlocked.Exchange(ref _refreshing, 1) == 1)
        {
            return;
        }

        try
        {
            var entries = Scan();
            _entries = entries;
            _log.Info($"应用索引已刷新，共 {entries.Count} 个入口。");
        }
        catch (Exception ex)
        {
            _log.Error("刷新应用索引失败。", ex);
        }
        finally
        {
            Interlocked.Exchange(ref _refreshing, 0);
            _firstScan.TrySetResult();
        }
    }

    private static List<AppEntry> Scan()
    {
        var folders = new[]
        {
            Environment.GetFolderPath(Environment.SpecialFolder.StartMenu),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu),
            Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory),
        };

        var results = new List<AppEntry>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var folder in folders.Where(Directory.Exists).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            foreach (var file in EnumerateShortcuts(folder))
            {
                var name = Path.GetFileNameWithoutExtension(file).Trim();
                if (name.Length == 0 || seen.Contains(name))
                {
                    continue;
                }

                var resolved = ShortcutResolver.Resolve(file);
                if (resolved is null)
                {
                    continue;
                }

                seen.Add(name);
                var icon = File.Exists(resolved.IconPath)
                    ? resolved.IconPath
                    : File.Exists(resolved.TargetPath) ? resolved.TargetPath : file;

                results.Add(new AppEntry(name, file)
                {
                    TargetPath = resolved.TargetPath,
                    IconPath = icon,
                });
            }
        }

        foreach (var app in AppsFolder.Enumerate())
        {
            if (!seen.Add(app.Name))
            {
                continue;
            }

            results.Add(new AppEntry(app.Name, app.LaunchPath)
            {
                TargetPath = app.ParsingName,
                IconPath = app.LaunchPath,
            });
        }

        results.Sort(static (left, right) => string.Compare(left.Name, right.Name, StringComparison.CurrentCulture));
        return results;
    }

    /// <summary>
    /// 安全地递归枚举快捷方式，跳过无权限目录与重解析点。
    /// Recursively enumerates shortcuts, skipping directories that deny access and reparse points.
    /// </summary>
    private static IEnumerable<string> EnumerateShortcuts(string root)
    {
        var stack = new Stack<string>();
        stack.Push(root);

        while (stack.Count > 0)
        {
            var directory = stack.Pop();

            string[] files;
            try
            {
                files = Directory.GetFiles(directory, "*.lnk", SearchOption.TopDirectoryOnly);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                files = [];
            }

            foreach (var file in files)
            {
                yield return file;
            }

            string[] children;
            try
            {
                children = Directory.GetDirectories(directory);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                children = [];
            }

            foreach (var child in children)
            {
                try
                {
                    if ((File.GetAttributes(child) & FileAttributes.ReparsePoint) != 0)
                    {
                        continue;
                    }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    continue;
                }

                stack.Push(child);
            }
        }
    }

    /// <inheritdoc />
    public void Dispose() => _timer?.Dispose();
}

/// <summary>
/// 解析后的快捷方式信息。
/// Resolved shortcut information.
/// </summary>
internal sealed class ShortcutInfo
{
    public required string TargetPath { get; init; }

    public required string Arguments { get; init; }

    public required string IconPath { get; init; }
}

/// <summary>
/// 通过 IShellLink 解析 .lnk。
/// Resolves .lnk files through IShellLink.
/// </summary>
internal static class ShortcutResolver
{
    private static readonly Guid ShellLinkClassId = new("00021401-0000-0000-C000-000000000046");

    private const uint SlrNoUi = 0x00000001;
    private const uint SlrNoUiForce = 0x00000800;

    public static ShortcutInfo? Resolve(string shortcutPath)
    {
        object? instance = null;
        try
        {
            var type = Type.GetTypeFromCLSID(ShellLinkClassId);
            if (type is null)
            {
                return null;
            }

            instance = Activator.CreateInstance(type);
            if (instance is not IShellLinkW link || instance is not IPersistFile persist)
            {
                return null;
            }

            persist.Load(shortcutPath, 0);
            link.Resolve(IntPtr.Zero, SlrNoUi | SlrNoUiForce);

            var target = new StringBuilder(1024);
            link.GetPath(target, target.Capacity, IntPtr.Zero, 0);
            var targetPath = target.ToString();
            if (string.IsNullOrWhiteSpace(targetPath) || !File.Exists(targetPath))
            {
                return null;
            }

            var arguments = new StringBuilder(1024);
            link.GetArguments(arguments, arguments.Capacity);

            var icon = new StringBuilder(1024);
            link.GetIconLocation(icon, icon.Capacity, out _);

            return new ShortcutInfo
            {
                TargetPath = targetPath,
                Arguments = arguments.ToString(),
                IconPath = string.IsNullOrWhiteSpace(icon.ToString()) ? targetPath : icon.ToString(),
            };
        }
        catch (Exception)
        {
            return null;
        }
        finally
        {
            if (instance is not null && System.Runtime.InteropServices.Marshal.IsComObject(instance))
            {
                System.Runtime.InteropServices.Marshal.ReleaseComObject(instance);
            }
        }
    }

    [System.Runtime.InteropServices.ComImport]
    [System.Runtime.InteropServices.Guid("00021401-0000-0000-C000-000000000046")]
    [System.Runtime.InteropServices.ClassInterface(System.Runtime.InteropServices.ClassInterfaceType.None)]
    private class ShellLink
    {
    }

    [System.Runtime.InteropServices.ComImport]
    [System.Runtime.InteropServices.InterfaceType(System.Runtime.InteropServices.ComInterfaceType.InterfaceIsIUnknown)]
    [System.Runtime.InteropServices.Guid("000214F9-0000-0000-C000-000000000046")]
    private interface IShellLinkW
    {
        void GetPath([System.Runtime.InteropServices.Out, System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.LPWStr)] StringBuilder pszFile, int cch, IntPtr pfd, uint fFlags);

        void GetIDList(out IntPtr ppidl);

        void SetIDList(IntPtr pidl);

        void GetDescription([System.Runtime.InteropServices.Out, System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.LPWStr)] StringBuilder pszName, int cch);

        void SetDescription([System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.LPWStr)] string pszName);

        void GetWorkingDirectory([System.Runtime.InteropServices.Out, System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.LPWStr)] StringBuilder pszDir, int cch);

        void SetWorkingDirectory([System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.LPWStr)] string pszDir);

        void GetArguments([System.Runtime.InteropServices.Out, System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.LPWStr)] StringBuilder pszArgs, int cch);

        void SetArguments([System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.LPWStr)] string pszArgs);

        void GetHotkey(out short pwHotkey);

        void SetHotkey(short wHotkey);

        void GetShowCmd(out int piShowCmd);

        void SetShowCmd(int iShowCmd);

        void GetIconLocation([System.Runtime.InteropServices.Out, System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.LPWStr)] StringBuilder pszIconPath, int cch, out int piIcon);

        void SetIconLocation([System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.LPWStr)] string pszIconPath, int iIcon);

        void SetRelativePath([System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.LPWStr)] string pszPathRel, uint dwReserved);

        void Resolve(IntPtr hwnd, uint fFlags);

        void SetPath([System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.LPWStr)] string pszFile);
    }

    [System.Runtime.InteropServices.ComImport]
    [System.Runtime.InteropServices.InterfaceType(System.Runtime.InteropServices.ComInterfaceType.InterfaceIsIUnknown)]
    [System.Runtime.InteropServices.Guid("0000010b-0000-0000-C000-000000000046")]
    private interface IPersistFile
    {
        void GetClassID(out Guid pClassID);

        [System.Runtime.InteropServices.PreserveSig]
        int IsDirty();

        void Load([System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.LPWStr)] string fileName, uint mode);

        void Save([System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.LPWStr)] string? fileName, [System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)] bool remember);

        void SaveCompleted([System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.LPWStr)] string fileName);

        void GetCurFile([System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.LPWStr)] out string fileName);
    }
}
