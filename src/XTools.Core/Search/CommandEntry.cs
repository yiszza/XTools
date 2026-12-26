using XTools.Contracts;
using XTools.Core.Manifest;

namespace XTools.Core.Search;

/// <summary>
/// 命令索引项：把清单定义、运行时处理器与预构建的索引文本组合在一起。
/// Index entry for a command: combines the manifest definition, the runtime handler, and prebuilt index text.
/// 卸载插件时宿主必须调用 <see cref="ClearPluginReferences"/>，以释放对插件程序集的引用。
/// When a plugin is uninstalled, the host must call <see cref="ClearPluginReferences"/> to release references to the plugin assembly.
/// </summary>
public sealed class CommandEntry
{
    /// <summary>默认全局热键。 Default global hotkey.</summary>
    public string? Hotkey { get; init; }

    private readonly string _pluginName = string.Empty;
    private readonly string _name = string.Empty;
    private readonly string? _description;

    /// <summary>
    /// 所属插件标识。
    /// Identifier of the owning plugin.
    /// </summary>
    public required string PluginId { get; init; }

    /// <summary>
    /// 所属插件名称，按当前界面语言解析。
    /// Name of the owning plugin, resolved for the current UI language.
    /// </summary>
    public required string PluginName
    {
        get => ManifestLocalization.ResolveName(_pluginName, PluginLocales);
        init => _pluginName = value ?? string.Empty;
    }

    /// <summary>
    /// 所属插件的多语言名称覆盖层。
    /// Per-language name overlays of the owning plugin.
    /// </summary>
    public IReadOnlyDictionary<string, LocalizedManifestText>? PluginLocales { get; init; }

    /// <summary>
    /// 命令标识。
    /// Command identifier.
    /// </summary>
    public required string CommandId { get; init; }

    /// <summary>
    /// 命令名称，按当前界面语言解析。
    /// Command name, resolved for the current UI language.
    /// </summary>
    public required string Name
    {
        get => ManifestLocalization.ResolveName(_name, Locales);
        init => _name = value ?? string.Empty;
    }

    /// <summary>
    /// 命令说明，按当前界面语言解析。
    /// Command description, resolved for the current UI language.
    /// </summary>
    public string? Description
    {
        get => ManifestLocalization.ResolveDescription(_description, Locales);
        init => _description = value;
    }

    /// <summary>
    /// 命令的多语言名称、说明与搜索关键字。
    /// Per-language command names, descriptions and search keywords.
    /// </summary>
    public IReadOnlyDictionary<string, LocalizedManifestText>? Locales { get; init; }

    /// <summary>
    /// 返回类型。
    /// Return type.
    /// </summary>
    public required CommandReturnType ReturnType { get; init; }

    /// <summary>
    /// 匹配规则。
    /// Match rule.
    /// </summary>
    public required MatchRule Match { get; init; }

    /// <summary>
    /// 命令图标的绝对路径；为 <see langword="null"/> 时使用默认图标。
    /// Absolute path of the command icon; the default icon is used when it is <see langword="null"/>.
    /// </summary>
    public string? IconPath { get; init; }

    /// <summary>
    /// 全局唯一键：<c>"插件id:命令id"</c>。
    /// Globally unique key: <c>"plugin-id:command-id"</c>.
    /// </summary>
    public string Key => string.Concat(PluginId, ":", CommandId);

    /// <summary>
    /// 命令处理器；插件卸载后为 <see langword="null"/>。
    /// Command handler; <see langword="null"/> after the plugin is uninstalled.
    /// </summary>
    public ICommandHandler? Handler { get; internal set; }

    /// <summary>
    /// 所属插件的上下文；插件卸载后为 <see langword="null"/>。
    /// Context of the owning plugin; <see langword="null"/> after the plugin is uninstalled.
    /// </summary>
    public IPluginContext? PluginContext { get; internal set; }

    /// <summary>
    /// 所属插件运行时；插件卸载后为 <see langword="null"/>。
    /// Runtime of the owning plugin; <see langword="null"/> after the plugin is uninstalled.
    /// </summary>
    internal Plugins.PluginRuntime? Runtime { get; set; }

    /// <summary>
    /// 全部语言的命令名称，用于跨语言匹配；当前语言的名称排在最前。
    /// Command names in every language for cross-language matching; the current language comes first.
    /// </summary>
    public IReadOnlyList<string> NameVariants { get; init; } = [];

    /// <summary>
    /// 全部语言的插件名称，用于跨语言匹配。
    /// Plugin names in every language for cross-language matching.
    /// </summary>
    public IReadOnlyList<string> PluginNameVariants { get; init; } = [];

    /// <summary>
    /// 命令名称的索引文本；<c>Results</c> 命令为空。
    /// Index texts of the command names; empty for <c>Results</c> commands.
    /// </summary>
    internal IndexedText[] NameIndexes { get; set; } = [];

    /// <summary>
    /// 插件名称的索引文本；<c>Results</c> 命令为空。
    /// Index texts of the plugin names; empty for <c>Results</c> commands.
    /// </summary>
    internal IndexedText[] PluginNameIndexes { get; set; } = [];

    /// <summary>
    /// 默认关键字和当前语言关键字的索引文本。
    /// Index text for base and active-language keywords.
    /// </summary>
    internal IndexedText[] KeywordIndexes { get; set; } = [];

    /// <summary>
    /// 释放对插件实例、处理器与程序集的所有引用。
    /// Releases all references to the plugin instance, handler, and assembly.
    /// </summary>
    public void ClearPluginReferences()
    {
        Handler = null;
        PluginContext = null;
        Runtime = null;
        KeywordIndexes = [];
        NameIndexes = [];
        PluginNameIndexes = [];
    }
}
