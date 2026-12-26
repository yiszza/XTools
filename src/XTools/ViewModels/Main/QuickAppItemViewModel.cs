using XTools.Contracts;
using XTools.Core.Search;
using XTools.Platform;

namespace XTools.ViewModels;

/// <summary>
/// 搜索结果中横向展示的应用项。
/// An app item displayed horizontally in the search results.
/// </summary>
public sealed class QuickAppItemViewModel : TopItemViewModel
{
    /// <summary>
    /// 创建应用项。
    /// Creates an app item.
    /// </summary>
    /// <param name="group">
    /// 应用结果命令。
    /// The app result command.
    /// </param>
    /// <param name="item">
    /// 结果项。
    /// Result item.
    /// </param>
    /// <param name="icons">
    /// 图标服务。
    /// Icon service.
    /// </param>
    public QuickAppItemViewModel(CommandEntry group, CommandResultItem item, IconService icons)
        : base(group, item.Title)
    {
        ItemId = item.Id;
        SourceIcon = item.Icon;
        Glyph = "\uE7C3";
        _ = LoadIconAsync(icons, item.Icon, group.IconPath, 40);
    }

    /// <summary>
    /// 结果项标识（应用路径）。
    /// Result item identifier, which is the app path.
    /// </summary>
    public string ItemId { get; }

    internal IconSpec? SourceIcon { get; }
}
