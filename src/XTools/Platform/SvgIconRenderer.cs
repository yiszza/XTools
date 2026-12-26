using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using SkiaSharp;
using Svg.Skia;

namespace XTools.Platform;

/// <summary>
/// SVG 图标栅格化：用 Skia（Avalonia 的渲染后端）把矢量图标按目标像素尺寸渲染成位图，
/// 因此插件图标与界面其余部分使用同一套渲染管线，不需要额外的 AVG/GDI 中间文件。
/// SVG icon rasterization: uses Skia (Avalonia's rendering backend) to render a vector icon into a bitmap at the
/// requested pixel size, so plugin icons go through the same pipeline as the rest of the UI without intermediate files.
/// </summary>
public static class SvgIconRenderer
{
    /// <summary>
    /// SVG 文件扩展名（小写、带点）。
    /// The SVG file extension (lowercase, with the dot).
    /// </summary>
    public const string Extension = ".svg";

    /// <summary>
    /// 品牌图标按尺寸缓存：设置窗口每次打开、欢迎页与搜索栏都会请求同一张图标。
    /// The brand icon is cached per size: the settings window, welcome page, and search bar all request the same icon.
    /// </summary>
    private static readonly ConcurrentDictionary<int, Bitmap?> HostIconCache = new();

    /// <summary>
    /// 加载宿主品牌图标：优先 SVG，缺失或损坏时退回 PNG。结果按尺寸缓存。
    /// Loads the host brand icon, preferring SVG and falling back to PNG when it is missing or broken. Cached per size.
    /// </summary>
    /// <param name="size">目标像素尺寸。The target pixel size.</param>
    /// <returns>品牌位图；两种资源都不可用时为 <see langword="null"/>。The brand bitmap, or null when neither asset is available.</returns>
    public static Bitmap? LoadHostIcon(int size) => HostIconCache.GetOrAdd(size, static value => LoadHostIconCore(value));

    /// <summary>
    /// 把宿主品牌图标设置到指定控件。
    /// Assigns the host brand icon to the given control.
    /// </summary>
    /// <param name="target">
    /// 显示图标的控件。
    /// The control that displays the icon.
    /// </param>
    /// <param name="size">
    /// 目标像素尺寸。
    /// The target pixel size.
    /// </param>
    public static void ApplyHostIcon(Image target, int size)
    {
        if (LoadHostIcon(size) is { } icon)
        {
            target.Source = icon;
        }
    }

    private static Bitmap? LoadHostIconCore(int size)
    {
        var assets = Path.Combine(AppContext.BaseDirectory, "Assets");
        var svg = Render(Path.Combine(assets, "XTools.svg"), size);
        if (svg is not null)
        {
            return svg;
        }

        var png = Path.Combine(assets, "XTools.png");
        if (!File.Exists(png))
        {
            return null;
        }

        using var stream = File.OpenRead(png);
        return new Bitmap(stream);
    }

    /// <summary>
    /// 把 SVG 文件渲染为位图；保持宽高比并缩放到 <paramref name="size"/> 像素内。
    /// Renders an SVG file to a bitmap, preserving the aspect ratio and fitting it inside <paramref name="size"/> pixels.
    /// 背景保持透明，圆角容器由 XAML 负责。
    /// The background stays transparent; rounded corners are provided by XAML.
    /// </summary>
    /// <param name="path">
    /// SVG 文件路径。
    /// The SVG file path.
    /// </param>
    /// <param name="size">
    /// 目标像素尺寸（长边）。
    /// The target pixel size (longest edge).
    /// </param>
    /// <returns>
    /// 位图；文件损坏或没有可绘制内容时为 <see langword="null"/>。
    /// The bitmap, or <see langword="null"/> when the file is broken or has nothing to draw.
    /// </returns>
    public static Bitmap? Render(string path, int size)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path) || size <= 0)
        {
            return null;
        }

        SKPicture? picture = null;
        SKSvg? svg = null;
        try
        {
            svg = SKSvg.CreateFromFile(path);
            picture = svg.Picture;
            if (picture is null)
            {
                return null;
            }

            var cull = picture.CullRect;
            if (cull.Width <= 0 || cull.Height <= 0)
            {
                return null;
            }

            var scale = size / Math.Max(cull.Width, cull.Height);
            var width = Math.Max(1, (int)Math.Round(cull.Width * scale));
            var height = Math.Max(1, (int)Math.Round(cull.Height * scale));

            using var surface = SKSurface.Create(
                new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Premul));
            if (surface is null)
            {
                return null;
            }

            var canvas = surface.Canvas;
            canvas.Clear(SKColors.Transparent);
            canvas.Scale(scale);
            canvas.Translate(-cull.Left, -cull.Top);
            canvas.DrawPicture(picture);
            canvas.Flush();

            using var image = surface.Snapshot();
            return ToBitmap(image, width, height);
        }
        catch (Exception)
        {
            // 损坏的 SVG 不应影响界面：调用方会退回默认图标。
            // A broken SVG must not affect the UI; the caller falls back to the default icon.
            return null;
        }
        finally
        {
            picture?.Dispose();
            (svg as IDisposable)?.Dispose();
        }
    }

    /// <summary>
    /// 把 Skia 图像直接写入 Avalonia 位图：省掉“编码 PNG 再解码”的一轮全图处理。
    /// 像素格式从 RGBA 换到 Avalonia 的 BGRA；写入失败时退回 PNG 路径。
    /// Writes the Skia image straight into an Avalonia bitmap, skipping a full "encode PNG then decode" round trip.
    /// Pixels go from RGBA to Avalonia's BGRA; when the fast path fails it falls back to PNG.
    /// </summary>
    private static Bitmap? ToBitmap(SKImage image, int width, int height)
    {
        var info = new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var raster = new SKBitmap(info);
        if (image.ReadPixels(info, raster.GetPixels(), raster.RowBytes, 0, 0))
        {
            var target = new WriteableBitmap(
                new PixelSize(width, height),
                new Vector(96, 96),
                PixelFormat.Bgra8888,
                AlphaFormat.Premul);
            using var frame = target.Lock();
            var stride = width * 4;
            var row = new byte[stride];
            if (frame.Format == PixelFormat.Bgra8888 && frame.RowBytes >= stride)
            {
                for (var y = 0; y < height; y++)
                {
                    Marshal.Copy(raster.GetPixels() + (y * raster.RowBytes), row, 0, stride);
                    for (var index = 0; index < stride; index += 4)
                    {
                        (row[index], row[index + 2]) = (row[index + 2], row[index]);
                    }

                    Marshal.Copy(row, 0, IntPtr.Add(frame.Address, y * frame.RowBytes), stride);
                }

                return target;
            }
        }

        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        if (data is null)
        {
            return null;
        }

        using var stream = data.AsStream();
        return new Bitmap(stream);
    }
}
