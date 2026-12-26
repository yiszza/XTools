using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using XTools.Platform;
using Xunit;

namespace XTools.Ui.Tests;

/// <summary>品牌资源的无头校验：内置 SVG 必须能栅格化，且能被赋给界面控件。</summary>
public sealed class BrandAssetTests
{
    [AvaloniaFact]
    public void 品牌图标可以从内置资源渲染()
    {
        var icon = SvgIconRenderer.LoadHostIcon(96);

        Assert.NotNull(icon);
        var icons = new IconService(Microsoft.Extensions.Logging.Abstractions.NullLogger<IconService>.Instance);
        Assert.Same(icon, icons.GetDefaultIcon());
        Assert.Equal(96, icon!.PixelSize.Width);
        Assert.Equal(96, icon.PixelSize.Height);
    }

    [AvaloniaFact]
    public void 品牌图标可以设置到图片控件()
    {
        var target = new Image();

        SvgIconRenderer.ApplyHostIcon(target, 174);

        Assert.NotNull(target.Source);
        // 允许 WriteableBitmap：SVG 走像素直写路径时返回的是它的子类。
        // Allow WriteableBitmap: the direct-pixel SVG path returns that subclass.
        Assert.IsAssignableFrom<Bitmap>(target.Source);
    }
}
