using XTools.Core.Plugins;
using XTools.Localization;
using XTools.Platform;

namespace XTools.ViewModels;

/// <summary>
/// 扩展管理页中的一行。
/// A row in the plugin management page.
/// </summary>
public sealed class PluginRowViewModel : IconCarrierViewModel
{
    /// <summary>
    /// 创建扩展行。
    /// Creates a plugin row.
    /// </summary>
    /// <param name="info">
    /// 扩展信息。
    /// Plugin info.
    /// </param>
    /// <param name="icons">
    /// 图标服务。
    /// Icon service.
    /// </param>
    public PluginRowViewModel(PluginInfo info, IconService icons)
    {
        Info = info;
        Commands = info.Commands
            .Select(command => new PluginCommandRowViewModel(command, icons))
            .ToList();

        Glyph = "\uE74C";
        _ = LoadIconAsync(icons, null, info.IconPath, 40);
        HasReadme = PluginReadme.Find(info.InstallDirectory) is not null;
    }

    /// <summary>
    /// 插件目录里是否有 README.md。
    /// Whether the plugin directory contains a README.md.
    /// </summary>
    public bool HasReadme { get; }

    /// <summary>
    /// 扩展信息。
    /// Plugin info.
    /// </summary>
    public PluginInfo Info { get; }

    /// <summary>
    /// 名称。
    /// Name.
    /// </summary>
    public string Name => Info.Name;

    /// <summary>
    /// 版本。
    /// Version.
    /// </summary>
    public string VersionText => "v" + Info.Version;

    /// <summary>
    /// 作者。
    /// Author.
    /// </summary>
    public string AuthorText => string.IsNullOrWhiteSpace(Info.Author) ? Strings.plugin_author_unknown.CurrentValue : Info.Author;

    /// <summary>
    /// 描述。
    /// Description.
    /// </summary>
    public string DescriptionText => string.IsNullOrWhiteSpace(Info.Description) ? Strings.plugin_no_description.CurrentValue : Info.Description;

    /// <summary>
    /// 标签文字。
    /// Tags text.
    /// </summary>
    public string TagsText => Info.Tags.Count == 0
        ? string.Empty
        : string.Format(Strings.plugin_tags.CurrentValue, string.Join(LocalizationText.ListSeparator, Info.GetTags()));

    /// <summary>
    /// 是否有标签。
    /// Whether the plugin has tags.
    /// </summary>
    public bool HasTags => Info.GetTags().Count > 0;

    /// <summary>
    /// 状态文字。
    /// State text.
    /// </summary>
    public string StateText => Info.State == PluginState.LoadFailed
        ? string.Format(
            Strings.plugin_load_failed.CurrentValue,
            Info.Error ?? Strings.plugin_unknown_reason.CurrentValue)
        : UiText.State(Info.State);

    /// <summary>
    /// 扩展是否启用，供卡片开关使用。
    /// Whether the plugin is enabled, used by the card switch.
    /// </summary>
    public bool IsEnabled => Info.Enabled;

    /// <summary>
    /// 启用状态文字。
    /// Enabled state text.
    /// </summary>
    public string EnabledText => Info.Enabled ? Strings.plugin_enabled.CurrentValue : Strings.plugin_disabled.CurrentValue;

    /// <summary>
    /// 启停按钮文字。
    /// Toggle button text.
    /// </summary>
    public string ToggleText => Info.Enabled ? Strings.plugin_disable.CurrentValue : Strings.plugin_enable.CurrentValue;

    /// <summary>
    /// 是否可以回滚到上一个版本。
    /// Whether the plugin can roll back to the previous version.
    /// </summary>
    public bool CanRollback => !string.IsNullOrWhiteSpace(Info.PreviousVersion);

    /// <summary>
    /// 回滚按钮文字。
    /// Rollback button text.
    /// </summary>
    public string RollbackText => string.Format(Strings.plugin_rollback_to.CurrentValue, Info.PreviousVersion);

    /// <summary>
    /// 标签集合，供详情页标签芯片展示。
    /// Tag items for detail-page chips.
    /// </summary>
    public IReadOnlyList<string> TagItems => Info.GetTags();

    /// <summary>
    /// 简短的运行状态名称（不包含错误详情）。
    /// Short runtime state label without error details.
    /// </summary>
    public string StatusSummaryText => UiText.State(Info.State);

    /// <summary>
    /// 是否加载失败。
    /// Whether loading failed.
    /// </summary>
    public bool IsLoadFailed => Info.State == PluginState.LoadFailed;

    /// <summary>
    /// 是否显示加载错误横幅。
    /// Whether to show the load-error banner.
    /// </summary>
    public bool HasLoadError => IsLoadFailed || !string.IsNullOrWhiteSpace(Info.Error);

    /// <summary>
    /// 加载错误说明。
    /// Load error message.
    /// </summary>
    public string LoadErrorMessage =>
        string.IsNullOrWhiteSpace(Info.Error) ? StateText : Info.Error;

