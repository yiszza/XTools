using XTools.Core.Settings;
using XTools.Desktop;
using XTools.Platform;
using XTools.ViewModels;
using Xunit;

namespace XTools.Ui.Tests;

public sealed class AccentPickerTests
{
    [Fact]
    public async Task AccentSelectionTracksSettingsAndSkipsRedundantWrites()
    {
        await using var env = new UiTestEnvironment();
        using var vm = new GeneralPageViewModel(env.Settings, StartupRegistration.LaunchPath);
        var changes = 0;
        env.Settings.Changed += (_, _) => changes++;

        vm.SelectAccent("abc123");
        Assert.True(vm.IsCustomAccent);
        Assert.Equal("#ABC123", env.Settings.Snapshot().ThemeColor);
        vm.SelectAccent("#ABC123");
        vm.ApplyPlaceholder();
        Assert.Equal(1, changes);

        env.Settings.Update(s => s.ThemeColor = AccentColors.All[0].Key);
        Assert.False(vm.IsCustomAccent);
        vm.SelectAccent(AccentColors.FollowSystemKey);
        Assert.False(vm.IsCustomAccent);
        Assert.Equal(AccentColors.FollowSystemKey, vm.AccentKey);
        Assert.Equal(3, changes);
    }

    [Theory]
    [InlineData("#000000")]
    [InlineData("#ffffff")]
    [InlineData("#ffff00")]
    [InlineData("#0000ff")]
    [InlineData("#0078d4")]
    public void AccentTextStaysReadableOnThemedSurfaces(string hex)
    {
        var color = ColorMath.Parse(hex);
        var light = DesktopTheme.AccentInk(color, false);
        var dark = DesktopTheme.AccentInk(color, true);
        Assert.True((ColorMath.Luminance(ColorMath.Parse("#f8f8f8")) + 0.05) / (ColorMath.Luminance(light) + 0.05) >= 4.5);
        Assert.True((ColorMath.Luminance(dark) + 0.05) / (ColorMath.Luminance(ColorMath.Parse("#303030")) + 0.05) >= 4.5);
    }

    [Fact]
    public void DarkModeAdjustmentDoesNotChangeSubsequentLightAccents()
    {
        var light = ThemeService.ResolveAccent("#101010", false);
        var dark = ThemeService.ResolveAccent("#101010", true);
        Assert.True(dark.GetBrightness() > light.GetBrightness());
        Assert.Equal(light, ThemeService.ResolveAccent("#101010", false));
    }

    [Theory]
    [InlineData("#336699")]
    [InlineData("#0067C0")]
    [InlineData("#FF8A00")]
    [InlineData("#101010")]
    public void Hsv与Hex互转保持一致(string hex)
    {
        var color = ColorMath.Parse(hex);
        var (h, s, v) = AccentMath.ToHsv(color);
        var roundTrip = ColorMath.Hex(AccentMath.FromHsv(h, s, v));
        Assert.Equal(hex.ToUpperInvariant(), roundTrip);
    }

    [Fact]
    public void 规范色值与Css透明色通道顺序正确()
    {
        Assert.True(AccentColors.TryNormalizeHex("0067c0", out var normalized));
        Assert.Equal("#0067C0", normalized);
        var css = ColorMath.RgbaHex(ColorMath.Parse("#0067C0"), 0x1C);
        Assert.Equal("#0067C01C", css.ToUpperInvariant());
    }

    [Fact]
    public void 色轮重叠位置优先命中内圈中心优先命中系统点()
    {
        // 外圈 0° 圆心在 (60,40)，内圈 0° 圆心在 (50,40)，中心白点在 (40,40)。
        Assert.Equal(AccentColors.OuterCount, AccentWheel.Hit(55, 40));
        Assert.Equal(0, AccentWheel.Hit(63, 40));
        Assert.Equal(AccentColors.OuterCount + AccentColors.InnerCount, AccentWheel.Hit(40, 40));
        Assert.Equal(-1, AccentWheel.Hit(2, 2));
    }
}
