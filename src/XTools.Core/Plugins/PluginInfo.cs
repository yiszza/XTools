using XTools.Contracts;
using XTools.Core.Manifest;

namespace XTools.Core.Plugins;

/// <summary>
/// 扩展状态。
/// Plugin state.
/// </summary>
public enum PluginState
{
    /// <summary>
    /// 已禁用。
    /// Disabled.
    /// </summary>
    Disabled,

    /// <summary>
    /// 加载中。
    /// Loading.
    /// </summary>
    Loading,

    /// <summary>
    /// 已加载，命令已进入索引。
    /// Loaded; commands are in the index.
    /// </summary>
    Loaded,

    /// <summary>
    /// 卸载中。
    /// Unloading.
    /// </summary>
    Unloading,

    /// <summary>
    /// 加载失败。
    /// Load failed.
    /// </summary>
    LoadFailed,
}

/// <summary>
/// 扩展管理页展示的命令信息。
/// Command information shown on the plugin management page.
/// </summary>
public sealed class PluginCommandInfo
{
    /// <summary>
    /// 命令标识。
    /// Command identifier.
    /// </summary>
    public required string Id { get; init; }

    private readonly string _name = string.Empty;
    private readonly string? _description;

    /// <summary>
    /// 命令名称，按当前界面语言解析。
    /// Command name resolved for the current UI language.
    /// </summary>
    public required string Name
    {
        get => ManifestLocalization.ResolveName(_name, Locales);
        init => _name = value;
    }

    /// <summary>
    /// 命令说明，按当前界面语言解析。
    /// Command description resolved for the current UI language.
    /// </summary>
    public string? Description => ManifestLocalization.ResolveDescription(_description, Locales);

    /// <summary>
    /// 清单原文说明，作为本地化回退。
    /// Original manifest description used as the fallback.
    /// </summary>
    public string? OriginalDescription
    {
        get => _description;
        init => _description = value;
    }

    /// <summary>
    /// 按语言的展示文案覆盖层。
    /// Per-language display overlays.
    /// </summary>
    public IReadOnlyDictionary<string, LocalizedManifestText>? Locales { get; init; }

    /// <summary>
    /// 返回类型。
    /// Return type.
    /// </summary>
    public required CommandReturnType ReturnType { get; init; }

    /// <summary>
    /// 接受的输入类型。
    /// Accepted input types.
    /// </summary>
    public required IReadOnlyList<InputType> InputTypes { get; init; }

    /// <summary>
    /// 使用次数。
    /// Usage count.
    /// </summary>
    public int UsageCount { get; init; }

    /// <summary>
    /// 图标绝对路径；没有可用图标时为 <see langword="null"/>。
    /// Absolute icon path, or <see langword="null"/> when no icon is available.
    /// </summary>
    public string? IconPath { get; init; }
}

/// <summary>
/// 扩展管理页展示的扩展信息快照。
/// Snapshot of plugin information shown on the plugin management page.
/// </summary>
public sealed class PluginInfo
{
    /// <summary>
    /// 扩展标识。
    /// Plugin identifier.
    /// </summary>
    public required string Id { get; init; }

    private readonly string _name = string.Empty;

    /// <summary>
    /// 扩展名称，按当前界面语言解析。
    /// Plugin name resolved for the current UI language.
    /// </summary>
    public required string Name
    {
        get => ManifestLocalization.ResolveName(_name, Locales);
        init => _name = value;
    }

    /// <summary>
    /// 版本。
    /// Version.
    /// </summary>
    public required string Version { get; init; }

    /// <summary>
    /// 作者。
    /// Author.
    /// </summary>
    public string? Author { get; init; }

    /// <summary>
    /// 描述，按当前界面语言解析。
    /// Description resolved for the current UI language.
    /// </summary>
    public string? Description => ManifestLocalization.ResolveDescription(OriginalDescription, Locales);

    /// <summary>
    /// 清单原文描述，作为本地化回退。
    /// Original manifest description used as the fallback.
    /// </summary>
    public string? OriginalDescription { get; init; }

    /// <summary>
    /// 按语言的展示文案覆盖层。
    /// Per-language display overlays.
    /// </summary>
    public IReadOnlyDictionary<string, LocalizedManifestText>? Locales { get; init; }

    /// <summary>
    /// 清单声明的展示标签，最多 5 个。
    /// Display tags declared in the manifest, at most five.
    /// </summary>
    public IReadOnlyList<string> Tags { get; init; } = [];

    /// <summary>
    /// 按当前界面语言解析标签。
    /// Resolves the tags for the current UI language.
    /// </summary>
    /// <returns>
    /// 当前语言的标签。
    /// The tags for the current language.
    /// </returns>
    public IReadOnlyList<string> GetTags() => ManifestLocalization.ResolveTags(Tags, Locales);

    /// <summary>
    /// 图标绝对路径。
    /// Absolute icon path.
    /// </summary>
    public string? IconPath { get; init; }

    /// <summary>
    /// 安装目录。
    /// Install directory.
    /// </summary>
    public required string InstallDirectory { get; init; }

    /// <summary>
    /// 是否启用。
    /// Whether the plugin is enabled.
    /// </summary>
    public required bool Enabled { get; init; }

    /// <summary>插件提供独立设置页。The plugin implements a settings page.</summary>
    public bool HasSettings { get; init; }

    /// <summary>
    /// 当前状态。
    /// Current state.
    /// </summary>
    public required PluginState State { get; init; }

    /// <summary>
    /// 失败原因。
    /// Failure reason.
    /// </summary>
    public string? Error { get; init; }

    /// <summary>
    /// 加载耗时（毫秒）。
    /// Load duration in milliseconds.
    /// </summary>
    public double? LoadDurationMs { get; init; }

    /// <summary>
    /// 最近一次卸载结果。
    /// Result of the most recent uninstall.
    /// </summary>
    public string? LastUnloadResult { get; init; }

    /// <summary>
    /// 完整性告警。
    /// Integrity warning.
    /// </summary>
    public string? IntegrityWarning { get; init; }

    /// <summary>
    /// 可回滚到的上一个版本；没有可回滚版本时为 <see langword="null"/>。
    /// Previous version available for rollback, or <see langword="null"/> when none is available.
    /// </summary>
    public string? PreviousVersion { get; init; }

    /// <summary>
    /// 连续失败次数。
    /// Consecutive failure count.
    /// </summary>
    public int FailureCount { get; init; }

    /// <summary>
    /// 安装时间。
    /// Install time.
    /// </summary>
    public DateTimeOffset InstalledAt { get; init; }

    /// <summary>
    /// 命令列表。
    /// Command list.
    /// </summary>
    public IReadOnlyList<PluginCommandInfo> Commands { get; init; } = [];
}
