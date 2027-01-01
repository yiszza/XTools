using AwAUI.UI;
using XTools.Core.Settings;
using XTools.Localization;
using XTools.Platform;
using XTools.ViewModels;

namespace XTools.Desktop.Views.Pages;

public partial class GeneralPageView
{
    internal static GeneralPageView? ActiveInstance { get; private set; }

    internal bool ClosePickerIfOpen()
    {
        if (!_picker) return false;
        _picker = false;
        if (IsMounted) Invalidate();
        return true;
    }

    private ComponentRefresh? _refresh;
    private LauncherApplication AppCore => (LauncherApplication)App;
    private GeneralPageViewModel? _vm;
    private bool _picker;
    private readonly AwAUI.UI.Ref<AwAUI.UI.Element> _previewRef = new();
    private string _custom = "#0067C0";
    private (double Hue, double Saturation, double Value) _hsv;

    private GeneralPageViewModel Vm => _vm ??= CreateViewModel();
    private string PreviewHex => ColorMath.Hex(AccentMath.FromHsv(_hsv.Hue, _hsv.Saturation, _hsv.Value));
    private string CustomAccentButtonClass => Vm.IsCustomAccent ? "xt-custom-accent-btn xt-accent-btn-custom" : "xt-custom-accent-btn";

    private (int Index, string Glyph, string Name)[] ThemeChoices =>
    [
        (0, "\uE7F4", Strings.general_theme_system.CurrentValue),
        (1, "\uE706", Strings.general_theme_light.CurrentValue),
        (2, "\uE708", Strings.general_theme_dark.CurrentValue)
    ];

    private static void OnChoiceKey(KeyEvent e, Action select)
    {
        if (e.IsComposing || e.Key is not (" " or "Enter")) return;
        e.PreventDefault();
        e.StopPropagation();
        select();
    }

    protected override void OnMount()
    {
        base.OnMount();
        _refresh = new ComponentRefresh(Invalidate);
        ActiveInstance = this;
        _refresh.Observe(Vm);
        if (AppCore.ShortcutError is { } error) Vm.Status = new(error, ToastSeverity.Error);
        LocalizationHost.CultureChanged += OnCultureChanged;
        if (HostWindow is { } window) window.Closed += OnWindowClosed;
    }

    protected override void OnUnmount()
    {
        _refresh?.Dispose();
        _refresh = null;
        _vm?.ApplyPlaceholder();
        _vm?.Dispose();
        _vm = null;
        LocalizationHost.CultureChanged -= OnCultureChanged;
        if (HostWindow is { } window) window.Closed -= OnWindowClosed;
        if (ReferenceEquals(ActiveInstance, this)) ActiveInstance = null;
        base.OnUnmount();
    }

    private GeneralPageViewModel CreateViewModel()
    {
        return new GeneralPageViewModel(
            AppCore.Settings,
            StartupRegistration.LaunchPath,
            () => AppCore.History.ClearAsync());
    }

    private void OnCultureChanged(object? sender, EventArgs e) { if (IsMounted) Invalidate(); }
    private void OnWindowClosed(Window window) { _vm?.ApplyPlaceholder(); }

    private void OnThemeSelected(int index) => Vm.ThemeIndex = index;
    private void OnLanguageSelected(int index) => Vm.LanguageIndex = index;
    private void OnAutoPasteSelected(int index) => Vm.AutoPasteIndex = index;
    private void OnHideChanged(bool value) => Vm.HideOnDeactivate = value;
    private void OnStartupChanged(bool value) => Vm.RunAtStartup = value;
    private void OnClipboardChanged(bool value) => Vm.ClipboardHistoryEnabled = value;
    private void OnWheelColor(string key) => Vm.SelectAccent(key);
    private void OpenHotkey() => Navigate?.Invoke("hotkey");

    private async void ClearClipboard()
    {
        var confirmed = await AppCore.Dialogs.ConfirmAsync(Strings.general_clipboard_clear.CurrentValue,
            Strings.general_clipboard_confirm.CurrentValue, Strings.general_clipboard_clear.CurrentValue, HostWindow, destructive: true);
        if (!confirmed || !IsMounted) return;
        await Vm.ClearClipboardHistoryAsync();
        if (IsMounted) Invalidate();
    }

    private void OpenCustomAccent()
    {
        var hex = AccentColors.TryNormalizeHex(Vm.AccentKey, out var value) ? value : DesktopTheme.Current.Accent;
        _custom = hex;
        _hsv = AccentMath.ToHsv(ColorMath.Parse(hex));
        _picker = true;
        Invalidate();
        ApplyPreviewColor();
    }

    private void CloseCustomAccent() { _picker = false; Invalidate(); }
    private static void StopBubble(PointerEvent e) => e.StopPropagation();

    private void OnHexInput(InputEvent e)
    {
        _custom = e.Value;
        if (AccentColors.TryNormalizeHex(_custom, out var hex))
        {
            _hsv = AccentMath.ToHsv(ColorMath.Parse(hex));
            Vm.SelectAccent(hex);
            ApplyPreviewColor();
        }
        Invalidate();
    }

    private void CommitHex()
    {
        // Invalid or partial edits revert to the last valid color, before dark-theme adjustments.
        _custom = PreviewHex;
        Invalidate();
    }

    private void OnHueChanged(double value) { _hsv.Hue = value / 360.0; ApplyHsv(); }
    private void OnSatChanged(double value) { _hsv.Saturation = value / 100.0; ApplyHsv(); }
    private void OnValChanged(double value) { _hsv.Value = value / 100.0; ApplyHsv(); }

    private void ApplyPreviewColor()
    {
        if (Root is { } root) root.RequestAfterLayout(() => { if (IsMounted && _previewRef.Current is { } el) el.SetStyleOverride("background-color", PreviewHex); });
    }

    private void ApplyHsv()
    {
        _custom = PreviewHex;
        Vm.SelectAccent(_custom);
        Invalidate();
        ApplyPreviewColor();
    }
}
