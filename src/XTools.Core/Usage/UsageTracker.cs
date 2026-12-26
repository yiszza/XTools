using Microsoft.Extensions.Logging;

namespace XTools.Core.Usage;

/// <summary>
/// 某条命令的使用统计快照：供排序使用，保证一次搜索内比较器只读不可变数据。
/// A usage snapshot for one command, used for sorting so that the comparer reads immutable data during a single search.
/// </summary>
/// <param name="Count">
/// 使用次数。
/// The usage count.
/// </param>
/// <param name="LastUsed">
/// 最近使用时间；从未使用时为 <see langword="null"/>。
/// The last used time, or <see langword="null"/> when the command was never used.
/// </param>
public readonly record struct UsageSnapshot(int Count, DateTimeOffset? LastUsed);

/// <summary>
/// 命令使用次数统计。键为 <c>"插件id:命令id"</c>；写入做 2 秒防抖，退出时强制写入。
/// Command usage count tracking. Keys are <c>"plugin-id:command-id"</c>; writes are debounced by 2 seconds and forced on exit.
/// </summary>
public sealed class UsageTracker : IAsyncDisposable
{
    private readonly object _gate = new();
    private readonly Dictionary<string, UsageEntry> _entries = new(StringComparer.Ordinal);
    private readonly string _path;
    private readonly ILogger<UsageTracker>? _logger;
    private Timer? _timer;
    private bool _disposed;
    private readonly SemaphoreSlim _saveGate = new(1, 1);
    private long _revision;
    private bool _dirty;

    /// <summary>
    /// 创建使用次数统计器。
    /// Creates the usage count tracker.
    /// </summary>
    /// <param name="path">
    /// 持久化文件路径。
    /// The persistence file path.
    /// </param>
    /// <param name="logger">
    /// 日志记录器。
    /// The logger.
    /// </param>
    public UsageTracker(string path, ILogger<UsageTracker>? logger = null)
    {
        _path = path;
        _logger = logger;
    }

    /// <summary>
    /// 使用次数发生变化时触发（可能在线程池线程）。
    /// Raised when a usage count changes (possibly on a thread pool thread).
    /// </summary>
    public event EventHandler? Changed;

    /// <summary>
    /// 从磁盘加载使用次数。
    /// Loads usage counts from disk.
    /// </summary>
    public void Load()
    {
        var file = JsonFiles.Read<UsageFile>(_path, _logger);
        if (file?.Commands is null)
        {
            return;
        }

        lock (_gate)
        {
            _entries.Clear();
            foreach (var (key, value) in file.Commands)
            {
                _entries[key] = new UsageEntry { Count = Math.Max(0, value.Count), LastUsed = value.LastUsed };
            }
        }
    }

    /// <summary>
    /// 读取命令的使用次数。
    /// Reads the usage count of a command.
    /// </summary>
    /// <param name="key">
    /// 命令键。
    /// The command key.
    /// </param>
    /// <returns>
    /// 使用次数。
    /// The usage count.
    /// </returns>
    public int GetCount(string key)
    {
        lock (_gate)
        {
            return _entries.TryGetValue(key, out var entry) ? entry.Count : 0;
        }
    }

    /// <summary>
    /// 读取命令最近一次使用时间。
    /// Reads the last used time of a command.
    /// </summary>
    /// <param name="key">
    /// 命令键。
    /// The command key.
    /// </param>
    /// <returns>
    /// 最近使用时间。
    /// The last used time.
    /// </returns>
    public DateTimeOffset? GetLastUsed(string key)
    {
        lock (_gate)
        {
            return _entries.TryGetValue(key, out var entry) ? entry.LastUsed : null;
        }
    }

    /// <summary>
    /// 取一份当前使用统计的不可变快照。排序期间记录新的使用不会改变快照，避免比较器前后不一致。
    /// Takes an immutable snapshot of the current usage counters. Recording new usage during sorting cannot change
    /// the snapshot, so the comparer stays consistent.
    /// </summary>
    /// <returns>
    /// 以命令键为索引的快照。
    /// A snapshot indexed by command key.
    /// </returns>
    public Dictionary<string, UsageSnapshot> Snapshot()
    {
        lock (_gate)
        {
            var snapshot = new Dictionary<string, UsageSnapshot>(_entries.Count, StringComparer.Ordinal);
            foreach (var (key, entry) in _entries)
            {
                snapshot[key] = new UsageSnapshot(entry.Count, entry.LastUsed);
            }

            return snapshot;
        }
    }

    /// <summary>
    /// 记录一次命令激活。
    /// Records one command activation.
    /// </summary>
    /// <param name="key">
    /// 命令键。
    /// The command key.
    /// </param>
    public void Record(string key)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);

        lock (_gate)
        {
            if (!_entries.TryGetValue(key, out var entry))
            {
                entry = new UsageEntry();
                _entries[key] = entry;
            }

            entry.Count++;
            entry.LastUsed = DateTimeOffset.Now;
            _revision++;
            _dirty = true;
        }

        ScheduleSave();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// 把使用次数写入磁盘。
    /// Writes usage counts to disk.
    /// </summary>
    /// <returns>
    /// 表示写入完成的任务。
    /// A task that completes when the write finishes.
    /// </returns>
    public async Task FlushAsync()
    {
        await _saveGate.WaitAsync().ConfigureAwait(false);
        try
        {
            UsageFile snapshot;
            long revision;
            lock (_gate)
            {
                _timer?.Dispose();
                _timer = null;
                if (!_dirty && File.Exists(_path))
                {
                    return;
                }

                snapshot = new UsageFile
                {
                    Commands = _entries.ToDictionary(
                        static pair => pair.Key,
                        static pair => new UsageEntryDto { Count = pair.Value.Count, LastUsed = pair.Value.LastUsed },
                        StringComparer.Ordinal),
                };
                revision = _revision;
            }

            await JsonFiles.WriteAsync(_path, snapshot, logger: _logger).ConfigureAwait(false);
            lock (_gate)
            {
                if (revision == _revision)
                    _dirty = false;
            }
        }
        finally
        {
            _saveGate.Release();
        }
    }

    private void ScheduleSave()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            if (_timer is null)
            {
                _timer = new Timer(static state => ((UsageTracker)state!).SaveFromTimer(), this, Timeout.Infinite, Timeout.Infinite);
            }

            _timer.Change(TimeSpan.FromSeconds(2), Timeout.InfiniteTimeSpan);
        }
    }

    private async void SaveFromTimer()
    {
        try
        {
            await FlushAsync().ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "写入使用次数失败。");
        }
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
        }

        await FlushAsync().ConfigureAwait(false);
    }

    private sealed class UsageEntry
    {
        public int Count { get; set; }

        public DateTimeOffset LastUsed { get; set; }
    }

    private sealed class UsageFile
    {
        public int Version { get; set; } = 1;

        public Dictionary<string, UsageEntryDto> Commands { get; set; } = new(StringComparer.Ordinal);
    }

    private sealed class UsageEntryDto
    {
        public int Count { get; set; }

        public DateTimeOffset LastUsed { get; set; }
    }
}
