using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using XTools.Platform;
using Xunit;

namespace XTools.Ui.Tests;

/// <summary>
/// 系统图标提取的回归校验：按请求尺寸输出，不把 32px 图标原样放大后返回错误尺寸。
/// Regression checks for shell icon extraction: it returns the requested size, and does not hand back the wrong
/// dimensions after upscaling a 32 px icon.
/// </summary>
public sealed class ShellIconTests
{
    private static string ExplorerPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");

    [AvaloniaFact]
    public void 系统图标按目标尺寸输出()
    {
        var png = Win32.ExtractIconPng(ExplorerPath, 48);

        Assert.NotNull(png);
        using var stream = new MemoryStream(png!, writable: false);
        using var bitmap = new Bitmap(stream);
        Assert.Equal(48, bitmap.PixelSize.Width);
        Assert.Equal(48, bitmap.PixelSize.Height);
    }

    [AvaloniaFact]
    public void 系统大图标支持到256像素()
    {
        var png = Win32.ExtractIconPng(ExplorerPath, 256);

        Assert.NotNull(png);
        using var stream = new MemoryStream(png!, writable: false);
        using var bitmap = new Bitmap(stream);
        Assert.Equal(256, bitmap.PixelSize.Width);
    }
}
