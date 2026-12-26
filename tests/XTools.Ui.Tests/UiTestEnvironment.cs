using Avalonia.Controls;
using Microsoft.Extensions.Logging.Abstractions;
using XTools.Contracts;
using XTools.Core;
using XTools.Core.Manifest;
using XTools.Core.Plugins;
using XTools.Core.Search;
using XTools.Core.Settings;
using XTools.Core.Usage;
using XTools.Platform;
using XTools.ViewModels;

namespace XTools.Ui.Tests;

/// <summary>无头 UI 测试的依赖与临时数据目录。</summary>
internal sealed class UiTestEnvironment : IAsyncDisposable
{
    private readonly AppShortcutIndex _shortcuts;
    private readonly PluginManager _plugins;
    private readonly UsageTracker _usage;
    private readonly SettingsService _settings;

    public UiTestEnvironment()
    {
        Root = Path.Combine(Path.GetTempPath(), "XTools-ui-tests", Guid.NewGuid().ToString("N"));
        Paths = new AppPaths(Root);
        Paths.EnsureCreated();

        _usage = new UsageTracker(Paths.UsageFile);
        _settings = new SettingsService(Paths.SettingsFile);
        _shortcuts = new AppShortcutIndex();
        _plugins = new PluginManager(
            Paths,
            NullLogger<PluginManager>.Instance,
            _usage,
            AvaloniaUiDispatcher.Instance);

        ViewModel = new MainViewModel(
            _plugins,
            new SearchService(_usage),
            _usage,
            new IconService(NullLogger<IconService>.Instance),
            _settings,
            _shortcuts,
            AvaloniaUiDispatcher.Instance);
    }

    public string Root { get; }

    public AppPaths Paths { get; }

    public PluginManager Plugins => _plugins;

    public MainViewModel ViewModel { get; }

    public XTools.Views.Settings.SettingsWindow CreateSettingsWindow() => new(
        _settings, _plugins,
        new XTools.Core.Store.StoreService(Paths, NullLogger<XTools.Core.Store.StoreService>.Instance),
        new IconService(NullLogger<IconService>.Instance), Paths,
        _ => null, _ => { }, _ => { }, _ => { }, () => { },
        NullLoggerFactory.Instance, Environment.ProcessPath!);

    public static string ScreenshotDirectory
    {
        get
        {
            var directory = AppContext.BaseDirectory;
            while (!string.IsNullOrEmpty(directory))
            {
                if (File.Exists(Path.Combine(directory, "XTools.sln")))
                {
                    var target = Path.Combine(directory, "artifacts", "headless");
                    Directory.CreateDirectory(target);
                    return target;
                }

                directory = Directory.GetParent(directory)?.FullName;
            }

            var fallback = Path.Combine(Path.GetTempPath(), "XTools-headless");
            Directory.CreateDirectory(fallback);
            return fallback;
        }
    }

    public async ValueTask DisposeAsync()
    {
        ViewModel.Actions = null;
        await _plugins.DisposeAsync().ConfigureAwait(false);
        await _usage.DisposeAsync().ConfigureAwait(false);
        await _settings.DisposeAsync().ConfigureAwait(false);
        _shortcuts.Dispose();

        try
        {
            Directory.Delete(Root, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // 临时目录清理失败不影响测试结果。
        }
    }

    public static CommandEntry CreateLayoutEntry() => new()
    {
        PluginId = "ui-tests",
        PluginName = "UI 测试",
        CommandId = "layout",
        Name = "布局命令",
        Description = "用于无头测试的布局",
        ReturnType = CommandReturnType.Ui,
        Match = new MatchRule { InputTypes = [InputType.Text] },
    };

    public sealed class FakeLayout : ILayout
    {
        public Control Root { get; } = new Border();

        public double InitialHeight => 120;

        public string? SearchBoxPlaceholder => "输入内容";

        public string? LastSearchText { get; private set; }

        public void OnSearchTextChanged(string text) => LastSearchText = text;

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
