using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using XTools.Core.Search;
using XTools.Core.Settings;
using XTools.Core.Usage;
using XTools.Localization;

namespace XTools.ViewModels;

/// <summary>
/// 热键设置页视图模型。
/// View model for the hotkey settings page.
/// </summary>
public sealed partial class HotkeyPageViewModel : StatusViewModel
{
    private readonly SettingsService _settings;
    private readonly Func<string, string?> _applyHotkey;
    private readonly Func<IReadOnlyList<CommandEntry>> _entries;
    private readonly Func<string, string, string?>? _bind;
    private readonly Func<string, bool>? _active;
    private readonly UsageTracker? _usage;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(RecordingKey))]
    private CommandHotkeyRow? _recordingTarget;

    public string? RecordingKey => RecordingTarget?.Key;

    [ObservableProperty]
    private string _filter = "";

    [ObservableProperty]
    private IReadOnlyList<CommandHotkeyRow> _rows = [];

    partial void OnFilterChanged(string value) => RefreshCommands();

    public void RefreshCommands()
    {
        var overrides = _settings.Snapshot().CommandHotkeys;
        var entries = _entries();
        var usage = _usage?.Snapshot();

        var filter = Filter.Trim();
        Rows = entries.Select(e =>
            {
                var gesture = overrides.GetValueOrDefault(e.Key, e.Hotkey ?? "") ?? "";
                return new CommandHotkeyRow(e.Key, e.Name, e.PluginName, gesture,
                    overrides.ContainsKey(e.Key), gesture.Length > 0 && _active?.Invoke(e.Key) == false);
            })
            .Where(row => row.Matches(filter))
            .OrderByDescending(row => row.Bound)
            .ThenByDescending(row => usage?.GetValueOrDefault(row.Key).Count ?? 0)
            .ThenBy(row => row.Plugin)
            .ThenBy(row => row.Name)
            .ThenBy(row => row.Key, StringComparer.Ordinal)
            .ToArray();
        if (RecordingKey is not null && !Rows.Any(row => row.Key == RecordingKey))
            CancelRecording();
    }

    public void Change(CommandHotkeyRow row, string? gesture)
    {
        var entry = _entries().FirstOrDefault(e => e.Key == row.Key);
        if (entry is null || _bind is null)
        {
            CancelRecording();
            return;
        }

        var error = _bind(row.Key, gesture ?? entry.Hotkey ?? "");
        if (error is not null)
        {
            Status = new(error, ToastSeverity.Error);
            return;
        }

        _settings.Update(settings =>
        {
            if (gesture is null)
                settings.CommandHotkeys.Remove(row.Key);
            else
                settings.CommandHotkeys[row.Key] = gesture;
        });
        CancelRecording();
        RefreshCommands();
        Status = new(Strings.hotkey_updated.CurrentValue, ToastSeverity.Success);
    }

    [ObservableProperty]
    private string _currentHotkey = "Alt+Space";

    [ObservableProperty]
    private bool _isRecording;

    [ObservableProperty]
    private string _recordingText = string.Empty;

    /// <summary>
    /// 创建热键页视图模型。
    /// Creates the view model for the hotkey page.
    /// </summary>
    /// <param name="settings">
    /// 设置服务。
    /// Settings service.
    /// </param>
    /// <param name="applyHotkey">
    /// 应用热键的回调，返回错误信息或 <see langword="null"/>。
    /// Callback that applies a hotkey and returns an error message or <see langword="null"/>.
    /// </param>
    public HotkeyPageViewModel(SettingsService settings, Func<string, string?> applyHotkey,
        Func<IReadOnlyList<CommandEntry>>? entries = null, Func<string, string, string?>? bind = null,
        Func<string, bool>? active = null, string? activeGesture = null, UsageTracker? usage = null)
    {
        _usage = usage;
        _entries = entries ?? (() => []);
        _bind = bind;
        _active = active;
        _settings = settings;
        _applyHotkey = applyHotkey;
        CurrentHotkey = activeGesture ?? settings.Snapshot().Hotkey;
        RefreshCommands();
    }

    /// <summary>
    /// 进入录制状态。
    /// Enters recording mode.
    /// </summary>
    public void BeginRecording(CommandHotkeyRow? target = null)
    {
        RecordingTarget = target;
        IsRecording = true;
        UpdateRecordingPreview(Strings.hotkey_recording.CurrentValue);
        Status = null;
    }

    /// <summary>
    /// 取消录制。
    /// Cancels recording.
    /// </summary>
    public void CancelRecording()
    {
        RecordingTarget = null;
        IsRecording = false;
        RecordingText = string.Empty;
    }

    /// <summary>
    /// 更新录制过程中的提示。
    /// Updates the hint shown while recording.
    /// </summary>
    /// <param name="text">
    /// 提示文字。
    /// Hint text.
    /// </param>
    public void UpdateRecordingPreview(string text)
    {
        if (IsRecording)
        {
            RecordingText = text;
        }
    }

    /// <summary>
    /// 提交录制到的热键。
    /// Commits the recorded hotkey.
    /// </summary>
    /// <param name="gesture">
    /// 热键文本。
    /// Hotkey text.
    /// </param>
    public void CommitRecording(string gesture)
    {
        if (!IsRecording) return;
        if (RecordingTarget is { } target)
        {
            Change(target, gesture);
            return;
        }

        var error = _applyHotkey(gesture);
        if (error is not null)
        {
            Status = new(error, ToastSeverity.Error);
            RecordingText = Strings.hotkey_recording.CurrentValue;
            return;
        }

        CurrentHotkey = _settings.Snapshot().Hotkey;
        CancelRecording();
        Status = new(Strings.hotkey_updated.CurrentValue, ToastSeverity.Success);
    }

    /// <summary>
    /// 恢复默认热键。
    /// Restores the default hotkey.
    /// </summary>
    [RelayCommand]
    private void RestoreDefault()
    {
        CancelRecording();
        var error = _applyHotkey("Alt+Space");
        if (error is not null)
        {
            Status = new(error, ToastSeverity.Error);
            return;
        }

        CurrentHotkey = _settings.Snapshot().Hotkey;
        Status = new(Strings.hotkey_restored.CurrentValue, ToastSeverity.Success);
    }

    /// <summary>
    /// 语言切换后刷新录制提示。
    /// Refreshes the recording hint after a language switch.
    /// </summary>
    public void RefreshLocalization()
    {
        RefreshCommands();
        UpdateRecordingPreview(Strings.hotkey_recording.CurrentValue);
    }
}

public sealed record CommandHotkeyRow(string Key, string Name, string Plugin, string Gesture, bool Modified, bool Conflict)
{
    public bool Bound => Gesture.Length > 0;
    public string Display => Bound ? Gesture : Strings.hotkey_none.CurrentValue;
    public string EditLabel => Bound ? Strings.hotkey_change.CurrentValue : Strings.hotkey_assign.CurrentValue;

    public bool Matches(string filter) =>
        Name.Contains(filter, StringComparison.CurrentCultureIgnoreCase) ||
        Plugin.Contains(filter, StringComparison.CurrentCultureIgnoreCase) ||
        Key.Contains(filter, StringComparison.OrdinalIgnoreCase) ||
        Gesture.Contains(filter, StringComparison.OrdinalIgnoreCase);
}
