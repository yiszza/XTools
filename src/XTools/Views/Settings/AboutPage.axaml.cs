using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Styling;
using ProMarkdown.Services;
using XTools.Platform;
using XTools.ViewModels;

namespace XTools.Views.Settings;

/// <summary>
/// 关于页。
/// The about page.
/// </summary>
public partial class AboutPage : UserControl
{
    /// <summary>
    /// 创建关于页。
    /// Creates the about page.
    /// </summary>
    /// <param name="viewModel">
    /// 视图模型。
    /// The view model.
    /// </param>
    public AboutPage(AboutPageViewModel viewModel)
    {
        InitializeComponent();
        SvgIconRenderer.ApplyHostIcon(BrandIcon, 174);
        // Release notes come from the update feed. Render text without fetching embedded images.
        NotesViewer.ImageOptions = new MarkdownImageOptions { AllowedSourceKinds = 0 };
        ActualThemeVariantChanged += (_, _) => ApplyNotesTheme();
        ApplyNotesTheme();
        ViewModel = viewModel;
        DataContext = viewModel;
    }

    /// <summary>
    /// 视图模型。
    /// The view model.
    /// </summary>
    public AboutPageViewModel ViewModel { get; }

    private void ApplyNotesTheme() =>
        NotesViewer.ThemePalette = ActualThemeVariant == ThemeVariant.Dark
            ? MarkdownThemePalette.Dark
            : MarkdownThemePalette.Light;

    private void OnCopyDiagnosticsClick(object? sender, RoutedEventArgs e)
    {
        if (Win32.SetClipboardText(ViewModel.Diagnostics))
        {
            CopiedHint.IsVisible = true;
        }
    }

    private void OnOpenDataClick(object? sender, RoutedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{ViewModel.DataDirectory}\"")
            {
                UseShellExecute = true,
            });
        }
        catch
        {
            // 路径仍显示在页面上，可手动打开。
            // The path stays visible on the page so it can be opened manually.
        }
    }
}
