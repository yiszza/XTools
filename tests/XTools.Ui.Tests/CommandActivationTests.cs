using XTools.Contracts;
using XTools.Core.Manifest;
using XTools.Core.Settings;
using XTools.ViewModels;
using Xunit;

namespace XTools.Ui.Tests;

public sealed class CommandActivationTests
{
    [Fact]
    public async Task UnmatchedQueryStillShowsTheEmptyHint()
    {
        await using var env = new UiTestEnvironment();
        var vm = env.ViewModel;
        vm.QueryText = "no-matching-command";
        await vm.RefreshAsync();

        Assert.Empty(vm.TopItems);
        Assert.Empty(vm.ResultRows);
        Assert.True(vm.IsEmptyHintVisible);
    }

    [Theory]
    [InlineData("action", CommandReturnType.Action, "query")]
    [InlineData("apps", CommandReturnType.Results, "query/item")]
    [InlineData("results", CommandReturnType.Results, "query/item")]
    [InlineData("action", CommandReturnType.Action, "", true)]
    [InlineData("capture", CommandReturnType.Action, "hotkey", true)]
    [InlineData("capture", CommandReturnType.Action, "query")]
    [InlineData("results", CommandReturnType.Results, "results/item", true)]
    public async Task ActivationUsesTheSelectedCommandAndAppliesItsActionOnce(
        string commandId, CommandReturnType type, string expected, bool hotkey = false)
    {
        await using var env = new UiTestEnvironment();
        var actions = new WindowActions();
        var vm = env.ViewModel;
        vm.Actions = actions;
        await env.Plugins.RegisterBuiltinAsync(new PluginDescriptor
        {
            Manifest = new PluginManifest { Id = "builtin", Name = "Test", Version = "1.0.0" },
            Directory = env.Root,
            EntryAssemblyPath = string.Empty,
            Commands = [
                new CommandDefinition
                {
                    Id = commandId, Name = commandId, ReturnType = type, Hotkey = "Ctrl+Alt+T",
                    Match = new MatchRule { InputTypes = [InputType.Text] },
                },
            ],
        }, commandId == "capture" ? new CapturePlugin() : new TestPlugin(commandId));

        await vm.AddPastedInputAsync(LauncherInput.FromText("query"));
        if (commandId == "action")
        {
            Assert.False(vm.IsEmptyHintVisible);
            Assert.Empty(vm.ResultRows);
        }
        if (commandId == "apps")
        {
            var quickApp = Assert.Single(vm.QuickApps);
            await vm.RefreshAsync();
            Assert.Same(quickApp, Assert.Single(vm.QuickApps));
        }

        if (hotkey)
        {
            var command = Assert.Single(env.Plugins.Commands);
            Assert.Equal("Ctrl+Alt+T", command.Hotkey);
            await vm.ActivateHotkeyAsync(command);
        }

        if (commandId == "results")
        {
            var row = Assert.Single(vm.ResultRows);
            Assert.False(row.HasSubtitle);
            await vm.ActivateRowAsync(row);
        }
        else if (!hotkey)
        {
            var selected = Assert.Single(vm.TopItems);
            Assert.Same(selected, vm.SelectedTopItem);
            Assert.True(selected.IsSelected);
            vm.ClearTopSelection();
            Assert.False(selected.IsSelected);
            vm.SelectTopItem(0);
            Assert.True(vm.HasTopSelection);
            await vm.ActivateTopSelectionAsync();
        }

        Assert.Equal(new CommandAction.CopyText(expected), Assert.Single(actions.Applied));
    }

    [Fact]
    public async Task CommandStripOnlyMaterializesVisibleCommandsAndReusesThem()
    {
        await using var env = new UiTestEnvironment();
        await RegisterManyCommandsAsync(env);
        var vm = env.ViewModel;
        await vm.AddPastedInputAsync(LauncherInput.FromText("query"));
        var visible = vm.TopItems.ToArray();
        Assert.Equal(9, visible.Length);
        Assert.Equal(visible, vm.CommandItems);
        await vm.RefreshAsync();
        Assert.Equal(visible, vm.TopItems);
        await vm.AddPastedInputAsync(LauncherInput.FromText("query 29"));
        Assert.Equal("command-29", vm.TopItems[0].Entry.CommandId);
    }

