using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Microsoft.Extensions.Logging.Abstractions;
using XTools.Contracts;
using XTools.Core;
using XTools.Core.Manifest;
using XTools.Core.Settings;
using XTools.Core.Store;
using XTools.Platform;
using Xunit;

namespace XTools.Ui.Tests;

public sealed class LifecycleTests
{
    [AvaloniaFact]
    public async Task ClipboardLoadLimitsTextAndPersistsClear()
    {
        await using var env = new UiTestEnvironment();
        await using var settings = new SettingsService(env.Paths.SettingsFile);
        var file = env.Paths.ClipboardHistoryFile;
        var state = new ClipboardHistoryState();
        for (var i = 0; i < 21; i++)
            state.Items.Add(new() { Id = i.ToString(), Text = new string('x', 100_000) });
        state.Items.Add(new() { Id = "file", Kind = "files", Files = ["sample.txt"] });
        await JsonFiles.WriteAsync(file, state);
        using var history = new ClipboardHistoryService(new ClipboardService(NullLogger<ClipboardService>.Instance),
            settings, env.Paths, NullLogger<ClipboardHistoryService>.Instance);
        var snapshot = history.Snapshot();
        Assert.Equal(2_000_000, snapshot.Sum(item => item.Text?.Length ?? 0));
        Assert.DoesNotContain(snapshot, item => item.Id == "20");
        Assert.Contains(snapshot, item => item.Id == "file");
        var saving = history.FlushAsync();
        history.Clear();
        history.Dispose();
        await saving;
        Assert.Empty(JsonFiles.Read<ClipboardHistoryState>(file)!.Items);
    }

    [AvaloniaFact]
    public async Task UnloadingWaitsForClosingLayoutAndIgnoresStaleClose()
    {
        await using var env = new UiTestEnvironment();
        await using var settings = new SettingsService(env.Paths.SettingsFile);
        var clipboard = new ClipboardService(NullLogger<ClipboardService>.Instance);
        using var history = new ClipboardHistoryService(clipboard, settings, env.Paths,
            NullLogger<ClipboardHistoryService>.Instance);
        using var memory = new MemoryOptimizer();
        var window = new MainWindow(env.ViewModel, env.Plugins, settings,
            new StoreService(env.Paths, NullLogger<StoreService>.Instance), clipboard, history,
            new IconService(NullLogger<IconService>.Instance), env.Paths, NullLogger<MainWindow>.Instance,
            NullLoggerFactory.Instance, memory);
        var plugin = new LayoutPlugin();
        try
        {
            await env.Plugins.RegisterBuiltinAsync(new PluginDescriptor
            {
                Manifest = new PluginManifest { Id = "layout", Name = "Test", Version = "1.0.0" },
                Directory = env.Root, EntryAssemblyPath = string.Empty,
                Commands = [new CommandDefinition
                {
                    Id = "show", Name = "show", ReturnType = CommandReturnType.Ui,
                    Match = new MatchRule { InputTypes = [InputType.Text] },
                }],
            }, plugin);
            var command = Assert.Single(env.Plugins.Commands);
            await env.ViewModel.ActivateHotkeyAsync(command);
            Assert.True(env.ViewModel.IsLayoutOpen);
            var close = window.CloseLayoutAsync(true, false);
            var unload = env.Plugins.CloseLayoutsAsync!("layout");
            await Task.Yield();
            Assert.False(unload.IsCompleted);
            await env.ViewModel.ActivateHotkeyAsync(command);
            Assert.Equal(1, plugin.Created);
            plugin.Release.TrySetResult();
            await Task.WhenAll(close, unload).WaitAsync(TimeSpan.FromSeconds(3));
            Assert.False(env.ViewModel.IsLayoutOpen);
            Assert.Equal("", env.ViewModel.QueryText);

            var oldContext = plugin.Context!;
            await env.ViewModel.ActivateHotkeyAsync(command);
            oldContext.Close(new CommandAction.Hide());
            await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() => { },
                Avalonia.Threading.DispatcherPriority.Background);
            Assert.True(env.ViewModel.IsLayoutOpen);
            await window.CloseLayoutAsync(true, false);
            Assert.Equal("", env.ViewModel.QueryText);
        }
        finally
        {
            plugin.Release.TrySetResult();
            await window.CloseLayoutAsync(false, false, false);
            window.PrepareForExit();
            window.Close();
        }
    }

    private sealed class LayoutPlugin : IPlugin, IUiCommandHandler
    {
        public int Created { get; private set; }
        public ILayoutContext? Context { get; private set; }
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task InitializeAsync(IPluginContext context, CancellationToken token) => Task.CompletedTask;
        public IReadOnlyDictionary<string, ICommandHandler> GetHandlers() =>
            new Dictionary<string, ICommandHandler> { ["show"] = this };
        public ILayout CreateLayout(ILayoutContext context, LauncherInput input)
        {
            Created++;
            Context = context;
            return new SlowLayout(Release.Task);
        }
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class SlowLayout(Task release) : ILayout
    {
        public Control Root { get; } = new Border();
        public double InitialHeight => 120;
        public string? SearchBoxPlaceholder => null;
        public void OnSearchTextChanged(string text) { }
        public async ValueTask DisposeAsync()
        {
            await release;
        }
    }
}
