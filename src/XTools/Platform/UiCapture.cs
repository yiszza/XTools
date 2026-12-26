using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Imaging;

namespace XTools.Platform;

/// <summary>
/// 开发期界面截图，使用 Avalonia 的离屏渲染。
/// Development-time UI screenshots using Avalonia off-screen rendering.
/// </summary>
public static class UiCapture
{
    /// <summary>
    /// 把控件渲染为 PNG 文件。
    /// Renders a control to a PNG file.
    /// </summary>
    /// <param name="target">
    /// 目标控件。
    /// The target control.
    /// </param>
    /// <param name="path">
    /// 输出路径。
    /// The output path.
    /// </param>
    /// <returns>
    /// 表示截图完成的任务。
    /// A task that completes when the capture is done.
    /// </returns>
    public static async Task CaptureAsync(Control target, string path)
    {
        // 按 1:1 逻辑像素输出，不乘屏幕缩放：文档截图在不同 DPI 的机器上保持一致尺寸，
        // 也避免高 DPI 下离屏渲染只画出部分子树的问题。
        // Renders at 1:1 logical pixels without multiplying by the screen scale, so documentation captures keep the
        // same dimensions across machines with different DPI and high-DPI off-screen renders stay complete.
        var width = Math.Max(1, (int)Math.Ceiling(target.Bounds.Width));
        var height = Math.Max(1, (int)Math.Ceiling(target.Bounds.Height));
        using var bitmap = new RenderTargetBitmap(new PixelSize(width, height), new Vector(96, 96));
        bitmap.Render(target);

        await using var stream = File.Create(path);
        bitmap.Save(stream, PngBitmapEncoderOptions.Default);
    }
}
