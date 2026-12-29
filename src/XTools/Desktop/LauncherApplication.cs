using System.Text.Json;
using AppPaths = XTools.Core.AppPaths;
using AwA.Arc;
using AwAUI;
using AwAUI.Desktop;
using AwAUI.Imaging;
using AwAUI.Platform;
using AwAUI.Threading;
using AwAUI.UI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using XTools.Builtin;
using XTools.Contracts;
using XTools.Core;
using XTools.Core.Manifest;
using XTools.Core.Plugins;
using XTools.Core.Store;
using XTools.Core.Settings;
using XTools.Core.Usage;
using XTools.Hosting;
using XTools.Localization;
using XTools.Platform;
using XTools.ViewModels;

namespace XTools.Desktop;

internal sealed partial class LauncherApplication(SingleInstance? instance, string? capture) : Application, IWindowActions
{
    internal LauncherApplication(IHost host) : this(null, null) => _host = host;

    private IHost _host = null!;
    private Window _launcher = null!;
    private Window? _preferences;
    private Window? _welcome;
    private Views.LauncherView _view = null!;
    private AwAUI.Platform.TrayIcon? _tray;
    private DesktopShortcut _shortcut = null!;
    private CommandHotkeyController _commandHotkeys = null!;
    private LauncherLayoutController _layouts = null!;
    internal DesktopDialogs Dialogs { get; private set; } = null!;
    private DesktopDispatcher _dispatcher = null!;
    private AwAUI.Graphics.Bitmap? _icon;
    private nint _previous;
    private uint _sequence;
    private int _generation;
    private AppSettings _appliedSettings = null!;
    private bool _exiting;
    private bool _resizePending;
    private Rect _launcherWorkArea;
    private T Service<T>() where T : notnull => _host.Services.GetRequiredService<T>();
    internal MainViewModel Model => Service<MainViewModel>();
    internal SettingsService Settings => Service<SettingsService>();
    internal AppPaths Paths => Service<AppPaths>();
    internal IPasteSource PasteSource => Service<IPasteSource>();
    internal ClipboardService Clipboard => Service<ClipboardService>();
    internal ClipboardHistoryService History => Service<ClipboardHistoryService>();
    internal HotkeyPreferenceSync Hotkey { get; private set; } = null!;
    internal HotkeyService CommandHotkeys => _commandHotkeys.Service;
    internal PluginManager Plugins => Service<PluginManager>();
    internal StoreService Store => Service<StoreService>();
    internal IconService Icons => Service<IconService>();
    internal ILoggerFactory Loggers => Service<ILoggerFactory>();
    internal string CurrentHotkey => string.IsNullOrWhiteSpace(_shortcut?.CurrentGesture) ? Settings.Snapshot().Hotkey : _shortcut.CurrentGesture;
    internal string? ShortcutError { get; private set; }
    internal string IconSource { get; private set; } = "";

