using System.Buffers;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Logging;
using XTools.Contracts;
using XTools.Core;
using XTools.Localization;
using XTools.Core.Clipboard;
using XTools.Core.Settings;

namespace XTools.Platform;

/// <summary>
/// 剪贴板历史：轮询剪贴板序列号，记录文本、图片与文件，并持久化到数据目录。
/// Clipboard history: polls the clipboard sequence number, records text, images, and files, and persists them
/// under the data directory.
/// </summary>
public sealed class ClipboardHistoryService : IClipboardHistoryAccessor, IDisposable, IAsyncDisposable
{
    private const int MaxItems = 60;
    private const int MaxTextLength = 100_000;

    /// <summary>
    /// 全部条目文本字符总量上限（约 4 MB UTF-16）：只按“条数 × 单条上限”限制时，60 条长文本会让
    /// 常驻内存和 JSON 体积都膨胀到十几 MB，这里再从总量上钳一次，优先丢弃最旧的大段文本。
    /// Upper bound on the total text characters across entries (about 4 MB of UTF-16). Limiting only by item count
    /// times per-item cap lets 60 long pastes bloat both memory and the JSON file, so the total is clamped here and
    /// the oldest large texts are dropped first.
    /// </summary>
    private const int MaxTotalTextChars = 2_000_000;
    private const int MaxTitleLength = 80;
    private const int MaxFileCount = 50;
    private const long MaxImageBytes = 8 * 1024 * 1024;

    /// <summary>
    /// 历史写入防抖：一次复制只落盘一次，连续复制不会每次都重写整份 JSON。
    /// Debounce for history writes: one copy writes the file once, and a burst of copies does not rewrite the whole JSON each time.
    /// </summary>
    private static readonly TimeSpan SaveDebounce = TimeSpan.FromMilliseconds(1200);

    private static readonly byte[] TextHashPrefix = "t:"u8.ToArray();
    private static readonly byte[] FilesHashPrefix = "f:"u8.ToArray();
    private static readonly byte[] FileHashSeparator = [(byte)'\u001f'];

    private readonly object _gate = new();
    private readonly SemaphoreSlim _saveGate = new(1, 1);
    private readonly List<Entry> _items = [];
    private volatile IReadOnlyList<ClipboardHistoryItem>? _snapshot;
    private readonly ClipboardService _clipboard;
    private readonly SettingsService _settings;
    private readonly AppPaths _paths;
    private readonly ILogger<ClipboardHistoryService> _logger;
    private readonly UiTimer _timer;
    private readonly IUiDispatcher _dispatcher;
    private readonly System.Threading.Timer _saveTimer;
    private uint _lastSequence;
    private bool _capturing;
    private bool _started;
    private bool _disposed;
    private bool _dirty;
    private long _revision;
    private long _clearGeneration;
    private bool _purgePending;
    private readonly HashSet<string> _pendingImages = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// 创建剪贴板历史服务。
    /// Creates the clipboard history service.
    /// </summary>
    /// <param name="clipboard">
    /// 剪贴板读写服务。
    /// The clipboard read/write service.
    /// </param>
    /// <param name="settings">
    /// 设置服务。
    /// The settings service.
    /// </param>
    /// <param name="paths">
    /// 数据目录。
    /// The application data paths.
    /// </param>
    /// <param name="logger">
    /// 日志记录器。
    /// The logger.
    /// </param>
    public ClipboardHistoryService(
        ClipboardService clipboard,
        SettingsService settings,
        AppPaths paths,
        ILogger<ClipboardHistoryService> logger,
        IUiDispatcher? dispatcher = null)
    {
        _clipboard = clipboard;
        _settings = settings;
        _paths = paths;
        _logger = logger;
        _dispatcher = dispatcher ?? ImmediateUiDispatcher.Instance;
        _timer = new UiTimer(_dispatcher, 700);
        _timer.Tick += OnTimerTick;
        _saveTimer = new System.Threading.Timer(
            static state => _ = ((ClipboardHistoryService)state!).OnSaveTimerAsync(),
            this,
            Timeout.Infinite,
            Timeout.Infinite);
        _settings.Changed += OnSettingsChanged;
        Load();
    }

