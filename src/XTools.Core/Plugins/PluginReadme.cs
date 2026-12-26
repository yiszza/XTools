using System.Globalization;
using System.Text;
using XTools.Localization;

namespace XTools.Core.Plugins;

/// <summary>
/// 插件 README 的定位与读取。插件目录里的 <c>README.md</c> 用于在扩展管理与扩展商店里展示说明，
/// 安装/发布时随插件目录一起复制。当前界面语言存在本地化文件（如 <c>README.zh.md</c>）时优先展示它，否则回退到 <c>README.md</c>。
/// Locates and reads a plugin README. <c>README.md</c> in the plugin directory is shown in extension management and
/// the store, and is copied together with the plugin folder on install/publish. A localized file for the current UI
/// language (such as <c>README.zh.md</c>) is preferred when present, otherwise it falls back to <c>README.md</c>.
/// </summary>
public static class PluginReadme
{
    /// <summary>
    /// README 大小上限（512 KB）：说明文档是展示内容，不应让一个文件拖慢打开速度。
    /// README size limit (512 KB): documentation is display content and must not slow down opening a dialog.
    /// </summary>
    public const long MaxBytes = 512 * 1024;

    /// <summary>
    /// 优先匹配的文件名，保持常见的大小写写法。
    /// Preferred file names, covering the common casings.
    /// </summary>
    private static readonly string[] PreferredNames = ["README.md", "readme.md", "Readme.md"];

    /// <summary>
    /// 在插件目录里查找 README。先按当前界面语言匹配 <c>README.&lt;language&gt;.md</c>，再按常见文件名匹配，
    /// 最后退回“不区分大小写、以 readme 开头”的 .md 文件。
    /// Finds a README in the plugin directory: matches <c>README.&lt;language&gt;.md</c> for the current UI language
    /// first, then the common file names, then any .md file whose name starts with "readme" (case-insensitive).
    /// </summary>
    /// <param name="directory">
    /// 插件目录。
    /// The plugin directory.
    /// </param>
    /// <param name="culture">
    /// 用于选择本地化 README 的区域；为 <see langword="null"/> 时使用当前 UI 区域。
    /// The culture used to pick a localized README; the current UI culture when <see langword="null"/>.
    /// </param>
    /// <returns>
    /// README 绝对路径；不存在时为 <see langword="null"/>。
    /// The absolute README path, or <see langword="null"/> when there is none.
    /// </returns>
    public static string? Find(string? directory, CultureInfo? culture = null)
    {
        if (string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory))
        {
            return null;
        }

