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
        Assert.False(File.Exists(JsonFiles.GetBackupPath(file)));
    }

    [AvaloniaFact]
    public async Task ClearPurgesRecoveryCopiesAndImagesAndSkipsNullRecords()
    {
        await using var env = new UiTestEnvironment();
        await using var settings = new SettingsService(env.Paths.SettingsFile);
        var file = env.Paths.ClipboardHistoryFile;
        var image = Path.Combine(env.Paths.ClipboardImagesDirectory, "old.png");
        var orphan = Path.Combine(env.Paths.ClipboardImagesDirectory, $"{Guid.NewGuid():N}.png");
        var unrelated = Path.Combine(env.Paths.ClipboardImagesDirectory, "keep.png");
        foreach (var path in new[] { image, orphan, unrelated })
            File.WriteAllBytes(path, [1]);
        File.WriteAllText(file, """
            {"items":[null,{"id":"text","text":"sample"},{"id":"pic","kind":"image","imageFile":"old.png"}]}
            """);
        var backup = JsonFiles.GetBackupPath(file);
        var quarantine = file + ".corrupt-20260101-010101";
        var temp = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
        foreach (var path in new[] { backup, quarantine, temp })
            File.Copy(file, path);
        await using var history = new ClipboardHistoryService(new ClipboardService(NullLogger<ClipboardService>.Instance),
            settings, env.Paths, NullLogger<ClipboardHistoryService>.Instance);
        Assert.Equal(["text", "pic"], history.Snapshot().Select(item => item.Id));
        await history.ClearAsync();
        Assert.Empty(history.Snapshot());
        Assert.Empty(JsonFiles.Read<ClipboardHistoryState>(file)!.Items);
        foreach (var path in new[] { backup, quarantine, temp, image, orphan })
            Assert.False(File.Exists(path));
        Assert.True(File.Exists(unrelated));
        File.WriteAllText(file, "{");
        Assert.Null(JsonFiles.Read<ClipboardHistoryState>(file));
    }

    [AvaloniaFact]
    public async Task FailedClearCanRetryWithoutBackingUpOldText()
    {
        await using var env = new UiTestEnvironment();
        await using var settings = new SettingsService(env.Paths.SettingsFile);
        var path = env.Paths.ClipboardHistoryFile;
        File.WriteAllText(path, """{"items":[{"text":"sample"}]}""");
        await using var history = new ClipboardHistoryService(new ClipboardService(NullLogger<ClipboardService>.Instance),
            settings, env.Paths, NullLogger<ClipboardHistoryService>.Instance);
        using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            var error = await Record.ExceptionAsync(history.ClearAsync);
            Assert.True(error is IOException or UnauthorizedAccessException);
        }
        await history.FlushAsync();
        Assert.Empty(JsonFiles.Read<ClipboardHistoryState>(path)!.Items);
        Assert.False(File.Exists(JsonFiles.GetBackupPath(path)));
    }

    [AvaloniaFact]
    public async Task LayoutTracksContentAfterMountAndStopsAtWorkAreaLimit()
    {
        await using var env = new UiTestEnvironment();
        await using var settings = new SettingsService(env.Paths.SettingsFile);
        var clipboard = new ClipboardService(NullLogger<ClipboardService>.Instance);
        using var history = new ClipboardHistoryService(clipboard, settings, env.Paths,
            NullLogger<ClipboardHistoryService>.Instance);
        using var memory = new MemoryOptimizer();
        var window = CreateWindow(env, settings, clipboard, history, memory);
        var plugin = new LayoutPlugin();
        plugin.Release.TrySetResult();
        try
        {
            await RegisterLayoutAsync(env, plugin);
            var command = Assert.Single(env.Plugins.Commands);
            window.Show();
            await env.ViewModel.ActivateHotkeyAsync(command);
            Assert.True(env.ViewModel.IsLayoutOpen);
            async Task SettleAsync()
            {
                window.UpdateLayout();
                await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() => { },
                    Avalonia.Threading.DispatcherPriority.Background);
                window.UpdateLayout();
            }

            await SettleAsync();
            var root = plugin.Panel!;
            var scroll = plugin.Scroll!;
            var initial = window.Height;
            root.Children.Add(new Border { Height = 230 });
            await SettleAsync();
            Assert.True(window.Height > initial);
            Assert.Equal(230, root.Bounds.Height, 1);

            root.Children.Add(new Border { Height = 10000 });
            await SettleAsync();
            var screen = window.Screens.Primary!;
            Assert.InRange(window.Height, 300, screen.WorkingArea.Height / screen.Scaling);
            Assert.True(scroll.Extent.Height > scroll.Viewport.Height);
            Assert.Equal(screen.WorkingArea.Height / screen.Scaling - 120 + WindowService.SearchBarHeight, window.Height, 1);

            root.Children.Clear();
            await SettleAsync();
            Assert.Equal(initial, window.Height);
        }
        finally
        {
            await window.CloseLayoutAsync(false, false);
            window.PrepareForExit();
            window.Close();
        }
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
        var window = CreateWindow(env, settings, clipboard, history, memory);
        var plugin = new LayoutPlugin();
        try
        {
            await RegisterLayoutAsync(env, plugin);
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

    private static MainWindow CreateWindow(UiTestEnvironment env, SettingsService settings,
        ClipboardService clipboard, ClipboardHistoryService history, MemoryOptimizer memory) =>
        new(env.ViewModel, env.Plugins, settings,
            new StoreService(env.Paths, NullLogger<StoreService>.Instance), clipboard, history,
            new IconService(NullLogger<IconService>.Instance), env.Paths, NullLogger<MainWindow>.Instance,
            NullLoggerFactory.Instance, memory);

    private static async Task RegisterLayoutAsync(UiTestEnvironment env, LayoutPlugin plugin)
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
    }

    private sealed class LayoutPlugin : IPlugin, IUiCommandHandler
    {
        public ScrollViewer? Scroll { get; private set; }
        public StackPanel? Panel { get; private set; }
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
            Panel = new StackPanel();
            Scroll = new ScrollViewer { Content = Panel };
            return new SlowLayout(Release.Task, Scroll);
        }
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class SlowLayout(Task release, Control panel) : ILayout
    {
        public Control Root { get; } = panel;
        public string? SearchBoxPlaceholder => null;
        public void OnSearchTextChanged(string text) { }
        public async ValueTask DisposeAsync()
        {
            await release;
        }
    }
}