    [Fact]
    public async Task HomeRefreshKeepsUnchangedTilesAndSelection()
    {
        await using var env = new UiTestEnvironment();
        await RegisterManyCommandsAsync(env);
        var vm = env.ViewModel;
        await vm.InitializeAsync();
        vm.MoveHomeSelection(1, 0);
        var tiles = vm.RecentItems.ToArray();
        Assert.Equal(18, tiles.Length);
        var changes = 0;
        vm.RecentItems.CollectionChanged += (_, _) => changes++;

        await vm.AddPastedInputAsync(LauncherInput.FromText("query"));
        vm.ClearAll();
        await vm.RefreshAsync();

        Assert.True(vm.IsHomeVisible);
        Assert.Equal(0, changes);
        Assert.Equal(tiles, vm.RecentItems);
        Assert.Same(tiles[1], Assert.Single(vm.RecentItems, item => item.IsSelected));
    }

    private static async Task RegisterManyCommandsAsync(UiTestEnvironment env)
    {
        var commands = Enumerable.Range(0, 30).Select(i => new CommandDefinition
        {
            Id = $"command-{i}", Name = $"query {i}", ReturnType = CommandReturnType.Action,
            Match = new MatchRule { InputTypes = [InputType.Text], Keywords = ["query"] },
        }).ToArray();
        await env.Plugins.RegisterBuiltinAsync(new PluginDescriptor
        {
            Manifest = new PluginManifest { Id = "test", Name = "Test", Version = "1.0.0" },
            Directory = env.Root, EntryAssemblyPath = string.Empty, Commands = commands,
        }, new ManyCommandsPlugin(commands));
    }

    private sealed class ManyCommandsPlugin(CommandDefinition[] commands) : IPlugin, IActionCommandHandler
    {
        public Task InitializeAsync(IPluginContext context, CancellationToken token) => Task.CompletedTask;
        public IReadOnlyDictionary<string, ICommandHandler> GetHandlers() =>
            commands.ToDictionary(command => command.Id, _ => (ICommandHandler)this);
        public Task<CommandAction> ExecuteAsync(CommandContext context, LauncherInput input) =>
            Task.FromResult<CommandAction>(new CommandAction.Hide());
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    [Fact]
    public async Task 多行文本输入块把完整文本交给命令()
    {
        await using var env = new UiTestEnvironment();
        var actions = new WindowActions();
        var vm = env.ViewModel;
        vm.Actions = actions;
        await env.Plugins.RegisterBuiltinAsync(new PluginDescriptor
        {
            Manifest = new PluginManifest { Id = "builtin", Name = "Test", Version = "1.0.0" },
            Directory = env.Root,
            EntryAssemblyPath = string.Empty,
            Commands = [
                new CommandDefinition
                {
                    Id = "action", Name = "action", ReturnType = CommandReturnType.Action,
                    Match = new MatchRule { InputTypes = [InputType.Text] },
                },
            ],
        }, new TestPlugin("action"));

        var text = "  " + string.Join('\n', Enumerable.Range(0, 200).Select(index => $"line {index} " + new string('x', 8))) + "\r\n";
        await vm.AddPastedInputAsync(LauncherInput.FromPastedText(text));
        Assert.Equal(text, Assert.Single(vm.InputChips).Text);

        var selected = Assert.Single(vm.TopItems);
        Assert.Same(selected, vm.SelectedTopItem);
        await vm.ActivateTopSelectionAsync();

        Assert.Equal(new CommandAction.CopyText(text), Assert.Single(actions.Applied));
    }

