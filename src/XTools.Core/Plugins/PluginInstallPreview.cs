namespace XTools.Core.Plugins;

/// <summary>
/// 安装前从插件目录读取的清单预览，用于展示信息与错误提示。
/// Manifest preview read from a plugin directory before installation, used for display and error messages.
/// </summary>
public sealed class PluginInstallPreview
{
    /// <summary>
    /// 是否可以安装。
    /// Whether installation is possible.
    /// </summary>
    public required bool IsValid { get; init; }

    /// <summary>
    /// 插件名称。
    /// Plugin name.
    /// </summary>
    public string? Name { get; init; }

    /// <summary>
    /// 版本。
    /// Version.
    /// </summary>
    public string? Version { get; init; }

    /// <summary>
    /// 展示标签，最多 5 个。
    /// Display tags, at most five.
    /// </summary>
    public IReadOnlyList<string> Tags { get; init; } = [];

    /// <summary>
    /// 校验错误。
    /// Validation errors.
    /// </summary>
    public IReadOnlyList<string> Errors { get; init; } = [];
}
