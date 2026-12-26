namespace XTools.Contracts;

/// <summary>
/// 结果列表中的一项。
/// An item in the result list.
/// </summary>
public sealed record CommandResultItem
{
    /// <summary>
    /// 插件内稳定的标识，同一批结果中不可重复。
    /// A stable id within the plugin; unique within a single batch of results.
    /// </summary>
    public required string Id { get; init; }

    /// <summary>
    /// 标题，显示为主要文字。
    /// The title, shown as the primary text.
    /// </summary>
    public required string Title { get; init; }

    /// <summary>
    /// 次要文字，可为 <see langword="null"/>。
    /// The secondary text, which may be <see langword="null"/>.
    /// </summary>
    public string? Subtitle { get; init; }

    /// <summary>
    /// 图标；为 <see langword="null"/> 时使用命令图标。
    /// The icon; the command icon is used when this is <see langword="null"/>.
    /// </summary>
    public IconSpec? Icon { get; init; }

    /// <summary>
    /// 可选，0～1，只用于同一命令内排序，越大越靠前；为 <see langword="null"/> 时保持插件返回的顺序。
    /// Optional, in the range 0 to 1; used only for ordering within one command, with higher values first. When <see langword="null"/>, the order returned by the plugin is preserved.
    /// </summary>
    public double? Score { get; init; }
}

/// <summary>
/// 命令执行完成后，由宿主执行的动作。action 和 results 处理器返回 <see langword="null"/> 时按 <see cref="Hide"/> 处理。
/// An action run by the host after a command completes. When action and results handlers return <see langword="null"/>, <see cref="Hide"/> is assumed.
/// </summary>
public abstract record CommandAction
{
    /// <summary>
    /// 隐藏主窗口，并把焦点还给之前的前台窗口。
    /// Hides the main window and returns focus to the previously foreground window.
    /// </summary>
    public sealed record Hide() : CommandAction;

    /// <summary>
    /// 保持主窗口打开；<paramref name="Toast"/> 不为空时显示轻提示。
    /// Keeps the main window open; shows a toast when <paramref name="Toast"/> is not empty.
    /// </summary>
    /// <param name="Toast">
    /// 提示文字，可为 <see langword="null"/>。
    /// The toast text, which may be <see langword="null"/>.
    /// </param>
    public sealed record KeepOpen(string? Toast) : CommandAction;

    /// <summary>
    /// 复制文本，保持主窗口打开并提示“已复制”。
    /// Copies the text, keeps the main window open, and shows a copied confirmation.
    /// </summary>
    /// <param name="Text">
    /// 要复制的文本。
    /// The text to copy.
    /// </param>
    public sealed record CopyText(string Text) : CommandAction;

    /// <summary>
    /// 隐藏主窗口，并把文本粘贴到之前的前台窗口。
    /// Hides the main window and pastes the text into the previously foreground window.
    /// </summary>
    /// <param name="Text">
    /// 要粘贴的文本。
    /// The text to paste.
    /// </param>
    public sealed record PasteText(string Text) : CommandAction;

    /// <summary>
    /// 用默认浏览器打开 HTTP 或 HTTPS 地址，然后隐藏主窗口。
    /// Opens an HTTP or HTTPS address in the default browser, then hides the main window.
    /// </summary>
    /// <param name="Url">
    /// 要打开的地址。
    /// The address to open.
    /// </param>
    public sealed record OpenUrl(string Url) : CommandAction;

    /// <summary>
    /// 用系统默认方式打开文件或文件夹，然后隐藏主窗口。
    /// Opens a file or folder with the system default handler, then hides the main window.
    /// </summary>
    /// <param name="Path">
    /// 文件或文件夹路径。
    /// The path of the file or folder.
    /// </param>
    public sealed record OpenPath(string Path) : CommandAction;

    /// <summary>
    /// 在资源管理器中定位到文件，然后隐藏主窗口。
    /// Reveals the file in File Explorer, then hides the main window.
    /// </summary>
    /// <param name="Path">
    /// 文件路径。
    /// The file path.
    /// </param>
    public sealed record ShowInFolder(string Path) : CommandAction;
}