    [Fact]
    public async Task AnEditInvalidatesThePreviousResultBeforeDebounceRuns()
    {
        await using var env = new UiTestEnvironment();
        var actions = new WindowActions();
        var vm = env.ViewModel;
        vm.Actions = actions;
        await env.Plugins.RegisterBuiltinAsync(new PluginDescriptor
        {
            Manifest = new PluginManifest { Id = "test", Name = "Test", Version = "1.0.0" },
            Directory = env.Root, EntryAssemblyPath = string.Empty,
            Commands = [new CommandDefinition
            {
                Id = "results", Name = "Results", ReturnType = CommandReturnType.Results,
                Match = new MatchRule { InputTypes = [InputType.Text], Keywords = ["query"] },
            }],
        }, new TestPlugin("results"));

        await vm.AddPastedInputAsync(LauncherInput.FromText("query"));
        var old = Assert.Single(vm.ResultRows);
        vm.QueryText = "que";
        Assert.Null(vm.SelectedRow);
        await vm.ActivateRowAsync(old);
        Assert.Empty(actions.Applied);

        await vm.RefreshAsync();
        await vm.ActivateRowAsync(Assert.Single(vm.ResultRows));
        Assert.Equal(new CommandAction.CopyText("que/item"), Assert.Single(actions.Applied));
    }

    [Fact]
    public async Task RemovingAHotkeyPersistsUntilResetAndConflictsKeepThePreviousValue()
    {
        await using var env = new UiTestEnvironment();
        var path = Path.Combine(env.Root, "hotkeys.json");
        await using var settings = new SettingsService(path);
        var entry = UiTestEnvironment.CreateLayoutEntry();
        var vm = new HotkeyPageViewModel(settings, _ => null, () => [entry],
            (_, gesture) => gesture == "Alt+Space" ? "conflict" : null);
        vm.BeginRecording(Assert.Single(vm.Rows));
        vm.CommitRecording("Ctrl+Alt+T");
        vm.BeginRecording(Assert.Single(vm.Rows));
        vm.CommitRecording("Alt+Space");
        Assert.Equal("conflict", vm.StatusMessage);
        Assert.Equal("Ctrl+Alt+T", settings.Snapshot().CommandHotkeys[entry.Key]);

        vm.Change(Assert.Single(vm.Rows), "");
        await settings.FlushAsync();
        await using var loaded = new SettingsService(path);
        loaded.Load();
        Assert.Equal("", loaded.Snapshot().CommandHotkeys[entry.Key]);
        vm.Change(Assert.Single(vm.Rows), null);
        Assert.Empty(settings.Snapshot().CommandHotkeys);
    }

    private sealed class WindowActions : IWindowActions
    {
        public List<CommandAction?> Applied { get; } = [];
        public void ShowToast(string message) => Assert.Fail(message);
        public Task ApplyActionAsync(CommandAction? action)
        {
            Applied.Add(action);
            return Task.CompletedTask;
        }
    }

    private sealed class CapturePlugin() : TestPlugin("capture"), IActionCommandHandler
    {
        public bool PreserveLauncherOnHotkey => true;
        public Task<CommandAction> ExecuteHotkeyAsync(CommandContext context, LauncherInput input) =>
            Task.FromResult<CommandAction>(new CommandAction.CopyText("hotkey"));
    }

    private class TestPlugin(string commandId) : IPlugin, IActionCommandHandler, IResultsCommandHandler, IInputMatcher
    {
        public bool CanMatch(LauncherInput input) => input.Text.Length > 0;
        public Task InitializeAsync(IPluginContext context, CancellationToken token) => Task.CompletedTask;
        public IReadOnlyDictionary<string, ICommandHandler> GetHandlers() =>
            new Dictionary<string, ICommandHandler> { [commandId] = this };
        public Task<CommandAction> ExecuteAsync(CommandContext context, LauncherInput input) =>
            Task.FromResult<CommandAction>(new CommandAction.CopyText(input.Text));
        public Task<IReadOnlyList<CommandResultItem>> QueryAsync(CommandContext context, LauncherInput input) =>
            Task.FromResult<IReadOnlyList<CommandResultItem>>([new() { Id = "item", Title = "Item" }]);
        public Task<CommandAction> ActivateAsync(CommandContext context, LauncherInput input, string itemId) =>
            Task.FromResult<CommandAction>(new CommandAction.CopyText($"{input.Text}/{itemId}"));
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
