using System.Globalization;
using System.Text.Json.Serialization;
using XTools.Contracts;

namespace XTools.Core.Manifest;

/// <summary>
/// 插件清单 <c>plugin.json</c> 的模型。属性名区分大小写，未知属性忽略。
/// Model of the plugin manifest <c>plugin.json</c>. Property names are case-sensitive and unknown properties are ignored.
/// </summary>
public sealed class PluginManifest
{
    /// <summary>
    /// 清单结构版本，当前固定为 1。
    /// Manifest schema version, currently fixed at 1.
    /// </summary>
    [JsonPropertyName("schemaVersion")]
    public int SchemaVersion { get; set; }

    /// <summary>
    /// 插件唯一标识。
    /// Unique plugin identifier.
    /// </summary>
    [JsonPropertyName("id")]
    public string? Id { get; set; }

    /// <summary>
    /// 显示名称。
    /// Display name.
    /// </summary>
    [JsonPropertyName("name")]
    public string? Name { get; set; }

    /// <summary>
    /// 描述。
    /// Description.
    /// </summary>
    [JsonPropertyName("description")]
    public string? Description { get; set; }

    /// <summary>
    /// 语义化版本。
    /// Semantic version.
    /// </summary>
    [JsonPropertyName("version")]
    public string? Version { get; set; }

    /// <summary>
    /// 作者。
    /// Author.
    /// </summary>
    [JsonPropertyName("author")]
    public string? Author { get; set; }

    /// <summary>
    /// 主页地址。
    /// Homepage URL.
    /// </summary>
    [JsonPropertyName("homepage")]
    public string? Homepage { get; set; }

    /// <summary>
    /// 插件图标相对路径。
    /// Relative path to the plugin icon.
    /// </summary>
    [JsonPropertyName("icon")]
    public string? Icon { get; set; }

    /// <summary>
    /// 要求的契约主版本；只比较主版本，不匹配时拒绝加载。
    /// Required contract major version; only the major version is compared, and a mismatch rejects the plugin.
    /// </summary>
    [JsonPropertyName("contractVersion")]
    public string? ContractVersion { get; set; }

    /// <summary>
    /// 要求的宿主最低版本。
    /// Minimum required host version.
    /// </summary>
    [JsonPropertyName("minHostVersion")]
    public string? MinHostVersion { get; set; }

    /// <summary>
    /// 入口程序集文件名。
    /// Entry assembly file name.
    /// </summary>
    [JsonPropertyName("entryAssembly")]
    public string? EntryAssembly { get; set; }

    /// <summary>
    /// 入口类型完整名称。
    /// Full name of the entry type.
    /// </summary>
    [JsonPropertyName("entryType")]
    public string? EntryType { get; set; }

    /// <summary>
    /// 展示标签，最多保留前 5 个，多余标签忽略。
    /// Display tags; only the first five are kept and extras are ignored.
    /// </summary>
    [JsonPropertyName("tags")]
    public List<string>? Tags { get; set; }

    /// <summary>
    /// 命令列表。
    /// Command list.
    /// </summary>
    [JsonPropertyName("commands")]
    public List<CommandManifest>? Commands { get; set; }

    /// <summary>
    /// 按语言的展示文案覆盖层，键为 ISO 639-1 或 BCP 47 语言标识（如 <c>en</c>、<c>zh-CN</c>）。
    /// 缺少时回退到 <see cref="Name"/>、<see cref="Description"/> 与 <see cref="Tags"/>。
    /// Per-language display overlays keyed by an ISO 639-1 or BCP 47 language tag (e.g. <c>en</c>, <c>zh-CN</c>).
    /// Missing entries fall back to <see cref="Name"/>, <see cref="Description"/>, and <see cref="Tags"/>.
    /// </summary>
    [JsonPropertyName("locales")]
    public Dictionary<string, LocalizedManifestText>? Locales { get; set; }
}

/// <summary>
/// 单一语言的展示文案覆盖层。
/// Display overlay for a single language.
/// </summary>
public sealed class LocalizedManifestText
{
    /// <summary>
    /// 名称。
    /// Name.
    /// </summary>
    [JsonPropertyName("name")]
    public string? Name { get; set; }

    /// <summary>
    /// 描述。
    /// Description.
    /// </summary>
    [JsonPropertyName("description")]
    public string? Description { get; set; }

    /// <summary>
    /// 插件的本地化展示标签。
    /// Localized plugin display tags.
    /// </summary>
    [JsonPropertyName("tags")]
    public List<string>? Tags { get; set; }

