using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using XTools.Localization;
using XTools.ViewModels;

namespace XTools.Views.Settings;

/// <summary>
/// 扩展详情窗口：状态、诊断与命令列表。
/// The plugin details window: state, diagnostics, and commands.
/// </summary>
public partial class PluginDetailsWindow : Window
{
    /// <summary>
    /// 创建扩展详情窗口。
    /// Creates the plugin details window.
    /// </summary>
    /// <param name="row">
    /// 扩展行。
    /// The plugin row.
    /// </param>
    public PluginDetailsWindow(PluginRowViewModel row)
    {
        InitializeComponent();
        DataContext = row;
        Title = string.Format(Strings.details_title.CurrentValue, row.Name);
        TitleVersionGrid.SizeChanged += (_, _) => ConstrainTitleWidth();
        VersionBadge.SizeChanged += (_, _) => ConstrainTitleWidth();
    }

    private void ConstrainTitleWidth()
    {
        var available = TitleVersionGrid.Bounds.Width - VersionBadge.DesiredSize.Width - 10;
        if (available > 0 && Math.Abs(PluginNameText.MaxWidth - available) > 0.5)
        {
            PluginNameText.MaxWidth = available;
        }
    }

    private void OnTopBarPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.Handled ||
            !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed ||
            e.Source is Visual source && (source is Button || source.GetVisualAncestors().OfType<Button>().Any()))
        {
            return;
        }

        e.Handled = true;
        if (e.ClickCount == 2)
        {
            WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
        }
        else
        {
            BeginMoveDrag(e);
        }
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape)
        {
            return;
        }

        Close();
        e.Handled = true;
    }

    private void OnCloseClick(object? sender, RoutedEventArgs e) => Close();

    private async void OnReadmeClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not PluginRowViewModel row)
        {
            return;
        }

        var error = ReadmeWindow.Show(this, row.Name, row.Info.InstallDirectory);
        if (error is not null)
        {
            await DialogHelper.ShowAsync(
                this,
                Strings.extensions_readme.CurrentValue,
                error);
        }
    }
}