    public static int Run(string[] args)
    {
        var output = Environment.GetEnvironmentVariable("XTOOLS_UI_CAPTURE");
        var preview = !string.IsNullOrWhiteSpace(output) &&
                      !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("XTOOLS_DATA_DIR"));
        using var single = preview ? null : new SingleInstance(AppInfo.InstanceMutexName, AppInfo.ShowEventName);
        if (single is { IsFirstInstance: false })
        {
            single.SignalFirstInstance();
            return 0;
        }
        return AwAppBuilder.Create().RunApplication(new LauncherApplication(single, preview ? output : null), args);
    }

    public override void Initialize()
    {
        ArcControls.Register();
        ArcTheme.Register();
    }

    public override void OnFrameworkInitializationCompleted()
    {
        var desktop = (DesktopApplicationLifetime)Lifetime!;
        desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        var dispatcher = desktop.PlatformBackend!.Dispatcher;
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(dispatcher));
        _dispatcher = new(dispatcher);
        var paths = new AppPaths();
        paths.EnsureCreated();
        _host = AppHost.Create(paths, _dispatcher);
        Settings.Load();
        if (capture is not null && Environment.GetEnvironmentVariable("XTOOLS_UI_THEME") is "light" or "dark")
            Settings.Update(s => s.Theme = Environment.GetEnvironmentVariable("XTOOLS_UI_THEME")!);
        LocalizationHost.Initialize(Settings.Snapshot().Language);
        Service<UsageTracker>().Load();
        var png = Win32.ExtractIconPng(Path.Combine(AppContext.BaseDirectory, "Assets", "XTools.ico"), 64);
        if (png is not null)
        {
            _icon = ImageDecoder.Decode(png);
            IconSource = "data:image/png;base64," + Convert.ToBase64String(png);
        }
        _dispatcher.Post(Start);
    }

    private async void Start()
    {
        try
        {
            var manifest = JsonSerializer.Deserialize<PluginManifest>(
                await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "builtin.json")));
            var validated = ManifestValidator.Validate(manifest, AppContext.BaseDirectory, AppInfo.HostSemVer);
            if (!validated.IsValid || validated.Descriptor is null)
                throw new InvalidDataException(string.Join(", ", validated.Errors));
            await Plugins.RegisterBuiltinAsync(validated.Descriptor,
                new BuiltinPlugin(() => _dispatcher.Post(OpenSettings), History));
            await Plugins.InitializeAsync();
            Model.Actions = this;
            await Model.InitializeAsync();
            _view = new Views.LauncherView { App = this };
            _launcher = new Window(new WindowOptions
            {
                Title = "XTools", Size = new Size(WindowService.MinWidth, WindowService.MinHeight), Icon = _icon,
                ShowInTaskbar = false, Topmost = true, Resizable = false,
                TransparentBackground = true, Decorations = WindowDecorations.None
            }) { Content = _view };
            Platform.Screens.Changed += RequestLauncherResize;
            _launcher.PositionChanged += window =>
            {
                if (window.CurrentScreen is { } screen && screen.WorkingArea != _launcherWorkArea)
                    RequestLauncherResize();
            };
            _launcher.Deactivated += _ =>
            {
                if (!_exiting && capture is null && Settings.Snapshot().HideOnDeactivate) Hide(false);
            };
            _launcher.ClosingRequested += e =>
            {
                if (!_exiting && !e.IsProgrammatic) { e.Cancel = true; Hide(); }
            };
            Dialogs = new DesktopDialogs(this, _launcher, () => _preferences, _icon);
            _layouts = new LauncherLayoutController(Model, Plugins, _view, _dispatcher, this,
                Loggers.CreateLogger<LauncherLayoutController>());
            _commandHotkeys = new CommandHotkeyController(Plugins, Model, _layouts,
                () => Show(false), Loggers.CreateLogger<HotkeyService>());
            _commandHotkeys.Start(TryCaptureHotkey);
            Plugins.CommandsChanged += OnPluginCommandsChanged;
            _appliedSettings = Settings.Snapshot();
            Settings.Changed += PreferencesChanged;
            _shortcut = new(Platform.HotKeys, () => _dispatcher.Post(() =>
            {
                if (!TryCaptureHotkey(CurrentHotkey)) Toggle();
            }));
            Hotkey = new(_shortcut, Settings, _ => ShortcutError = null);
            if (capture is not null)
            {
                await CaptureAsync(capture);
                return;
            }
            _sequence = Win32.GetClipboardSequenceNumber();
            History.Start();
            _shortcut.TryApply(Settings.Snapshot().Hotkey, out var error);
            ShortcutError = error;
            SyncCommandHotkeys();
            CreateTray();
            instance?.StartListening(() => _dispatcher.Post(() => Show(false)));
            if (!Settings.Snapshot().WelcomeShown) Welcome();
            else if (error is not null) OpenSettings();
        }
        catch (Exception ex)
        {
            Service<ILogger<LauncherApplication>>().LogError(ex, "Desktop startup failed");
            Lifetime!.Shutdown(1);
        }
    }

    private void CreateTray()
    {
        _tray = Platform.Tray.Create();
        _tray.Icon = _icon;
        _tray.Clicked += Toggle;
        RefreshTray();
        _tray.IsVisible = true;
    }

    private void RefreshTray()
    {
        if (_tray is null) return;
        _tray.ToolTip = string.Format(Strings.tray_tooltip.CurrentValue, Settings.Snapshot().Hotkey);
        _tray.Menu = new NativeMenu
        {
            Items =
            {
                new NativeMenuItem(Strings.tray_show.CurrentValue, () => Show(false)),
                new NativeMenuItem(Strings.tray_settings.CurrentValue, OpenSettings),
                NativeMenuItem.Separator(),
                new NativeMenuItem(Strings.tray_exit.CurrentValue, Quit)
            }
        };
    }

    internal Task CloseLayoutAsync(bool restoreText, bool refresh) =>
        _layouts.CloseAsync(restoreText, refresh);

    private void SyncCommandHotkeys() => _commandHotkeys.Synchronize(Settings.Snapshot());

    private void OnPluginCommandsChanged(object? sender, EventArgs e)
    {
        if (_exiting) return;
        if (!_dispatcher.CheckAccess()) { _dispatcher.Post(() => OnPluginCommandsChanged(sender, e)); return; }
        SyncCommandHotkeys();
        Model.RefreshLocalization();
    }

    internal bool TryCaptureHotkey(string gesture) =>
        _preferences is { IsVisible: true } && _preferences.Content is Views.SettingsView view && view.TryCaptureGesture(gesture);

    private void PreferencesChanged(object? sender, EventArgs e)
    {
        if (!_dispatcher.CheckAccess()) { _dispatcher.Post(() => PreferencesChanged(sender, e)); return; }
        var previous = _appliedSettings;
        var options = Settings.Snapshot();
        _appliedSettings = options;
        var languageChanged = LocalizationHost.Apply(options.Language);
        if (languageChanged)
        {
            Plugins.RefreshLocalization();
            if (_preferences is not null) _preferences.Title = Strings.settings_title.CurrentValue;
        }
        if (languageChanged || previous.Hotkey != options.Hotkey) RefreshTray();
        if (previous.CommandHotkeys.Count != options.CommandHotkeys.Count ||
            previous.CommandHotkeys.Any(pair => options.CommandHotkeys.GetValueOrDefault(pair.Key) != pair.Value))
            SyncCommandHotkeys();

        var themeChanged = previous.Theme != options.Theme || previous.ThemeColor != options.ThemeColor;
        if (_launcher.IsVisible && (themeChanged || previous.LauncherOpacity != options.LauncherOpacity))
            DesktopTheme.Apply(_launcher, options);
        if (themeChanged)
        {
            if (_preferences is { IsVisible: true }) DesktopTheme.Apply(_preferences, options);
            if (_welcome is { IsVisible: true }) DesktopTheme.Apply(_welcome, options);
            Dialogs.ApplyTheme(options);
        }
        if (_launcher.IsVisible) _view.RefreshFromHost();
        (_preferences?.Content as Views.SettingsView)?.RefreshFromHost();
    }

    internal void Toggle()
    {
        if (_launcher.IsVisible) Hide();
        else Show(true);
    }

    private async void Show(bool autoPaste)
    {
        var generation = ++_generation;
        if (!_launcher.IsVisible)
        {
            _previous = Win32.GetForegroundWindow();
            Service<MemoryOptimizer>().OnWindowShown();
            Model.RestoreIdleResources();
            Layout(true);
            _launcher.Show();
            DesktopTheme.Apply(_launcher, Settings.Snapshot());
        }
        _launcher.BringToFront();
        _launcher.Activate();
        _dispatcher.Post(() => _view.FocusSearch(true));
        var mode = Settings.Snapshot().AutoPasteMode;
        if (!autoPaste || mode == AutoPasteModes.Off || _sequence == Win32.GetClipboardSequenceNumber()) return;
        var previous = Model.QueryText;
        var input = await Clipboard.TryCreateInputAsync("");
        if (mode == AutoPasteModes.Media && input is { IsTextOnly: true }) return;
        if (input is null && mode == AutoPasteModes.All && await Clipboard.GetTextAsync() is { Length: > 0 } text)
            input = LauncherInput.FromText(text);
        if (input is not null && generation == _generation && Model.QueryText == previous)
            await Model.AddPastedInputAsync(input);
    }

    internal void Hide(bool restore = true)
    {
        if (!_launcher.IsVisible) return;
        _generation++;
        _sequence = Win32.GetClipboardSequenceNumber();
        _launcher.Hide();
        Service<MemoryOptimizer>().OnWindowHidden();
        if (restore && Win32.IsWindow(_previous)) Win32.SetForegroundWindow(_previous);
        ReleaseWhenIdle(_generation);
    }

    private async void ReleaseWhenIdle(int generation)
    {
        await Task.Delay(TimeSpan.FromSeconds(30));
        if (!_exiting && generation == _generation && !_launcher.IsVisible && _preferences is null) Model.ReleaseIdleResources();
    }

    internal void RequestLauncherResize()
    {
        // 在本轮布局结束后调整原生窗口，合并同一帧内的多次测量。
        // Coalesce measurements and resize outside the current layout pass.
        if (_resizePending || _launcher is not { IsVisible: true } || _exiting) return;
        _resizePending = true;
        _dispatcher.Post(() =>
        {
            _resizePending = false;
            if (!_exiting && _launcher.IsVisible) Layout();
        });
    }

    private void Layout(bool reposition = false)
    {
        var screens = Platform.Screens;
        var screen = _launcher.CurrentScreen;
        if (reposition)
        {
            var (x, y) = Win32.GetCursorPosition();
            screen = screens.All.FirstOrDefault(s =>
                s.Bounds.Contains(new Point((float)(x / s.Scaling), (float)(y / s.Scaling))));
        }
        screen ??= screens.Primary;
        var area = screen.WorkingArea;
        _launcherWorkArea = area;
        var size = WindowService.FitLauncher(_view.DesiredSize, area.Size, Model.IsLayoutOpen);
        if (_launcher.ClientSize != size) _launcher.Resize(size);
        if (reposition)
        {
            var pos = LauncherPlacement.Compute(area.X, area.Y, area.Width, area.Height, 1, size.Width, size.Height);
            _launcher.Position = new Point(pos.X, pos.Y);
        }
        else _launcher.EnsureOnScreen(screen);
    }

    internal void LogLayoutFailure(ILayout layout, string operation, Exception error) =>
        Service<ILogger<LauncherApplication>>().LogWarning(error,
            "Plugin layout {Layout} failed during {Operation}", layout.GetType().FullName, operation);

    public void ShowToast(string message) => _view.Toast(message);

    public Task ApplyActionAsync(CommandAction? action) =>
        WindowService.DispatchAsync(action, () => { Hide(); Model.ClearAll(); }, ShowToast,
            _previous, () => !_exiting && !_launcher.IsVisible, Service<ILogger<LauncherApplication>>());

    internal void OpenSettings() => OpenSettings(null);

    internal void OpenSettings(string? page)
    {
        Hide(false);
        if (_preferences is null)
        {
            _preferences = new Window(new WindowOptions
            {
                Title = Strings.settings_title.CurrentValue, Icon = _icon, Size = new Size(1000, 780),
                MinWidth = 800, MinHeight = 500, Backdrop = WindowBackdrop.Mica,
                Decorations = WindowDecorations.ExtendClientArea, StartupLocation = WindowStartupLocation.CenterScreen
            }) { Content = new Views.SettingsView { App = this } };
            _preferences.Closed += _ => _preferences = null;
            _preferences.Show();
            DesktopTheme.Apply(_preferences, Settings.Snapshot());
        }
        if (page is not null) (_preferences.Content as Views.SettingsView)?.Navigate(page);
        _preferences.BringToFront();
        _preferences.Activate();
    }

    private void Welcome()
    {
        _welcome = new Window(new WindowOptions
        {
            Title = Strings.welcome_title.CurrentValue, ShowInTaskbar = false, Icon = _icon, Size = new Size(556, 580), Resizable = false, Decorations = WindowDecorations.ExtendClientArea, Backdrop = WindowBackdrop.None,
            StartupLocation = WindowStartupLocation.CenterScreen
        }) { Content = new Views.WelcomeView { App = this, Start = () => Show(false) } };
        _welcome.Closed += _ => _welcome = null;
        _welcome.Show();
        DesktopTheme.Apply(_welcome, Settings.Snapshot());
        if (capture is null) Settings.Update(s => s.WelcomeShown = true);
    }

    internal async void Quit()
    {
        if (_exiting) return;
        _exiting = true;
        try
        {
            if (_layouts is not null) await _layouts.StopAsync();
            // Keep the UI loop alive for ClosingSettings, including asynchronous page disposal.
            if (_host is not null) await Plugins.DisposeAsync();
        }
        catch (Exception ex)
        {
            Serilog.Log.Error(ex, "Plugin shutdown failed");
        }
        finally { Lifetime!.Shutdown(); }
    }

    public override void OnExit(int exitCode)
    {
        _exiting = true;
        Platform.Screens.Changed -= RequestLauncherResize;
        Dialogs?.CloseAll();
        _tray?.Dispose();
        _shortcut?.Dispose();
        _commandHotkeys?.Dispose();
        if (_host is not null)
        {
            Plugins.CommandsChanged -= OnPluginCommandsChanged;
            // OnExit can also be entered directly by the platform after the UI loop has stopped.
            if (_layouts is not null) _ = _layouts.StopAsync();
            Settings.Changed -= PreferencesChanged;
            if (_host is IAsyncDisposable asyncHost) asyncHost.DisposeAsync().AsTask().GetAwaiter().GetResult();
            else _host.Dispose();
        }
        _icon?.Dispose();
        base.OnExit(exitCode);
    }
}