    /// <summary>命令的本地化搜索关键字。 Localized command search keywords.</summary>
    [JsonPropertyName("keywords")]
    public List<string>? Keywords { get; set; }
}

/// <summary>
/// 清单中的命令定义。
/// Command definition in the manifest.
/// </summary>
public sealed class CommandManifest
{
    /// <summary>默认全局热键。 Default global hotkey.</summary>
    [JsonPropertyName("hotkey")]
    public string? Hotkey { get; set; }

    /// <summary>
    /// 命令标识，插件内唯一。
    /// Command identifier, unique within the plugin.
    /// </summary>
    [JsonPropertyName("id")]
    public string? Id { get; set; }

    /// <summary>
    /// 命令名称。
    /// Command name.
    /// </summary>
    [JsonPropertyName("name")]
    public string? Name { get; set; }

    /// <summary>
    /// 命令说明。
    /// Command description.
    /// </summary>
    [JsonPropertyName("description")]
    public string? Description { get; set; }

    /// <summary>
    /// 命令图标相对路径。
    /// Relative path to the command icon.
    /// </summary>
    [JsonPropertyName("icon")]
    public string? Icon { get; set; }

    /// <summary>
    /// 返回类型：<c>ui</c>、<c>action</c> 或 <c>results</c>。
    /// Return type: <c>ui</c>, <c>action</c>, or <c>results</c>.
    /// </summary>
    [JsonPropertyName("returnType")]
    public string? ReturnType { get; set; }

    /// <summary>
    /// 匹配规则。
    /// Match rule.
    /// </summary>
    [JsonPropertyName("match")]
    public CommandMatchManifest? Match { get; set; }

    /// <summary>
    /// 按语言的展示文案覆盖层。
    /// Per-language display overlays.
    /// </summary>
    [JsonPropertyName("locales")]
    public Dictionary<string, LocalizedManifestText>? Locales { get; set; }
}

/// <summary>
/// 清单中的匹配规则。
/// Match rule in the manifest.
/// </summary>
public sealed class CommandMatchManifest
{
    /// <summary>
    /// 接受的输入类型。
    /// Accepted input types.
    /// </summary>
    [JsonPropertyName("inputTypes")]
    public List<string>? InputTypes { get; set; }

    /// <summary>
    /// 额外关键字。
    /// Additional keywords.
    /// </summary>
    [JsonPropertyName("keywords")]
    public List<string>? Keywords { get; set; }

    /// <summary>
    /// 文本正则。
    /// Text regex.
    /// </summary>
    [JsonPropertyName("regex")]
    public string? Regex { get; set; }

    /// <summary>
    /// 允许的文件扩展名，小写、不带点。
    /// Allowed file extensions, lowercase and without a leading dot.
    /// </summary>
    [JsonPropertyName("fileExtensions")]
    public List<string>? FileExtensions { get; set; }
}

/// <summary>
/// 已校验并解析路径后的命令定义。
/// Command definition after validation and path resolution.
/// </summary>
public sealed class CommandDefinition
{
    /// <summary>默认全局热键。 Default global hotkey.</summary>
    public string? Hotkey { get; init; }

    /// <summary>
    /// 命令标识。
    /// Command identifier.
    /// </summary>
    public required string Id { get; init; }

    /// <summary>
    /// 命令名称。
    /// Command name.
    /// </summary>
    public required string Name { get; init; }

    /// <summary>
    /// 命令说明。
    /// Command description.
    /// </summary>
    public string? Description { get; init; }

    /// <summary>
    /// 返回类型。
    /// Return type.
    /// </summary>
    public required CommandReturnType ReturnType { get; init; }

    /// <summary>
    /// 运行时匹配规则。
    /// Runtime match rule.
    /// </summary>
    public required MatchRule Match { get; init; }

    /// <summary>
    /// 解析后的图标绝对路径；没有图标时为 <see langword="null"/>。
    /// Resolved absolute icon path, or <see langword="null"/> when no icon is available.
    /// </summary>
    public string? IconPath { get; init; }

    /// <summary>
    /// 按语言的展示文案覆盖层。
    /// Per-language display overlays.
    /// </summary>
    public IReadOnlyDictionary<string, LocalizedManifestText>? Locales { get; init; }

    /// <summary>
    /// 按当前界面语言取命令名称。
    /// Gets the command name for the current UI language.
    /// </summary>
    /// <param name="culture">
    /// 界面区域；为 <see langword="null"/> 时使用当前 UI 区域。
    /// UI culture; the current UI culture when <see langword="null"/>.
    /// </param>
    /// <returns>
    /// 本地化后的名称。
    /// The localized name.
    /// </returns>
    public string GetName(CultureInfo? culture = null) =>
        ManifestLocalization.ResolveName(Name, Locales, culture);

