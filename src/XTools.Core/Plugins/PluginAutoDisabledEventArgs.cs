namespace XTools.Core.Plugins;

/// <summary>
/// 自动禁用事件参数。
/// Event arguments for automatic disabling.
/// </summary>
public sealed class PluginAutoDisabledEventArgs : EventArgs
{
    /// <summary>
    /// 扩展标识。
    /// Plugin identifier.
    /// </summary>
    public required string PluginId { get; init; }

    /// <summary>
    /// 扩展名称。
    /// Plugin name.
    /// </summary>
    public required string PluginName { get; init; }

    /// <summary>
    /// 连续失败次数。
    /// Consecutive failure count.
    /// </summary>
    public required int FailureCount { get; init; }
}
