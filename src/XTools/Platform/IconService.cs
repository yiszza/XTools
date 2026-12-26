using Avalonia.Media.Imaging;
using Microsoft.Extensions.Logging;
using SkiaSharp;
using XTools.Core.Apps;

namespace XTools.Platform;

/// <summary>
/// 图标加载与缓存。缓存只保存路径、尺寸与宿主创建的位图，从不保存插件对象。
/// 采用“最近最少使用”淘汰而不是整体清空：图标种类超过上限时只丢掉最久未用的一项，
/// 避免一次浏览大量文件后每新增一个图标都要把整张缓存重新解码。
/// Icon loading and caching. The cache stores only paths, sizes, and bitmaps created by the host; it never holds plugin objects.
/// It evicts the least recently used entry instead of clearing everything, so browsing many files does not force a full re-decode
/// every time one more icon is needed.
/// </summary>
public sealed class IconService
{
    /// <summary>
    /// 缓存上限；超过后只淘汰最久未使用的一项。
    /// Cache limit; once exceeded only the least recently used entry is evicted.
    /// </summary>
    private const int MaxCacheEntries = 240;

    /// <summary>
    /// 单个位图允许的最大像素边长，避免异常缩放值产生超大纹理。
    /// Maximum pixel edge of a single bitmap, so an unexpected scaling value cannot allocate a huge texture.
    /// </summary>
    private const int MaxPixelSize = 512;

    private readonly Dictionary<string, CacheEntry> _cache = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Task<Bitmap?>> _inflight = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _cacheGate = new();
    private readonly object _iconGate = new();
    private readonly ILogger<IconService> _logger;
    private readonly string _defaultIconPath;
    private long _clock;
    private bool _idle;

    /// <summary>
    /// 创建图标服务，并定位 <c>Assets/XTools.png</c> 作为默认图标。
    /// Creates the icon service and locates <c>Assets/XTools.png</c> as the default icon.
    /// </summary>
    /// <param name="logger">
    /// 日志记录器。
    /// The logger.
    /// </param>
    public IconService(ILogger<IconService> logger)
    {
        _logger = logger;
        _defaultIconPath = Path.Combine(AppContext.BaseDirectory, "Assets", "XTools.png");
    }

    /// <summary>
    /// 当前 UI 缩放（1.0 表示 100%）。宿主注入；为 <see langword="null"/> 时按 1.0 处理。
    /// 图标按“逻辑尺寸 × 缩放”取物理像素，避免 125%/150% 下把 32px 图标放大显示而发虚。
    /// Current UI scaling (1.0 for 100%). Injected by the host; treated as 1.0 when null.
    /// Icons are fetched at "logical size x scaling" physical pixels so 125%/150% displays do not upscale a 32px bitmap.
    /// </summary>
    public Func<double>? ScalingProvider { get; set; }

    /// <summary>
    /// 诊断：缓存中保存的图标条目数（含加载失败的空结果）。
    /// Diagnostic: number of cached icon entries, including cached load failures.
    /// </summary>
    public int CacheCount
    {
        get
        {
            lock (_cacheGate)
            {
                return _cache.Count;
            }
        }
    }

    /// <summary>
    /// 获取宿主默认图标。
    /// Gets the host default icon.
    /// </summary>
    /// <returns>
    /// 位图。
    /// The bitmap.
    /// </returns>
    public Bitmap? GetDefaultIcon()
    {
        var key = CacheKey(_defaultIconPath, 0);
        lock (_cacheGate)
        {
            if (TryTakeLocked(key, out var cached))
            {
                return cached;
            }
        }

        var image = LoadBitmap(_defaultIconPath);
        lock (_cacheGate)
        {
            if (!_idle)
            {
                StoreLocked(key, image);
            }
        }

        return image;
    }

    /// <summary>
    /// 同步读取已缓存的图标；未命中时返回 <see langword="false"/>，调用方可以跳过异步队列。
    /// Reads a cached icon synchronously; returns <see langword="false"/> on a miss so the caller can skip the async queue.
    /// </summary>
    /// <param name="path">
    /// 文件路径。
    /// The file path.
    /// </param>
    /// <param name="size">
    /// 逻辑像素尺寸。
    /// The logical pixel size.
    /// </param>
    /// <param name="bitmap">
    /// 命中的位图；命中“加载失败”的空结果时为 <see langword="null"/>。
    /// The cached bitmap, or null when a cached load failure is hit.
    /// </param>
    /// <returns>
    /// 命中时为 <see langword="true"/>。
    /// <see langword="true"/> when the cache was hit.
    /// </returns>
    public bool TryGetCached(string? path, uint size, out Bitmap? bitmap)
    {
        bitmap = null;
        if (string.IsNullOrWhiteSpace(path))
        {
            return false;
        }

        var key = CacheKey(path, PixelSize(size));
        lock (_cacheGate)
        {
            return TryTakeLocked(key, out bitmap);
        }
    }

