using System.Diagnostics;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using XTools.Builtin;
using XTools.Core;
using XTools.Core.Manifest;
using XTools.Core.Plugins;
using XTools.Core.Settings;
using XTools.Core.Usage;
using XTools.Hosting;
using XTools.Localization;
using XTools.Platform;

namespace XTools;

/// <summary>
/// 应用入口。负责单实例、宿主、主窗口、托盘与内置扩展。
/// Application entry point. Owns the single instance, host, main window, tray, and built-in plugins.
/// </summary>
public partial class App : Application
{
    private IHost? _host;
    private SingleInstance? _singleInstance;
    private MainWindow? _window;
    private AppPaths? _paths;
    private SettingsService? _settings;
    private UsageTracker? _usage;
    private PluginManager? _plugins;
    private IClassicDesktopStyleApplicationLifetime? _desktop;
    private bool _shuttingDown;

    /// <inheritdoc />
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    /// <inheritdoc />
    public override async void OnFrameworkInitializationCompleted()
    {
        base.OnFrameworkInitializationCompleted();

        if (ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime desktop)
        {
            return;
        }

        _desktop = desktop;
        desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        Window.WindowOpenedEvent.AddClassHandler<Window>(static (window, _) => ImeCommitFilter.Attach(window));

        try
        {
            await StartAsync(desktop).ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            TryLog(ex, "启动失败");
            await ShutdownAsync().ConfigureAwait(true);
        }
    }

