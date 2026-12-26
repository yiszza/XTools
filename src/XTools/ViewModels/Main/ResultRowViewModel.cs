using Avalonia.Media.Imaging;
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

    /// <summary>
    /// 复用键：命令键 + 结果项标识；“显示更多”行用保留字区分。
    /// Reuse key: command key plus result item id; the "show more" row uses a reserved marker.
    /// </summary>
    /// <param name="group">
    /// 所属命令。
    /// Owning command.
    /// </param>
    /// <param name="item">
    /// 结果项；为 <see langword="null"/> 时是“显示更多”行。
    /// Result item; null for the "show more" row.
    /// </param>
    /// <returns>
    /// 复用键。
    /// The reuse key.
    /// </returns>
    public static string BuildCacheKey(CommandEntry group, CommandResultItem? item) =>
        string.Concat(group.Key, "\u001f", item?.Id ?? "\u0000more");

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
        row.Update(item, showGroupHeader, 0);
        row.LoadIcon(icons, item.Icon, group.IconPath, 32);
        _ = row.LoadGroupIconAsync(icons);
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
    /// <param name="totalCount">
    /// 该组的结果总数。
    /// Total number of results in the group.
    /// </param>
    /// <returns>
    /// 行模型。
    /// Row view model.
    /// </returns>
    public static ResultRowViewModel CreateMore(CommandEntry group, int totalCount)
    {
        var row = new ResultRowViewModel(group, isMoreRow: true);
        row.Update(null, showGroupHeader: false, totalCount);
        return row;
    }

    /// <summary>
    /// 更新可变的显示内容；图标由创建时的加载负责，复用行不重复请求。
    /// Updates the mutable display content; icons are loaded once at creation and reused rows do not re-request them.
    /// </summary>
    /// <param name="item">
    /// 结果项；为 <see langword="null"/> 时是“显示更多”行。
    /// Result item; null for the "show more" row.
    /// </param>
    /// <param name="showGroupHeader">
    /// 是否显示组标题。
    /// Whether to show the group header.
    /// </param>
    /// <param name="totalCount">
    /// 结果总数。
    /// Total result count.
    /// </param>
    internal void Update(CommandResultItem? item, bool showGroupHeader, int totalCount)
    {
        ItemId = item?.Id ?? string.Empty;
        ShowGroupHeader = showGroupHeader;
        Title = item?.Title ?? string.Format(Strings.result_show_all.CurrentValue, totalCount);
        Subtitle = item?.Subtitle ?? string.Empty;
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
    public Bitmap? GroupImage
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

    private Bitmap? _groupImage;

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
