using XTools.Contracts;
using XTools.Core.Search;
using XTools.Platform;

namespace XTools.ViewModels;

/// <summary>
/// 搜索框中的布局命令块。
/// A layout command chip in the search box.
/// </summary>
public sealed class LayoutChipViewModel : SearchChipViewModel
{
    /// <summary>
    /// 创建布局命令块。
    /// Creates a layout command chip.
    /// </summary>
    /// <param name="entry">
    /// 布局命令。
    /// Layout command.
    /// </param>
    /// <param name="icons">
    /// 图标服务。
    /// Icon service.
    /// </param>
    public LayoutChipViewModel(CommandEntry entry, IconService icons)
    {
        DisplayName = entry.Name;
        ToolTip = entry.Description ?? entry.PluginName;
        Glyph = entry.ReturnType switch
        {
            CommandReturnType.Ui => "\uE7C3",
            CommandReturnType.Action => "\uE768",
            _ => "\uE8FD",
        };

        _ = LoadIconAsync(icons, null, entry.IconPath, 28);
    }
}
