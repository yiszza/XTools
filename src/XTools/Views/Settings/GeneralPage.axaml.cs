using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using XTools.Controls;
using XTools.Platform;
using XTools.ViewModels;

namespace XTools.Views.Settings;

/// <summary>
/// 通用设置页。
/// The general settings page.
/// </summary>
public partial class GeneralPage : UserControl
{
    private Flyout? _customAccentFlyout;
    private CustomAccentPanel? _customAccentPanel;

    /// <summary>
    /// 创建通用设置页。
    /// Creates the general settings page.
    /// </summary>
    /// <param name="viewModel">
    /// 视图模型。
    /// The view model.
    /// </param>
    public GeneralPage(GeneralPageViewModel viewModel)
    {
        InitializeComponent();
        ViewModel = viewModel;
        DataContext = viewModel;
    }

    /// <summary>
    /// 视图模型。
    /// The view model.
    /// </summary>
    public GeneralPageViewModel ViewModel { get; }

    /// <summary>
    /// 请求切换到全局快捷键页。
    /// Raised when the user asks to open the hotkey page.
    /// </summary>
    public event EventHandler? HotkeyRequested;

    private void OnHotkeyClick(object? sender, RoutedEventArgs e) =>
        HotkeyRequested?.Invoke(this, EventArgs.Empty);

    private void OnWheelColorChosen(object? sender, string key) => ViewModel.SelectAccent(key);

    private void OnCustomAccentClick(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button button)
        {
            return;
        }

        EnsureCustomAccentFlyout();

        // 自定义面板从当前生效主题色开始，改动即时应用到整个界面。
        // The custom panel starts from the effective accent and applies changes live across the UI.
        _customAccentPanel?.LoadColor(ThemeService.CurrentAccent);
        _customAccentFlyout?.ShowAt(button);
    }

    private void EnsureCustomAccentFlyout()
    {
        if (_customAccentFlyout is not null)
        {
            return;
        }

        _customAccentPanel = new CustomAccentPanel();
        _customAccentPanel.ColorChanged += (_, hex) => ViewModel.SelectAccent(hex);
        _customAccentFlyout = new Flyout
        {
            Content = _customAccentPanel,
            Placement = PlacementMode.BottomEdgeAlignedRight,
        };
    }

    private async void OnClearClipboardHistoryClick(object? sender, RoutedEventArgs e) =>
        await ViewModel.ClearClipboardHistoryAsync();

    private void OnPlaceholderLostFocus(object? sender, RoutedEventArgs e) =>
        ViewModel.ApplyPlaceholder();

    private void OnPlaceholderKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            ViewModel.ApplyPlaceholder();
            e.Handled = true;
        }
    }
}
