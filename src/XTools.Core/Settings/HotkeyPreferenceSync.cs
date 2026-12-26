namespace XTools.Core.Settings;

/// <summary>
/// 全局热键的注册能力，由宿主平台实现。
/// The ability to register a global hotkey, implemented by the host platform.
/// </summary>
public interface IHotkeyRegistration
{
    /// <summary>
    /// 当前真正生效的热键文本（已规范化）。
    /// The hotkey text that is actually in effect, normalized.
    /// </summary>
    string CurrentGesture { get; }

    /// <summary>
    /// 尝试注册新的热键；失败时保留原来的热键。
    /// Tries to register a new hotkey and keeps the previous one on failure.
    /// </summary>
    /// <param name="gesture">
    /// 热键文本。
    /// The hotkey text.
    /// </param>
    /// <param name="error">
    /// 失败原因。
    /// The failure reason.
    /// </param>
    /// <returns>
    /// 成功时为 <see langword="true"/>。
    /// <see langword="true"/> on success.
    /// </returns>
    bool TryApply(string gesture, out string? error);
}

/// <summary>
/// 把“注册热键”和“写入设置”绑在一起：注册成功才持久化规范化后的文本，失败时绝不覆盖用户已保存的值。
/// Binds hotkey registration to persistence: only a successful registration is written back, normalized, and a
/// failure never overwrites the value the user already saved.
/// </summary>
public sealed class HotkeyPreferenceSync
{
    private readonly IHotkeyRegistration _registration;
    private readonly SettingsService _settings;
    private readonly Action<string>? _applied;

    /// <summary>
    /// 创建同步器。
    /// Creates the synchronizer.
    /// </summary>
    /// <param name="registration">
    /// 热键注册。
    /// Hotkey registration.
    /// </param>
    /// <param name="settings">
    /// 设置服务。
    /// Settings service.
    /// </param>
    /// <param name="applied">
    /// 注册成功后回调实际生效的热键，用于更新托盘提示等外部展示。
    /// Callback invoked with the effective hotkey after a successful registration, used to update external surfaces such as the tray tooltip.
    /// </param>
    public HotkeyPreferenceSync(
        IHotkeyRegistration registration,
        SettingsService settings,
        Action<string>? applied = null)
    {
        _registration = registration;
        _settings = settings;
        _applied = applied;
    }

    /// <summary>
    /// 应用新的热键，成功时立即写回设置，让界面与磁盘都拿到新值。
    /// Applies a new hotkey and writes it back to settings on success, so both the UI and the saved file see the new value.
    /// </summary>
    /// <param name="gesture">
    /// 热键文本。
    /// The hotkey text.
    /// </param>
    /// <returns>
    /// 失败原因；成功时为 <see langword="null"/>。
    /// The failure reason, or <see langword="null"/> on success.
    /// </returns>
    public string? Apply(string gesture)
    {
        if (!_registration.TryApply(gesture, out var error))
        {
            return error;
        }

        var applied = _registration.CurrentGesture;
        _settings.Update(settings => settings.Hotkey = applied);
        _applied?.Invoke(applied);
        return null;
    }
}
