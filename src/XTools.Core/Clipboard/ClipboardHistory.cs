namespace XTools.Core.Clipboard;

/// <summary>
/// 剪贴板历史条目的类型。
/// The kind of a clipboard history entry.
/// </summary>
public enum ClipboardHistoryKind
{
    /// <summary>
    /// 文本。
    /// Text.
    /// </summary>
    Text = 0,

    /// <summary>
    /// 图片。
    /// An image.
    /// </summary>
    Image = 1,

    /// <summary>
    /// 文件或文件夹。
    /// Files or folders.
    /// </summary>
    Files = 2,
}

/// <summary>
/// 一条剪贴板历史。宿主实现持久化，内置命令只读取快照并请求复制。
/// One clipboard history entry. The host persists it; the built-in command only reads snapshots and requests a copy.
/// </summary>
/// <param name="Id">
/// 条目标识。
/// The entry id.
/// </param>
/// <param name="Kind">
/// 条目类型。
/// The entry kind.
/// </param>
/// <param name="Title">
/// 列表主文字。
/// The primary text shown in the result list.
/// </param>
/// <param name="CapturedAt">
/// 记录时间。
/// When the entry was captured.
/// </param>
/// <param name="Text">
/// 文本内容；非文本条目为 <see langword="null"/>。
/// The text content, or <see langword="null"/> for non-text entries.
/// </param>
/// <param name="ImagePath">
/// 图片文件路径；非图片条目为 <see langword="null"/>。
/// The image file path, or <see langword="null"/> for non-image entries.
/// </param>
/// <param name="Files">
/// 文件或文件夹路径；非文件条目为空集合。
/// File or folder paths; empty for non-file entries.
/// </param>
public sealed record ClipboardHistoryItem(
    string Id,
    ClipboardHistoryKind Kind,
    string Title,
    DateTimeOffset CapturedAt,
    string? Text,
    string? ImagePath,
    IReadOnlyList<string> Files);

/// <summary>
/// 内置剪贴板命令访问宿主历史的接口。
/// The interface through which the built-in clipboard command accesses host history.
/// </summary>
public interface IClipboardHistoryAccessor
{
    /// <summary>
    /// 获取当前历史快照，按最近记录优先排序。
    /// Gets a snapshot of the current history, newest first.
    /// </summary>
    /// <returns>
    /// 历史条目快照。
    /// A snapshot of the history entries.
    /// </returns>
    IReadOnlyList<ClipboardHistoryItem> Snapshot();

    /// <summary>
    /// 把条目内容放回剪贴板；必须在 UI 线程调用。
    /// Puts an entry back on the clipboard; must be called on the UI thread.
    /// </summary>
    /// <param name="item">
    /// 要复制的条目。
    /// The entry to copy.
    /// </param>
    /// <returns>
    /// 成功时为 <see langword="true"/>。
    /// <see langword="true"/> on success.
    /// </returns>
    bool Copy(ClipboardHistoryItem item);

    /// <summary>
    /// 清空历史与已保存的图片；必须在 UI 线程调用。
    /// Clears the history and saved images; must be called on the UI thread.
    /// </summary>
    void Clear();

    Task ClearAsync()
    {
        Clear();
        return Task.CompletedTask;
    }
}
