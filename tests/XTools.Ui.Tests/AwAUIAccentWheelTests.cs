using XTools.Core.Settings;
using XTools.Desktop;
using Xunit;

namespace XTools.Ui.Tests;

public sealed class AwAUIAccentWheelTests
{
    [Fact]
    public void EverySwatchCanBePickedAtItsCenter()
    {
        for (var index = 0; index < AccentColors.All.Count; index++)
        {
            var outer = index < AccentColors.OuterCount;
            var radius = outer ? 20 : 10;
            var angle = (outer ? index : index - 12) * Math.Tau / (outer ? 12 : 6);
            Assert.Equal(index, AccentWheel.Hit(40 + (float)(radius * Math.Cos(angle)),
                40 + (float)(radius * Math.Sin(angle))));
        }
    }

    [Theory]
    [InlineData(40, 40, 18)] // Follow Windows
    [InlineData(48, 40, 18)] // White center overlaps the inner ring
    [InlineData(55, 40, 12)] // Inner ring covers outer
    [InlineData(48, 45, 12)] // Lower inner index is on top
    [InlineData(59, 45, 0)]  // Lower outer index is on top
    [InlineData(75, 40, -1)] // Accent preview is not selectable
    [InlineData(0, 0, -1)]
    public void HitTestingFollowsPaintOrder(int x, int y, int expected) =>
        Assert.Equal(expected, AccentWheel.Hit(x, y));
}
