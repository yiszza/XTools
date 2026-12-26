using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Styling;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;
using ProMarkdown.Services;
using XTools.Core.Plugins;

namespace XTools.Views.Settings;

/// <summary>
/// 插件 README 的 Markdown 渲染视图，使用 ProMarkdown 的 <c>MarkdownTextBlock</c>。
/// Markdown rendering surface for a plugin README, using ProMarkdown's <c>MarkdownTextBlock</c>.
/// </summary>
public partial class ReadmeView : UserControl
{
    private const double LinkClickDragThreshold = 4d;
    private string? _rootDirectory;
    private string? _currentDocumentPath;
    private Point? _pendingLinkOrigin;
    private string? _pendingLinkPath;

    /// <summary>
    /// 创建 README 视图。
    /// Creates the README view.
    /// </summary>
    public ReadmeView()
    {
        InitializeComponent();
        Viewer.AddHandler(PointerPressedEvent, OnViewerPointerPressed, RoutingStrategies.Tunnel);
        Viewer.AddHandler(PointerMovedEvent, OnViewerPointerMoved, RoutingStrategies.Tunnel);
        Viewer.AddHandler(PointerReleasedEvent, OnViewerPointerReleased, RoutingStrategies.Tunnel);
        Viewer.AddHandler(PointerExitedEvent, OnViewerPointerExited, RoutingStrategies.Tunnel);
        DetachedFromVisualTree += (_, _) => ClearPendingLink();
        ActualThemeVariantChanged += (_, _) => ApplyTheme();
        ApplyTheme();
    }

    /// <summary>
    /// 当前显示的文档绝对路径；未提供源路径时为 <see langword="null"/>。
    /// The absolute path of the displayed document, or <see langword="null"/> when no source path was supplied.
    /// </summary>
    internal string? CurrentDocumentPath => _currentDocumentPath;

    /// <summary>
    /// 加载 Markdown 文本。相对图片和链接按当前文档解析；远程图片被禁用，避免查看说明时产生网络访问。
    /// Loads the Markdown text. Relative images and links resolve against the current document; remote images are
    /// disabled so viewing a README never triggers network access.
    /// </summary>
    /// <param name="markdown">
    /// Markdown 文本。
    /// The Markdown text.
    /// </param>
    /// <param name="baseDirectory">
    /// 相对路径的基准目录（通常是插件目录），同时也是本地 Markdown 链接允许访问的根目录。
    /// The base directory for relative paths (usually the plugin directory), and the root allowed for local
    /// Markdown link navigation.
    /// </param>
    /// <param name="sourcePath">
    /// 当前 Markdown 文件路径；提供后相对链接按文件所在位置解析。
    /// The current Markdown file path; when supplied, relative links resolve from the file location.
    /// </param>
    public void Load(string markdown, string? baseDirectory, string? sourcePath = null)
    {
        ClearPendingLink();
        _rootDirectory = TryGetFullDirectory(baseDirectory);
        _currentDocumentPath = TryGetFullPath(sourcePath);
        if (_rootDirectory is null && _currentDocumentPath is not null)
        {
            _rootDirectory = Path.GetDirectoryName(_currentDocumentPath);
        }

        Viewer.ImageLoader = DefaultMarkdownImageLoader.Instance;

        // 只允许插件目录内的文件与内嵌 data: 图片：查看说明不应触发网络请求，也不应加载用户磁盘上的任意路径。
        // Only files inside the plugin directory and inline data: images are allowed: viewing a README never issues
        // network requests and never loads arbitrary paths from the user's disk.
        Viewer.ImageOptions = new MarkdownImageOptions
        {
            AllowedSourceKinds = MarkdownImageSourceKinds.File | MarkdownImageSourceKinds.Data,
        };
        Viewer.BaseUri = TryCreateFileUri(_currentDocumentPath) ?? TryCreateDirectoryUri(_rootDirectory);
        Viewer.Markdown = markdown;
        Scroller.Offset = default;
        ApplyTheme();
    }

