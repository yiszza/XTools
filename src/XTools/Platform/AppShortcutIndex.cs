using XTools.Core.Apps;

namespace XTools.Platform;

/// <summary>
/// 首页可展示的一个开始菜单或桌面快捷方式。
/// A Start menu or desktop shortcut that can be shown on the home page.
/// </summary>
/// <param name="Key">
/// 使用记录与固定列表使用的键。
/// The key used by usage records and the pinned list.
/// </param>
/// <param name="Name">
/// 显示名称。
/// Display name.
/// </param>
/// <param name="Path">
/// 快捷方式的绝对路径。
/// Absolute path of the shortcut.
/// </param>
/// <param name="IconPath">
/// 用于提取图标的文件路径。
/// File path used to extract the icon.
/// </param>
public sealed record AppShortcut(string Key, string Name, string Path, string IconPath)
{
    internal static string KeyFor(string launchPath) => "app:" + launchPath;
}

/// <summary>
/// 首页用的应用快捷方式索引：递归扫描开始菜单与桌面，缓存结果并由定时器每 10 分钟刷新一次。
/// 与插件内的应用索引相互独立，避免宿主依赖插件内部类型。
/// The app shortcut index used by the home page: it recursively scans the Start menu and the desktop,
/// caches the results, and refreshes them every 10 minutes from a timer.
/// It stays independent of the app index inside plugins so the host does not depend on plugin-internal types.
/// </summary>
public sealed class AppShortcutIndex : IDisposable
{
    private const int MaxDepth = 3;
    private const int MaxResolvedEntries = 160;

    private readonly object _gate = new();
    private readonly object _resolveGate = new();
    private readonly Dictionary<string, CachedShortcut> _resolveCache = new(StringComparer.OrdinalIgnoreCase);
    private readonly Timer _timer;
    private IReadOnlyList<AppShortcut> _entries = [];
    private int _refreshing;
    private bool _disposed;

    /// <summary>
    /// 创建索引，并在约 150 毫秒后由定时器在线程池上执行首次扫描。
    /// Creates the index; the timer runs the first scan on the thread pool after about 150 milliseconds.
    /// </summary>
    public AppShortcutIndex()
    {
        _timer = new Timer(
            static state => ((AppShortcutIndex)state!).Refresh(),
            this,
            TimeSpan.FromMilliseconds(150),
            TimeSpan.FromMinutes(10));
    }

    /// <summary>
    /// 每次扫描完成并替换缓存后触发（线程池线程）。
    /// Raised after each scan replaces the cache (on a thread pool thread).
    /// </summary>
    public event EventHandler? Changed;

    /// <summary>
    /// 读取当前缓存的快捷方式列表。
    /// Returns the currently cached shortcut list.
    /// </summary>
    /// <returns>
    /// 首页候选快照，常用系统工具在前，其余按名称排序。
    /// A snapshot with common Windows utilities first, then other apps by name.
    /// </returns>
    public IReadOnlyList<AppShortcut> GetEntries()
    {
        lock (_gate)
        {
            return _entries;
        }
    }

    /// <summary>
    /// 立即重新扫描；已有扫描在进行时直接返回。
    /// Rescans immediately; returns at once when another scan is already running.
    /// </summary>
    public void Refresh()
    {
        if (_disposed || Interlocked.Exchange(ref _refreshing, 1) == 1)
        {
            return;
        }

        try
        {
            var entries = Scan();
            lock (_gate)
            {
                _entries = entries;
            }

            Changed?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception)
        {
            // 扫描失败时保留上一次结果，首页仍可展示命令与其他入口。
            // On failure keep the previous results so the home page can still show commands and other entries.
        }
        finally
        {
            Interlocked.Exchange(ref _refreshing, 0);
        }
    }

    // Shell identifiers are stable across UI languages. Only rank apps found on this PC.
    private static int QuickAccessRank(string? path) => path switch
    {
        AppsFolder.LaunchPrefix + "Microsoft.Windows.Explorer" => 0,
        AppsFolder.LaunchPrefix + "Microsoft.WindowsNotepad_8wekyb3d8bbwe!App" => 1,
        AppsFolder.LaunchPrefix + "Microsoft.WindowsCalculator_8wekyb3d8bbwe!App" => 2,
        AppsFolder.LaunchPrefix + "Microsoft.Paint_8wekyb3d8bbwe!App" => 3,
        AppsFolder.LaunchPrefix + "Microsoft.WindowsTerminal_8wekyb3d8bbwe!App" => 4,
        AppsFolder.LaunchPrefix + "Microsoft.WindowsCamera_8wekyb3d8bbwe!App" => 5,
        AppsFolder.LaunchPrefix + "Microsoft.WindowsAlarms_8wekyb3d8bbwe!App" => 6,
        AppsFolder.LaunchPrefix + "Microsoft.ZuneMusic_8wekyb3d8bbwe!Microsoft.ZuneMusic" => 7,
        AppsFolder.LaunchPrefix + "Microsoft.WindowsSoundRecorder_8wekyb3d8bbwe!App" => 8,
        _ => int.MaxValue,
    };