    /// <summary>
    /// 开始监听剪贴板；设置关闭时不执行任何操作。
    /// Starts watching the clipboard; does nothing while the setting is disabled.
    /// </summary>
    public void Start()
    {
        if (_disposed || _started || !_settings.Snapshot().ClipboardHistoryEnabled)
        {
            return;
        }

        _lastSequence = Win32.GetClipboardSequenceNumber();
        _started = true;
        _timer.Start();
    }

    /// <summary>
    /// 停止监听剪贴板。
    /// Stops watching the clipboard.
    /// </summary>
    public void Stop()
    {
        _started = false;
        _timer.Stop();
    }

    /// <inheritdoc />
    public IReadOnlyList<ClipboardHistoryItem> Snapshot()
    {
        if (_snapshot is { } cached)
        {
            return cached;
        }

        lock (_gate)
        {
            return _snapshot ??= _items
                .Select(static entry => new ClipboardHistoryItem(
                    entry.Id,
                    entry.Kind,
                    entry.Title,
                    entry.CapturedAt,
                    entry.Text,
                    entry.ImagePath,
                    entry.Files.ToArray()))
                .ToArray();
        }
    }

    /// <inheritdoc />
    public bool Copy(ClipboardHistoryItem item)
    {
        Entry? entry;
        lock (_gate)
        {
            entry = _items.FirstOrDefault(candidate => string.Equals(candidate.Id, item.Id, StringComparison.Ordinal));
        }

        if (entry is null)
        {
            return false;
        }

        return entry.Kind switch
        {
            ClipboardHistoryKind.Text => _clipboard.SetText(entry.Text ?? string.Empty),
            ClipboardHistoryKind.Files => _clipboard.SetFiles(entry.Files),
            ClipboardHistoryKind.Image => CopyImage(entry),
            _ => false,
        };
    }

    /// <inheritdoc />
    public void Clear() => ClearAsync().GetAwaiter().GetResult();

    public Task ClearAsync()
    {
        if (_started)
            _lastSequence = Win32.GetClipboardSequenceNumber();

        lock (_gate)
        {
            // A backup or interrupted capture can leave images outside the current index.
            // Snapshot only our generated names so later captures survive a retry.
            var directory = Directory.CreateDirectory(_paths.ClipboardImagesDirectory);
            foreach (var image in Directory.EnumerateFiles(directory.FullName, "*.png"))
                if (Guid.TryParseExact(Path.GetFileNameWithoutExtension(image), "N", out _))
                    _pendingImages.Add(image);

            _clearGeneration++;
            foreach (var item in _items)
                if (item.ImagePath is { } path)
                    _pendingImages.Add(path);
            _items.Clear();
            _snapshot = null;
            _revision++;
            _dirty = _purgePending = true;
        }

        return FlushAsync();
    }

