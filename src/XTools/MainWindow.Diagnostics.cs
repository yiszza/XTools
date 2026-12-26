using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Microsoft.Extensions.Logging;
using XTools.Contracts;
using XTools.Core.Plugins;
using XTools.Core.Search;
using XTools.Platform;
using XTools.ViewModels;
using XTools.Views.Main;
using XTools.Views.Settings;

namespace XTools;

/// <summary>
/// 主窗口的开发期诊断、冒烟与截图脚本，不参与正常启动路径。
/// Development-time diagnostics, smoke tests, and screenshot scripts for the main window; not part of the normal startup path.
/// </summary>
public partial class MainWindow
{
    /// <summary>
    /// 诊断：验证“隐藏到托盘后释放界面集合与图标缓存”这条链路确实执行。
    /// 显示窗口让首页图标加载完，再隐藏，读取集合与缓存计数；二者都应归零。
    /// Diagnostic: verifies that hiding to the tray actually releases the UI collections and the icon cache.
    /// It shows the window so home icons load, hides it, then reads the collection and cache counts; both should be zero.
    /// </summary>
    /// <param name="reportPath">
    /// 报告文件路径。
    /// The report file path.
    /// </param>
    /// <returns>
    /// 表示诊断完成的任务。
    /// A task that represents diagnostic completion.
    /// </returns>
    public async Task RunIdleProbeAsync(string reportPath)
    {
        var lines = new List<string>
        {
            "XTools 空闲释放探针",
            $"时间：{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss}",
            "口径：隐藏到托盘后，结果/命令条/首页/输入块集合应清空，图标缓存应归零。",
            string.Empty,
        };

        ShowWindow();
        await Task.Delay(1800).ConfigureAwait(true);
        var shownCache = _icons.CacheCount;
        lines.Add(MemoryOptimizer.Capture().Format("A 显示中"));
        lines.Add(
            $"   集合：结果行 {_viewModel.ResultRows.Count}，命令条 {_viewModel.CommandItems.Count}，" +
            $"首页 {_viewModel.RecentItems.Count}；图标缓存 {shownCache} 项");

        HideWindow();
        await Task.Delay(600).ConfigureAwait(true);
        var hotCache = _icons.CacheCount;
        var hotHome = _viewModel.RecentItems.Count;
        lines.Add($"B 隐藏 0.6 秒（热路径，未到 {IdleReleaseDelayMilliseconds / 1000} 秒）");
        lines.Add($"   集合：首页 {hotHome}；图标缓存 {hotCache} 项（应保持不变）");

        await Task.Delay(IdleReleaseDelayMilliseconds + 400).ConfigureAwait(true);
        var hiddenCache = _icons.CacheCount;
        var hiddenRows = _viewModel.ResultRows.Count;
        var hiddenStrip = _viewModel.CommandItems.Count;
        var hiddenHome = _viewModel.RecentItems.Count;
        lines.Add(MemoryOptimizer.Capture().Format("C 空闲释放后"));
        lines.Add($"   集合：结果行 {hiddenRows}，命令条 {hiddenStrip}，首页 {hiddenHome}；图标缓存 {hiddenCache} 项");

        var hotPathKept = hotCache == shownCache && hotHome > 0;
        var released = hiddenCache == 0 && hiddenRows == 0 && hiddenStrip == 0 && hiddenHome == 0;
        lines.Add(string.Empty);
        lines.Add(hotPathKept ? "热路径：通过（隐藏未满阈值时保留集合）" : "热路径：失败（隐藏后立刻丢弃了集合）");
        lines.Add(released ? "结论：通过（空闲后集合与图标缓存已释放）" : "结论：失败（空闲后仍有集合或图标缓存驻留）");

        // 恢复显示，避免探针把应用留在“已释放”状态影响后续截图；顺便量一次“释放后重新显示”的耗时。
        // Show again so the probe does not leave the app in the released state for later captures, and record how long
        // the rebuild-after-release path takes.
        var stopwatch = System.Diagnostics.Stopwatch.StartNew();
        ShowWindow();
        lines.Add($"C 重新显示（重建集合）{stopwatch.Elapsed.TotalMilliseconds:0.0} 毫秒");
        await Task.Delay(400).ConfigureAwait(true);

        var fullPath = Path.GetFullPath(reportPath);
        var directory = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        File.WriteAllLines(fullPath, lines);
        _logger.LogInformation("空闲释放探针已写入 {Path}", fullPath);
    }

