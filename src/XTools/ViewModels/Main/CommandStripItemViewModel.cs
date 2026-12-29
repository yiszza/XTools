using XTools.Contracts;
using XTools.Core.Search;
using XTools.Platform;

namespace XTools.ViewModels;

/// <summary>
/// 命令条中的一个入口。
/// An entry in the command strip.
/// </summary>
public sealed class CommandStripItemViewModel : TopItemViewModel
{
    /// <summary>
    /// 创建命令条入口。
    /// Creates a command strip entry.
    /// </summary>
    /// <param name="entry">
    /// 命令。
    /// Command.
    /// </param>
    /// <param name="icons">
    /// 图标服务。
    /// Icon service.
    /// </param>
    public CommandStripItemViewModel(CommandEntry entry, IconService icons)
        : base(entry, entry.Name)
    {
        Glyph = entry.ReturnType switch
        {
            CommandReturnType.Ui => "\uE7C3",
            CommandReturnType.Action => "\uE768",
            _ => "\uE8FD",
        };

        // 内置网页搜索没有图标文件，用放大镜表情代替动作命令的播放字形。
        // The built-in web search has no icon file, so a magnifier emoji replaces the play glyph used by action commands.
        if (string.IsNullOrEmpty(entry.IconPath) &&
            string.Equals(entry.PluginId, "builtin", StringComparison.Ordinal) &&
            string.Equals(entry.CommandId, "websearch", StringComparison.Ordinal))
        {
            Emoji = "🔍";
            return;
        }

        _ = LoadIconAsync(icons, null, entry.IconPath, 40);
    }
}
