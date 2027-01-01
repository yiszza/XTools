using XTools.Contracts;
using XTools.Core.Search;
using XTools.Localization;
using XTools.Platform;

namespace XTools.ViewModels;

/// <summary>
/// 结果列表中的一行：结果项或“显示更多”。组标题合并到每组第一行。
/// 行实例按“命令 + 结果项标识”复用：每次按键只更新文字与标题位置，不再重建上百个视图模型与图标任务。
/// A row in the result list: a result item or "show more". The group header is merged into the first row of each group.
/// Row instances are reused per (command, result item id): each keystroke only updates text and header placement instead
/// of rebuilding hundreds of view models and icon loads.
/// </summary>
public sealed class ResultRowViewModel : IconCarrierViewModel
{
    private ResultRowViewModel(CommandEntry group, bool isMoreRow)
    {
        GroupEntry = group;
        GroupName = group.Name;
        IsMoreRow = isMoreRow;
        Glyph = "\uE8FD";
    }

    private IconSpec? _sourceIcon;
    private bool _iconRequested;
    private bool _groupIconRequested;

    /// <summary>
    /// 创建结果项行。
    /// Creates a result item row.
    /// </summary>
    /// <param name="group">
    /// 所属命令。
    /// Owning command.
    /// </param>
    /// <param name="item">
    /// 结果项。
    /// Result item.
    /// </param>
    /// <param name="showGroupHeader">
    /// 是否显示组标题。
    /// Whether to show the group header.
    /// </param>
    /// <param name="icons">
    /// 图标服务。
    /// Icon service.
    /// </param>
    /// <returns>
    /// 行模型。
    /// Row view model.
    /// </returns>
    public static ResultRowViewModel CreateItem(
        CommandEntry group,
        CommandResultItem item,
        bool showGroupHeader,
        IconService icons)
    {
        var row = new ResultRowViewModel(group, isMoreRow: false);
        row.Update(item, showGroupHeader, 0, icons);
        return row;
    }

    /// <summary>
    /// 创建“显示更多”行。
    /// Creates the "show more" row.
    /// </summary>
    /// <param name="group">
    /// 所属命令。
    /// Owning command.
    /// </param>
    /// <param name="moreCount">
    /// 展开后可新增的结果数。
    /// Number of additional results that can be shown.
    /// </param>
    /// <returns>
    /// 行模型。
    /// Row view model.
    /// </returns>
    public static ResultRowViewModel CreateMore(CommandEntry group, int moreCount)
    {
        var row = new ResultRowViewModel(group, isMoreRow: true);
        row.Title = string.Format(Strings.result_show_all.CurrentValue, moreCount);
        return row;
    }

    internal void Update(CommandResultItem? item, bool showGroupHeader, int moreCount, IconService icons)
    {
        if (item is null)
        {
            Title = string.Format(Strings.result_show_all.CurrentValue, moreCount);
            return;
        }

        ItemId = item.Id ?? string.Empty;
        ShowGroupHeader = showGroupHeader;
        Title = item.Title;
        Subtitle = item.Subtitle ?? string.Empty;
        if (!_iconRequested || _sourceIcon != item.Icon)
        {
            _iconRequested = true;
            _sourceIcon = item.Icon;
            _ = LoadIconAsync(icons, item.Icon, GroupEntry.IconPath, 32);
        }

        if (showGroupHeader && !_groupIconRequested && GroupEntry.PluginId != "builtin")
        {
            _groupIconRequested = true;
            _ = LoadGroupIconAsync(icons);
        }
    }

    /// <summary>
    /// 所属命令。
    /// Owning command.
    /// </summary>
    public CommandEntry GroupEntry { get; }

    /// <summary>
    /// 是否为“显示更多”行。
    /// Whether this is the "show more" row.
    /// </summary>
    public bool IsMoreRow { get; }

    private bool _showGroupHeader;

    /// <summary>
    /// 是否显示组标题。
    /// Whether the group header is shown.
    /// </summary>
    public bool ShowGroupHeader
    {
        get => _showGroupHeader;
        private set => SetProperty(ref _showGroupHeader, value);
    }

    /// <summary>
    /// 组标题。
    /// Group header.
    /// </summary>
    public string GroupName { get; }

    private string _title = string.Empty;

    /// <summary>
    /// 标题。
    /// Title.
    /// </summary>
    public string Title
    {
        get => _title;
        private set => SetProperty(ref _title, value);
    }

    private string _subtitle = string.Empty;

    /// <summary>
    /// 次要文字。
    /// Subtitle.
    /// </summary>
    public string Subtitle
    {
        get => _subtitle;
        private set
        {
            if (SetProperty(ref _subtitle, value))
            {
                OnPropertyChanged(nameof(HasSubtitle));
            }
        }
    }

    /// <summary>
    /// 结果项标识。
    /// Result item identifier.
    /// </summary>
    public string ItemId { get; private set; } = string.Empty;

    /// <summary>
    /// 是否有次要文字。
    /// Whether a subtitle is present.
    /// </summary>
    public bool HasSubtitle => !string.IsNullOrEmpty(Subtitle);

    /// <summary>
    /// 组图标图片。
    /// Group icon image.
    /// </summary>
    public AwAUI.UI.ImageSource? GroupImage
    {
        get => _groupImage;
        private set
        {
            if (SetProperty(ref _groupImage, value))
            {
                OnPropertyChanged(nameof(HasGroupImage));
            }
        }
    }

    private AwAUI.UI.ImageSource? _groupImage;

    /// <summary>
    /// 组图标是否为图片。
    /// Whether the group icon is an image.
    /// </summary>
    public bool HasGroupImage => GroupImage is not null;

    private async Task LoadGroupIconAsync(IconService icons)
    {
        if (icons.TryGetCached(GroupEntry.IconPath, 16, out var cached))
        {
            GroupImage = cached;
            return;
        }

        var image = await icons.GetAsync(GroupEntry.IconPath, 16);
        if (image is not null)
        {
            GroupImage = image;
        }
    }
}
