using AwAUI.Platform;
using AwAUI.UI;
using XTools.Core.Settings;
using XTools.Localization;
using XTools.Platform;
using XTools.ViewModels;

namespace XTools.Desktop.Views.Pages;

public partial class HotkeyPageView
{
    internal static HotkeyPageView? ActiveInstance { get; private set; }

    private readonly ScrollController _scroll = new();
    private ComponentRefresh? _refresh;
    private LauncherApplication AppCore => (LauncherApplication)App;
    private HotkeyPageViewModel? _vm;
    private HotkeyPageViewModel Vm => _vm ??= CreateViewModel();

    protected override void OnMount()
    {
        base.OnMount();
        _refresh = new ComponentRefresh(Invalidate);
        ActiveInstance = this;
        _refresh.Observe(Vm);
        AppCore.Usage.Changed += OnCommandsChanged;
        AppCore.Settings.Changed += OnCommandsChanged;
        AppCore.Plugins.CommandsChanged += OnCommandsChanged;
        LocalizationHost.CultureChanged += OnCultureChanged;
    }

    protected override void OnUnmount()
    {
        _refresh?.Dispose();
        _refresh = null;
        if (ReferenceEquals(ActiveInstance, this)) ActiveInstance = null;
        _vm?.CancelRecording();
        AppCore.Usage.Changed -= OnCommandsChanged;
        AppCore.Settings.Changed -= OnCommandsChanged;
        AppCore.Plugins.CommandsChanged -= OnCommandsChanged;
        LocalizationHost.CultureChanged -= OnCultureChanged;
        base.OnUnmount();
    }

    private HotkeyPageViewModel CreateViewModel()
    {
        return new HotkeyPageViewModel(
            AppCore.Settings,
            gesture => AppCore.Hotkey.Apply(gesture),
            () => AppCore.Plugins.Commands,
            (key, gesture) => AppCore.CommandHotkeys.Bind(key, gesture),
            key => AppCore.CommandHotkeys.IsActive(key),
            AppCore.CurrentHotkey,
            AppCore.Usage);
    }

    private void OnCommandsChanged(object? sender, EventArgs e) => _refresh?.Dispatch(() => _vm?.RefreshCommands());
    private void OnCultureChanged(object? sender, EventArgs e) { _vm?.RefreshLocalization(); if (IsMounted) Invalidate(); }

    private void ClearFilter() => Vm.Filter = "";

    private static string CommandGlyph(string key) => key switch
    {
        "builtin:apps" => "\uE71D",
        "builtin:calc" => "\uE8EF",
        "builtin:clipboard" => "\uE77F",
        "builtin:settings" => "\uE713",
        "builtin:websearch" => "\uE774",
        _ => "\uE74C",
    };

    private void BeginMainRecording() => Vm.BeginRecording();
    private void BeginRowRecording(CommandHotkeyRow row) => Vm.BeginRecording(row);
    private void CancelRecording() => Vm.CancelRecording();
    private void RemoveRow(CommandHotkeyRow row) => Vm.Change(row, "");
    private void ResetRow(CommandHotkeyRow row) => Vm.Change(row, null);
    private void RestoreDefault() => Vm.RestoreDefaultCommand.Execute(null);

    internal bool TryCommitGesture(string gesture)
    {
        if (!Vm.IsRecording) return false;
        Vm.CommitRecording(gesture);
        return true;
    }

    internal bool CancelRecordingIfActive()
    {
        if (!Vm.IsRecording) return false;
        Vm.CancelRecording();
        return true;
    }

    internal bool HandleRecordingKey(KeyEvent e)
    {
        if (!Vm.IsRecording) return false;
        if (e.IsComposing) return true;
        if (e.Key is "Control" or "Shift" or "Alt" or "Meta")
        {
            Vm.UpdateRecordingPreview(Strings.hotkey_recording.CurrentValue);
            return true;
        }
        var code = DesktopShortcut.Virtual(e.PhysicalKey);
        if (code == 0) { Vm.UpdateRecordingPreview(Strings.hotkey_recording.CurrentValue); return true; }
        var parts = new List<string>();
        if (e.Modifiers.HasFlag(KeyModifiers.Control)) parts.Add("Ctrl");
        if (e.Modifiers.HasFlag(KeyModifiers.Alt)) parts.Add("Alt");
        if (e.Modifiers.HasFlag(KeyModifiers.Shift)) parts.Add("Shift");
        if (e.Modifiers.HasFlag(KeyModifiers.Meta)) parts.Add("Win");
        parts.Add(HotkeyGesture.FormatKey(code));
        TryCommitGesture(string.Join('+', parts));
        return true;
    }
}