    private List<AppShortcut> Scan()
    {
        var folders = new[]
        {
            Environment.GetFolderPath(Environment.SpecialFolder.StartMenu),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu),
            Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory),
        }.Where(path => !string.IsNullOrEmpty(path) && Directory.Exists(path))
         .Distinct(StringComparer.OrdinalIgnoreCase);

        var results = new List<AppShortcut>();
        // 先按名称选出要显示的项，再解析快捷方式，保持同名项的目录优先级；
        // 随后补充 shell:AppsFolder 中未出现的商店应用（UWP / MSIX）。
        // Select by name before resolving shortcuts, preserving folder priority for duplicates,
        // then append Store apps (UWP / MSIX) from shell:AppsFolder that were not already listed.
        var shortcutEntries = folders.SelectMany(EnumerateShortcuts)
            .Select(file => (File: file, Name: Path.GetFileNameWithoutExtension(file).Trim()))
            .Where(item => item.Name.Length > 0)
            .DistinctBy(item => item.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
        var seenNames = new HashSet<string>(
            shortcutEntries.Select(static item => item.Name),
            StringComparer.OrdinalIgnoreCase);

        var candidates = new List<(string Name, string? File, AppsFolderEntry? StoreApp)>(shortcutEntries.Count);
        foreach (var (file, name) in shortcutEntries)
        {
            candidates.Add((name, file, null));
        }

        foreach (var app in AppsFolder.Enumerate())
        {
            if (seenNames.Add(app.Name))
            {
                candidates.Add((app.Name, null, app));
            }
        }

        foreach (var candidate in candidates
            .OrderBy(static item => QuickAccessRank(item.StoreApp?.LaunchPath))
            .ThenBy(static item => item.Name, StringComparer.CurrentCulture))
        {
            if (candidate.StoreApp is { } storeApp)
            {
                results.Add(new AppShortcut(
                    AppShortcut.KeyFor(storeApp.LaunchPath),
                    storeApp.Name,
                    storeApp.LaunchPath,
                    storeApp.LaunchPath));
                continue;
            }

            var file = candidate.File!;
            // Limit eager COM resolution, not the set of shortcuts eligible for recents.
            var info = results.Count < MaxResolvedEntries ? ResolveCached(file) : null;
            var iconPath = info is { } resolved
                ? File.Exists(resolved.IconPath)
                    ? resolved.IconPath
                    : File.Exists(resolved.TargetPath) ? resolved.TargetPath : file
                : file;
            results.Add(new AppShortcut(AppShortcut.KeyFor(file), candidate.Name, file, iconPath));
        }

        return results;
    }

    /// <summary>
    /// 解析快捷方式并缓存结果：每 10 分钟的重复扫描不再对每个 .lnk 重新走一遍 COM。
    /// 文件写入时间变化（快捷方式被替换/编辑）时才重新解析。
    /// Resolves a shortcut and caches the result, so the ten-minute rescan no longer runs COM for every .lnk.
    /// It resolves again only when the file write time changes (shortcut replaced or edited).
    /// </summary>
    private ShellShortcut.Info? ResolveCached(string shortcutPath)
    {
        DateTime writeTime;
        try
        {
            writeTime = File.GetLastWriteTimeUtc(shortcutPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            writeTime = DateTime.MinValue;
        }

        lock (_resolveGate)
        {
            if (_resolveCache.TryGetValue(shortcutPath, out var cached) && cached.WriteTime == writeTime)
            {
                return cached.Info;
            }
        }

        var info = ShellShortcut.Resolve(shortcutPath);
        lock (_resolveGate)
        {
            if (_resolveCache.Count > 512)
            {
                _resolveCache.Clear();
            }

            _resolveCache[shortcutPath] = new CachedShortcut(writeTime, info);
        }

        return info;
    }

    private sealed record CachedShortcut(DateTime WriteTime, ShellShortcut.Info? Info);

    private static IEnumerable<string> EnumerateShortcuts(string root)
    {
        var stack = new Stack<(string Path, int Depth)>();
        stack.Push((root, 0));

        while (stack.Count > 0)
        {
            var (directory, depth) = stack.Pop();
            if (depth > MaxDepth)
            {
                continue;
            }

            string[] files;
            string[] subdirectories;
            try
            {
                files = Directory.GetFiles(directory);
                subdirectories = Directory.GetDirectories(directory);
            }
            catch (Exception)
            {
                continue;
            }

            foreach (var file in files)
            {
                var extension = Path.GetExtension(file).ToLowerInvariant();
                if (extension is ".lnk" or ".url")
                {
                    yield return file;
                }
            }

            foreach (var subdirectory in subdirectories)
            {
                try
                {
                    if ((File.GetAttributes(subdirectory) & FileAttributes.ReparsePoint) != 0)
                    {
                        continue;
                    }
                }
                catch (Exception)
                {
                    continue;
                }

                stack.Push((subdirectory, depth + 1));
            }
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
        _timer.Dispose();
    }
}
