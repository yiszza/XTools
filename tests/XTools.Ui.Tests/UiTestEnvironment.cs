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

/// <summary>AwAUI/ViewModel 测试共用的独立数据目录与服务环境。</summary>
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
        _plugins = new PluginManager(Paths, NullLogger<PluginManager>.Instance, _usage, ImmediateUiDispatcher.Instance);

        ViewModel = new MainViewModel(
            _plugins,
            new SearchService(_usage),
            _usage,
            new IconService(NullLogger<IconService>.Instance),
            _settings,
            _shortcuts,
            ImmediateUiDispatcher.Instance);
    }

    public string Root { get; }
    public AppPaths Paths { get; }
    public PluginManager Plugins => _plugins;
    public UsageTracker Usage => _usage;
    public SettingsService Settings => _settings;
    public MainViewModel ViewModel { get; }

    public async ValueTask DisposeAsync()
    {
        ViewModel.Actions = null;
        await _plugins.DisposeAsync();
        await _usage.DisposeAsync();
        await _settings.DisposeAsync();
        _shortcuts.Dispose();
        try { Directory.Delete(Root, recursive: true); } catch { }
    }

    public static CommandEntry CreateLayoutEntry() => new()
    {
        PluginId = "ui-tests", PluginName = "UI 测试", CommandId = "layout", Name = "布局命令",
        Description = "用于测试的 AwAUI 布局", ReturnType = CommandReturnType.Ui,
        Match = new MatchRule { InputTypes = [InputType.Text] },
    };

    public sealed class FakeLayout : ILayout
    {
        public AwAUI.UI.Node Root { get; set; } = new AwAUI.UI.Div();
        public string? SearchBoxPlaceholder => "输入内容";
        public string? LastSearchText { get; private set; }
        public void OnSearchTextChanged(string text) => LastSearchText = text;
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
