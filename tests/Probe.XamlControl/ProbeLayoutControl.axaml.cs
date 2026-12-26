using Avalonia.Controls;
using Avalonia.Interactivity;

namespace Probe.XamlControl;

/// <summary>
/// M1 验证用的 XAML UserControl。
/// A XAML UserControl used for M1 verification.
/// </summary>
public sealed partial class ProbeLayoutControl : UserControl
{
    /// <summary>
    /// 创建控件。
    /// Creates the control.
    /// </summary>
    public ProbeLayoutControl()
    {
        InitializeComponent();
    }

    /// <summary>
    /// 更新显示文本。
    /// Updates the displayed text.
    /// </summary>
    /// <param name="text">
    /// 文本。
    /// The text.
    /// </param>
    public void SetText(string text) => Message.Text = text;

    private void OnClick(object? sender, RoutedEventArgs e)
    {
        Message.Text = "XAML 按钮已点击";
    }
}