    /// <summary>
    /// 按路径加载图标。位图文件直接解码（PNG/ICO/JPG/BMP/GIF），SVG 用 Skia 按目标尺寸栅格化，
    /// 可执行文件与快捷方式提取系统图标。
    /// Loads an icon by path. Bitmap files are decoded directly (PNG/ICO/JPG/BMP/GIF), SVG is rasterized with Skia at
    /// the requested size, and executables/shortcuts use the shell icon.
    /// </summary>
    /// <param name="path">
    /// 文件路径。
    /// The file path.
    /// </param>
    /// <param name="size">
    /// 期望的逻辑像素尺寸。
    /// The desired logical pixel size.
    /// </param>
    /// <returns>
    /// 位图；无法加载时为 <see langword="null"/>。
    /// The bitmap, or <see langword="null"/> when it cannot be loaded.
    /// </returns>
    public async Task<Bitmap?> GetAsync(string? path, uint size = 32)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        var pixelSize = PixelSize(size);
        var key = CacheKey(path, pixelSize);
        Task<Bitmap?> pending;
        lock (_cacheGate)
        {
            if (TryTakeLocked(key, out var cached))
            {
                return cached;
            }

            // 同一路径 + 尺寸的并发请求只做一次提取，首页一次加载几十个图标时避免重复 I/O。
            // Concurrent requests for the same path and size share a single extraction, avoiding duplicate I/O when the home page loads dozens of icons at once.
            if (_inflight.TryGetValue(key, out var existing))
            {
                pending = existing;
            }
            else
            {
                pending = Task.Run(() => LoadAndCache(path, pixelSize, key));
                _inflight[key] = pending;
            }
        }