    /// <inheritdoc />
    public void Dispose() => DisposeAsync().AsTask().GetAwaiter().GetResult();

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _settings.Changed -= OnSettingsChanged;
        _timer.Stop();
        _timer.Tick -= OnTimerTick;
        _timer.Dispose();
        _saveTimer.Dispose();
        await FlushAsync().ConfigureAwait(false);
    }

    /// <summary>
    /// 串行生成快照并写入，退出时等待正在保存的快照。
    /// Serialize snapshots with writes so shutdown also waits for a pending save.
    /// </summary>
    public async Task FlushAsync()
    {
        await _saveGate.WaitAsync().ConfigureAwait(false);
        try
        {
            ClipboardHistoryState state;
            long revision;
            long generation;
            string[]? images;
            lock (_gate)
            {
                if (!_dirty && File.Exists(_paths.ClipboardHistoryFile))
                    return;

                state = BuildStateLocked();
                revision = _revision;
                generation = _clearGeneration;
                images = _purgePending ? _pendingImages.ToArray() : null;
            }

            if (images is not null)
            {
                await JsonFiles.ReplaceWithoutHistoryAsync(_paths.ClipboardHistoryFile, state, _logger).ConfigureAwait(false);
                foreach (var path in images)
                    File.Delete(path);
            }
            else
            {
                await JsonFiles.WriteAsync(_paths.ClipboardHistoryFile, state, logger: _logger).ConfigureAwait(false);
            }

            lock (_gate)
            {
                if (_revision == revision)
                    _dirty = false;
                if (images is not null && _clearGeneration == generation)
                {
                    _purgePending = false;
                    _pendingImages.Clear();
                }
            }
        }
        finally
        {
            _saveGate.Release();
        }
    }

    private async Task OnSaveTimerAsync()
    {
        try
        {
            await FlushAsync().ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "写入剪贴板历史失败。");
        }
    }

    private bool CopyImage(Entry entry)
    {
        if (entry.ImagePath is null || !File.Exists(entry.ImagePath))
        {
            return false;
        }

        try
        {
            return _clipboard.SetImage(File.ReadAllBytes(entry.ImagePath));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(ex, "读取剪贴板历史图片失败：{Path}", entry.ImagePath);
            return false;
        }
    }

    private void OnSettingsChanged(object? sender, EventArgs e)
    {
        if (_dispatcher.CheckAccess())
        {
            SyncEnabled();
        }
        else
        {
            _dispatcher.Post(SyncEnabled);
        }
    }

    private void SyncEnabled()
    {
        if (_settings.Snapshot().ClipboardHistoryEnabled)
        {
            Start();
        }
        else
        {
            Stop();
        }
    }

    private async void OnTimerTick(object? sender, EventArgs e)
    {
        if (_capturing || _disposed)
        {
            return;
        }

        var sequence = Win32.GetClipboardSequenceNumber();
        if (sequence == 0 || sequence == _lastSequence)
        {
            return;
        }

        _lastSequence = sequence;
        var generation = _clearGeneration;
        _capturing = true;
        try
        {
            var input = await _clipboard.TryCreateInputAsync(string.Empty).ConfigureAwait(true);
            if (_disposed || !_started || generation != _clearGeneration)
                return;

            if (input is null || input.IsTextOnly)
            {
                var text = input?.Text ?? await _clipboard.GetTextAsync().ConfigureAwait(true);
                if (!_disposed && _started && generation == _clearGeneration && !string.IsNullOrWhiteSpace(text))
                {
                    AddText(text);
                }

                return;
            }

            var files = input.Items
                .OfType<FileItem>()
                .Select(static item => item.Path)
                .Where(static path => !string.IsNullOrWhiteSpace(path))
                .ToArray();
            if (files.Length > 0)
            {
                AddFiles(files);
                return;
            }

            var image = input.Items.OfType<ImageItem>().FirstOrDefault();
            if (image is { HasInMemoryData: true })
            {
                await AddImageAsync(image.PngData, generation).ConfigureAwait(true);
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "记录剪贴板历史失败。");
        }
        finally
        {
            _capturing = false;
        }
    }

    private void AddText(string text)
    {
        var value = text.Length > MaxTextLength ? text[..MaxTextLength] : text;
        Add(new Entry
        {
            Id = NewId(),
            Kind = ClipboardHistoryKind.Text,
            Key = HashText(value),
            Title = BuildTextTitle(value),
            CapturedAt = DateTimeOffset.Now,
            Text = value,
        });
    }

    private void AddFiles(IReadOnlyList<string> paths)
    {
        var files = paths
            .Where(static path => !string.IsNullOrWhiteSpace(path))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(MaxFileCount)
            .ToArray();
        if (files.Length == 0)
        {
            return;
        }

        var name = Path.GetFileName(files[0]);
        var title = files.Length == 1 ? name : $"{name} +{files.Length - 1}";
        Add(new Entry
        {
            Id = NewId(),
            Kind = ClipboardHistoryKind.Files,
            Key = HashFiles(files),
            Title = string.IsNullOrWhiteSpace(title) ? Strings.chip_file.CurrentValue : title,
            CapturedAt = DateTimeOffset.Now,
            Files = [.. files],
        });
    }

    private async Task AddImageAsync(ReadOnlyMemory<byte> png, long generation)
    {
        if (png.Length == 0 || png.Length > MaxImageBytes)
        {
            return;
        }

        var key = Hash("i:" + Convert.ToHexString(SHA256.HashData(png.Span)));
        lock (_gate)
        {
            var existing = _items.FirstOrDefault(item => item.Key == key);
            if (existing is not null)
            {
                MoveToTop(existing);
                return;
            }
        }

        var id = NewId();
        var path = Path.Combine(_paths.ClipboardImagesDirectory, id + ".png");
        try
        {
            await File.WriteAllBytesAsync(path, png).ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(ex, "保存剪贴板历史图片失败。");
            return;
        }

        if (_disposed || !_started || generation != _clearGeneration)
        {
            TryDelete(path);
            return;
        }

        Add(new Entry
        {
            Id = id,
            Kind = ClipboardHistoryKind.Image,
            Key = key,
            Title = Strings.input_type_image.CurrentValue,
            CapturedAt = DateTimeOffset.Now,
            ImagePath = path,
        });
    }

    private void Add(Entry entry)
    {
        List<string> deletedImages = [];
        lock (_gate)
        {
            var index = _items.FindIndex(item => item.Key == entry.Key);
            if (index >= 0)
            {
                var existing = _items[index];
                entry.Id = existing.Id;
                if (entry.ImagePath is not null && existing.ImagePath is not null)
                {
                    deletedImages.Add(entry.ImagePath);
                    entry.ImagePath = existing.ImagePath;
                }

                _items.RemoveAt(index);
            }

            _items.Insert(0, entry);
            while (_items.Count > MaxItems)
            {
                var removed = _items[^1];
                _items.RemoveAt(_items.Count - 1);
                if (removed.ImagePath is not null)
                {
                    deletedImages.Add(removed.ImagePath);
                }
            }

            TrimTextLocked();
            _snapshot = null;
        }

        foreach (var image in deletedImages)
        {
            TryDelete(image);
        }

        ScheduleSave();
    }

    private void TrimTextLocked()
    {
        var total = _items.Sum(item => item.Text?.Length ?? 0);
        for (var i = _items.Count - 1; i >= 0 && total > MaxTotalTextChars; i--)
        {
            if (_items[i].Text is not { } text)
                continue;

            total -= text.Length;
            _items.RemoveAt(i);
            _dirty = true;
        }
    }

    private void MoveToTop(Entry entry)
    {
        lock (_gate)
        {
            var index = _items.IndexOf(entry);
            if (index <= 0)
            {
                entry.CapturedAt = DateTimeOffset.Now;
                _snapshot = null;
                return;
            }

            _items.RemoveAt(index);
            entry.CapturedAt = DateTimeOffset.Now;
            _items.Insert(0, entry);
            _snapshot = null;
        }

        ScheduleSave();
    }

    private void Load()
    {
        var state = JsonFiles.Read<ClipboardHistoryState>(_paths.ClipboardHistoryFile, _logger);
        if (state?.Items is not { Count: > 0 })
        {
            return;
        }

        var items = new List<Entry>();
        foreach (var record in state.Items.OfType<ClipboardHistoryRecord>().Take(MaxItems))
        {
            var kind = record.Kind switch
            {
                "image" => ClipboardHistoryKind.Image,
                "files" => ClipboardHistoryKind.Files,
                _ => ClipboardHistoryKind.Text,
            };

            string? imagePath = null;
            if (kind == ClipboardHistoryKind.Image)
            {
                var fileName = Path.GetFileName(record.ImageFile);
                if (string.IsNullOrWhiteSpace(fileName))
                {
                    continue;
                }

                imagePath = Path.Combine(_paths.ClipboardImagesDirectory, fileName);
                if (!File.Exists(imagePath))
                {
                    continue;
                }
            }

            items.Add(new Entry
            {
                Id = string.IsNullOrWhiteSpace(record.Id) ? NewId() : record.Id,
                Kind = kind,
                Key = record.Key ?? Hash("legacy:" + record.Id),
                Title = string.IsNullOrWhiteSpace(record.Title) ? Strings.chip_clipboard.CurrentValue : record.Title,
                CapturedAt = record.CapturedAt,
                Text = kind == ClipboardHistoryKind.Text ? record.Text : null,
                ImagePath = imagePath,
                Files = record.Files?.Where(path => !string.IsNullOrWhiteSpace(path)).ToList() ?? [],
            });
        }

        lock (_gate)
        {
            _items.Clear();
            _items.AddRange(items);
            TrimTextLocked();
            _snapshot = null;
        }
    }

    /// <summary>
    /// 标记为待写入并重置防抖定时器；历史内容只在防抖到期后写一次。
    /// Marks the state dirty and restarts the debounce timer, so the history is written once per burst.
    /// </summary>
    private void ScheduleSave()
    {
        lock (_gate)
        {
            _revision++;
            _dirty = true;
        }

        if (_disposed)
        {
            return;
        }

        _saveTimer.Change(SaveDebounce, Timeout.InfiniteTimeSpan);
    }

    private ClipboardHistoryState BuildStateLocked() => new()
    {
        Items = _items
            .Select(static entry => new ClipboardHistoryRecord
            {
                Id = entry.Id,
                Kind = entry.Kind switch
                {
                    ClipboardHistoryKind.Image => "image",
                    ClipboardHistoryKind.Files => "files",
                    _ => "text",
                },
                Key = entry.Key,
                Title = entry.Title,
                CapturedAt = entry.CapturedAt,
                Text = entry.Text,
                ImageFile = entry.ImagePath is null ? null : Path.GetFileName(entry.ImagePath),
                Files = entry.Files.Count == 0 ? null : [.. entry.Files],
            })
            .ToList(),
    };

    /// <summary>
    /// 生成列表主文字：只扫描前若干字符，遇到换行即止，连续空白折叠成一个空格。
    /// 旧实现对整段文本做 Split，粘贴无换行的长文本时会按空白切出上万个字符串；
    /// 这里在栈上截断，分配量与文本长度无关。
    /// Builds the list title by scanning only the leading characters, stopping at the first line break and collapsing
    /// runs of whitespace. The old implementation split the whole text, which allocated tens of thousands of strings
    /// for a long single-line paste; this version truncates on the stack, so the allocation is independent of length.
    /// </summary>
    private static string BuildTextTitle(string text)
    {
        Span<char> buffer = stackalloc char[MaxTitleLength];
        var count = 0;
        var spacePending = false;
        var truncated = false;

        // 多扫一段用于判断“是否还有内容”，但不为它分配任何对象。
        // Scan a little further to detect trailing content, without allocating for it.
        var limit = Math.Min(text.Length, MaxTitleLength * 4);
        for (var index = 0; index < limit; index++)
        {
            var ch = text[index];
            if (ch == '\r')
            {
                continue;
            }

            if (ch == '\n')
            {
                truncated = index + 1 < text.Length;
                break;
            }

            if (char.IsWhiteSpace(ch))
            {
                spacePending = count > 0;
                continue;
            }

            if (spacePending)
            {
                if (count >= MaxTitleLength - 1)
                {
                    truncated = true;
                    break;
                }

                buffer[count++] = ' ';
                spacePending = false;
            }

            if (count >= MaxTitleLength - 1)
            {
                truncated = true;
                break;
            }

            buffer[count++] = ch;
        }

        if (count == 0)
        {
            return Strings.chip_blank_text.CurrentValue;
        }

        var title = new string(buffer[..count]);
        return truncated || limit < text.Length ? title + "…" : title;
    }

    private static string NewId() => Guid.NewGuid().ToString("N");

    private static string Hash(string value) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

    /// <summary>
    /// 文本去重键：前缀与正文分段喂给增量哈希，避免为大段文本拼接字符串再复制一次 UTF-8 字节。
    /// Deduplication key for text: the prefix and body are fed to an incremental hash, avoiding a concatenated
    /// string plus a second UTF-8 copy for large pastes.
    /// </summary>
    private static string HashText(string text)
    {
        var encoder = Encoding.UTF8;
        var buffer = ArrayPool<byte>.Shared.Rent(encoder.GetMaxByteCount(text.Length));
        try
        {
            var written = encoder.GetBytes(text, 0, text.Length, buffer, 0);
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            hash.AppendData(TextHashPrefix);
            hash.AppendData(buffer, 0, written);
            return Convert.ToHexString(hash.GetHashAndReset());
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    /// <summary>
    /// 文件列表去重键：逐个路径小写后追加，路径之间用单元分隔符隔开。
    /// Deduplication key for a file list: lowercase paths appended one by one, separated by the unit separator.
    /// </summary>
    private static string HashFiles(IReadOnlyList<string> files)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData(FilesHashPrefix);
        for (var index = 0; index < files.Count; index++)
        {
            if (index > 0)
            {
                hash.AppendData(FileHashSeparator);
            }

            hash.AppendData(Encoding.UTF8.GetBytes(files[index].ToLowerInvariant()));
        }

        return Convert.ToHexString(hash.GetHashAndReset());
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _ = ex;
        }
    }

    private sealed class Entry
    {
        public required string Id { get; set; }

        public required ClipboardHistoryKind Kind { get; init; }

        public required string Key { get; init; }

        public required string Title { get; init; }

        public required DateTimeOffset CapturedAt { get; set; }

        public string? Text { get; init; }

        public string? ImagePath { get; set; }

        public List<string> Files { get; init; } = [];
    }
}