    /// <summary>
    /// 按当前界面语言取命令说明。
    /// Gets the command description for the current UI language.
    /// </summary>
    /// <param name="culture">
    /// 界面区域；为 <see langword="null"/> 时使用当前 UI 区域。
    /// UI culture; the current UI culture when <see langword="null"/>.
    /// </param>
    /// <returns>
    /// 本地化后的说明。
    /// The localized description.
    /// </returns>
    public string? GetDescription(CultureInfo? culture = null) =>
        ManifestLocalization.ResolveDescription(Description, Locales, culture);

    /// <summary>默认和当前语言的搜索关键字。 Base and localized command search keywords.</summary>
    public IReadOnlyList<string> GetKeywords(CultureInfo? culture = null) =>
        ManifestLocalization.ResolveKeywords(Match.Keywords, Locales, culture);
}

/// <summary>
/// 已校验的插件描述。
/// Validated plugin descriptor.
/// </summary>
public sealed class PluginDescriptor
{
    /// <summary>
    /// 原始清单。
    /// Original manifest.
    /// </summary>
    public required PluginManifest Manifest { get; init; }

    /// <summary>
    /// 插件目录绝对路径。
    /// Absolute path to the plugin directory.
    /// </summary>
    public required string Directory { get; init; }

    /// <summary>
    /// 入口程序集绝对路径。
    /// Absolute path to the entry assembly.
    /// </summary>
    public required string EntryAssemblyPath { get; init; }

    /// <summary>
    /// 插件图标绝对路径。
    /// Absolute path to the plugin icon.
    /// </summary>
    public string? IconPath { get; init; }

    /// <summary>
    /// 命令定义。
    /// Command definitions.
    /// </summary>
    public required IReadOnlyList<CommandDefinition> Commands { get; init; }

    /// <summary>
    /// 经过清洗的展示标签，最多 5 个。
    /// Sanitized display tags, at most five.
    /// </summary>
    public IReadOnlyList<string> Tags { get; init; } = [];

    /// <summary>
    /// 插件标识。
    /// Plugin identifier.
    /// </summary>
    public string Id => Manifest.Id!;

    /// <summary>
    /// 插件名称，按当前界面语言解析。
    /// Plugin name resolved for the current UI language.
    /// </summary>
    public string Name => ManifestLocalization.ResolveName(Manifest.Name, Manifest.Locales);

    /// <summary>
    /// 插件说明，按当前界面语言解析。
    /// Plugin description resolved for the current UI language.
    /// </summary>
    public string? Description => ManifestLocalization.ResolveDescription(Manifest.Description, Manifest.Locales);

    /// <summary>
    /// 展示标签，按当前界面语言解析。
    /// Display tags resolved for the current UI language.
    /// </summary>
    public IReadOnlyList<string> LocalizedTags => ManifestLocalization.ResolveTags(Tags, Manifest.Locales);

    /// <summary>
    /// 版本字符串。
    /// Version string.
    /// </summary>
    public string Version => Manifest.Version!;
}

/// <summary>
/// 清单加载结果。存在错误时 <see cref="Descriptor"/> 为 <see langword="null"/>。
/// Manifest load result. <see cref="Descriptor"/> is <see langword="null"/> when errors exist.
/// </summary>
public sealed class ManifestLoadResult
{
    /// <summary>
    /// 解析出的清单模型，JSON 解析失败时为 <see langword="null"/>。
    /// Parsed manifest model, or <see langword="null"/> when JSON parsing fails.
    /// </summary>
    public PluginManifest? Manifest { get; init; }

    /// <summary>
    /// 校验通过后的描述。
    /// Descriptor produced after successful validation.
    /// </summary>
    public PluginDescriptor? Descriptor { get; init; }

    /// <summary>
    /// 错误列表，非空表示不能加载。
    /// Error list; a non-empty list means the plugin cannot be loaded.
    /// </summary>
    public IReadOnlyList<string> Errors { get; init; } = [];

    /// <summary>
    /// 警告列表，不影响加载。
    /// Warning list; warnings do not block loading.
    /// </summary>
    public IReadOnlyList<string> Warnings { get; init; } = [];

    /// <summary>
    /// 是否可以加载。
    /// Whether the plugin can be loaded.
    /// </summary>
    public bool IsValid => Descriptor is not null && Errors.Count == 0;
}
