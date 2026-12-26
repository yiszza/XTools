namespace XTools.ViewModels;

/// <summary>
/// 搜索框输入块的公共基类：布局命令块和图片/文件块使用同一套视觉布局。
/// Common base for search box chips; the layout command chip and the image/file chips share one visual layout.
/// </summary>
public abstract class SearchChipViewModel : IconCarrierViewModel
{
    public bool IsTextChip { get; protected init; }
    public bool HasDisplayName => DisplayName.Length > 0;

    /// <summary>
    /// 显示名称。
    /// Display name.
    /// </summary>
    public string DisplayName { get; protected init; } = string.Empty;

    /// <summary>
    /// 提示文字。
    /// Tooltip text.
    /// </summary>
    public string ToolTip { get; protected init; } = string.Empty;
}
