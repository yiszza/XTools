using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using System.Text.Json;
using AwAUI.Imaging;
using AwAUI.UI;
using XTools.Contracts;
using XTools.Core.Plugins;

namespace XTools.Desktop;

internal sealed partial class LauncherApplication
{
    private sealed class HotSwapReport
    {
        public bool Ok { get; set; }
        public int Passed { get; set; }
        public int Failed { get; set; }
        public List<HotSwapItem> Items { get; set; } = new();
        public List<string> Notes { get; set; } = new();
        public List<string> Screenshots { get; set; } = new();
        public List<string> LastUnloadResults { get; set; } = new();
    }

    private sealed class HotSwapItem
    {
        public required string Name { get; set; }
        public bool Pass { get; set; }
        public string? Detail { get; set; }
    }

    private async Task RunHotSwapSmokeAsync(string pluginFolderA, string reportPath)
    {
        var reportDir = Path.GetDirectoryName(Path.GetFullPath(reportPath))!;
        Directory.CreateDirectory(reportDir);
        var report = new HotSwapReport();
        var dataRoot = Environment.GetEnvironmentVariable("XTOOLS_DATA_DIR")
            ?? Path.Combine(Path.GetTempPath(), "xtools-hswap-fallback");
        var sampleSvg = Environment.GetEnvironmentVariable("XTOOLS_HSWAP_SAMPLE_SVG");
        var folderB = Environment.GetEnvironmentVariable("XTOOLS_HSWAP_PLUGIN_B");
        var folderB2 = Environment.GetEnvironmentVariable("XTOOLS_HSWAP_PLUGIN_B2");
        var versionA = Environment.GetEnvironmentVariable("XTOOLS_HSWAP_VERSION_A") ?? "0.2.0";
        var versionB = Environment.GetEnvironmentVariable("XTOOLS_HSWAP_VERSION_B") ?? "0.2.1";
        var markerB = Environment.GetEnvironmentVariable("XTOOLS_HSWAP_MARKER_B") ?? "";
        var markerB2 = Environment.GetEnvironmentVariable("XTOOLS_HSWAP_MARKER_B2") ?? "";
        const string PluginId = "iconpacks-gallery";

        void Check(string name, bool pass, string? detail = null)
        {
            report.Items.Add(new HotSwapItem { Name = name, Pass = pass, Detail = detail });
            report.Passed = report.Items.Count(i => i.Pass);
            report.Failed = report.Items.Count(i => !i.Pass);
            Console.WriteLine($"[HSWAP {(pass ? "PASS" : "FAIL")}] {name}{(string.IsNullOrWhiteSpace(detail) ? "" : " - " + detail)}");
            SaveReport();
        }

        void SaveReport()
        {
            report.Ok = report.Failed == 0 && report.Items.Count > 0;
            try
            {
                File.WriteAllText(reportPath, JsonSerializer.Serialize(report, new JsonSerializerOptions
                {
                    WriteIndented = true,
                    Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
                }));
            }
            catch (Exception ex)
            {
                Console.WriteLine("Save report failed: " + ex.Message);
            }
        }

        void Note(string text) => report.Notes.Add(text);

        void Shot(string fileName)
        {
            try
            {
                if (_launcher.Host is null) return;
                _launcher.Host.RunFrame();
                _launcher.Host.RunFrame();
                using var snap = _launcher.Host.CaptureSnapshot(1);
                if (snap is null) { Note("截图失败 CaptureSnapshot 返回 null: " + fileName); return; }
                var full = Path.Combine(reportDir, fileName);
                PngCodec.Save(snap, full);
                report.Screenshots.Add(fileName);
            }
            catch (Exception ex)
            {
                Note("截图异常 " + fileName + ": " + ex.Message);
            }
        }

        int PluginCommands() => Plugins.Commands.Count(c => c.PluginId == PluginId);
        int GalleryCommandCount() => Plugins.Commands.Count(c => c.PluginId == PluginId && c.CommandId == "gallery");

        async Task PumpAsync(int frames = 8, int delayMs = 45)
        {
            for (var i = 0; i < frames; i++)
            {
                try { _launcher.Host?.RunFrame(); } catch { }
                await Task.Delay(delayMs);
            }
            try { _launcher.Host?.RunFrame(); } catch { }
        }

        async Task<bool> OpenGalleryAsync(string input)
        {
            if (Model.IsLayoutOpen || _layouts.Current is not null) { await CloseLayoutAsync(true, true); await PumpAsync(3, 40); }
            if (!_launcher.IsVisible) Show(false);
            Model.ClearAll();
            Model.QueryText = input;
            var entry = Plugins.Commands.FirstOrDefault(c => c.PluginId == PluginId && c.CommandId == "gallery");
            if (entry is null) return false;
            await Model.ActivateCommandAsync(entry);
            await PumpAsync(14, 55);
            return Model.IsLayoutOpen && _layouts.Current is not null;
        }

        async Task<bool> OpenConvertAsync(string svgPath)
        {
            if (Model.IsLayoutOpen || _layouts.Current is not null) { await CloseLayoutAsync(true, true); await PumpAsync(3, 40); }
            if (!_launcher.IsVisible) Show(false);
            Model.ClearAll();
            if (!string.IsNullOrWhiteSpace(svgPath) && File.Exists(svgPath))
                await Model.AddPastedInputAsync(LauncherInput.FromFiles(string.Empty, [new FileItem(svgPath, false)]));
            var entry = Plugins.Commands.FirstOrDefault(c => c.PluginId == PluginId && c.CommandId == "convert-shape-to-path");
            if (entry is null) return false;
            await Model.ActivateCommandAsync(entry);
            await PumpAsync(28, 70);
            return Model.IsLayoutOpen && _layouts.Current is not null;
        }

        bool IsLocked(string path)
        {
            try
            {
                using var fs = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
                return false;
            }
            catch { return true; }
        }

        string? InstalledEntryDll(string? version = null)
        {
            var info = Plugins.GetPluginInfo(PluginId);
            var dir = version is null ? info?.InstallDirectory : Path.Combine(Path.GetDirectoryName(info?.InstallDirectory.TrimEnd(Path.DirectorySeparatorChar)) ?? "", version);
            if (dir is null) return null;
            var p = Path.Combine(dir, "IconPacks.Gallery.dll");
            return File.Exists(p) ? p : null;
        }

        string StorageSummary()
        {
            var files = Directory.Exists(dataRoot) ? Directory.GetFiles(dataRoot, "storage.json", SearchOption.AllDirectories) : Array.Empty<string>();
            return string.Join("|", files.Select(f => File.Exists(f) ? File.ReadAllText(f) : ""));
        }

        List<Element> Cards()
        {
            var list = new List<Element>();
            if (_launcher.Host is { } host) CollectByClass(host.Root.RootElement, "ipg-card", list);
            return list;
        }

        async Task WaitCollectedAsync(IEnumerable<WeakReference> weaks)
        {
            var arr = weaks.ToArray();
            // 单线程连续执行标准 ALC 回收检查（不中途穿插 UI 帧渲染，避免渲染栈临时引用干扰 GC 结果）。
            await Task.Run(() => HsWaitForCollectionSequential(arr, 30));
            await PumpAsync(2, 40);
        }

        void RecordUnloadResult(string phase)
        {
            var r = Plugins.GetPluginInfo(PluginId)?.LastUnloadResult;
            report.LastUnloadResults.Add($"{phase}: {r ?? "(null)"}");
        }

        try
        {
            Console.WriteLine("== HotSwap smoke started ==");
            Show(false);
            _launcher.Host?.RunFrame();
            await Task.Delay(800);
            _launcher.Host?.RunFrame();

            // 1. Hot install from folder
            var installA = await Plugins.InstallLocalAsync(pluginFolderA);
            Model.RefreshLocalization();
            await PumpAsync(6, 60);
            var infoA = Plugins.GetPluginInfo(PluginId);
            Check("从文件夹热安装插件成功（宿主不重启）", installA.Success && installA.PluginId == PluginId, installA.Message);
            Check("安装后插件已启用并处于已加载状态，版本正确",
                infoA is { Enabled: true } && infoA.State != PluginState.Disabled && infoA.Version == versionA,
                $"ver={infoA?.Version}, state={infoA?.State}");
            Check("安装后注册 2 个 UI 命令且无重复", PluginCommands() == 2 && GalleryCommandCount() == 1, $"cmds={PluginCommands()}");
            var styleCountBase = AppStyleSheets.Count;
            Note($"初始全局 AppStyleSheets.Count={styleCountBase}");

            Model.ClearAll();
            Model.QueryText = "图标库";
            await Model.RefreshAsync();
            await PumpAsync(8, 80);
            Check("安装后宿主搜索索引立即能找到新插件命令",
                (Model.TopItems.Any(t => t.Entry.PluginId == PluginId) || Model.ResultRows.Any(r => r.GroupEntry.PluginId == PluginId)), $"top={Model.TopItems.Count}, resultRows={Model.ResultRows.Count}");
            Shot("01-search-after-install.png");

            // 2. Open gallery and interact in real launcher window
            var openedRocket = await OpenGalleryAsync("iconpacks rocket");
            Check("真实启动器激活插件画廊布局并渲染 rocket 图标卡片",
                openedRocket && Model.IsLayoutOpen && Cards().Count >= 20, $"cards={Cards().Count}, width={_launcher.ClientSize.Width:0}");
            Check("布局打开时窗口宽度加宽到插件宽度（>850 且不超过 1100+20）",
                _launcher.ClientSize.Width > 850 && _launcher.ClientSize.Width <= 1120, $"windowW={_launcher.ClientSize.Width:0}");
            Shot("02-gallery-rocket-light.png");

            // Click a card star and detail favorite through live DOM Input system
            var cardStar = Cards().Count > 0 ? FindChildButtonStar(Cards()[0]) : null;
            if (cardStar is not null)
            {
                if (_launcher.Host is not null) _launcher.Host.Root.Input.DispatchClick(cardStar);
                await PumpAsync(6, 60);
            }
            var detailStar = FindFirstByClass(_launcher.Host!.Root.RootElement, "ipg-detail-star");
            if (detailStar is not null)
            {
                if (_launcher.Host is not null) _launcher.Host.Root.Input.DispatchClick(detailStar);
                await PumpAsync(6, 60);
            }
            var storageText = StorageSummary();
            Check("真实 DOM 点击收藏后插件 storage.json 持久化写入收藏",
                storageText.Contains("favorites", StringComparison.Ordinal) && storageText.Length > 20);

            // Switch format via DOM click on second format segment
            var fmtBtns = new List<Element>();
            CollectByClass(_launcher.Host!.Root.RootElement, "ipg-fmt", fmtBtns);
            if (fmtBtns.Count == 2)
            {
                _launcher.Host!.Root.Input.DispatchClick(fmtBtns[1]);
                await PumpAsync(6, 60);
                fmtBtns = new List<Element>();
                CollectByClass(_launcher.Host!.Root.RootElement, "ipg-fmt", fmtBtns);
                Check("DOM 点击 SVG 格式按钮后界面切换到 SVG 选中态",
                    fmtBtns.Count == 2 && fmtBtns[1].HasClass("is-active"));
                // switch back to Path
                if (fmtBtns.Count == 2) _launcher.Host!.Root.Input.DispatchClick(fmtBtns[0]);
                await PumpAsync(4, 50);
            }
            // 冒烟脚本本身不能把旧 DOM 节点带入后续 await，否则测试会强引用旧插件视图。
            cardStar = null;
            detailStar = null;
            fmtBtns = null;

            // 3. Hot reload while layout is open
            var firstPair = CaptureLayoutAndAlcWeak(_layouts.Current!);
            var beforeReloadLayoutWeak = firstPair[0];
            var beforeReloadAlcWeak = firstPair[1];
            var firstAlcWeak = firstPair[1];
            await Plugins.ReloadAsync(PluginId);
            Model.RefreshLocalization();
            await PumpAsync(10, 60);
            Check("布局打开时执行 ReloadAsync 热重载后旧布局自动关闭",
                !Model.IsLayoutOpen && Model.ActiveLayout is null);
            RecordUnloadResult("first reload");
            Check("热重载后命令仍为 2 个且无重复", PluginCommands() == 2 && GalleryCommandCount() == 1);
            var dllPathAfterReload = InstalledEntryDll();
            Check("热重载后插件入口 DLL 无文件锁", dllPathAfterReload is not null && !IsLocked(dllPathAfterReload), dllPathAfterReload);
            await WaitCollectedAsync([beforeReloadLayoutWeak, beforeReloadAlcWeak]);
            Check("热重载后旧 ILayout 与旧 AssemblyLoadContext 均被 GC 回收",
                !beforeReloadLayoutWeak.IsAlive && !beforeReloadAlcWeak.IsAlive,
                $"layoutAlive={beforeReloadLayoutWeak.IsAlive}, alcAlive={beforeReloadAlcWeak.IsAlive}");
            Check("热重载后 AppStyleSheets 全局样式表数量未增加", AppStyleSheets.Count == styleCountBase, $"count={AppStyleSheets.Count}");

            // 4. Reopen after reload and verify persisted favorites
            var reopenedAfterReload = await OpenGalleryAsync("iconpacks rocket");
            Check("热重载后重新打开画廊正常且此前收藏的 storage 数据保留",
                reopenedAfterReload && Cards().Count >= 20 && StorageSummary().Contains("favorites", StringComparison.Ordinal));
            Shot("03-gallery-after-first-reload.png");

            // 5. 8-cycle hot reload stress alternating open / closed
            var layoutWeaks = new List<WeakReference>();
            var alcWeaks = new List<WeakReference>();
            for (var i = 1; i <= 8; i++)
            {
                await OpenGalleryAsync(i % 2 == 0 ? "iconpacks rocket" : "icon home");
                if (_layouts.Current is { } s)
                {
                    var pair = CaptureLayoutAndAlcWeak(s);
                    layoutWeaks.Add(pair[0]);
                    alcWeaks.Add(pair[1]);
                }
                if (i % 2 == 0) await CloseLayoutAsync(true, true);
                await Plugins.ReloadAsync(PluginId);
                await PumpAsync(4, 35);
            }
            if (Model.IsLayoutOpen || _layouts.Current is not null) await CloseLayoutAsync(true, true);
            await PumpAsync(6, 60);
            var aliveAlcs = alcWeaks.Count(w => w.IsAlive);
            var aliveLayouts = layoutWeaks.Count(w => w.IsAlive);
            await WaitCollectedAsync(alcWeaks.Concat(layoutWeaks));
            Check("连续 8 轮交替开关状态热重载后，全部 8 个旧 AssemblyLoadContext 均回收",
                alcWeaks.All(w => !w.IsAlive), $"remaining={alcWeaks.Count(w => w.IsAlive)} (立即统计 {aliveAlcs})");
            Check("连续 8 轮热重载后，全部 8 个旧布局实例均回收",
                layoutWeaks.All(w => !w.IsAlive), $"remaining={layoutWeaks.Count(w => w.IsAlive)} (立即统计 {aliveLayouts})");
            Check("8 轮重载后命令仍无重复且 AppStyleSheets 数量保持恒定",
                PluginCommands() == 2 && GalleryCommandCount() == 1 && AppStyleSheets.Count == styleCountBase,
                $"cmds={PluginCommands()}, appStyles={AppStyleSheets.Count}");
            RecordUnloadResult("after 8-cycle stress");
            var stressLastResult = report.LastUnloadResults.LastOrDefault() ?? "";
            Note("压力循环最后一次 LastUnloadResult: " + stressLastResult);

            // 6. Cross-version hot update from folder while layout open
            if (!string.IsNullOrWhiteSpace(folderB) && Directory.Exists(folderB))
            {
                await OpenGalleryAsync("iconpacks rocket");
                var oldDirDll = InstalledEntryDll();
                var updB = await Plugins.InstallLocalAsync(folderB);
                Model.RefreshLocalization();
                await PumpAsync(8, 60);
                Check("布局打开状态下从文件夹热更新到新版本成功", updB.Success, updB.Message);
                var infoB = Plugins.GetPluginInfo(PluginId);
                Check("热更新后插件版本号更新且已加载", infoB is { Enabled: true } && infoB.Version == versionB, $"ver={infoB?.Version}");
                Check("跨版本热更新后旧版本目录中的 DLL 不被锁定",
                    oldDirDll is null || !IsLocked(oldDirDll), oldDirDll);
                await OpenGalleryAsync("iconpacks rocket");
                if (!string.IsNullOrWhiteSpace(markerB))
                {
                    var textAll = AllText(_launcher.Host!.Root.RootElement);
                    Check("跨版本热更新后执行的是新版本 DLL 代码（出现版本 B 代码标记）",
                        textAll.Contains(markerB, StringComparison.Ordinal), $"marker={markerB}");
                }
                Shot("04-after-version-update-b.png");

                // 7. Same-version reinstall with changed code marker
                if (!string.IsNullOrWhiteSpace(folderB2) && Directory.Exists(folderB2))
                {
                    await OpenGalleryAsync("iconpacks rocket");
                    var sameB2 = await Plugins.InstallLocalAsync(folderB2);
                    Model.RefreshLocalization();
                    await PumpAsync(8, 60);
                    Check("同版本覆盖重装（InstallLocalAsync）成功", sameB2.Success, sameB2.Message);
                    await OpenGalleryAsync("iconpacks rocket");
                    if (!string.IsNullOrWhiteSpace(markerB2))
                    {
                        var textAll2 = AllText(_launcher.Host!.Root.RootElement);
                        Check("同版本覆盖重装后加载了新 DLL 代码（B2 标记出现且 B 标记消失）",
                            textAll2.Contains(markerB2, StringComparison.Ordinal) && !textAll2.Contains(markerB, StringComparison.Ordinal),
                            $"hasB2={textAll2.Contains(markerB2, StringComparison.Ordinal)}, hasB={!string.IsNullOrEmpty(markerB) && textAll2.Contains(markerB, StringComparison.Ordinal)}");
                    }
                    Shot("05-after-same-version-reinstall.png");
                }

                // 8. Rollback
                var rbError = await Plugins.RollbackAsync(PluginId);
                Model.RefreshLocalization();
                await PumpAsync(8, 60);
                var afterRbOpen = await OpenGalleryAsync("iconpacks rocket");
                Check("回滚到上一版本成功且回滚后画廊可正常打开", rbError is null && afterRbOpen && Cards().Count >= 20,
                    $"err={rbError}, nowVer={Plugins.GetPluginInfo(PluginId)?.Version}");
                Shot("06-after-rollback.png");
                Check("跨版本更新/重装/回滚后 AppStyleSheets 仍无累积", AppStyleSheets.Count == styleCountBase, $"appStyles={AppStyleSheets.Count}");
            }

            // 9. Convert shape to path in real window + Disable/Enable while open
            if (!string.IsNullOrWhiteSpace(sampleSvg) && File.Exists(sampleSvg))
            {
                var convOpened = await OpenConvertAsync(sampleSvg);
                var previewTextCount = FindTextNodesLength(_launcher.Host!.Root.RootElement, "ipc-data-text");
                Check("真实窗口内打开 convertShapetoPath 并完成 svg_union 原生转换与原图/预览渲染",
                    convOpened && previewTextCount > 20, $"previewChars={previewTextCount}");
                Shot("07-convert-in-real-launcher.png");

                await Plugins.DisableAsync(PluginId);
                Model.RefreshLocalization();
                await PumpAsync(10, 60);
                Check("布局打开时禁用插件会自动关闭布局、注销全部命令且不锁 DLL",
                    !Model.IsLayoutOpen && PluginCommands() == 0,
                    $"cmds={PluginCommands()}, disabledState={Plugins.GetPluginInfo(PluginId)?.State}");
                RecordUnloadResult("disable");
                var convDll = InstalledEntryDll();
                Check("禁用后插件 DLL 可独占读写（无文件锁）", convDll is null || !IsLocked(convDll));

                await Plugins.EnableAsync(PluginId);
                Model.RefreshLocalization();
                await PumpAsync(10, 60);
                var afterEnableOpen = await OpenGalleryAsync("iconpacks rocket");
                Check("重新启用插件后命令恢复、布局可再次打开且收藏数据保留",
                    PluginCommands() == 2 && afterEnableOpen && StorageSummary().Contains("favorites", StringComparison.Ordinal));
            }

            // 10. Uninstall and reinstall
            if (Model.IsLayoutOpen) await CloseLayoutAsync(true, true);
            await Plugins.UninstallAsync(PluginId);
            Model.RefreshLocalization();
            await PumpAsync(8, 60);
            Check("卸载插件后插件记录移除且命令清空",
                Plugins.GetPluginInfo(PluginId) is null && PluginCommands() == 0);

            var reinstall = await Plugins.InstallLocalAsync(pluginFolderA);
            Model.RefreshLocalization();
            await PumpAsync(8, 60);
            var finalOpen = await OpenGalleryAsync("iconpacks rocket");
            Check("卸载后再次从文件夹热安装并打开画廊成功",
                reinstall.Success && finalOpen && Cards().Count >= 20, $"install={reinstall.Message}, cards={Cards().Count}");
            Shot("08-after-uninstall-reinstall.png");
            Check("最终 AppStyleSheets 数量与首次安装后完全一致（无跨热插拔累积）", AppStyleSheets.Count == styleCountBase);

            if (Model.IsLayoutOpen) await CloseLayoutAsync(true, true);
            await PumpAsync(4, 50);

            if (firstAlcWeak.IsAlive)
            {
                await Task.Run(() => HsWaitForCollectionSequential([firstAlcWeak], 30));
            }
            Check("首次热重载的旧 AssemblyLoadContext 最终也完成回收（允许短暂延迟）", !firstAlcWeak.IsAlive, $"firstAlcAlive={firstAlcWeak.IsAlive}");

            // Log error check
            var logsDir = Path.Combine(dataRoot, "logs");
            var logFiles = Directory.Exists(logsDir) ? Directory.GetFiles(logsDir, "*.log", SearchOption.AllDirectories) : Array.Empty<string>();
            var errorLines = new List<string>();
            foreach (var lf in logFiles)
            {
                using (var lfs = new FileStream(lf, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var sr = new StreamReader(lfs))
                {
                    while (await sr.ReadLineAsync() is { } line)
                        if (line.Contains("[ERR]", StringComparison.Ordinal) || line.Contains("[FTL]", StringComparison.Ordinal))
                            errorLines.Add(Path.GetFileName(lf) + ": " + (line.Length > 180 ? line[..180] : line));
                }
            }
            Check("整个热插拔全过程宿主日志无 [ERR]/[FTL] 错误", errorLines.Count == 0, string.Join(" | ", errorLines.Take(3)));
        }
        catch (Exception ex)
        {
            Check("热插拔冒烟流程无未捕获异常", false, ex.ToString());
        }
        finally
        {
            SaveReport();
            Console.WriteLine($"== HotSwap smoke finished: passed={report.Passed}, failed={report.Failed} ==");
            try { Quit(); } catch { }
        }
    }


    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void HsWaitForCollectionSequential(WeakReference[] weaks, int attempts)
    {
        for (var i = 0; i < attempts; i++)
        {
            if (weaks.All(w => !w.IsAlive)) return;
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            Thread.Sleep(50);
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference[] CaptureLayoutAndAlcWeak(ILayout layout) =>
        [new WeakReference(layout, false), new WeakReference(AssemblyLoadContext.GetLoadContext(layout.GetType().Assembly)!, false)];

    private static void CollectByClass(Element el, string cls, List<Element> output)
    {
        if (el.HasClass(cls)) output.Add(el);
        foreach (var child in el.Children) CollectByClass(child, cls, output);
    }

    private static Element? FindFirstByClass(Element root, string cls)
    {
        if (root.HasClass(cls)) return root;
        foreach (var child in root.Children)
            if (FindFirstByClass(child, cls) is { } found) return found;
        return null;
    }

    private static Element? FindChildButtonStar(Element cardRoot)
    {
        return FindFirstByClass(cardRoot, "ipg-card-star");
    }

    private static string AllText(Element root)
    {
        var parts = new List<string>();
        void Walk(Element el)
        {
            if (el.Children.Count == 0 && !string.IsNullOrEmpty(el.TextContent)) parts.Add(el.TextContent);
            foreach (var c in el.Children) Walk(c);
        }
        Walk(root);
        return string.Join("\n", parts);
    }

    private static int FindTextNodesLength(Element root, string cls)
    {
        var matches = new List<Element>();
        CollectByClass(root, cls, matches);
        return matches.Count == 0 ? 0 : (matches[0].TextContent ?? string.Empty).Length;
    }
}
