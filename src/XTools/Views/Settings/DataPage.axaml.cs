using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Interactivity;
using XTools.ViewModels;

namespace XTools.Views.Settings;

/// <summary>
/// 我的数据页。
/// The data settings page.
/// </summary>
public partial class DataPage : UserControl
{
    /// <summary>
    /// 创建数据页。
    /// Creates the data page.
    /// </summary>
    /// <param name="viewModel">
    /// 视图模型。
    /// The view model.
    /// </param>
    public DataPage(DataPageViewModel viewModel)
    {
        InitializeComponent();
        ViewModel = viewModel;
        DataContext = viewModel;
    }

    /// <summary>
    /// 视图模型。
    /// The view model.
    /// </summary>
    public DataPageViewModel ViewModel { get; }

    private void OnOpenClick(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string path })
        {
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"")
            {
                UseShellExecute = true,
            });
        }
        catch
        {
            // 打不开目录时保持设置窗口不动；路径本身仍然可见，可手动复制。
            // Keep the settings window usable when Explorer cannot open the folder; the path remains visible.
        }
    }
}
