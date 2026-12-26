using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using XTools.Core.Settings;

namespace XTools.Controls;

/// <summary>
/// 自定义主题色面板：预览、十六进制输入与 HSV 滑杆，改动立即回调给调用方。
/// The custom accent panel: preview, hex input, and HSV sliders; changes are raised immediately.
/// </summary>
public partial class CustomAccentPanel : UserControl
{
    private bool _syncing;
    private double _hue;
    private double _saturation;
    private double _value = 1;

    /// <summary>
    /// 创建自定义主题色面板。
    /// Creates the custom accent panel.
    /// </summary>
    public CustomAccentPanel()
    {
        InitializeComponent();
    }

    /// <summary>
    /// 用户选择了新的颜色，参数为规范化后的 <c>#RRGGBB</c>。
    /// Raised when the user picks a new color; the argument is a normalized <c>#RRGGBB</c>.
    /// </summary>
    public event EventHandler<string>? ColorChanged;

    /// <summary>
    /// 当前面板表示的颜色。
    /// The color currently shown by the panel.
    /// </summary>
    public Color CurrentColor => FromHsv(_hue, _saturation, _value);

    /// <summary>
    /// 用指定颜色初始化面板，不触发 <see cref="ColorChanged"/>。
    /// Initializes the panel from a color without raising <see cref="ColorChanged" />.
    /// </summary>
    /// <param name="color">
    /// 初始颜色。
    /// The initial color.
    /// </param>
    public void LoadColor(Color color)
    {
        var (hue, saturation, value) = ToHsv(color);
        _hue = hue;
        _saturation = saturation;
        _value = value;
        SyncControls(updateHex: true);
    }

    private void SyncControls(bool updateHex)
    {
        _syncing = true;
        try
        {
            HueSlider.Value = _hue * 360;
            SaturationSlider.Value = _saturation * 100;
            ValueSlider.Value = _value * 100;
            UpdatePreviewAndLabels();
            if (updateHex)
            {
                HexInput.Text = CurrentHex();
            }
        }
        finally
        {
            _syncing = false;
        }
    }

    private void UpdatePreviewAndLabels()
    {
        var color = FromHsv(_hue, _saturation, _value);
        Preview.Background = new SolidColorBrush(color);
        HueValue.Text = $"{Math.Round(_hue * 360):0}°";
        SaturationValue.Text = $"{Math.Round(_saturation * 100):0}%";
        ValueValue.Text = $"{Math.Round(_value * 100):0}%";
    }

    private string CurrentHex()
    {
        var color = CurrentColor;
        return $"#{color.R:X2}{color.G:X2}{color.B:X2}";
    }

    private void OnSliderChanged(object? sender, RangeBaseValueChangedEventArgs e)
    {
        if (_syncing)
        {
            return;
        }

        _hue = Math.Clamp(HueSlider.Value / 360, 0, 1);
        _saturation = Math.Clamp(SaturationSlider.Value / 100, 0, 1);
        _value = Math.Clamp(ValueSlider.Value / 100, 0, 1);
        SyncControls(updateHex: true);
        ColorChanged?.Invoke(this, CurrentHex());
    }

    private void OnHexTextChanged(object? sender, TextChangedEventArgs e)
    {
        if (_syncing || !AccentColors.TryNormalizeHex(HexInput.Text, out var hex))
        {
            return;
        }

        var color = Color.Parse(hex);
        var (hue, saturation, value) = ToHsv(color);
        _hue = hue;
        _saturation = saturation;
        _value = value;
        // 不回写 HexInput，避免用户输入时被打断或光标跳到末尾。
        // Do not write back to HexInput so typing is not interrupted and the caret stays put.
        SyncControls(updateHex: false);
        ColorChanged?.Invoke(this, hex);
    }

    private void OnHexKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || !AccentColors.TryNormalizeHex(HexInput.Text, out var hex))
        {
            return;
        }

        _syncing = true;
        try
        {
            HexInput.Text = hex;
        }
        finally
        {
            _syncing = false;
        }

        ColorChanged?.Invoke(this, hex);
        e.Handled = true;
    }

    private static (double Hue, double Saturation, double Value) ToHsv(Color color)
    {
        var r = color.R / 255.0;
        var g = color.G / 255.0;
        var b = color.B / 255.0;
        var max = Math.Max(r, Math.Max(g, b));
        var min = Math.Min(r, Math.Min(g, b));
        var delta = max - min;
        var value = max;
        var saturation = max <= 0 ? 0 : delta / max;
        double hue;
        if (delta <= 0)
        {
            hue = 0;
        }
        else if (max == r)
        {
            hue = ((g - b) / delta) % 6;
        }
        else if (max == g)
        {
            hue = ((b - r) / delta) + 2;
        }
        else
        {
            hue = ((r - g) / delta) + 4;
        }

        hue /= 6;
        if (hue < 0)
        {
            hue += 1;
        }

        return (hue, saturation, value);
    }

    private static Color FromHsv(double hue, double saturation, double value)
    {
        hue = ((hue % 1) + 1) % 1;
        saturation = Math.Clamp(saturation, 0, 1);
        value = Math.Clamp(value, 0, 1);
        var chroma = value * saturation;
        var sector = hue * 6;
        var x = chroma * (1 - Math.Abs((sector % 2) - 1));
        var m = value - chroma;
        double r, g, b;
        switch ((int)Math.Floor(sector) % 6)
        {
            case 0:
                (r, g, b) = (chroma, x, 0);
                break;
            case 1:
                (r, g, b) = (x, chroma, 0);
                break;
            case 2:
                (r, g, b) = (0, chroma, x);
                break;
            case 3:
                (r, g, b) = (0, x, chroma);
                break;
            case 4:
                (r, g, b) = (x, 0, chroma);
                break;
            default:
                (r, g, b) = (chroma, 0, x);
                break;
        }

        static byte ToByte(double channel) => (byte)Math.Round(Math.Clamp(channel, 0, 1) * 255);
        return Color.FromRgb(ToByte(r + m), ToByte(g + m), ToByte(b + m));
    }
}