    private async Task StartAsync(IClassicDesktopStyleApplicationLifetime desktop)
    {
        var startup = Stopwatch.StartNew();
        var arguments = Environment.GetCommandLineArgs();
        var diagnostics = HasDiagnosticArguments(arguments);

        // 诊断参数优先于单实例判断：否则已有实例会让 --memory-probe 等静默失效。
        // Diagnostic arguments take precedence over the single-instance check; otherwise a running instance would silently swallow --memory-probe and the like.
        if (!diagnostics)
        {
            _singleInstance = new SingleInstance(AppInfo.InstanceMutexName, AppInfo.ShowEventName);
            if (!_singleInstance.IsFirstInstance)
            {
                _singleInstance.SignalFirstInstance();
                _singleInstance.Dispose();
                _singleInstance = null;
                Environment.Exit(0);
                return;
            }
        }

        _paths = new AppPaths();
        _paths.EnsureCreated();
        CleanupPasteFolder(_paths);

        _host = AppHost.Create(_paths);
        _settings = _host.Services.GetRequiredService<SettingsService>();
        _settings.Load();

        // 在创建任何窗口之前应用已保存的主题偏好，避免先以系统主题绘制再闪一下。
        // Apply the saved theme preference before any window is created so the UI is not painted with the system
        // theme first and then re-themed.
        Platform.LocalizationHost.Initialize(_settings.Snapshot().Language);
        ThemeService.Apply(AppThemeModes.Parse(_settings.Snapshot().Theme));
        ThemeService.ApplyAccent(_settings.Snapshot().ThemeColor);
        _usage = _host.Services.GetRequiredService<UsageTracker>();
        _usage.Load();
        _plugins = _host.Services.GetRequiredService<PluginManager>();

        _window = _host.Services.GetRequiredService<MainWindow>();

        await _window.InitializeAsync().ConfigureAwait(true);
        _host.Services.GetRequiredService<ClipboardHistoryService>().Start();

        // 首次启动欢迎页：诊断/截图模式不显示，避免干扰自动化。
        // First-run welcome: skipped in diagnostics/capture modes so automation is not disturbed.
        var captureMode =
            !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("XTOOLS_UI_QUERY"))
            || !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("XTOOLS_UI_CAPTURE"));
        if (!diagnostics && !captureMode)
        {
            _window.ShowWelcomeIfNeeded();
        }

        // 延后到下一次调度器循环再登记主窗口：Avalonia 在启动完成时会自动显示已登记的 MainWindow，
        // 过早登记会让启动器在托盘常驻状态下可见并抢走焦点。主窗口的显示/隐藏由 WindowService 管理。
        // Defer registration to the next dispatcher turn: Avalonia automatically shows a registered MainWindow when
        // startup completes, which would leave the launcher visible and steal focus. WindowService owns show/hide.
        Avalonia.Threading.Dispatcher.UIThread.Post(
            () => desktop.MainWindow = _window,
            Avalonia.Threading.DispatcherPriority.Background);
        _host.Services.GetRequiredService<ILogger<App>>()
            .LogInformation("启动：窗口与热键就绪，耗时 {ElapsedMs:0} 毫秒。", startup.Elapsed.TotalMilliseconds);

        if (_singleInstance is not null)
        {
            _singleInstance.StartListening(
                () => Avalonia.Threading.Dispatcher.UIThread.Post(() => _window?.ShowFromExternal()));
        }

        var settingsSmokeIndex = Array.IndexOf(arguments, "--settings-smoke");
        if (settingsSmokeIndex >= 0 && settingsSmokeIndex + 1 < arguments.Length)
        {
            await Task.Run(() => _plugins.InitializeAsync()).ConfigureAwait(true);
            await _window.RunSettingsSmokeAsync(arguments[settingsSmokeIndex + 1]).ConfigureAwait(true);
            ForceExit();
            return;
        }

        var memoryIndex = Array.IndexOf(arguments, "--memory-probe");
        if (memoryIndex >= 0 && memoryIndex + 1 < arguments.Length)
        {
            await Task.Run(() => _plugins.InitializeAsync()).ConfigureAwait(true);
            await _window.RunMemoryProbeAsync(arguments[memoryIndex + 1]).ConfigureAwait(true);
            ForceExit();
            return;
        }

        var smokeIndex = Array.IndexOf(arguments, "--plugin-smoke");
        if (smokeIndex >= 0 && smokeIndex + 2 < arguments.Length)
        {
            await RegisterBuiltinAsync(_plugins).ConfigureAwait(true);
            await _window.RunPluginSmokeAsync(arguments[smokeIndex + 1], arguments[smokeIndex + 2]).ConfigureAwait(true);
            ForceExit();
            return;
        }

        var probeIndex = Array.IndexOf(arguments, "--unload-probe");
        if (probeIndex >= 0 && probeIndex + 1 < arguments.Length)
        {
            await _window.RunUnloadProbeAsync(
                Path.Combine(AppContext.BaseDirectory, "Probes"),
                arguments[probeIndex + 1]).ConfigureAwait(true);
            ForceExit();
            return;
        }

        var readmeIndex = Array.IndexOf(arguments, "--readme-probe");
        if (readmeIndex >= 0 && readmeIndex + 2 < arguments.Length)
        {
            await _window.RunReadmeProbeAsync(arguments[readmeIndex + 1], arguments[readmeIndex + 2])
                .ConfigureAwait(true);
            ForceExit();
            return;
        }

        var welcomeIndex = Array.IndexOf(arguments, "--welcome-probe");
        if (welcomeIndex >= 0 && welcomeIndex + 1 < arguments.Length)
        {
            await _window.RunWelcomeProbeAsync(arguments[welcomeIndex + 1]).ConfigureAwait(true);
            ForceExit();
            return;
        }

        var idleIndex = Array.IndexOf(arguments, "--idle-probe");
        if (idleIndex >= 0 && idleIndex + 1 < arguments.Length)
        {
            await Task.Run(() => _plugins.InitializeAsync()).ConfigureAwait(true);
            await _window.RunIdleProbeAsync(arguments[idleIndex + 1]).ConfigureAwait(true);
            ForceExit();
            return;
        }

        var hotkeyIndex = Array.IndexOf(arguments, "--hotkey-probe");
        if (hotkeyIndex >= 0 && hotkeyIndex + 2 < arguments.Length)
        {
            File.WriteAllText(arguments[hotkeyIndex + 2], _window.RunHotkeyProbe(arguments[hotkeyIndex + 1]));
            await _settings.FlushAsync().ConfigureAwait(true);
            ForceExit();
            return;
        }

        _ = InitializePluginsAsync(_plugins);
    }

    private static bool HasDiagnosticArguments(string[] arguments) =>
        arguments.Contains("--memory-probe", StringComparer.Ordinal) ||
        arguments.Contains("--idle-probe", StringComparer.Ordinal) ||
        arguments.Contains("--welcome-probe", StringComparer.Ordinal) ||
        arguments.Contains("--hotkey-probe", StringComparer.Ordinal) ||
        arguments.Contains("--plugin-smoke", StringComparer.Ordinal) ||
        arguments.Contains("--unload-probe", StringComparer.Ordinal) ||
        arguments.Contains("--readme-probe", StringComparer.Ordinal) ||
        arguments.Contains("--settings-smoke", StringComparer.Ordinal);

    private async Task InitializePluginsAsync(PluginManager manager)
    {
        var stopwatch = Stopwatch.StartNew();
        try
        {
            await Task.Run(() => manager.InitializeAsync()).ConfigureAwait(true);
            await RegisterBuiltinAsync(manager).ConfigureAwait(true);
            if (_window is not null)
            {
                await _window.RunStartupDiagnosticsAsync().ConfigureAwait(true);
            }

            // 截图模式完成截图后直接结束进程：自动化不需要再手工关掉常驻的启动器。
            // Exit after a capture-mode screenshot finishes so automation does not have to kill the resident launcher.
            if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("XTOOLS_UI_CAPTURE")))
            {
                ForceExit();
                return;
            }

            _host?.Services.GetRequiredService<ILogger<App>>()
                .LogInformation("启动：插件加载完成，耗时 {ElapsedMs:0} 毫秒。", stopwatch.Elapsed.TotalMilliseconds);

            // 字体回退会短暂加载大块字体表；启动稳定后做一次非阻塞 GC，释放已经不可达的块。
            // Font fallback briefly loads large font tables; once startup settles, run a non-blocking GC to release the now-unreachable blocks.
            _ = Task.Run(async () =>
            {
                await Task.Delay(TimeSpan.FromSeconds(6)).ConfigureAwait(false);
                MemoryOptimizer.TrimManagedHeapOnce();
            });
        }
        catch (Exception ex)
        {
            TryLog(ex, "加载扩展失败");
        }
    }

    private async Task RegisterBuiltinAsync(PluginManager manager)
    {
        var manifestPath = Path.Combine(AppContext.BaseDirectory, "builtin.json");
        if (!File.Exists(manifestPath))
        {
            TryLog(null, "找不到 builtin.json，跳过内置扩展注册");
            return;
        }

        var json = await File.ReadAllTextAsync(manifestPath).ConfigureAwait(true);
        PluginManifest? manifest;
        try
        {
            manifest = JsonSerializer.Deserialize<PluginManifest>(json);
        }
        catch (JsonException ex)
        {
            TryLog(ex, "内置扩展清单解析失败");
            return;
        }

        var result = ManifestValidator.Validate(manifest, AppContext.BaseDirectory, AppInfo.HostSemVer);
        if (!result.IsValid || result.Descriptor is null)
        {
            TryLog(null, "内置扩展清单校验失败：" + string.Join(LocalizationText.SentenceSeparator, result.Errors));
            return;
        }

        var plugin = new BuiltinPlugin(
            () => _window?.OpenSettingsFromHost(),
            _host?.Services.GetService<ClipboardHistoryService>());
        await manager.RegisterBuiltinAsync(result.Descriptor, plugin).ConfigureAwait(true);
    }

    private void TryLog(Exception? exception, string message)
    {
        try
        {
            _host?.Services.GetService<ILogger<App>>()?.LogError(exception, "{Message}", message);
        }
        catch (Exception)
        {
            Debug.WriteLine(message + " " + exception);
        }
    }

    /// <summary>
    /// 按依赖顺序关闭：窗口/托盘/热键 → 插件 → 使用统计/设置 → 宿主 → 单实例。
    /// 关闭完成后由 Avalonia 退出进程，不再使用 <c>Process.Kill</c>。
    /// Shuts down in dependency order: window/tray/hotkeys -> plugins -> usage/settings -> host -> single instance.
    /// Once disposal completes, Avalonia exits the process; <c>Process.Kill</c> is no longer used.
    /// </summary>
    public async Task ShutdownAsync()
    {
        if (_shuttingDown)
        {
            return;
        }

        _shuttingDown = true;

        async Task DisposeServiceAsync(IAsyncDisposable service)
        {
            try
            {
                await service.DisposeAsync().ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                // A failed flush must not prevent other services from saving their data.
                TryLog(ex, $"退出时释放 {service.GetType().Name} 失败");
            }
        }

        try
        {
            _window?.PrepareForExit();
            if (_host?.Services.GetService<ClipboardHistoryService>() is { } clipboardHistory)
            {
                await DisposeServiceAsync(clipboardHistory).ConfigureAwait(false);
            }

            if (_plugins is not null)
            {
                await DisposeServiceAsync(_plugins).ConfigureAwait(false);
            }

            if (_usage is not null)
            {
                await DisposeServiceAsync(_usage).ConfigureAwait(false);
            }

            if (_settings is not null)
            {
                await DisposeServiceAsync(_settings).ConfigureAwait(false);
            }

            if (_host is not null)
            {
                if (_host.Services.GetService<AppShortcutIndex>() is { } shortcuts)
                {
                    shortcuts.Dispose();
                }

                if (_host.Services.GetService<MemoryOptimizer>() is { } memory)
                {
                    memory.Dispose();
                }

                if (_host is IAsyncDisposable asyncHost)
                {
                    await asyncHost.DisposeAsync().ConfigureAwait(false);
                }
                else
                {
                    _host.Dispose();
                }
            }
        }
        catch (Exception ex)
        {
            TryLog(ex, "退出时释放资源失败");
        }
        finally
        {
            _singleInstance?.Dispose();
            _singleInstance = null;

            if (_paths is not null)
            {
                CleanupPasteFolder(_paths);
            }

            // 关闭必须在 UI 线程执行；ShutdownAsync 后半段可能在线程池继续。
            // Shutdown must run on the UI thread; the later half of ShutdownAsync may continue on the thread pool.
            if (Avalonia.Threading.Dispatcher.UIThread.CheckAccess())
            {
                _desktop?.Shutdown();
            }
            else
            {
                Avalonia.Threading.Dispatcher.UIThread.Post(() => _desktop?.Shutdown());
            }
        }
    }

    private static void ForceExit()
    {
        // 诊断模式不依赖窗口关闭流程，直接终止进程。
        // Diagnostic mode bypasses the window shutdown flow and terminates the process directly.
        Environment.Exit(0);
    }

    private static void CleanupPasteFolder(AppPaths paths)
    {
        try
        {
            // 旧版本会把粘贴图片写到 temp\paste；启动/退出时清理遗留文件，新版本不再落盘。
            // Older versions wrote pasted images to temp\paste; leftover files are cleaned up on startup and exit, and the current version no longer writes to disk.
            if (Directory.Exists(paths.TempPasteDirectory))
            {
                Directory.Delete(paths.TempPasteDirectory, recursive: true);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Debug.WriteLine(ex);
        }
    }
}
