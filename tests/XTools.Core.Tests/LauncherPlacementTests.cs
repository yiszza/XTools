using XTools.Core;
using Xunit;

namespace XTools.Core.Tests;

public sealed class LauncherPlacementTests
{
    [Fact]
    public void 默认定位水平居中并落在工作区上方三分之一()
    {
        var (x, y) = LauncherPlacement.Compute(0, 0, 1920, 1080, 1, 760, 184);

        Assert.Equal((1920 - 760) / 2, x);
        Assert.Equal(360, y);
    }

    [Fact]
    public void 窗口高于可用空间时向上夹紧()
    {
        var (_, y) = LauncherPlacement.Compute(0, 0, 1920, 1080, 1, 760, 900);

        Assert.Equal(1080 - 900, y);
    }

    [Theory]
    [InlineData(1.25)]
    [InlineData(1.5)]
    [InlineData(2.0)]
    public void 高缩放屏幕下窗口仍完整落在工作区内(double scaling)
    {
        var (x, y) = LauncherPlacement.Compute(0, 0, 1920, 1040, scaling, 760, 400);
        var width = (int)Math.Round(760 * scaling);
        var height = (int)Math.Round(400 * scaling);

        Assert.InRange(x, 0, 1920 - width);
        Assert.InRange(y, 0, 1040 - height);
    }

    [Fact]
    public void 副屏使用工作区偏移计算坐标()
    {
        var (x, y) = LauncherPlacement.Compute(1920, -200, 1920, 1080, 1, 760, 184);

        Assert.Equal(1920 + ((1920 - 760) / 2), x);
        Assert.Equal(-200 + 360, y);
    }

    [Fact]
    public void 缩放值非法时按一倍处理()
    {
        var (x, y) = LauncherPlacement.Compute(0, 0, 1920, 1080, 0, 760, 184);

        Assert.Equal((1920 - 760) / 2, x);
        Assert.Equal(360, y);
    }

    [Fact]
    public void 夹紧只为越界窗口调整位置()
    {
        var (x, y) = LauncherPlacement.Clamp(0, 0, 1920, 1080, 1, 760, 600, 100, 900);
        Assert.Equal(100, x);
        Assert.Equal(480, y);

        var (insideX, insideY) = LauncherPlacement.Clamp(0, 0, 1920, 1080, 1, 760, 600, 100, 200);
        Assert.Equal(100, insideX);
        Assert.Equal(200, insideY);
    }
}
