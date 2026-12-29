using System.Collections.Concurrent;
using AwAUI.UI;

namespace XTools.Platform;

/// <summary>将 SVG 文件交给 AwAUI 内建矢量图片解码器。</summary>
public static class SvgIconRenderer
{
    public const string Extension = ".svg";
    private static readonly ConcurrentDictionary<int, ImageSource?> HostIcons = new();

    public static ImageSource? LoadHostIcon(int size) => HostIcons.GetOrAdd(size, static _ =>
    {
        var ico = Path.Combine(AppContext.BaseDirectory, "Assets", "XTools.ico");
        if (File.Exists(ico)) return ImageSource.FromFile(ico);
        var svg = Path.Combine(AppContext.BaseDirectory, "Assets", "XTools.svg");
        return File.Exists(svg) ? ImageSource.FromFile(svg) : null;
    });

    public static void ApplyHostIcon(Image target, int size) => target.Source = LoadHostIcon(size);

    public static ImageSource? Render(string path, int size) =>
        !string.IsNullOrWhiteSpace(path) && File.Exists(path) && size > 0 ? ImageSource.FromFile(path) : null;
}