    /// <summary>
    /// 是否存在完整性提醒。
    /// Whether an integrity warning is present.
    /// </summary>
    public bool HasIntegrityWarning => !string.IsNullOrWhiteSpace(Info.IntegrityWarning);

    /// <summary>
    /// 加载耗时文字。
    /// Load duration text.
    /// </summary>
    public string LoadDurationText => Info.LoadDurationMs is { } milliseconds
        ? string.Format(Strings.plugin_load_ms.CurrentValue, milliseconds.ToString("0"))
        : "—";

    /// <summary>
    /// 最近卸载结果。
    /// Last unload result.
    /// </summary>
    public string LastUnloadText =>
        string.IsNullOrWhiteSpace(Info.LastUnloadResult) ? "—" : Info.LastUnloadResult;

    /// <summary>
    /// 连续失败或健康状态文字。
    /// Consecutive-failure or health status text.
    /// </summary>
    public string HealthText => Info.FailureCount > 0
        ? string.Format(Strings.plugin_failures.CurrentValue, Info.FailureCount)
        : Strings.plugin_ok.CurrentValue;

    /// <summary>
    /// 诊断信息。
    /// Diagnostic information.
    /// </summary>
    public string Diagnostics
    {
        get
        {
            var integrity = HasIntegrityWarning ? $"　⚠ {Info.IntegrityWarning}" : string.Empty;
            return string.Format(
                Strings.plugin_diagnostics.CurrentValue,
                LoadDurationText,
                LastUnloadText,
                HealthText + integrity);
        }
    }

    /// <summary>
    /// 语言切换后刷新由代码拼接的文字。
    /// Refreshes text composed in code after a language switch.
    /// </summary>
    public void RefreshLocalization()
    {
        OnPropertyChanged(nameof(Name));
        OnPropertyChanged(nameof(AuthorText));
        OnPropertyChanged(nameof(DescriptionText));
        OnPropertyChanged(nameof(TagsText));
        OnPropertyChanged(nameof(StateText));
        OnPropertyChanged(nameof(EnabledText));
        OnPropertyChanged(nameof(ToggleText));
        OnPropertyChanged(nameof(RollbackText));
        OnPropertyChanged(nameof(Diagnostics));
        OnPropertyChanged(nameof(StatusSummaryText));
        OnPropertyChanged(nameof(LoadErrorMessage));
        OnPropertyChanged(nameof(LoadDurationText));
        OnPropertyChanged(nameof(LastUnloadText));
        OnPropertyChanged(nameof(HealthText));
        foreach (var command in Commands)
        {
            command.RefreshLocalization();
        }
    }

    /// <summary>
    /// 命令列表。
    /// Command list.
    /// </summary>
    public IReadOnlyList<PluginCommandRowViewModel> Commands { get; }

    /// <summary>
    /// 是否有命令。
    /// Whether the plugin has commands.
    /// </summary>
    public bool HasCommands => Commands.Count > 0;
}

/// <summary>
/// 扩展详情中的命令行。
/// A command row in the plugin details.
/// </summary>
public sealed class PluginCommandRowViewModel : IconCarrierViewModel
{
    private readonly PluginCommandInfo _command;
    private readonly Contracts.CommandReturnType _returnType;
    private readonly IReadOnlyList<Contracts.InputType> _inputTypes;
    private readonly int _usageCount;

    /// <summary>
    /// 创建命令行。
    /// Creates a command row.
    /// </summary>
    /// <param name="command">
    /// 命令信息。
    /// Command info.
    /// </param>
    /// <param name="icons">
    /// 图标服务。
    /// Icon service.
    /// </param>
    public PluginCommandRowViewModel(PluginCommandInfo command, IconService icons)
    {
        _command = command;
        _returnType = command.ReturnType;
        _inputTypes = command.InputTypes;
        _usageCount = command.UsageCount;
        Glyph = command.ReturnType switch
        {
            Contracts.CommandReturnType.Ui => "\uE7C3",
            Contracts.CommandReturnType.Action => "\uE768",
            _ => "\uE8FD",
        };

        _ = LoadIconAsync(icons, null, command.IconPath, 24);
    }

    /// <summary>
    /// 命令名称，按当前界面语言解析。
    /// Command name resolved for the current UI language.
    /// </summary>
    public string Name => _command.Name;

    /// <summary>
    /// 返回类型。
    /// Return type.
    /// </summary>
    public string ReturnTypeText => UiText.ReturnType(_returnType);

    /// <summary>
    /// 输入类型。
    /// Input types.
    /// </summary>
    public string InputTypesText => UiText.InputTypes(_inputTypes);

    /// <summary>
    /// 使用次数。
    /// Usage count.
    /// </summary>
    public string UsageText => string.Format(Strings.plugin_usage_count.CurrentValue, _usageCount);

    /// <summary>
    /// 语言切换后刷新文字。
    /// Refreshes the text after a language switch.
    /// </summary>
    public void RefreshLocalization()
    {
        OnPropertyChanged(nameof(Name));
        OnPropertyChanged(nameof(ReturnTypeText));
        OnPropertyChanged(nameof(InputTypesText));
        OnPropertyChanged(nameof(UsageText));
    }
}