    private void OnViewerPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(Viewer).Properties.IsLeftButtonPressed)
        {
            ClearPendingLink();
            return;
        }

        var point = e.GetPosition(Viewer);
        if (!TryGetLinkedMarkdownTarget(point, out var path))
        {
            ClearPendingLink();
            return;
        }

        _pendingLinkOrigin = point;
        _pendingLinkPath = path;

        // 拦截本地 Markdown 链接，避免 ProMarkdown 把它交给系统默认程序打开。
        // Intercept local Markdown links so ProMarkdown does not hand them to the OS default application.
        e.Handled = true;
    }

    private void OnViewerPointerMoved(object? sender, PointerEventArgs e)
    {
        if (_pendingLinkOrigin is { } origin &&
            HasExceededLinkClickDragThreshold(origin, e.GetPosition(Viewer)))
        {
            ClearPendingLink();
        }
    }

    private void OnViewerPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        var point = e.GetPosition(Viewer);
        var pendingPath = _pendingLinkPath;
        var pendingOrigin = _pendingLinkOrigin;
        ClearPendingLink();
        if (pendingPath is null ||
            pendingOrigin is not { } origin ||
            HasExceededLinkClickDragThreshold(origin, point) ||
            !TryGetLinkedMarkdownTarget(point, out var releasedPath) ||
            !string.Equals(pendingPath, releasedPath, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        e.Handled = true;
        NavigateTo(pendingPath);
    }

    private void OnViewerPointerExited(object? sender, PointerEventArgs e) => ClearPendingLink();

    internal bool TryGetLinkedMarkdownTarget(Point point, out string path)
    {
        path = string.Empty;
        var hit = Viewer.HitTestMarkdown(point);
        if (hit is null)
        {
            return false;
        }

        for (MarkdownObject? current = hit.AstNode.Node;
             current is not null;
             hit.ParseResult.TryGetParent(current, out current))
        {
            switch (current)
            {
                case LinkInline { IsImage: false } link:
                    var url = link.GetDynamicUrl?.Invoke() ?? link.Url;
                    return PluginReadme.TryResolveMarkdownLink(Viewer.BaseUri, url, out path);
                case AutolinkInline autolink:
                    var autolinkUrl = autolink.IsEmail ? $"mailto:{autolink.Url}" : autolink.Url;
                    return PluginReadme.TryResolveMarkdownLink(Viewer.BaseUri, autolinkUrl, out path);
            }
        }

        return false;
    }

    private void NavigateTo(string path)
    {
        if (!PluginReadme.TryReadLinked(_rootDirectory, path, out var markdown, out _))
        {
            return;
        }

        var fullPath = TryGetFullPath(path);
        if (fullPath is null ||
            string.Equals(fullPath, _currentDocumentPath, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        _currentDocumentPath = fullPath;
        Viewer.BaseUri = TryCreateFileUri(fullPath) ?? TryCreateDirectoryUri(Path.GetDirectoryName(fullPath));
        Viewer.Markdown = markdown;
        Scroller.Offset = default;
    }

    private void ClearPendingLink()
    {
        _pendingLinkOrigin = null;
        _pendingLinkPath = null;
    }

    private static bool HasExceededLinkClickDragThreshold(Point origin, Point current)
    {
        var deltaX = current.X - origin.X;
        var deltaY = current.Y - origin.Y;
        return (deltaX * deltaX) + (deltaY * deltaY) >
               LinkClickDragThreshold * LinkClickDragThreshold;
    }

    private void ApplyTheme()
    {
        var dark = ActualThemeVariant == ThemeVariant.Dark;
        Viewer.ThemePalette = dark ? MarkdownThemePalette.Dark : MarkdownThemePalette.Light;
    }

    private static string? TryGetFullDirectory(string? directory)
    {
        if (string.IsNullOrWhiteSpace(directory))
        {
            return null;
        }

        try
        {
            return Path.GetFullPath(directory);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }
    }

    private static string? TryGetFullPath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        try
        {
            return Path.GetFullPath(path);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }
    }

    private static Uri? TryCreateFileUri(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        try
        {
            return new Uri(Path.GetFullPath(path));
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException or UriFormatException)
        {
            return null;
        }
    }

    private static Uri? TryCreateDirectoryUri(string? directory)
    {
        if (string.IsNullOrWhiteSpace(directory))
        {
            return null;
        }

        try
        {
            var full = Path.GetFullPath(directory);
            if (!full.EndsWith(Path.DirectorySeparatorChar))
            {
                full += Path.DirectorySeparatorChar;
            }

            return new Uri(full);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException or UriFormatException)
        {
            return null;
        }
    }
}