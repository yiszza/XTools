using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using XTools.Controls;
using XTools.Core.Settings;
using XTools.ViewModels;
using Xunit;

namespace XTools.Ui.Tests;

/// <summary>自定义主题色面板的输入与滑杆联动校验。</summary>
public sealed class AccentPickerTests
{
    [AvaloniaFact]
    public void 输入十六进制色值会回调并同步滑杆()
    {
        var panel = new CustomAccentPanel();
        string? received = null;
        panel.ColorChanged += (_, hex) => received = hex;
        panel.LoadColor(Color.Parse("#336699"));
        var hexInput = panel.FindControl<TextBox>("HexInput");
        Assert.NotNull(hexInput);

        hexInput!.Text = "#FF0000";
        Dispatcher.UIThread.RunJobs();

        Assert.Equal("#FF0000", received);
        var hue = panel.FindControl<Slider>("HueSlider");
        var saturation = panel.FindControl<Slider>("SaturationSlider");
        var value = panel.FindControl<Slider>("ValueSlider");
        Assert.NotNull(hue);
        Assert.NotNull(saturation);
        Assert.NotNull(value);
        Assert.Equal(0, hue!.Value, 3);
        Assert.Equal(100, saturation!.Value, 3);
        Assert.Equal(100, value!.Value, 3);
    }

    [AvaloniaFact]
    public void 拖动明度滑杆会生成新颜色()
    {
        var panel = new CustomAccentPanel();
        panel.LoadColor(Color.Parse("#FF0000"));
        string? received = null;
        panel.ColorChanged += (_, hex) => received = hex;
        var value = panel.FindControl<Slider>("ValueSlider");
        Assert.NotNull(value);

        value!.Value = 50;

        Assert.Equal("#800000", received);
        var hexInput = panel.FindControl<TextBox>("HexInput");
        Assert.NotNull(hexInput);
        Assert.Equal("#800000", hexInput!.Text);
    }

    [AvaloniaFact]
    public void 色轮点击按叠压顺序选中色点()
    {
        var palette = AccentColors.All
            .Select(option => new AccentOptionViewModel(option.Key, option.Key, Color.Parse(option.Key), false))
            .ToList();
        var system = new AccentOptionViewModel(AccentColors.FollowSystemKey, "Windows", Colors.White, true);
        var wheel = new AccentWheel
        {
            Width = 80,
            Height = 80,
            Palette = palette,
            SystemOption = system,
            AccentBrush = Brushes.DodgerBlue,
        };
        var selected = new List<string>();
        wheel.ColorChosen += (_, key) => selected.Add(key);
        var window = new Window
        {
            Width = 80,
            Height = 80,
            Content = wheel,
        };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        // 外圈 0° 色点圆心 (60, 40)；内圈 0° 色点圆心 (50, 40)；重叠处应命中叠在上面的内圈。
        window.MouseDown(new Point(65, 40), MouseButton.Left);
        window.MouseUp(new Point(65, 40), MouseButton.Left);
        window.MouseDown(new Point(55, 40), MouseButton.Left);
        window.MouseUp(new Point(55, 40), MouseButton.Left);
        window.MouseDown(new Point(40, 40), MouseButton.Left);
        window.MouseUp(new Point(40, 40), MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        window.Close();

        Assert.Equal([palette[0].Key, palette[AccentColors.OuterCount].Key, AccentColors.FollowSystemKey], selected);
    }

    [AvaloniaFact]
    public void 初始颜色会填充十六进制与滑杆()
    {
        var panel = new CustomAccentPanel();

        panel.LoadColor(Color.Parse("#0067C0"));

        var hexInput = panel.FindControl<TextBox>("HexInput");
        var saturation = panel.FindControl<Slider>("SaturationSlider");
        Assert.NotNull(hexInput);
        Assert.NotNull(saturation);
        Assert.Equal("#0067C0", hexInput!.Text);
        Assert.Equal(100, saturation!.Value, 3);
        Assert.Equal(192.0 / 255 * 100, panel.FindControl<Slider>("ValueSlider")!.Value, 2);
    }
}