    /// <summary>
    /// 开发期诊断：按环境变量设置查询并截图。
    /// Development diagnostic: sets the query from environment variables and captures a screenshot.
    /// </summary>
    /// <returns>
    /// 表示诊断完成的任务。
    /// A task that represents diagnostic completion.
    /// </returns>
    public async Task RunStartupDiagnosticsAsync()
    {
        ApplyDiagnosticTheme();

        var query = Environment.GetEnvironmentVariable("XTOOLS_UI_QUERY");
        if (!string.IsNullOrEmpty(query))
        {
            _viewModel.QueryText = query;
            SearchBar.FocusSearchBox(selectAll: false);
            await Task.Delay(800).ConfigureAwait(true);
        }

        var capturePath = Environment.GetEnvironmentVariable("XTOOLS_UI_CAPTURE");
        if (string.IsNullOrEmpty(capturePath))
        {
            return;
        }

        ShowWindow();
        SearchBar.FocusSearchBox(selectAll: false);
        await Task.Delay(1000).ConfigureAwait(true);
        ApplyThemeAppearance();
        var original = Surface.Background;
        try
        {
            var dark = ActualThemeVariant == Avalonia.Styling.ThemeVariant.Dark;
            Surface.Background = new SolidColorBrush(Color.Parse(dark ? "#202020" : "#F3F3F3"));
            await Task.Delay(200).ConfigureAwait(true);
            await UiCapture.CaptureAsync(Surface, capturePath).ConfigureAwait(true);
            _logger.LogInformation("界面截图已保存：{Path}", capturePath);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "界面截图失败。");
        }
        finally
        {
            Surface.Background = original;
        }
    }

    /// <summary>
    /// 安装一个扩展并做搜索、布局、卸载的冒烟测试。
    /// Installs a plugin and smoke-tests search, layout, and uninstall.
    /// </summary>
    /// <param name="pluginFolder">
    /// 扩展文件夹。
    /// The plugin folder.
    /// </param>
    /// <param name="reportPath">
    /// 报告输出路径。
    /// The report output path.
    /// </param>
    /// <returns>
    /// 表示测试完成的任务。
    /// A task that represents test completion.
    /// </returns>
    public async Task RunPluginSmokeAsync(string pluginFolder, string reportPath)
    {
        var lines = new List<string>();
        try
        {
            var install = await _plugins.InstallLocalAsync(pluginFolder).ConfigureAwait(true);
            lines.Add("安装：" + install.Message);
            if (!install.Success || install.PluginId is null)
            {
                File.WriteAllText(reportPath, string.Join(Environment.NewLine, lines) + Environment.NewLine);
                return;
            }

            var id = install.PluginId;
            foreach (var query in new[] { "sjc", "sjcgj", "时间戳工具", "shijianchuo", "时间戳z", "1+1", "nzgj" })
            {
                var (commands, groups) = await _viewModel.DiagnosticSearchAsync(query).ConfigureAwait(true);
                lines.Add($"{query} => 命令：[{string.Join("、", commands)}]　分组：[{string.Join("、", groups)}]");
            }

            var uiEntry = _plugins.Commands.FirstOrDefault(
                command => command.PluginId == id && command.ReturnType == CommandReturnType.Ui);
            if (uiEntry is not null)
            {
                var smokeInput = Environment.GetEnvironmentVariable("XTOOLS_SMOKE_INPUT");
                if (string.IsNullOrWhiteSpace(smokeInput))
                {
                    smokeInput = "1700000000";
                }

                using var cancellation = new CancellationTokenSource();
                var context = new LayoutContext(this, uiEntry, cancellation.Token);
                var layout = _plugins.CreateLayout(uiEntry, context, LauncherInput.FromText(smokeInput));
                if (layout is null)
                {
                    lines.Add("布局：返回 null");
                }
                else
                {
                    _layoutSession = new LayoutSession(uiEntry, layout, context, cancellation);
                    _viewModel.BeginLayout(uiEntry, layout);
                    LayoutHost.Mount(layout.Root);
                    layout.OnSearchTextChanged(smokeInput);
                    FitLayout(layout, animate: false);
                    ShowWindow();
                    await Task.Delay(500).ConfigureAwait(true);

                    var capture = Environment.GetEnvironmentVariable("XTOOLS_UI_CAPTURE");
                    if (!string.IsNullOrEmpty(capture))
                    {
                        var dark = ActualThemeVariant == Avalonia.Styling.ThemeVariant.Dark;
                        var original = Surface.Background;
                        Surface.Background = new SolidColorBrush(Color.Parse(dark ? "#202020" : "#F3F3F3"));
                        await UiCapture.CaptureAsync(Surface, capture).ConfigureAwait(true);
                        Surface.Background = original;
                    }

                    lines.Add("布局：挂载并更新成功");
                    await CloseLayoutAsync(restoreText: true, refresh: false).ConfigureAwait(true);
                    layout = null!;
                    context = null!;
                }
            }

            await _plugins.DisableAsync(id).ConfigureAwait(true);
            lines.Add("卸载：" + (_plugins.GetPluginInfo(id)?.LastUnloadResult ?? "未知"));
            await _plugins.UninstallAsync(id).ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            lines.Add("异常：" + ex.GetBaseException().Message);
        }

        File.WriteAllText(reportPath, string.Join(Environment.NewLine, lines) + Environment.NewLine);
    }

    /// <summary>
    /// M1 技术验证：安装探针、调用命令、挂载布局、卸载并记录结果。
    /// M1 technical verification: install probes, invoke commands, mount layouts, uninstall, and record the results.
    /// </summary>
    /// <param name="probeRoot">
    /// 探针目录。
    /// The probe directory.
    /// </param>
    /// <param name="reportPath">
    /// 报告路径。
    /// The report path.
    /// </param>
    /// <returns>
    /// 表示验证完成的任务。
    /// A task that represents verification completion.
    /// </returns>
    public async Task RunUnloadProbeAsync(string probeRoot, string reportPath)
    {
        var lines = new List<string>();
        if (!Directory.Exists(probeRoot))
        {
            File.WriteAllText(reportPath, "探针目录不存在：" + probeRoot);
            return;
        }

        foreach (var folder in Directory.GetDirectories(probeRoot).OrderBy(static path => path, StringComparer.Ordinal))
        {
            var name = Path.GetFileName(folder);
            try
            {
                var install = await _plugins.InstallLocalAsync(folder).ConfigureAwait(true);
                if (!install.Success || install.PluginId is null)
                {
                    lines.Add($"{name}: 安装失败：{install.Message}");
                    continue;
                }

                var id = install.PluginId;
                var input = LauncherInput.FromText("probe");

                var actionEntry = _plugins.Commands.FirstOrDefault(
                    entry => entry.PluginId == id && entry.ReturnType == CommandReturnType.Action);
                if (actionEntry is not null)
                {
                    var action = await _plugins
                        .ExecuteActionAsync(actionEntry, input, AvaloniaUiDispatcher.Instance, CancellationToken.None)
                        .ConfigureAwait(true);
                    lines.Add($"{name}: 动作命令返回 {action?.GetType().Name ?? "null"}");
                }

                var resultsEntry = _plugins.Commands.FirstOrDefault(
                    entry => entry.PluginId == id && entry.ReturnType == CommandReturnType.Results);
                if (resultsEntry is not null)
                {
                    var items = await _plugins.QueryAsync(resultsEntry, input, AvaloniaUiDispatcher.Instance, CancellationToken.None)
                        .ConfigureAwait(true);
                    lines.Add($"{name}: 结果命令返回 {items.Count} 项");
                }

                var uiEntry = _plugins.Commands.FirstOrDefault(
                    entry => entry.PluginId == id && entry.ReturnType == CommandReturnType.Ui);
                if (uiEntry is not null)
                {
                    using var cancellation = new CancellationTokenSource();
                    try
                    {
                        var context = new ProbeLayoutContext(uiEntry, AvaloniaUiDispatcher.Instance, cancellation.Token);
                        var layout = _plugins.CreateLayout(uiEntry, context, input);
                        if (layout is null)
                        {
                            lines.Add($"{name}: 布局返回 null");
                        }
                        else
                        {
                            LayoutHost.Mount(layout.Root);
                            layout.OnSearchTextChanged("42");
                            await Task.Delay(120).ConfigureAwait(true);
                            var size = $"{layout.Root.Bounds.Width:0}x{layout.Root.Bounds.Height:0}";
                            LayoutHost.Unmount();
                            await layout.DisposeAsync().ConfigureAwait(true);
                            layout = null!;
                            context = null!;
                            lines.Add($"{name}: 布局挂载成功（{size}）");
                        }
                    }
                    catch (Exception ex)
                    {
                        lines.Add($"{name}: 布局失败：{ex.GetBaseException().Message}");
                    }
                }

                await _plugins.DisableAsync(id).ConfigureAwait(true);
                lines.Add($"{name}: 卸载结果：{_plugins.GetPluginInfo(id)?.LastUnloadResult ?? "未知"}");
                await _plugins.UninstallAsync(id).ConfigureAwait(true);
            }
            catch (Exception ex)
            {
                lines.Add($"{name}: 异常：{ex.GetBaseException().Message}");
            }
        }

        File.WriteAllText(reportPath, string.Join(Environment.NewLine, lines) + Environment.NewLine);
    }

    /// <summary>
    /// 开发期打开设置窗口并截取热键、外观、扩展管理与扩展商店四个页面。
    /// Development-time: opens the settings window and captures the hotkey, appearance, extensions, and store pages.
    /// </summary>
    /// <param name="outputDirectory">
    /// 截图输出目录。
    /// The screenshot output directory.
    /// </param>
    /// <returns>
    /// 表示截图完成的任务。
    /// A task that represents screenshot completion.
    /// </returns>
    public async Task RunSettingsSmokeAsync(string outputDirectory)
    {
        // 与主窗口截图一致，允许用 XTOOLS_UI_THEME 强制浅色/深色，便于逐个主题核对。
        // Matches the main-window capture: XTOOLS_UI_THEME forces light/dark so each variant can be checked.
        ApplyDiagnosticTheme();

        Directory.CreateDirectory(outputDirectory);
        OpenSettings();
        await Task.Delay(1200).ConfigureAwait(true);
        if (_settingsWindow is null)
        {
            return;
        }

        await UiCapture.CaptureAsync(_settingsWindow.RootElement, Path.Combine(outputDirectory, "settings-general.png"))
            .ConfigureAwait(true);
        _settingsWindow.SelectPage("hotkey");
        await Task.Delay(500).ConfigureAwait(true);
        await UiCapture.CaptureAsync(_settingsWindow.RootElement, Path.Combine(outputDirectory, "settings-hotkey.png"))
            .ConfigureAwait(true);
        _settingsWindow.SelectPage("extensions");
        await Task.Delay(700).ConfigureAwait(true);
        await UiCapture.CaptureAsync(_settingsWindow.RootElement, Path.Combine(outputDirectory, "settings-extensions.png"))
            .ConfigureAwait(true);
        _settingsWindow.SelectPage("store");
        await Task.Delay(2500).ConfigureAwait(true);
        await UiCapture.CaptureAsync(_settingsWindow.RootElement, Path.Combine(outputDirectory, "settings-store.png"))
            .ConfigureAwait(true);
        _settingsWindow.SelectPage("data");
        await Task.Delay(300).ConfigureAwait(true);
        await UiCapture.CaptureAsync(_settingsWindow.RootElement, Path.Combine(outputDirectory, "settings-data.png"))
            .ConfigureAwait(true);
        _settingsWindow.SelectPage("about");
        await Task.Delay(300).ConfigureAwait(true);
        await UiCapture.CaptureAsync(_settingsWindow.RootElement, Path.Combine(outputDirectory, "settings-about.png"))
            .ConfigureAwait(true);
        _settingsWindow.SetSearchText("主题");
        await Task.Delay(300).ConfigureAwait(true);
        await UiCapture.CaptureAsync(_settingsWindow.RootElement, Path.Combine(outputDirectory, "settings-search.png"))
            .ConfigureAwait(true);
        _settingsWindow.SetSearchText(string.Empty);

        // 扩展开启时，顺带截图详情窗口，验证卡片与诊断绑定。
        // When an extension is installed, capture the details window to verify card and diagnostic bindings.
        if (_plugins.GetPluginInfos().FirstOrDefault() is { } firstPlugin)
        {
            var details = new PluginDetailsWindow(new PluginRowViewModel(firstPlugin, _icons));
            details.Show(_settingsWindow);
            await Task.Delay(700).ConfigureAwait(true);
            if (details.Content is Control detailsContent)
            {
                await UiCapture.CaptureAsync(detailsContent, Path.Combine(outputDirectory, "settings-plugin-details.png"))
                    .ConfigureAwait(true);
            }

            details.Close();
        }

        // 已安装扩展带有 README 时，顺带打开说明窗口截图，验证 ProMarkdown 渲染链路。
        // When an installed plugin ships a README, also open the README window and capture it to verify the
        // ProMarkdown rendering path.
        if (_plugins.GetPluginInfos().FirstOrDefault(info => info.HasSettings) is { } configurable)
        {
            var settings = new PluginSettingsWindow(new PluginRowViewModel(configurable, _icons), _plugins);
            settings.Show(_settingsWindow);
            await Task.Delay(500).ConfigureAwait(true);
            if (settings.Content is Control content)
                await UiCapture.CaptureAsync(content, Path.Combine(outputDirectory, "settings-plugin-settings.png")).ConfigureAwait(true);
            settings.Close();
        }

        var readmePlugin = _plugins.GetPluginInfos()
            .FirstOrDefault(info => PluginReadme.Find(info.InstallDirectory) is not null);
        if (readmePlugin is null)
        {
            return;
        }

        if (ReadmeWindow.Create(readmePlugin.Name, readmePlugin.InstallDirectory, out var readmeError) is not { } readmeWindow)
        {
            _logger.LogWarning("扩展说明截图跳过：{Error}", readmeError);
            return;
        }

        readmeWindow.Show(_settingsWindow);
        await Task.Delay(1500).ConfigureAwait(true);
        if (readmeWindow.Content is Control readmeContent)
        {
            await UiCapture.CaptureAsync(readmeContent, Path.Combine(outputDirectory, "settings-readme.png"))
                .ConfigureAwait(true);
        }

        readmeWindow.Close();
    }

    /// <summary>
    /// 开发期渲染首次启动欢迎页并截图，用于核对品牌图标与文案排版。
    /// Development-time: renders the first-run welcome page and captures it, used to check the brand icon and copy layout.
    /// </summary>
    /// <param name="capturePath">
    /// 截图输出路径。
    /// The capture output path.
    /// </param>
    /// <returns>
    /// 表示截图完成的任务。
    /// A task that represents capture completion.
    /// </returns>
    public async Task RunWelcomeProbeAsync(string capturePath)
    {
        ApplyDiagnosticTheme();

        var welcome = new WelcomeWindow(_settings, _hotkeys.CurrentGesture, null);
        welcome.Show();
        await Task.Delay(600).ConfigureAwait(true);
        if (welcome.Content is Control content)
        {
            await UiCapture.CaptureAsync(content, capturePath).ConfigureAwait(true);
        }

        welcome.Close();
    }

    /// <summary>
    /// 开发期应用一次快捷键，返回注册结果、实际生效值与已保存值，用于核对“改完不显示”这类回归。
    /// Development-time: applies a hotkey once and returns the registration result, the effective value, and the
    /// saved value, used to catch regressions such as a changed shortcut not being shown.
    /// </summary>
    /// <param name="gesture">
    /// 要应用的热键文本。
    /// The hotkey text to apply.
    /// </param>
    /// <returns>
    /// 一行诊断结果。
    /// A single diagnostic line.
    /// </returns>
    public string RunHotkeyProbe(string gesture)
    {
        ApplyThemeAppearance();
        ShowWindow();
        var error = ApplyHotkey(gesture);
        var saved = _settings.Snapshot().Hotkey;
        var effective = _hotkeys.CurrentGesture;
        HideWindow();
        return $"input={gesture} error={error ?? "none"} effective={effective} saved={saved} "
            + $"match={(string.Equals(saved, effective, StringComparison.Ordinal) ? "yes" : "no")}";
    }

    /// <summary>
    /// 开发期渲染一个 Markdown 文件并截图，用于核对 ProMarkdown 的排版与相对图片解析。
    /// Development-time: renders a Markdown file and captures it, used to check ProMarkdown layout and relative image resolution.
    /// </summary>
    /// <param name="markdownPath">
    /// Markdown 文件路径。
    /// The Markdown file path.
    /// </param>
    /// <param name="capturePath">
    /// 截图输出路径。
    /// The screenshot output path.
    /// </param>
    /// <returns>
    /// 表示渲染与截图完成的任务。
    /// A task that represents the render and capture completion.
    /// </returns>
    public async Task RunReadmeProbeAsync(string markdownPath, string capturePath)
    {
        ApplyDiagnosticTheme();

        var fullPath = Path.GetFullPath(markdownPath);
        var markdown = File.ReadAllText(fullPath);
        var window = new ReadmeWindow();
        window.Load("README 预览", markdown, Path.GetDirectoryName(fullPath), fullPath);
        window.Topmost = true;
        window.Show();
        window.Activate();
        await Task.Delay(2500).ConfigureAwait(true);
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        if (window.Content is Control content)
        {
            await UiCapture.CaptureAsync(content, capturePath).ConfigureAwait(true);
        }

        window.Close();
    }

    /// <summary>
    /// 诊断截图使用 XTOOLS_UI_THEME 强制浅色或深色主题。
    /// Diagnostic captures use XTOOLS_UI_THEME to force the light or dark theme.
    /// </summary>
    private static void ApplyDiagnosticTheme()
    {
        var theme = Environment.GetEnvironmentVariable("XTOOLS_UI_THEME");
        if (Application.Current is not { } app)
        {
            return;
        }

        if (string.Equals(theme, "light", StringComparison.OrdinalIgnoreCase))
        {
            app.RequestedThemeVariant = Avalonia.Styling.ThemeVariant.Light;
        }
        else if (string.Equals(theme, "dark", StringComparison.OrdinalIgnoreCase))
        {
            app.RequestedThemeVariant = Avalonia.Styling.ThemeVariant.Dark;
        }
    }

    /// <summary>
    /// 诊断：输出启动、回收、常驻、显示、再次隐藏五个阶段的内存快照。
    /// Diagnostic: outputs memory snapshots for five phases: startup, trim, steady state, show, and hide again.
    /// </summary>
    /// <param name="reportPath">
    /// 报告文件路径。
    /// The report file path.
    /// </param>
    /// <returns>
    /// 表示诊断完成的任务。
    /// A task that represents diagnostic completion.
    /// </returns>
    public async Task RunMemoryProbeAsync(string reportPath)
    {
        var lines = new List<string>
        {
            "XTools 空载内存报告",
            $"时间：{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss}",
            "口径：专用工作集 = 任务管理器「内存(专用工作集)」；提交 = Private Bytes；GC 堆 = 托管堆。",
            string.Empty,
        };

        await Task.Delay(3000).ConfigureAwait(true);
        lines.Add(MemoryOptimizer.Capture().Format("A 启动稳定（托盘）"));

        MemoryOptimizer.TrimIdle();
        await Task.Delay(1200).ConfigureAwait(true);
        lines.Add(MemoryOptimizer.Capture().Format("B 回收后（托盘）"));

        await Task.Delay(4000).ConfigureAwait(true);
        lines.Add(MemoryOptimizer.Capture().Format("C 常驻 5 秒后"));

        ShowWindow();
        await Task.Delay(1800).ConfigureAwait(true);
        lines.Add(MemoryOptimizer.Capture().Format("D 窗口显示"));

        HideWindow();
        await Task.Delay(4000).ConfigureAwait(true);
        lines.Add(MemoryOptimizer.Capture().Format("E 再次隐藏后"));

        // 连续采样 30 秒，用峰值而不是单点判定，避免恰好落在两次回收之间。
        // Samples continuously for 30 seconds and uses the peak rather than a single point, so a reading that happens to fall between two collections does not skew the result.
        var samples = new List<MemorySnapshot>();
        for (var i = 0; i < 15; i++)
        {
            await Task.Delay(2000).ConfigureAwait(true);
            samples.Add(MemoryOptimizer.Capture());
        }

        var idle = samples[^1];
        var peakWorkingSet = samples.Max(snapshot => snapshot.WorkingSetMb);
        var metric = samples.Max(snapshot =>
            snapshot.PrivateWorkingSetAvailable ? snapshot.PrivateWorkingSetMb : snapshot.WorkingSetMb);
        var metricName = idle.PrivateWorkingSetAvailable
            ? "专用工作集"
            : "总工作集（专用工作集必然更小）";
        lines.Add($"F 常驻 30 秒峰值        工作集 {peakWorkingSet,7:F1} MB（{samples.Count} 次采样）");
        lines.Add(idle.Format("G 常驻 30 秒后"));
        lines.Add(string.Empty);
        lines.Add($"内存策略：{MemoryOptimizer.QuotaStatus}");
        lines.Add($"30 秒采样峰值（{metricName}）：{metric:F1} MB");
        lines.Add("说明：运行时不再设置工作集配额、不做周期 GC/工作集回收；本报告中的 B 阶段是探针显式执行的一次回收。");

        var fullPath = Path.GetFullPath(reportPath);
        var directory = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        File.WriteAllLines(fullPath, lines);
        _logger.LogInformation("内存报告已写入 {Path}", fullPath);
    }
}
