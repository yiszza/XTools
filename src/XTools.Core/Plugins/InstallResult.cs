namespace XTools.Core.Plugins;

/// <summary>
/// 安装或更新结果。
/// Install or update result.
/// </summary>
public sealed class InstallResult
{
    /// <summary>
    /// 是否成功。
    /// Whether the operation succeeded.
    /// </summary>
    public required bool Success { get; init; }

    /// <summary>
    /// 结果说明。
    /// Result message.
    /// </summary>
    public required string Message { get; init; }

    /// <summary>
    /// 扩展标识。
    /// Plugin identifier.
    /// </summary>
    public string? PluginId { get; init; }

    /// <summary>
    /// 版本。
    /// Version.
    /// </summary>
    public string? Version { get; init; }

    /// <summary>
    /// 是否为更新。
    /// Whether this is an update.
    /// </summary>
    public bool IsUpdate { get; init; }
}
