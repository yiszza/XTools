using AwAUI.UI;
using Microsoft.Extensions.Logging;
using XTools.Core.Apps;

namespace XTools.Platform;

/// <summary>图标加载与 LRU 缓存，返回由 AwAUI 图片缓存共享解码的 ImageSource。</summary>
public sealed class IconService
{
    private const int MaxCacheEntries = 240;
    private const int MaxPixelSize = 512;
    private readonly Dictionary<IconKey, LinkedListNode<CacheEntry>> _cache = [];
    private readonly LinkedList<CacheEntry> _recency = [];
    private readonly Dictionary<IconKey, Task<ImageSource?>> _inflight = [];
    private readonly object _cacheGate = new();
    private readonly object _iconGate = new();
    private readonly ILogger<IconService> _logger;
    private int _capacity = MaxCacheEntries;

    public IconService(ILogger<IconService> logger) => _logger = logger;
    public Func<double>? ScalingProvider { get; set; }
    public ImageSource? GetDefaultIcon() => SvgIconRenderer.LoadHostIcon(96);

    public bool TryGetCached(string? path, uint size, out ImageSource? image)
    {
        image = null;
        if (string.IsNullOrWhiteSpace(path)) return false;
        var key = new IconKey(path, PixelSize(size));
        lock (_cacheGate) return TryTakeLocked(key, out image);
    }

    public Task<ImageSource?> GetAsync(string? path, uint size = 32)
    {
        if (string.IsNullOrWhiteSpace(path)) return Task.FromResult(GetDefaultIcon());
        var key = new IconKey(path, PixelSize(size));
        lock (_cacheGate)
        {
            if (TryTakeLocked(key, out var cached)) return Task.FromResult(cached);
            if (_inflight.TryGetValue(key, out var existing)) return existing;
            return _inflight[key] = Task.Run(() => LoadAndCache(key));
        }
    }

    public void Trim()
    {
        lock (_cacheGate)
        {
            _capacity = MaxCacheEntries / 2;
            while (_cache.Count > _capacity) EvictOldestLocked();
        }
    }

    public void Resume()
    {
        lock (_cacheGate) _capacity = MaxCacheEntries;
    }

    private uint PixelSize(uint size)
    {
        if (size == 0) return 0;
        var scale = ScalingProvider?.Invoke() ?? 1.0;
        if (!double.IsFinite(scale) || scale <= 0) scale = 1.0;
        return (uint)Math.Clamp(Math.Round(size * scale), 1, MaxPixelSize);
    }

    private ImageSource? LoadAndCache(IconKey key)
    {
        ImageSource? result = null;
        var (path, size) = key;
        try
        {
            if (AppsFolder.IsLaunchPath(path))
            {
                lock (_iconGate) result = PngSource(Win32.ExtractShellItemIconPng(path, (int)size));
            }
            else if (File.Exists(path))
            {
                var extension = Path.GetExtension(path);
                if (extension.Equals(SvgIconRenderer.Extension, StringComparison.OrdinalIgnoreCase))
                {
                    result = ImageSource.FromBytes(File.ReadAllBytes(path));
                }
                else if (!extension.Equals(".ico", StringComparison.OrdinalIgnoreCase) && SearchImages.IsCandidate(path))
                {
                    result = ImageSource.FromFile(path);
                }
                else
                {
                    // A shortcut can point to a document, not just an executable.
                    lock (_iconGate) result = PngSource(Win32.ExtractIconPng(path, (int)size));
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "加载图标失败：{Path}", path);
        }
        finally
        {
            // Only the producer retires its task. Delayed waiters cannot remove a newer load.
            lock (_cacheGate)
            {
                _inflight.Remove(key);
                if (_cache.Count >= _capacity) EvictOldestLocked();
                _cache.Add(key, _recency.AddLast(new CacheEntry(key, result)));
            }
        }

        return result;
    }

    private static ImageSource? PngSource(byte[]? png) => png is { Length: > 0 } ? ImageSource.FromBytes(png) : null;

    internal static ImageSource? DecodeThumbnail(Stream stream, int maxEdge) =>
        EncodeThumbnailPng(stream, maxEdge) is { } png ? ImageSource.FromBytes(png) : null;

    internal static byte[]? EncodeThumbnailPng(Stream stream, int maxEdge)
    {
        try
        {
            using var source = new System.Drawing.Bitmap(stream);
            if (source.Width <= 0 || source.Height <= 0) return null;
            var scale = Math.Min(1.0, (double)maxEdge / Math.Max(source.Width, source.Height));
            var width = Math.Max(1, (int)Math.Round(source.Width * scale));
            var height = Math.Max(1, (int)Math.Round(source.Height * scale));
            using var output = new MemoryStream();
            if (width == source.Width && height == source.Height)
            {
                source.Save(output, System.Drawing.Imaging.ImageFormat.Png);
            }
            else
            {
                using var thumb = new System.Drawing.Bitmap(width, height);
                using (var graphics = System.Drawing.Graphics.FromImage(thumb))
                {
                    graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                    graphics.DrawImage(source, 0, 0, width, height);
                }
                thumb.Save(output, System.Drawing.Imaging.ImageFormat.Png);
            }
            return output.ToArray();
        }
        catch (Exception) { return null; }
    }

    private bool TryTakeLocked(IconKey key, out ImageSource? image)
    {
        if (!_cache.TryGetValue(key, out var node))
        {
            image = null;
            return false;
        }

        if (node != _recency.Last)
        {
            _recency.Remove(node);
            _recency.AddLast(node);
        }

        image = node.Value.Image;
        return true;
    }

    private void EvictOldestLocked()
    {
        _cache.Remove(_recency.First!.Value.Key);
        _recency.RemoveFirst();
    }

    private readonly record struct CacheEntry(IconKey Key, ImageSource? Image);

    private readonly record struct IconKey(string Path, uint Size)
    {
        public bool Equals(IconKey other) =>
            Size == other.Size && StringComparer.OrdinalIgnoreCase.Equals(Path, other.Path);

        public override int GetHashCode() =>
            HashCode.Combine(StringComparer.OrdinalIgnoreCase.GetHashCode(Path), Size);
    }
}
