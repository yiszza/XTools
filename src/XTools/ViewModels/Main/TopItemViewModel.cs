using XTools.Core.Search;

namespace XTools.ViewModels;

/// <summary>
/// 顶部命令/应用行的公共项。
/// Common item for a top command/app row.
/// </summary>
public abstract class TopItemViewModel : IconCarrierViewModel
{
    /// <summary>
    /// 创建顶部项。
    /// Creates a top item.
    /// </summary>
    /// <param name="entry">
    /// 所属命令。
    /// Owning command.
    /// </param>
    /// <param name="title">
    /// 显示标题。
    /// Display title.
    /// </param>
    protected TopItemViewModel(CommandEntry entry, string title)
    {
        Entry = entry;
        Title = title;
    }

    /// <summary>
    /// 所属命令。
    /// Owning command.
    /// </summary>
    public CommandEntry Entry { get; }

    /// <summary>
    /// 显示标题。
    /// Display title.
    /// </summary>
    public string Title { get; }
}
