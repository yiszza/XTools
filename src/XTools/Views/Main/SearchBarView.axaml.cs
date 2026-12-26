using System.Globalization;
using Avalonia.Media;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using XTools.Platform;
using XTools.ViewModels;

namespace XTools.Views.Main;

/// <summary>
/// 搜索栏：输入块、文本框与设置按钮。
/// The search bar: input chips, the text box, and the settings button.
/// </summary>
public partial class SearchBarView : UserControl
{
    /// <summary>
    /// 右上角按钮使用的应用图标（SVG，走宿主自己的 Skia 栅格化管线）。
    /// The app icon used by the top-right button (SVG, rasterized through the host's own Skia pipeline).
    /// </summary>
    private const int AppIconRenderSize = 96;

    /// <summary>
    /// 创建搜索栏。
    /// Creates the search bar.
    /// </summary>
    public SearchBarView()
    {
        InitializeComponent();
        AppIcon.Source = SvgIconRenderer.LoadHostIcon(AppIconRenderSize);
        SearchBox.AddHandler(KeyDownEvent, OnSearchKeyDown, RoutingStrategies.Tunnel);
        SearchBox.TextChanged += (_, _) => CollapseOverflow();
        SearchBox.SizeChanged += (_, _) => CollapseOverflow();
    }

    private void CollapseOverflow()
    {
        if (DataContext is not MainViewModel vm || vm.IsLayoutOpen ||
            SearchBox.Bounds.Width <= 0 || SearchBox.Text is not { Length: > 0 } text ||
            text != vm.QueryText)
        {
            return;
        }

        var typeface = new Typeface(SearchBox.FontFamily, SearchBox.FontStyle, SearchBox.FontWeight);
        if (text.Length > 256 || new FormattedText(text, CultureInfo.CurrentCulture,
                SearchBox.FlowDirection, typeface, SearchBox.FontSize, SearchBox.Foreground)
            .WidthIncludingTrailingWhitespace > SearchBox.Bounds.Width - 2)
        {
            vm.CollapseQueryToChip();
        }
    }

    /// <summary>
    /// 右上角圆形按钮点击后的回调，由主窗口注入。
    /// Callback invoked when the round button in the top-right corner is clicked; injected by the main window.
    /// </summary>
    public Action? OpenSettingsRequested { get; set; }

    /// <summary>
    /// 让搜索框获得焦点。
    /// Focuses the search box.
    /// </summary>
    /// <param name="selectAll">
    /// 是否全选文本。
    /// Whether to select all text.
    /// </param>
    public void FocusSearchBox(bool selectAll)
    {
        SearchBox.Focus();
        if (selectAll)
        {
            SearchBox.SelectAll();
        }
        else
        {
            var caret = SearchBox.Text?.Length ?? 0;
            SearchBox.CaretIndex = caret;
            SearchBox.SelectionStart = caret;
            SearchBox.SelectionEnd = caret;
        }
    }

    /// <summary>
    /// 搜索框控件，供主窗口判断焦点。
    /// The search box control, used by the main window to check focus.
    /// </summary>
    public TextBox SearchInput => SearchBox;

    private void OnSettingsClick(object? sender, RoutedEventArgs e) =>
        OpenSettingsRequested?.Invoke();

    private void OnSearchKeyDown(object? sender, KeyEventArgs e)
    {
        if (DataContext is not MainViewModel viewModel)
        {
            return;
        }

        if (
            e.Key == Key.Back
            && string.IsNullOrEmpty(viewModel.QueryText)
            && viewModel.RemoveLastInput()
        )
        {
            e.Handled = true;
        }
    }
}