        try
        {
            return await pending.ConfigureAwait(true);
        }
        finally
        {
            lock (_cacheGate)
            {
                if (_inflight.TryGetValue(key, out var current) && current == pending)
                    _inflight.Remove(key);
            }
        }
    }

    /// <summary>
    /// 清空图标缓存字典并进入空闲模式，让位图随 GC 回收。这里不主动 <c>Dispose</c>：位图可能仍被
    /// 搜索框输入块等界面元素引用，交由 GC 在对象不再可达时统一释放更安全。
    /// Clears the icon cache dictionary and enters idle mode so the bitmaps can be collected by the GC.
    /// It deliberately does not call <c>Dispose</c>: bitmaps may still be referenced by UI elements such as the
    /// input chips in the search box, so letting the GC release them once they are unreachable is safer.
    /// </summary>
    public void Trim()
    {
        lock (_cacheGate)
        {
            _idle = true;
            _cache.Clear();
        }
    }

    /// <summary>
    /// 退出空闲模式，允许重新填充图标缓存。
    /// Leaves idle mode and allows the icon cache to be filled again.
    /// </summary>
    public void Resume()
    {
        lock (_cacheGate)
        {
            _idle = false;
        }
    }

    private uint PixelSize(uint size)
    {
        if (size == 0)
        {
            return 0;
        }

        var scaling = ScalingProvider?.Invoke() ?? 1.0;
        if (!double.IsFinite(scaling) || scaling <= 0)
        {
            scaling = 1.0;
        }

        return (uint)Math.Clamp(Math.Round(size * scaling), 1, MaxPixelSize);
    }

    private Bitmap? LoadAndCache(string path, uint size, string key)
    {
        Bitmap? result = null;
        try
        {
            if (AppsFolder.IsLaunchPath(path))
            {
                lock (_iconGate)
                {
                    result = LoadShellItemIcon(path, (int)size);
                }
            }
            else if (File.Exists(path))
            {
                var extension = Path.GetExtension(path).ToLowerInvariant();
                if (extension is ".exe" or ".dll" or ".lnk" or ".url" or ".ico")
                {
                    lock (_iconGate)
                    {
                        result = LoadShellIcon(path, (int)size);
                    }
                }
                else if (extension == SvgIconRenderer.Extension)
                {
                    // Svg.Skia 的解析器不是线程安全的，和系统图标一样串行执行；几十像素的图标开销可以忽略。
                    // The Svg.Skia parser is not thread-safe, so it is serialized like the shell icon path; the cost for
                    // an icon of a few dozen pixels is negligible.
                    lock (_iconGate)
                    {
                        result = SvgIconRenderer.Render(path, (int)size);
                    }
                }
                else
                {
                    result = LoadBitmap(path, (int)size);
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "加载图标失败：{Path}", path);
            result = null;
        }

        lock (_cacheGate)
        {
            // 空闲期间不重新填充缓存：这些加载任务来自已释放的首页，结果应随 GC 回收。
            // Do not refill the cache while idle: these load tasks come from a released home page and their results should be collected by the GC.
            if (_idle)
            {
                return result;
            }

            StoreLocked(key, result);
        }

        return result;
    }

    /// <summary>
    /// 命中时刷新最近使用时间；由调用方持有 <see cref="_cacheGate"/>。
    /// Refreshes the last-use stamp on a hit; the caller must hold <see cref="_cacheGate"/>.
    /// </summary>
    private bool TryTakeLocked(string key, out Bitmap? bitmap)
    {
        if (_cache.TryGetValue(key, out var entry))
        {
            entry.LastUse = ++_clock;
            bitmap = entry.Image;
            return true;
        }

        bitmap = null;
        return false;
    }

    /// <summary>
    /// 写入缓存并按最近最少使用淘汰；由调用方持有 <see cref="_cacheGate"/>。
    /// Stores an entry and evicts the least recently used one; the caller must hold <see cref="_cacheGate"/>.
    /// </summary>
    private void StoreLocked(string key, Bitmap? bitmap)
    {
        if (!_cache.ContainsKey(key) && _cache.Count >= MaxCacheEntries)
        {
            EvictOldestLocked();
        }

        _cache[key] = new CacheEntry(bitmap, ++_clock);
    }

    private void EvictOldestLocked()
    {
        string? oldestKey = null;
        var oldestUse = long.MaxValue;
        foreach (var (candidateKey, entry) in _cache)
        {
            if (entry.LastUse < oldestUse)
            {
                oldestUse = entry.LastUse;
                oldestKey = candidateKey;
            }
        }

        if (oldestKey is not null)
        {
            // 不 Dispose：淘汰的位图可能仍被某个正在渲染的界面元素引用，交给 GC 回收可避免 use-after-dispose。
            // Do not dispose: an evicted bitmap may still be referenced by a UI element that is still rendering,
            // so letting the GC release it avoids a use-after-dispose.
            _cache.Remove(oldestKey);
        }
    }

    private static string CacheKey(string path, uint pixelSize) => string.Concat(path, "|", pixelSize.ToString());

    private static Bitmap? LoadShellIcon(string path, int size)
    {
        var png = Win32.ExtractIconPng(path, size);
        if (png is null)
        {
            return null;
        }

        using var stream = new MemoryStream(png, writable: false);
        return new Bitmap(stream);
    }

    private static Bitmap? LoadShellItemIcon(string parsingPath, int size)
    {
        var png = Win32.ExtractShellItemIconPng(parsingPath, size);
        if (png is null)
        {
            return null;
        }

        using var stream = new MemoryStream(png, writable: false);
        return new Bitmap(stream);
    }

    // 仅缓存目标尺寸，避免小图标长期持有整张照片的像素。
    // Retain only the requested size instead of keeping a full photo for a small icon.
    internal static Bitmap DecodeThumbnail(Stream stream, int maxEdge)
    {
        SKImageInfo info;
        using (var managedStream = new SKManagedStream(stream, disposeManagedStream: false))
        using (var codec = SKCodec.Create(managedStream))
        {
            info = codec?.Info ?? default;
        }

        stream.Position = 0;
        if (Math.Max(info.Width, info.Height) <= maxEdge)
        {
            return new Bitmap(stream);
        }

        return info.Width >= info.Height
            ? Bitmap.DecodeToWidth(stream, maxEdge, BitmapInterpolationMode.HighQuality)
            : Bitmap.DecodeToHeight(stream, maxEdge, BitmapInterpolationMode.HighQuality);
    }

    private static Bitmap? LoadBitmap(string path, int size = 120)
    {
        try
        {
            if (!File.Exists(path))
            {
                return null;
            }

            using var stream = File.OpenRead(path);
            return DecodeThumbnail(stream, size > 0 ? size : MaxPixelSize);
        }
        catch (Exception)
        {
            return null;
        }
    }

    private sealed class CacheEntry(Bitmap? image, long lastUse)
    {
        public Bitmap? Image { get; } = image;

        public long LastUse { get; set; } = lastUse;
    }
}
