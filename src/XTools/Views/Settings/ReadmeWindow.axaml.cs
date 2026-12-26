using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using XTools.Core.Plugins;
using XTools.Localization;

namespace XTools.Views.Settings;

/// <summary>
/// 插件 README 窗口：标题为扩展名，正文用 ProMarkdown 渲染，Esc 或“关闭”退出。
/// Plugin README window: the title is the plugin name, the body is rendered by ProMarkdown, and Esc or "Close" dismisses it.
/// </summary>
public partial class ReadmeWindow : Window
{
    /// <summary>
    /// 创建 README 窗口。
    /// Creates the README window.
    /// </summary>
    public ReadmeWindow()
    {
        InitializeComponent();
    }

    /// <summary>
    /// 显示插件目录中的 README；没有 README 或读取失败时返回失败原因，不打开窗口。
    /// Shows the README from a plugin directory; returns the failure reason without opening a window when the README
    /// is missing or cannot be read.
    /// </summary>
    /// <param name="owner">
    /// 所属窗口，可为 <see langword="null"/>。
    /// The owner window, or <see langword="null"/>.
    /// </param>
    /// <param name="title">
    /// 窗口标题（通常是扩展名称）。
    /// The window title (usually the plugin name).
    /// </param>
    /// <param name="pluginDirectory">
    /// 插件目录。
    /// The plugin directory.
    /// </param>
    /// <returns>
    /// 成功时为 <see langword="null"/>，否则为失败原因。
    /// <see langword="null"/> on success, otherwise the failure reason.
    /// </returns>
    public static string? Show(Window? owner, string title, string pluginDirectory)
    {
        var window = Create(title, pluginDirectory, out var error);
        if (window is null)
        {
            return error;
        }

        if (owner is not null)
        {
            window.Show(owner);
        }
        else
        {
            window.Show();
        }

        window.Activate();
        return null;
    }

    /// <summary>
    /// 根据插件目录创建 README 窗口，但不显示；诊断截图与 <see cref="Show"/> 共用这条路径。
    /// Creates a README window from a plugin directory without showing it; diagnostics and <see cref="Show"/> share
    /// this path.
    /// </summary>
    /// <param name="title">
    /// 窗口标题（通常是扩展名称）。
    /// The window title (usually the plugin name).
    /// </param>
    /// <param name="pluginDirectory">
    /// 插件目录。
    /// The plugin directory.
    /// </param>
    /// <param name="error">
    /// 没有 README 或读取失败时的原因。
    /// The reason when there is no README or it cannot be read.
    /// </param>
    /// <returns>
    /// 已加载内容的窗口；失败时为 <see langword="null"/>。
    /// A window with the content loaded, or <see langword="null"/> on failure.
    /// </returns>
    public static ReadmeWindow? Create(string title, string pluginDirectory, out string? error)
    {
        if (!PluginReadme.TryRead(pluginDirectory, out var markdown, out var path, out error))
        {
            error ??= Strings.readme_missing.CurrentValue;
            return null;
        }

        var window = new ReadmeWindow();
        window.Load(title, markdown, pluginDirectory, path);
        return window;
    }

    /// <summary>
    /// 加载标题与 Markdown 内容。诊断截图也用它直接构造窗口。
    /// Loads the title and Markdown content; the diagnostics screenshot uses it to build the window directly.
    /// </summary>
    /// <param name="title">
    /// 窗口标题。
    /// The window title.
    /// </param>
    /// <param name="markdown">
    /// Markdown 文本。
    /// The Markdown text.
    /// </param>
    /// <param name="baseDirectory">
    /// 相对路径的基准目录。
    /// The base directory for relative paths.
    /// </param>
    /// <param name="sourcePath">
    /// README 文件路径。
    /// The README file path;.
    /// </param>
    public void Load(string title, string markdown, string? baseDirectory, string? sourcePath)
    {
        Title = title + Strings.readme_title_suffix.CurrentValue;
        Viewer.Load(markdown, baseDirectory, sourcePath);
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            Close();
        }
    }

    private void OnCloseClick(object? sender, RoutedEventArgs e) => Close();
}