/// <summary>
/// 剪贴板历史的持久化状态。
/// The persisted state of the clipboard history.
/// </summary>
public sealed class ClipboardHistoryState
{
    /// <summary>
    /// 状态版本。
    /// The state version.
    /// </summary>
    public int Version { get; set; } = 1;

    /// <summary>
    /// 条目列表。
    /// The entries.
    /// </summary>
    public List<ClipboardHistoryRecord> Items { get; set; } = [];
}

/// <summary>
/// 持久化的一条剪贴板历史。
/// One persisted clipboard history entry.
/// </summary>
public sealed class ClipboardHistoryRecord
{
    /// <summary>
    /// 条目标识。
    /// The entry id.
    /// </summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>
    /// 条目类型：text、image 或 files。
    /// The entry kind: text, image, or files.
    /// </summary>
    public string Kind { get; set; } = "text";

    /// <summary>
    /// 去重键。
    /// The deduplication key.
    /// </summary>
    public string? Key { get; set; }

    /// <summary>
    /// 列表主文字。
    /// The primary text shown in the result list.
    /// </summary>
    public string Title { get; set; } = string.Empty;

    /// <summary>
    /// 记录时间。
    /// When the entry was captured.
    /// </summary>
    public DateTimeOffset CapturedAt { get; set; }

    /// <summary>
    /// 文本内容。
    /// The text content.
    /// </summary>
    public string? Text { get; set; }

    /// <summary>
    /// 图片文件名（位于 <c>data\clipboard-images</c>）。
    /// The image file name under <c>data\clipboard-images</c>.
    /// </summary>
    public string? ImageFile { get; set; }

    /// <summary>
    /// 文件或文件夹路径。
    /// File or folder paths.
    /// </summary>
    public List<string>? Files { get; set; }
}