        try
        {
            var candidates = Directory
                .EnumerateFiles(directory, "*.md", SearchOption.TopDirectoryOnly)
                .Where(file =>
                    Path.GetFileName(file).EndsWith(".md", StringComparison.OrdinalIgnoreCase) &&
                    Path.GetFileName(file).StartsWith("readme", StringComparison.OrdinalIgnoreCase))
                .ToList();
            return SelectName(candidates, culture);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>
    /// 读取插件 README。文件不存在时返回 <see langword="false"/> 且不设置错误（属于正常情况）；
    /// 文件过大或无法读取时返回 <see langword="false"/> 并给出原因。
    /// Reads the plugin README. Returns <see langword="false"/> without an error when the file does not exist
    /// (a normal case); a file that is too large or unreadable returns <see langword="false"/> with a reason.
    /// </summary>
    /// <param name="directory">
    /// 插件目录。
    /// The plugin directory.
    /// </param>
    /// <param name="markdown">
    /// README 文本；失败时为空字符串。
    /// The README text, or an empty string on failure.
    /// </param>
    /// <param name="path">
    /// README 绝对路径；不存在时为 <see langword="null"/>。
    /// The absolute README path, or <see langword="null"/> when there is none.
    /// </param>
    /// <param name="error">
    /// 失败原因；文件不存在时为 <see langword="null"/>。
    /// The failure reason, or <see langword="null"/> when the file simply does not exist.
    /// </param>
    /// <param name="culture">
    /// 用于选择本地化 README 的区域；为 <see langword="null"/> 时使用当前 UI 区域。
    /// The culture used to pick a localized README; the current UI culture when <see langword="null"/>.
    /// </param>
    /// <returns>
    /// 读取成功时为 <see langword="true"/>。
    /// <see langword="true"/> when the README was read.
    /// </returns>
    public static bool TryRead(
        string? directory,
        out string markdown,
        out string? path,
        out string? error,
        CultureInfo? culture = null)
    {
        markdown = string.Empty;
        error = null;
        path = Find(directory, culture);
        return path is not null && TryReadFile(path, out markdown, out error);
    }

    /// <summary>
    /// 将 Markdown 文档里的链接解析成本地文件路径。只有指向 <c>.md</c>/<c>.markdown</c> 的文件链接会返回
    /// <see langword="true"/>；http、mailto 等非文件链接返回 <see langword="false"/>，仍由默认启动器处理。
    /// Resolves a link from a Markdown document to a local file path. Only file links ending in
    /// <c>.md</c>/<c>.markdown</c> return <see langword="true"/>; non-file links such as http and mailto return
    /// <see langword="false"/> and remain handled by the default launcher.
    /// </summary>
    /// <param name="baseUri">
    /// 当前文档或其目录的绝对文件 URI。
    /// The absolute file URI of the current document or its directory.
    /// </param>
    /// <param name="url">
    /// Markdown 链接目标。
    /// The Markdown link target.
    /// </param>
    /// <param name="path">
    /// 解析后的本地绝对路径；失败时为空字符串。
    /// The resolved local absolute path, or an empty string on failure.
    /// </param>
    /// <returns>
    /// 链接指向本地 Markdown 文件时为 <see langword="true"/>。
    /// <see langword="true"/> when the link targets a local Markdown file.
    /// </returns>
    public static bool TryResolveMarkdownLink(Uri? baseUri, string? url, out string path)
    {
        path = string.Empty;
        if (string.IsNullOrWhiteSpace(url))
        {
            return false;
        }

        var trimmed = url.Trim();
        Uri? resolvedUri;
        if (Uri.TryCreate(trimmed, UriKind.Absolute, out var absoluteUri))
        {
            if (!absoluteUri.IsFile)
            {
                return false;
            }

            resolvedUri = absoluteUri;
        }
        else if (Path.IsPathFullyQualified(trimmed))
        {
            try
            {
                resolvedUri = new Uri(Path.GetFullPath(trimmed));
            }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
            {
                return false;
            }
        }
        else
        {
            if (baseUri is null || !baseUri.IsAbsoluteUri || !baseUri.IsFile)
            {
                return false;
            }

            // Markdown 的 #片段 与 ?查询 不属于文件名；Uri 在 Windows 文件基址下会把它们编码进路径，因此先剥离。
            // Markdown #fragments and ?queries are not part of the file name; Uri would encode them into a Windows
            // file path when resolving against a file base URI, so strip them before resolving.
            var relative = trimmed;
            var fragmentIndex = relative.IndexOf('#');
            if (fragmentIndex >= 0)
            {
                relative = relative[..fragmentIndex];
            }

            var queryIndex = relative.IndexOf('?');
            if (queryIndex >= 0)
            {
                relative = relative[..queryIndex];
            }

            // Markdown 文档通常使用正斜杠；反斜杠在 Windows 上写作相对路径时也按目录分隔符处理。
            // Markdown documents normally use forward slashes; treat backslashes as separators for Windows paths.
            relative = relative.Replace('\\', '/');
            if (!Uri.TryCreate(baseUri, relative, out resolvedUri) ||
                !resolvedUri.IsAbsoluteUri ||
                !resolvedUri.IsFile)
            {
                return false;
            }
        }

        try
        {
            var candidate = Path.GetFullPath(resolvedUri.LocalPath);
            if (!IsMarkdownPath(candidate))
            {
                return false;
            }

            path = candidate;
            return true;
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }
    }

    /// <summary>
    /// 读取插件目录内被链接的 Markdown 文档。目录外的路径、非 Markdown 文件、超大文件或不可读文件均返回
    /// <see langword="false"/>，避免 README 链接读取插件目录之外的内容。
    /// Reads a linked Markdown document inside the plugin directory. Paths outside the directory, non-Markdown
    /// files, oversized files, and unreadable files all return <see langword="false"/>, preventing README links from
    /// reading content outside the plugin directory.
    /// </summary>
    /// <param name="rootDirectory">
    /// 允许访问的根目录（通常是插件目录）。
    /// The allowed root directory (usually the plugin directory).
    /// </param>
    /// <param name="path">
    /// 已解析的 Markdown 文件路径。
    /// The resolved Markdown file path.
    /// </param>
    /// <param name="markdown">
    /// 文件内容；失败时为空字符串。
    /// The file content, or an empty string on failure.
    /// </param>
    /// <param name="error">
    /// 失败原因；成功时为 <see langword="null"/>。
    /// The failure reason, or <see langword="null"/> on success.
    /// </param>
    /// <returns>
    /// 读取成功时为 <see langword="true"/>。
    /// <see langword="true"/> when the document was read.
    /// </returns>
    public static bool TryReadLinked(
        string? rootDirectory,
        string? path,
        out string markdown,
        out string? error)
    {
        markdown = string.Empty;
        error = null;
        if (string.IsNullOrWhiteSpace(path) ||
            !IsMarkdownPath(path) ||
            !IsWithinDirectory(rootDirectory, path))
        {
            return false;
        }

        return TryReadFile(path, out markdown, out error);
    }

    /// <summary>
    /// 判断路径是否位于指定目录内部（包含子目录，不包含目录自身）。
    /// Determines whether a path is inside the specified directory (including subdirectories, excluding the directory itself).
    /// </summary>
    /// <param name="directory">
    /// 根目录。
    /// The root directory.
    /// </param>
    /// <param name="path">
    /// 待判断的路径。
    /// The candidate path.
    /// </param>
    /// <returns>
    /// 路径位于根目录内部时为 <see langword="true"/>。
    /// <see langword="true"/> when the path is inside the root directory.
    /// </returns>
    public static bool IsWithinDirectory(string? directory, string? path)
    {
        if (string.IsNullOrWhiteSpace(directory) || string.IsNullOrWhiteSpace(path))
        {
            return false;
        }

        try
        {
            var root = Path.GetFullPath(directory)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            var fullPath = Path.GetFullPath(path);
            var prefix = root + Path.DirectorySeparatorChar;
            var comparison = OperatingSystem.IsWindows()
                ? StringComparison.OrdinalIgnoreCase
                : StringComparison.Ordinal;
            return fullPath.StartsWith(prefix, comparison);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }
    }

    private static bool TryReadFile(string path, out string markdown, out string? error)
    {
        markdown = string.Empty;
        error = null;
        try
        {
            var length = new FileInfo(path).Length;
            if (length > MaxBytes)
            {
                error = string.Format(Strings.readme_too_large.CurrentValue, MaxBytes / 1024);
                return false;
            }

            markdown = File.ReadAllText(path, Encoding.UTF8);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            error = string.Format(Strings.readme_unreadable.CurrentValue, ex.Message);
            return false;
        }
    }

    internal static string? SelectName(List<string> candidates, CultureInfo? culture = null)
    {
        if (candidates.Count == 0)
        {
            return null;
        }

        culture ??= CultureInfo.CurrentUICulture;
        foreach (var name in LocalizedNames(culture))
        {
            var localized = MatchName(candidates, name);
            if (localized is not null)
            {
                return localized;
            }
        }

        foreach (var name in PreferredNames)
        {
            var preferred = MatchName(candidates, name);
            if (preferred is not null)
            {
                return preferred;
            }
        }

        return candidates
            .OrderBy(static file => file, StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault();
    }

    private static bool IsMarkdownPath(string path)
    {
        var extension = Path.GetExtension(path);
        return string.Equals(extension, ".md", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(extension, ".markdown", StringComparison.OrdinalIgnoreCase);
    }

    private static IEnumerable<string> LocalizedNames(CultureInfo culture)
    {
        var specific = culture.Name;
        if (!string.IsNullOrWhiteSpace(specific))
        {
            yield return "README." + specific + ".md";
        }

        var language = culture.TwoLetterISOLanguageName;
        if (!string.IsNullOrWhiteSpace(language) &&
            !string.Equals(language, specific, StringComparison.OrdinalIgnoreCase))
        {
            yield return "README." + language + ".md";
        }
    }

    private static string? MatchName(IEnumerable<string> files, string name) =>
        files.FirstOrDefault(file =>
            string.Equals(Path.GetFileName(file), name, StringComparison.OrdinalIgnoreCase));
}