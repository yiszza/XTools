using AwAUI.UI;
using Microsoft.Extensions.Logging.Abstractions;
using XTools.Platform;
using Xunit;

namespace XTools.Ui.Tests;

public sealed class BrandAssetTests
{
    [Fact]
    public void 品牌图标来源可用且默认图标共享缓存()
    {
        var icon = SvgIconRenderer.LoadHostIcon(96);
        Assert.NotNull(icon);
        var icons = new IconService(NullLogger<IconService>.Instance);
        Assert.Same(icon, icons.GetDefaultIcon());
    }

    [Fact]
    public void 品牌图标可以设置到AwAUI图片元素()
    {
        var target = new Image();
        SvgIconRenderer.ApplyHostIcon(target, 174);
        Assert.NotNull(target.Source);
        Assert.Same(target.Source, SvgIconRenderer.LoadHostIcon(174));
    }
}
