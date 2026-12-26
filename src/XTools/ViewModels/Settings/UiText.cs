using XTools.Contracts;
using XTools.Core.Plugins;
using XTools.Localization;

namespace XTools.ViewModels;

/// <summary>
/// 界面文案映射。
/// UI text mappings.
/// </summary>
public static class UiText
{
    /// <summary>
    /// 列表分隔符：中文用顿号，其他语言用逗号加空格。
    /// List separator: an ideographic comma for Chinese and a comma plus space otherwise.
    /// </summary>
    public static string ListSeparator => LocalizationText.ListSeparator;

    /// <summary>
    /// 命令返回类型的中文名称。
    /// Chinese display name for a command return type.
    /// </summary>
    /// <param name="returnType">
    /// 返回类型。
    /// Return type.
    /// </param>
    /// <returns>
    /// 中文名称。
    /// Chinese display name.
    /// </returns>
    public static string ReturnType(CommandReturnType returnType) => returnType switch
    {
        CommandReturnType.Ui => Strings.ui_type_ui.CurrentValue,
        CommandReturnType.Action => Strings.ui_type_action.CurrentValue,
        CommandReturnType.Results => Strings.ui_type_results.CurrentValue,
        _ => Strings.ui_type_unknown.CurrentValue,
    };

    /// <summary>
    /// 输入类型的中文名称。
    /// Chinese display name for an input type.
    /// </summary>
    /// <param name="inputType">
    /// 输入类型。
    /// Input type.
    /// </param>
    /// <returns>
    /// 中文名称。
    /// Chinese display name.
    /// </returns>
    public static string InputType(InputType inputType) => inputType switch
    {
        XTools.Contracts.InputType.Text => Strings.input_type_text.CurrentValue,
        XTools.Contracts.InputType.Image => Strings.input_type_image.CurrentValue,
        XTools.Contracts.InputType.File => Strings.input_type_file.CurrentValue,
        XTools.Contracts.InputType.Folder => Strings.input_type_folder.CurrentValue,
        _ => Strings.input_type_unknown.CurrentValue,
    };

    /// <summary>
    /// 输入类型列表的中文名称。
    /// Chinese display names for a list of input types.
    /// </summary>
    /// <param name="inputTypes">
    /// 输入类型列表。
    /// Input types.
    /// </param>
    /// <returns>
    /// 以顿号分隔的中文名称。
    /// Chinese display names joined by an ideographic comma.
    /// </returns>
    public static string InputTypes(IEnumerable<InputType> inputTypes) =>
        string.Join(ListSeparator, inputTypes.Select(InputType));

    /// <summary>
    /// 扩展状态的中文名称。
    /// Chinese display name for a plugin state.
    /// </summary>
    /// <param name="state">
    /// 状态。
    /// State.
    /// </param>
    /// <returns>
    /// 中文名称。
    /// Chinese display name.
    /// </returns>
    public static string State(PluginState state) => state switch
    {
        PluginState.Disabled => Strings.plugin_state_disabled.CurrentValue,
        PluginState.Loading => Strings.plugin_state_loading.CurrentValue,
        PluginState.Loaded => Strings.plugin_state_loaded.CurrentValue,
        PluginState.Unloading => Strings.plugin_state_unloading.CurrentValue,
        PluginState.LoadFailed => Strings.plugin_state_failed.CurrentValue,
        _ => Strings.plugin_state_unknown.CurrentValue,
    };
}
