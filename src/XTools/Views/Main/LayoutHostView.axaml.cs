using Avalonia;
using Avalonia.Controls;

namespace XTools.Views.Main;

/// <summary>
/// 布局宿主：把插件返回的控件挂载到搜索框下方。
/// The layout host: mounts the control returned by a plugin below the search box.
/// </summary>
public partial class LayoutHostView : UserControl
{
    /// <summary>
    /// 创建布局宿主。
    /// Creates the layout host.
    /// </summary>
    public LayoutHostView() => InitializeComponent();

    /// <summary>
    /// 挂载布局根元素。
    /// Mounts the layout root element.
    /// </summary>
    /// <param name="element">
    /// 插件返回的控件。
    /// The control returned by a plugin.
    /// </param>
    public void Mount(Control element)
    {
        Host.Content = element;
        element.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch;
        element.VerticalAlignment = Avalonia.Layout.VerticalAlignment.Stretch;
    }

    /// <summary>
    /// 卸载布局。
    /// Unmounts the layout.
    /// </summary>
    public void Unmount() => Host.Content = null;

    /// <summary>
    /// 按可用宽度测量布局内容需要的高度。
    /// Measures the height required by the layout content for a given available width.
    /// </summary>
    /// <param name="width">
    /// 可用宽度。
    /// The available width.
    /// </param>
    /// <returns>
    /// 期望高度；无法测量时为 0。
    /// The desired height, or 0 when it cannot be measured.
    /// </returns>
    public double MeasureContentHeight(double width)
    {
        if (Host.Content is not Control content)
        {
            return 0;
        }

        content.Measure(new Size(width, double.PositiveInfinity));
        return content.DesiredSize.Height > 0 ? content.DesiredSize.Height : 0;
    }
}
