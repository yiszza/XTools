using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;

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
    public void Unmount()
    {
        Host.Content = null;
        _contentHeight = null;
    }

    private double? _contentHeight;
    private bool _pending;
    internal event Action<double>? ContentHeightChanged;

    protected override Size MeasureOverride(Size availableSize)
    {
        // 当前窗口高度可能只够显示加载提示。按工作区上限测量，让滚动视图仍有有限的视口。
        // Measure up to the work area limit even when the current window only fits the loading state.
        var desired = base.MeasureOverride(new Size(availableSize.Width, MaxHeight));
        if (Host.Content is not null && _contentHeight != desired.Height)
        {
            _contentHeight = desired.Height;
            if (!_pending)
            {
                _pending = true;
                Dispatcher.UIThread.Post(NotifyHeightChanged, DispatcherPriority.Loaded);
            }
        }

        return desired.Constrain(availableSize);
    }

    private void NotifyHeightChanged()
    {
        _pending = false;
        if (_contentHeight is { } height)
            ContentHeightChanged?.Invoke(height);
    }
}
