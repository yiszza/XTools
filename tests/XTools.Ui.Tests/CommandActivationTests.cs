using XTools.Contracts;
using XTools.Core.Manifest;
using XTools.Core.Search;
using XTools.Core.Settings;
using XTools.ViewModels;
using Xunit;

namespace XTools.Ui.Tests;

public sealed class CommandActivationTests
{
    [Fact]
    public async Task SpecificMatchesBeatWebFallbackWithoutOverridingAnExplicitChoice()
    {
        await using var env = new UiTestEnvironment();
        await env.Plugins.RegisterBuiltinAsync(new PluginDescriptor
        {
            Manifest = new PluginManifest { Id = "builtin", Name = "Test", Version = "1.0.0" },
            Directory = env.Root, EntryAssemblyPath = string.Empty,
            Commands = [new CommandDefinition
            {
                Id = "websearch", Name = "Web search", ReturnType = CommandReturnType.Action,
                Match = new MatchRule { InputTypes = [InputType.Text], Keywords = ["search"] },
            }],
        }, new TestPlugin("websearch", fallback: true));

        var vm = env.ViewModel;
        await vm.RefreshAsync();
        Assert.DoesNotContain(vm.RecentItems, item => item.Entry?.CommandId == "websearch");
        await vm.AddPastedInputAsync(LauncherInput.FromText("23*45"));
        var web = Assert.Single(vm.CommandItems);
        Assert.Same(web, vm.SelectedTopItem);
        var calc = ResultNavigationTests.Group("calc", 1);
        vm.BuildRows([calc]);
        Assert.Same(Assert.Single(vm.ResultRows), vm.SelectedRow);
        Assert.Null(vm.SelectedTopItem);
        vm.SelectTopItem(0);
        vm.BuildRows([calc, ResultNavigationTests.Group("other", 1)]);
        Assert.Same(web, vm.SelectedTopItem);
        Assert.Null(vm.SelectedRow);

        await vm.AddPastedInputAsync(LauncherInput.FromText("jsb"));
        var apps = ResultNavigationTests.Group("apps", 1);
        CommandGroup Match(string title) => new()
        {
            Entry = apps.Entry, Score = 0.30, Items = [apps.Items[0] with { Title = title }],
        };
        vm.BuildRows([Match("JavaScript bundle")]);
        Assert.Same(web, vm.SelectedTopItem);
        vm.BuildRows([Match("记事本")]);
        Assert.Same(Assert.Single(vm.QuickApps), vm.SelectedTopItem);
        Assert.Single(vm.TopItems, item => item.IsSelected);

        await vm.AddPastedInputAsync(LauncherInput.FromText("search"));
        vm.BuildRows([Match("Search tools"), calc]);
        Assert.Same(web, vm.SelectedTopItem);
    }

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

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task OnlySuccessfulAppSearchLaunchesContributeToHomeRecents(bool opened)
    {
        await using var env = new UiTestEnvironment();
        await env.Plugins.RegisterBuiltinAsync(new PluginDescriptor
        {
            Manifest = new PluginManifest { Id = "builtin", Name = "Test", Version = "1.0.0" },
            Directory = env.Root, EntryAssemblyPath = string.Empty,
            Commands = [new CommandDefinition
            {
                Id = "apps", Name = "Apps", ReturnType = CommandReturnType.Results,
                Match = new MatchRule { InputTypes = [InputType.Text] },
            }],
        }, new AppLaunchPlugin(opened));

        await env.ViewModel.AddPastedInputAsync(LauncherInput.FromText("Item"));
        await env.ViewModel.ActivateTopSelectionAsync();
        Assert.Equal(opened ? 1 : 0, env.Usage.GetCount("app:item"));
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

    [Fact]
    public async Task UsedCommandsLeadTheHomeGridWithoutDisplacingOtherShortcuts()
    {
        await using var env = new UiTestEnvironment();
        await RegisterManyCommandsAsync(env);
        var vm = env.ViewModel;
        await vm.InitializeAsync();
        Assert.False(vm.ShowingOnlyRecentItems);
        var recent = vm.RecentItems[^1];
        env.Usage.Record(recent.Key);
        await vm.RefreshAsync();
        Assert.Same(recent, vm.RecentItems[0]);
        Assert.Equal(recent.Title, vm.SelectionCaption);
        Assert.Equal(18, vm.RecentItems.Count);
        Assert.False(vm.ShowingOnlyRecentItems);

        vm.MoveHomeSelection(2, 0);
        var selected = Assert.Single(vm.RecentItems, item => item.IsSelected);
        foreach (var item in vm.RecentItems) env.Usage.Record(item.Key);
        await vm.RefreshAsync();
        Assert.True(vm.ShowingOnlyRecentItems);
        Assert.Same(selected, Assert.Single(vm.RecentItems, item => item.IsSelected));
        Assert.Equal(selected.Title, vm.SelectionCaption);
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
    public async Task HotkeysGroupBindingsBeforeRankingByUsageEvenWithConflictsAndFilters()
    {
        await using var env = new UiTestEnvironment();
        static CommandEntry Entry(string id, string? hotkey = null) => new()
        {
            PluginId = "test", PluginName = "Test", CommandId = id, Name = id, Hotkey = hotkey,
            ReturnType = CommandReturnType.Action, Match = new MatchRule { InputTypes = [InputType.Text] },
        };
        var conflict = Entry("A", "Alt+F8");
        var removed = Entry("B", "Alt+F9");
        var bound = Entry("C");
        var popular = Entry("D");
        env.Settings.Update(s => s.CommandHotkeys[removed.Key] = "");
        env.Usage.Record(bound.Key);
        env.Usage.Record(popular.Key);
        env.Usage.Record(popular.Key);
        var vm = new HotkeyPageViewModel(env.Settings, _ => null, () => [conflict, removed, bound, popular],
            (_, _) => null, key => key != conflict.Key, usage: env.Usage);
        vm.Filter = "test";
        Assert.Equal(["A", "D", "C", "B"], vm.Rows.Select(row => row.Name));
        vm.BeginRecording(vm.Rows[2]);
        vm.CommitRecording("Ctrl+Alt+C");
        Assert.Equal(["C", "A", "D", "B"], vm.Rows.Select(row => row.Name));
        Assert.Equal(ToastSeverity.Success, vm.Status?.Severity);
        Assert.False(vm.IsRecording);
        Assert.True(vm.Rows[1].Conflict);
        vm.Change(vm.Rows[0], "");
        Assert.Equal(["A", "D", "C", "B"], vm.Rows.Select(row => row.Name));
        vm.BeginRecording(vm.Rows[1]);
        vm.Filter = "Alt+F8";
        Assert.False(vm.IsRecording);
        Assert.Null(vm.RecordingKey);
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
        Assert.Equal(ToastSeverity.Error, vm.Status?.Severity);
        Assert.Equal(entry.Key, vm.RecordingKey);
        Assert.True(vm.IsRecording);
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
        public void ShowToast(ToastMessage message) => Assert.Fail(message.Text);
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

    private sealed class AppLaunchPlugin(bool opened) : TestPlugin("apps")
    {
        public override Task<CommandAction> ActivateAsync(CommandContext context, LauncherInput input, string itemId) =>
            Task.FromResult<CommandAction>(opened ? new CommandAction.Hide() : new CommandAction.KeepOpen("Failed"));
    }

    private class TestPlugin(string commandId, bool fallback = false) : IPlugin, IActionCommandHandler, IResultsCommandHandler, IInputMatcher
    {
        public bool IsFallback => fallback;
        public bool CanMatch(LauncherInput input) => input.Text.Length > 0;
        public Task InitializeAsync(IPluginContext context, CancellationToken token) => Task.CompletedTask;
        public IReadOnlyDictionary<string, ICommandHandler> GetHandlers() =>
            new Dictionary<string, ICommandHandler> { [commandId] = this };
        public Task<CommandAction> ExecuteAsync(CommandContext context, LauncherInput input) =>
            Task.FromResult<CommandAction>(new CommandAction.CopyText(input.Text));
        public Task<IReadOnlyList<CommandResultItem>> QueryAsync(CommandContext context, LauncherInput input) =>
            Task.FromResult<IReadOnlyList<CommandResultItem>>([new() { Id = "item", Title = "Item" }]);
        public virtual Task<CommandAction> ActivateAsync(CommandContext context, LauncherInput input, string itemId) =>
            Task.FromResult<CommandAction>(new CommandAction.CopyText($"{input.Text}/{itemId}"));
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
