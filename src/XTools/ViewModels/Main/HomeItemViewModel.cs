using XTools.Contracts;
using XTools.Core.Search;
using XTools.Platform;

namespace XTools.ViewModels;

/// <summary>
/// 首页“最近使用”网格中的一个入口：命令或应用快捷方式。
/// An entry in the home page "recent" grid: a command or an app shortcut.
/// </summary>
public sealed class HomeItemViewModel : IconCarrierViewModel
{
    private HomeItemViewModel(
        string key,
        string title,
        CommandEntry? entry,
        string? launchPath,
        string? iconPath,
        IconService icons)
    {
        Key = key;
        Title = title;
        Entry = entry;
        LaunchPath = launchPath;
        IconPath = iconPath;
        Glyph = entry is null ? "\uE7C3" : entry.ReturnType switch
        {
            CommandReturnType.Ui => "\uE7C3",
            CommandReturnType.Action => "\uE713",
            _ => "\uE8FD",
        };

        if (string.IsNullOrEmpty(iconPath) && entry?.PluginId == "builtin")
        {
            if (entry.CommandId == "websearch") Emoji = "🔍";
            return;
        }

        if (string.IsNullOrEmpty(iconPath))
        {
            Image = icons.GetDefaultIcon();
        }
        else
        {
            _ = LoadIconAsync(icons, null, iconPath, 48);
        }
    }

    /// <summary>
    /// 由命令创建首页入口。
    /// Creates a home entry from a command.
    /// </summary>
    /// <param name="entry">
    /// 命令。
    /// Command.
    /// </param>
    /// <param name="icons">
    /// 图标服务。
    /// Icon service.
    /// </param>
    /// <returns>
    /// 首页入口。
    /// Home entry.
    /// </returns>
    public static HomeItemViewModel FromCommand(CommandEntry entry, IconService icons) =>
        new(entry.Key, entry.Name, entry, null, entry.IconPath, icons);

    /// <summary>
    /// 由应用快捷方式创建首页入口。
    /// Creates a home entry from an app shortcut.
    /// </summary>
    /// <param name="app">
    /// 快捷方式。
    /// App shortcut.
    /// </param>
    /// <param name="icons">
    /// 图标服务。
    /// Icon service.
    /// </param>
    /// <returns>
    /// 首页入口。
    /// Home entry.
    /// </returns>
    public static HomeItemViewModel FromApp(AppShortcut app, IconService icons) =>
        new(app.Key, app.Name, null, app.Path, app.IconPath, icons);

    /// <summary>
    /// 使用记录使用的键。
    /// Key used by usage records.
    /// </summary>
    public string Key { get; }

    /// <summary>
    /// 图标下方显示的名称。
    /// Name shown below the icon.
    /// </summary>
    public string Title { get; }

    /// <summary>
    /// 对应的命令；应用快捷方式为 <see langword="null"/>。
    /// Matching command; <see langword="null"/> for an app shortcut.
    /// </summary>
    public CommandEntry? Entry { get; }

    /// <summary>
    /// 应用快捷方式路径；命令入口为 <see langword="null"/>。
    /// App shortcut path; <see langword="null"/> for a command entry.
    /// </summary>
    public string? LaunchPath { get; }

    internal string? IconPath { get; }
}
