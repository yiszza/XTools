using AwAUI.Headless;
using AwAUI.Platform;
using AwAUI.Render;
using AwAUI.Text;
using AwAUI.Themes.Fluent;
using AwAUI.UI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using XTools.Contracts;
using XTools.Core.Manifest;
using XTools.Core.Store;
using XTools.Desktop;
using XTools.Desktop.Views;
using XTools.Desktop.Views.Components;
using XTools.Localization;
using XTools.Platform;
using XTools.ViewModels;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace XTools.Ui.Tests;

public sealed class AwAUIHeadlessComponentTests
{
    private sealed class ResizingContent : Component
    {
        private int _rows = 1;
        private bool _horizontal;

        public void ChangeSize(int count, bool horizontal = false)
        {
            _rows = count;
            _horizontal = horizontal;
            Invalidate();
        }

        protected override Node Build() => new Div
        {
            Class = _horizontal ? "xt-row" : "xt-col",
            Children = [.. Enumerable.Range(0, _rows).Select(_ => new Div { Class = "xt-tile-icon" })],
        };
    }

    [Fact]
    public async Task PluginCanGrowAndShrinkWithoutLauncherModelChanges()
    {
        await using var env = new UiTestEnvironment();
        using var services = CreateHost(env);
        var content = new ResizingContent();
        env.ViewModel.BeginLayout(UiTestEnvironment.CreateLayoutEntry(), new UiTestEnvironment.FakeLayout { Root = content });
        var view = new LauncherView { App = new LauncherApplication(services) };
        WithHost(view, host =>
        {
            var initial = view.DesiredSize;
            Assert.True(initial.Height > 0);
            content.ChangeSize(30);
            host.RunFrame();
            host.RunFrame();
            Assert.True(view.DesiredSize.Height > WindowService.MaxPluginHeight, view.DesiredSize.ToString());
            var scroll = Find(host.Root.RootElement, n => n.HasClass("xt-layout-scroll"))!.ScrollController!;
            Assert.True(scroll.MaxOffset.Y > 0);
            content.ChangeSize(30, horizontal: true);
            host.RunFrame();
            host.RunFrame();
            Assert.True(view.DesiredSize.Width > WindowService.MaxWidth, view.DesiredSize.ToString());
            Assert.True(scroll.MaxOffset.X > 0);
            content.ChangeSize(1);
            host.RunFrame();
            host.RunFrame();
            Assert.Equal(initial, view.DesiredSize);
            Assert.Equal(0, scroll.MaxOffset.X);
            Assert.Equal(0, scroll.MaxOffset.Y);
        });
    }

    [Fact]
    public async Task SingleActionFillsTheStripAndMultiTileSearchShowsTheSelectedName()
    {
        await using var env = new UiTestEnvironment();
        using var services = CreateHost(env);
        var vm = env.ViewModel;
        vm.IsHomeVisible = false;
        vm.BuildRows([ResultNavigationTests.Group("apps", 1)]);
        WithHost(new LauncherView { App = new LauncherApplication(services) }, host =>
        {
            var root = host.Root.RootElement;
            var strip = Find(root, n => n.HasClass("xt-command-strip"))!;
            var tile = Find(strip, n => n.HasClass("xt-tile"))!;
            Assert.True(tile.GetBoundingClientRect().Width >= strip.GetBoundingClientRect().Width - 4);
            Assert.NotNull(Find(tile, n => n.HasClass("xt-return-key")));
            Assert.Null(Find(root, n => n.HasClass("xt-selection-caption")));

            vm.BuildRows([ResultNavigationTests.Group("apps", 3)]);
            host.RunFrame();
            Assert.NotNull(Find(root, n => n.HasClass("xt-selection-caption")));
            Press(host, PhysicalKey.ArrowRight, "ArrowRight");
            Assert.Equal("apps 1", vm.SelectedTopItem?.Title);
            Assert.True(Find(root, "search")!.IsFocused);
        });
    }

    [Fact]
    public async Task ThreeColumnHomeKeepsNamesBesideIconsAndMovesByVisualRow()
    {
        await using var env = new UiTestEnvironment();
        using var services = CreateHost(env);
        var vm = env.ViewModel;
        var icons = new IconService(NullLogger<IconService>.Instance);
        for (var i = 0; i < 8; i++)
            vm.RecentItems.Add(HomeItemViewModel.FromCommand(UiTestEnvironment.CreateLayoutEntry(), icons));
        vm.MoveHomeSelection(0, 0);
        WithHost(new LauncherView { App = new LauncherApplication(services) }, host =>
        {
            var grid = Find(host.Root.RootElement, n => n.HasClass("xt-tile-grid"));
            Assert.NotNull(grid);
            var tile = grid.Children[0];
            var label = Find(tile, n => n.HasClass("xt-tile-label"))!.GetBoundingClientRect();
            var icon = Find(tile, n => n.HasClass("xt-tile-icon"))!.GetBoundingClientRect();
            Assert.True(label.Left >= icon.Right && label.Width > 100);
            Assert.Equal(tile.GetBoundingClientRect().Left, grid.Children[3].GetBoundingClientRect().Left);
            Assert.True(grid.Children[3].GetBoundingClientRect().Top >= tile.GetBoundingClientRect().Bottom);
            Press(host, PhysicalKey.ArrowDown, "ArrowDown");
            Assert.True(vm.RecentItems[3].IsSelected);
            Press(host, PhysicalKey.ArrowRight, "ArrowRight");
            Press(host, PhysicalKey.ArrowUp, "ArrowUp");
            Assert.True(vm.RecentItems[1].IsSelected);
            Press(host, PhysicalKey.ArrowUp, "ArrowUp");
            Assert.True(vm.RecentItems[1].IsSelected);
        }, 600);
    }

    [Fact]
    public async Task HomeStartsAtThreeRowsAndExpandsWithoutChangingSelection()
    {
        await using var env = new UiTestEnvironment();
        using var services = CreateHost(env);
        var vm = env.ViewModel;
        var icons = new IconService(NullLogger<IconService>.Instance);
        var view = new LauncherView { App = new LauncherApplication(services) };
        WithHost(view, host =>
        {
            var root = host.Root.RootElement;
            void Fill(int count)
            {
                while (vm.RecentItems.Count < count)
                    vm.RecentItems.Add(HomeItemViewModel.FromCommand(UiTestEnvironment.CreateLayoutEntry(), icons));
                view.RefreshFromHost();
                host.RunFrame();
                host.RunFrame();
            }

            Fill(9);
            var compact = view.DesiredSize.Height;
            Assert.Null(Find(root, n => n.HasClass("xt-home-expand")));
            Fill(18);
            Assert.Equal(compact, view.DesiredSize.Height);
            var header = Find(root, n => n.HasClass("xt-home-header"))!;
            var top = header.GetBoundingClientRect().Top;
            Press(host, PhysicalKey.PageDown, "PageDown");
            Assert.True(vm.RecentItems[9].IsSelected);
            var scroll = Find(root, n => n.HasClass("xt-home-scroll"))!;
            Assert.True(scroll.ScrollController!.OffsetY > 0);
            Assert.Equal(top, header.GetBoundingClientRect().Top);
            Press(host, PhysicalKey.PageUp, "PageUp");
            Assert.True(vm.RecentItems[0].IsSelected);
            Assert.Equal(0, scroll.ScrollController.OffsetY);
            host.Root.Input.DispatchClick(Find(root, n => n.HasClass("xt-home-expand"))!);
            host.RunFrame();
            Assert.True(view.DesiredSize.Height > compact);
            host.Root.Input.DispatchClick(Find(root, n => n.HasClass("xt-home-expand"))!);
            host.RunFrame();
            Assert.Equal(compact, view.DesiredSize.Height);
            Assert.True(vm.RecentItems[0].IsSelected);
        }, width: 760, height: 340);
    }

    [Fact]
    public async Task HomeScrollFollowsKeyboardSelectionInAShortWorkArea()
    {
        await using var env = new UiTestEnvironment();
        using var services = CreateHost(env);
        var vm = env.ViewModel;
        var icons = new IconService(NullLogger<IconService>.Instance);
        for (var i = 0; i < 18; i++)
            vm.RecentItems.Add(HomeItemViewModel.FromCommand(UiTestEnvironment.CreateLayoutEntry(), icons));
        vm.MoveHomeSelection(0, 0);
        WithHost(new LauncherView { App = new LauncherApplication(services) }, host =>
        {
            var root = host.Root.RootElement;
            var scroll = Find(root, n => n.HasClass("xt-home-scroll"))!;
            var viewport = scroll.GetBoundingClientRect();
            var tiles = Find(root, n => n.HasClass("xt-tile-grid"))!;
            for (var i = 0; i < 5; i++) Press(host, PhysicalKey.ArrowDown, "ArrowDown");
            Assert.True(scroll.ScrollController!.OffsetY > 0);
            Assert.True(vm.RecentItems[15].IsSelected);
            Assert.True(tiles.Children[15].GetBoundingClientRect().Bottom <= viewport.Bottom + 1);
            for (var i = 0; i < 5; i++) Press(host, PhysicalKey.ArrowUp, "ArrowUp");
            Assert.True(vm.RecentItems[0].IsSelected);
            Assert.True(tiles.Children[0].GetBoundingClientRect().Top >= viewport.Top - 1);
        }, width: 760, height: 300);
    }

    [Fact]
    public async Task ClipboardCopyHintOnlyAppearsForSelectedHistoryEntries()
    {
        await using var env = new UiTestEnvironment();
        using var services = CreateHost(env);
        var vm = env.ViewModel;
        vm.IsHomeVisible = false;
        var history = ResultNavigationTests.Group("clipboard", 3);
        vm.BuildRows([new XTools.Core.Search.CommandGroup
        {
            Entry = history.Entry, Score = 1,
            Items = [history.Items[0], history.Items[1] with { Id = "empty" },
                history.Items[2] with { Id = "__clear_clipboard_history__" }],
        }]);
        vm.SelectFirstResult();
        WithHost(new LauncherView { App = new LauncherApplication(services) }, host =>
        {
            var root = host.Root.RootElement;
            Assert.NotNull(Find(root, n => n.HasClass("xt-copy-hint")));
            Press(host, PhysicalKey.ArrowDown, "ArrowDown");
            Assert.Null(Find(root, n => n.HasClass("xt-copy-hint")));
            Press(host, PhysicalKey.ArrowDown, "ArrowDown");
            Assert.Null(Find(root, n => n.HasClass("xt-copy-hint")));
            Assert.NotNull(Find(root, n => n.HasClass("is-destructive") && n.HasClass("is-selected")));
        });
    }

    [Fact]
    public async Task WebAlternativeStaysBelowResultsAndTabVisitsEachSection()
    {
        await using var env = new UiTestEnvironment();
        using var services = CreateHost(env);
        var vm = env.ViewModel;
        vm.IsHomeVisible = false;
        var web = new CommandStripItemViewModel(new XTools.Core.Search.CommandEntry
        {
            PluginId = "builtin", PluginName = "Built-in", CommandId = "websearch", Name = "Search",
            ReturnType = CommandReturnType.Action, Match = new() { InputTypes = [InputType.Text] },
        }, new IconService(NullLogger<IconService>.Instance));
        vm.CommandItems.Add(web);
        vm.HasCommandItems = true;
        var history = ResultNavigationTests.Group("clipboard", 3);
        vm.BuildRows([history]);
        vm.SelectFirstResult();
        WithHost(new LauncherView { App = new LauncherApplication(services) }, host =>
        {
            var root = host.Root.RootElement;
            var footer = Find(root, n => n.HasClass("xt-web-bar"));
            Assert.NotNull(footer);
            Assert.True(Find(root, n => n.HasClass("xt-results-scroll"))!.GetBoundingClientRect().Bottom
                <= footer.GetBoundingClientRect().Top + 1);
            Press(host, PhysicalKey.Tab, "Tab");
            Assert.Same(web, vm.SelectedTopItem);
            Press(host, PhysicalKey.Tab, "Tab");
            Assert.Same(vm.ResultRows[0], vm.SelectedRow);

            vm.BuildRows([ResultNavigationTests.Group("apps", 5), history]);
            host.RunFrame();
            Press(host, PhysicalKey.Tab, "Tab", KeyModifiers.Shift);
            Assert.Same(vm.QuickApps[0], vm.SelectedTopItem);
            Press(host, PhysicalKey.ArrowDown, "ArrowDown");
            Assert.Same(vm.QuickApps[3], vm.SelectedTopItem);
            Press(host, PhysicalKey.ArrowDown, "ArrowDown");
            Assert.Same(vm.ResultRows[0], vm.SelectedRow);
            Press(host, PhysicalKey.Tab, "Tab");
            Assert.Same(web, vm.SelectedTopItem);
            Press(host, PhysicalKey.Tab, "Tab");
            Assert.Same(vm.QuickApps[0], vm.SelectedTopItem);
            Assert.True(Find(root, "search")!.IsFocused);
        });
    }

    [Fact]
    public async Task HomeClipboardShortcutStartsOneEditableSearchAndEscapeReturnsHome()
    {
        await using var env = new UiTestEnvironment();
        using var services = CreateHost(env);
        var vm = env.ViewModel;
        WithHost(new LauncherView { App = new LauncherApplication(services) }, host =>
        {
            var root = host.Root.RootElement;
            var shortcut = Find(root, n => n.HasClass("xt-home-clipboard"));
            Assert.NotNull(shortcut);
            Assert.Null(Find(shortcut, n => n.HasClass("xt-key-hint")));
            host.Root.Input.DispatchClick(shortcut);
            host.RunFrame();
            Assert.Equal("cb ", vm.QueryText);
            Assert.Empty(vm.SearchChips);
            Assert.True(Find(root, "search")!.IsFocused);
            host.Root.Input.DispatchTextInput("example");
            host.RunFrame();
            Assert.Equal("cb example", vm.QueryText);
            Press(host, PhysicalKey.Escape, "Escape");
            Assert.True(vm.IsHomeVisible);
            Assert.Empty(vm.QueryText);
        });
    }

    [Theory]
    [InlineData("welcome-calculate", "12*8")]
    [InlineData("welcome-history", "cb ")]
    public async Task WelcomeExamplesOpenAnEditableQuery(string id, string expected)
    {
        await using var env = new UiTestEnvironment();
        using var services = CreateHost(env);
        string? example = null;
        var view = new WelcomeView { App = new LauncherApplication(services), Start = query => example = query };
        WithHost(view, host =>
        {
            var button = Find(host.Root.RootElement, id);
            Assert.NotNull(button);
            host.Root.Input.DispatchClick(button);
            Assert.Equal(expected, example);
            Assert.True(env.Settings.Snapshot().WelcomeShown);
        }, 556);
    }

    [Fact]
    public async Task HomeAndResultHeightsFollowRenderedRows()
    {
        await using var env = new UiTestEnvironment();
        using var services = CreateHost(env);
        var vm = env.ViewModel;
        var icons = new IconService(NullLogger<IconService>.Instance);
        var view = new LauncherView { App = new LauncherApplication(services) };
        WithHost(view, host =>
        {
            float Height()
            {
                view.RefreshFromHost();
                host.RunFrame();
                host.RunFrame();
                return view.DesiredSize.Height;
            }

            var empty = Height();
            for (var i = 0; i < MainViewModel.HomeColumns; i++)
                vm.RecentItems.Add(HomeItemViewModel.FromCommand(UiTestEnvironment.CreateLayoutEntry(), icons));
            var oneRow = Height();
            Assert.True(oneRow > empty);
            vm.RecentItems.Add(HomeItemViewModel.FromCommand(UiTestEnvironment.CreateLayoutEntry(), icons));
            Assert.True(Height() > oneRow);
            vm.RecentItems.RemoveAt(0);
            Assert.Equal(oneRow, Height());

            vm.IsHomeVisible = false;
            vm.BuildRows([ResultNavigationTests.Group("short", 2)]);
            var shortList = Height();
            vm.BuildRows([ResultNavigationTests.Group("a", 4), ResultNavigationTests.Group("b", 4), ResultNavigationTests.Group("c", 4)]);
            Assert.True(Height() > WindowService.MaxListHeight);
            var scroll = Find(host.Root.RootElement, n => n.HasClass("xt-results-scroll"))!.ScrollController!;
            Assert.True(scroll.MaxOffset.Y > 0);
            vm.SelectFirstResult();
            for (var i = 0; i < vm.ResultRows.Count - 1; i++)
                Press(host, PhysicalKey.ArrowDown, "ArrowDown");
            Assert.Same(vm.ResultRows[^1], vm.SelectedRow);
            Assert.True(scroll.OffsetY > 0);
            vm.BuildRows([ResultNavigationTests.Group("short", 2)]);
            Assert.Equal(shortList, Height());
            Assert.Equal(0, scroll.MaxOffset.Y);
        });
    }

    [Fact]
    public async Task LateGroupsKeepTheChosenRowOnScreenAndPageKeysMoveByViewport()
    {
        await using var env = new UiTestEnvironment();
        using var services = CreateHost(env);
        var vm = env.ViewModel;
        vm.IsHomeVisible = false;
        var files = ResultNavigationTests.Group("files", 30);
        vm.BuildRows([files]);
        WithHost(new LauncherView { App = new LauncherApplication(services) }, host =>
        {
            var root = host.Root.RootElement;
            var stack = Find(root, n => n.HasClass("xt-results-stack"))!;
            var viewport = stack.Parent!.GetBoundingClientRect();
            void AssertVisible()
            {
                var item = stack.Children[vm.ResultRows.IndexOf(vm.SelectedRow!)];
                var row = Find(item, n => n.HasClass("is-selected"))!.GetBoundingClientRect();
                Assert.True(row.Top >= viewport.Top && row.Bottom <= viewport.Bottom, $"{row} outside {viewport}");
                Assert.True(Find(root, "search")!.IsFocused);
            }

            Press(host, PhysicalKey.ArrowDown, "ArrowDown");
            var selected = vm.SelectedRow;
            vm.BuildRows([ResultNavigationTests.Group("first", 4), ResultNavigationTests.Group("second", 4),
                ResultNavigationTests.Group("third", 4), files]);
            host.RunFrame();
            host.RunFrame();
            Assert.Same(selected, vm.SelectedRow);
            AssertVisible();
            for (var i = 0; i < 3; i++) Press(host, PhysicalKey.ArrowDown, "ArrowDown");
            Assert.True(vm.SelectedRow!.IsMoreRow);
            Press(host, PhysicalKey.Enter, "Enter");
            Assert.Equal(files.Items[4].Id, vm.SelectedRow!.ItemId);
            AssertVisible();
            var before = vm.ResultRows.IndexOf(vm.SelectedRow);
            Press(host, PhysicalKey.PageDown, "PageDown");
            Assert.InRange(vm.ResultRows.IndexOf(vm.SelectedRow!), before + 7, before + 10);
            AssertVisible();
            Press(host, PhysicalKey.PageUp, "PageUp");
            Assert.Equal(before, vm.ResultRows.IndexOf(vm.SelectedRow!));
            AssertVisible();
        });
    }

    [Fact]
    public async Task LauncherUpdatesMountedTilesAndRowsWithoutRebuildingTheList()
    {
        await using var env = new UiTestEnvironment();
        using var services = CreateHost(env);
        var vm = env.ViewModel;
        vm.IsHomeVisible = false;
        var group = ResultNavigationTests.Group("files", 2);
        var apps = ResultNavigationTests.Group("apps", 2);
        vm.BuildRows([apps, group]);
        var view = new LauncherView { App = new LauncherApplication(services) };
        WithHost(view, host =>
        {
            var root = host.Root.RootElement;
            var tile = Find(root, node => node.HasClass("xt-tile"))!;
            var stack = Find(root, node => node.HasClass("xt-results-stack"))!;
            Element Row(int index) => Find(stack.Children[index], node => node.HasClass("xt-result-item"))!;

            Assert.True(tile.HasClass("is-selected"));
            Press(host, PhysicalKey.ArrowDown, "ArrowDown");
            Assert.False(tile.HasClass("is-selected"));
            Assert.True(Row(0).HasClass("is-selected"));
            var hint = Find(Row(0), n => n.HasClass("xt-key-hint"));
            Assert.NotNull(hint);
            Assert.Equal("\uE751", hint.TextContent);
            Assert.Equal("Enter", hint.AriaLabel);
            Press(host, PhysicalKey.ArrowDown, "ArrowDown");
            Assert.False(Row(0).HasClass("is-selected"));
            Assert.True(Row(1).HasClass("is-selected"));
            Assert.Null(Find(Row(0), n => n.HasClass("xt-return-key")));
            Assert.NotNull(Find(Row(1), n => n.HasClass("xt-return-key")));

            vm.ResultRows[0].IsHovered = true;
            host.RunFrame();
            Assert.True(Row(0).HasClass("is-hovered"));
            vm.BuildRows([apps, new XTools.Core.Search.CommandGroup
            {
                Entry = group.Entry, Score = 1,
                Items = [group.Items[0] with { Icon = IconSpec.FromEmoji("A"), Subtitle = "detail" }, group.Items[1]],
            }]);
            host.RunFrame();
            Assert.NotNull(Find(Row(0), node => node.HasClass("emoji")));
            Assert.NotNull(Find(Row(0), node => node.HasClass("xt-result-subtitle")));
            Assert.True(Row(1).HasClass("is-selected"));
        });
        Assert.False(vm.ResultRows[0].IsHovered);
    }

    [Fact]
    public void MountedIconTracksImageAndEmojiChanges()
    {
        var icons = new IconService(NullLogger<IconService>.Instance);
        var item = HomeItemViewModel.FromCommand(UiTestEnvironment.CreateLayoutEntry(), icons);
        WithHost(new IconView { Item = item }, host =>
        {
            var root = host.Root.RootElement;
            Assert.NotNull(Find(root, node => node.HasClass("xt-icon-image")));
            item.Image = null;
            item.Emoji = "B";
            host.RunFrame();
            Assert.Null(Find(root, node => node.HasClass("xt-icon-image")));
            Assert.NotNull(Find(root, node => node.HasClass("emoji")));
        });
    }

    private sealed class ObservableLayout : ILayout
    {
        public Node Root => new Div();
        public string? SearchBoxPlaceholder => null;
        public event Action? LayoutInvalidated;
        public int SubscriberCount => LayoutInvalidated?.GetInvocationList().Length ?? 0;
        public List<int> SubscribersAtDisposal { get; } = [];
        public ValueTask DisposeAsync()
        {
            SubscribersAtDisposal.Add(SubscriberCount);
            return ValueTask.CompletedTask;
        }
    }

    private sealed class LayoutPlugin : IPlugin, IUiCommandHandler
    {
        public ObservableLayout Page { get; } = new();
        public ILayoutContext? Context { get; private set; }
        public bool ReleasedBeforeUnload { get; private set; }
        public ILayout GetSettingsPage() => Page;
        public ILayout CreateLayout(ILayoutContext context, LauncherInput input)
        {
            Context = context;
            return Page;
        }
        public Task InitializeAsync(IPluginContext context, CancellationToken token) => Task.CompletedTask;
        public IReadOnlyDictionary<string, ICommandHandler> GetHandlers() =>
            new Dictionary<string, ICommandHandler> { ["show"] = this };
        public ValueTask DisposeAsync()
        {
            ReleasedBeforeUnload = Page.SubscribersAtDisposal.Count == 1;
            return ValueTask.CompletedTask;
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task UnloadWaitsForTheActualFrameBeforeDisposingPluginUi(bool settings)
    {
        await using var env = new UiTestEnvironment();
        using var services = CreateHost(env);
        var app = new LauncherApplication(services);
        var plugin = new LayoutPlugin();
        await env.Plugins.RegisterBuiltinAsync(new PluginDescriptor
        {
            Manifest = new PluginManifest { Id = "probe", Name = "Probe", Version = "1.0.0" },
            Directory = env.Root,
            EntryAssemblyPath = string.Empty,
            Commands = [new CommandDefinition
            {
                Id = "show", Name = "Show", ReturnType = CommandReturnType.Ui,
                Match = new MatchRule { InputTypes = [InputType.Text] },
            }],
        }, plugin);
        var launcher = new LauncherView { App = app };
        var controller = new LauncherLayoutController(env.ViewModel, env.Plugins, launcher,
            ImmediateUiDispatcher.Instance, app, NullLogger.Instance);
        if (!settings) await env.ViewModel.ActivateCommandAsync(Assert.Single(env.Plugins.Commands));

        Task unload = Task.CompletedTask;
        Task duplicate = Task.CompletedTask;
        WithHost(settings ? new PluginSettingsPanel { App = app, PluginId = "probe" } : launcher, host =>
        {
            Assert.Equal(1, plugin.Page.SubscriberCount);
            unload = env.Plugins.DisposeAsync().AsTask();
            if (!settings)
            {
                Assert.True(plugin.Context!.CancellationToken.IsCancellationRequested);
                duplicate = controller.CloseAsync(true, false);
                Assert.False(duplicate.IsCompleted);
            }
            Assert.False(unload.IsCompleted);
            Assert.Empty(plugin.Page.SubscribersAtDisposal);
            host.RunFrame();
            Assert.Equal(0, plugin.Page.SubscriberCount);
        });
        await Task.WhenAll(unload, duplicate).WaitAsync(TimeSpan.FromSeconds(3));
        Assert.Equal([0], plugin.Page.SubscribersAtDisposal);
        Assert.True(plugin.ReleasedBeforeUnload);
        Assert.Null(controller.Current);
        await controller.StopAsync();
    }

    [Fact]
    public async Task LauncherReleaseWaitsForMountedLayoutAndIgnoresPreviousMounts()
    {
        await using var env = new UiTestEnvironment();
        using var services = CreateHost(env);
        var view = new LauncherView { App = new LauncherApplication(services) };
        WithHost(view, host =>
        {
            Assert.True(view.LayoutDetached.IsCompletedSuccessfully);
            for (var i = 0; i < 2; i++)
            {
                var layout = new ObservableLayout();
                env.ViewModel.BeginLayout(UiTestEnvironment.CreateLayoutEntry(), layout);
                host.RunFrame();
                Assert.Equal(1, layout.SubscriberCount);
                env.ViewModel.EndLayout(true, false);
                var detached = view.LayoutDetached;
                Assert.False(detached.IsCompleted);
                host.RunFrame();
                Assert.True(detached.IsCompletedSuccessfully);
                Assert.Equal(0, layout.SubscriberCount);
            }
        });
    }

    private sealed class FaultingLayout(string failure) : ILayout
    {
        public Node Root => new Div { Id = "plugin-content" };
        public string? SearchBoxPlaceholder => null;
        public event Action? LayoutInvalidated
        {
            add { if (failure == "subscribe") throw new InvalidOperationException(failure); }
            remove { if (failure == "unsubscribe") throw new InvalidOperationException(failure); }
        }
        public Node BuildNode() => failure == "render" ? throw new InvalidOperationException(failure) : Root;
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    [Theory]
    [InlineData("subscribe")]
    [InlineData("unsubscribe")]
    [InlineData("render")]
    public void LayoutFailureDoesNotPreventUnmount(string failure)
    {
        Task? detached = null;
        var errors = new List<(string Operation, string Message)>();
        var view = new PluginLayoutHost
        {
            OnFailure = (_, stage, error) => errors.Add((stage, error.Message)),
            Layout = new FaultingLayout(failure),
            TrackDetach = task => detached = task,
        };
        WithHost(view, host =>
        {
            if (failure != "render") Assert.NotNull(Find(host.Root.RootElement, "plugin-content"));
        });
        Assert.True(detached?.IsCompletedSuccessfully);
        Assert.Equal((failure, failure), Assert.Single(errors));
    }

    [Fact]
    public void PluginLayoutHostReleasesItsSubscriptionOnUnmount()
    {
        var layout = new ObservableLayout();
        WithHost(new PluginLayoutHost { Layout = layout }, _ => Assert.Equal(1, layout.SubscriberCount));
        Assert.Equal(0, layout.SubscriberCount);
    }

    [Fact]
    public void SettingRow生成的AwAUI组件挂载插槽并派发真实点击()
    {
        var clicked = 0;
        var button = new Button("执行") { Id = "slot-action", OnClick = _ => clicked++ };
        var row = new SettingRow
        {
            Title = "测试标题", Desc = "测试说明", Last = true,
            Children = [button],
        };

        WithHost(row, host =>
        {
            var element = Find(host.Root.RootElement, "slot-action");
            Assert.NotNull(element);
            host.Root.Input.DispatchClick(element!);
            Assert.Equal(1, clicked);
        });
    }

    [Fact]
    public void LayoutBuilder按钮在AwAUI宿主中通过Input系统触发回调()
    {
        var clicks = 0;
        var card = LayoutBuilder.CreateCard(LayoutBuilder.CreateButton("运行", () => clicks++));
        // Locate generated button through child hierarchy.
        WithHost(card, host =>
        {
            var buttonElement = Find(host.Root.RootElement, node => node.Tag == "button");
            Assert.NotNull(buttonElement);
            host.Root.Input.DispatchClick(buttonElement!);
            Assert.Equal(1, clicks);
        });
    }

    private sealed class PasteBoard(string? text, InputItem? item = null) : Clipboard, IPasteSource
    {
        public int Reads { get; private set; }
        public override Task<string?> GetTextAsync() => Task.FromResult<string?>(text);
        public override Task<bool> SetTextAsync(string value) => throw new NotSupportedException();
        public Task<LauncherInput?> TryCreateInputAsync()
        {
            Reads++;
            if (item is not null) return Task.FromResult<LauncherInput?>(LauncherInput.FromItems(string.Empty, [item]));
            return Task.FromResult(text is not null ? LauncherInput.FromPastedText(text) : null);
        }
    }

    private static IHost CreateHost(UiTestEnvironment env, IPasteSource? source = null)
    {
        var builder = Host.CreateEmptyApplicationBuilder(null);
        builder.Services.AddSingleton(env.ViewModel);
        builder.Services.AddSingleton(env.Plugins);
        builder.Services.AddSingleton(env.Settings);
        builder.Services.AddSingleton(env.Usage);
        builder.Services.AddSingleton(env.Paths);
        builder.Services.AddSingleton(new IconService(NullLogger<IconService>.Instance));
        if (source is not null) builder.Services.AddSingleton(source);
        return builder.Build();
    }

    private static void Press(UIHost host, PhysicalKey key, string logical, KeyModifiers modifiers = KeyModifiers.None)
    {
        foreach (var type in new[] { RawKeyEventType.Down, RawKeyEventType.Up })
            host.Root.Input.DispatchKey(new RawKeyEvent(type, key, modifiers, false, 0, TimeSpan.Zero, logical), "");
        host.RunFrame();
        host.RunFrame();
    }

    [Theory]
    [InlineData("sample123")]
    [InlineData("第一行\n第二行")]
    public async Task PasteReplacesTheEntireInputWithoutSelectingItFirst(string text)
    {
        await using var env = new UiTestEnvironment();
        var board = new PasteBoard(text);
        using var services = CreateHost(env, board);
        WithHost(new LauncherView { App = new LauncherApplication(services) }, host =>
        {
            host.Root.Input.Clipboard = board;
            var field = Assert.IsType<InputElement>(Find(host.Root.RootElement, "search"));
            field.Focus();
            host.Root.Input.DispatchTextInput("old");
            Press(host, PhysicalKey.KeyV, "v", KeyModifiers.Control);
            Assert.Equal(1, board.Reads);
            if (MultilineText.IsMultiline(text))
            {
                Assert.True(Assert.Single(env.ViewModel.SearchChips).IsTextChip);
            }
            else
            {
                Assert.Equal(text, env.ViewModel.QueryText);
                Assert.Empty(env.ViewModel.SearchChips);
                host.Root.Input.DispatchTextInput("!");
                Assert.Equal(text + "!", env.ViewModel.QueryText);
            }

            Press(host, PhysicalKey.Insert, "Insert", KeyModifiers.Shift);
            Assert.Equal(2, board.Reads);
            if (MultilineText.IsMultiline(text))
                Assert.Equal(text, Assert.Single(env.ViewModel.InputChips).Text);
            else
                Assert.Equal(text, env.ViewModel.QueryText);
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task PastingAnAttachmentReplacesTextAndTypingReplacesTheAttachment(bool image)
    {
        await using var env = new UiTestEnvironment();
        InputItem item = image
            ? new ImageItem(Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAFgwJ/lYQ5WQAAAABJRU5ErkJggg=="))
            : new FileItem(Path.Combine(env.Root, "demo.txt"), false);
        var board = new PasteBoard(null, item);
        using var services = CreateHost(env, board);
        WithHost(new LauncherView { App = new LauncherApplication(services) }, host =>
        {
            host.Root.Input.Clipboard = board;
            Find(host.Root.RootElement, "search")!.Focus();
            host.Root.Input.DispatchTextInput("abc");
            Press(host, PhysicalKey.KeyV, "v", KeyModifiers.Control);
            Assert.Equal(1, board.Reads);
            Assert.Empty(env.ViewModel.QueryText);
            Assert.Same(item, Assert.Single(env.ViewModel.InputChips).Item);
            host.Root.Input.DispatchTextInput("new");
            host.RunFrame();
            Assert.Empty(env.ViewModel.InputChips);
            Assert.Equal("new", env.ViewModel.QueryText);
        });
    }

    [Theory]
    [InlineData(PhysicalKey.ArrowLeft)]
    [InlineData(PhysicalKey.ArrowRight)]
    [InlineData(PhysicalKey.ArrowUp)]
    [InlineData(PhysicalKey.ArrowDown)]
    [InlineData(PhysicalKey.PageUp)]
    [InlineData(PhysicalKey.PageDown)]
    [InlineData(PhysicalKey.Enter)]
    [InlineData(PhysicalKey.Backspace)]
    public async Task PluginInputRetainsFocus(PhysicalKey key)
    {
        await using var env = new UiTestEnvironment();
        using var services = CreateHost(env);
        var layout = new UiTestEnvironment.FakeLayout { Root = new Input { Id = "plugin-input" } };
        env.ViewModel.BeginLayout(UiTestEnvironment.CreateLayoutEntry(), layout);
        WithHost(new LauncherView { App = new LauncherApplication(services) }, host =>
        {
            var field = Assert.IsType<InputElement>(Find(host.Root.RootElement, "plugin-input"));
            field.Focus();
            Press(host, key, key.ToString());
            Assert.True(field.IsFocused);
            Assert.True(env.ViewModel.IsLayoutOpen);
        });
    }

    [Fact]
    public async Task ToastOverlaysTheLowerRightWithoutResizingOrMovingLauncherContent()
    {
        await using var env = new UiTestEnvironment();
        using var services = CreateHost(env);
        var view = new LauncherView { App = new LauncherApplication(services) };
        WithHost(view, host =>
        {
            var root = host.Root.RootElement;
            var surface = Find(root, n => n.HasClass("xt-launcher-surface"))!.GetBoundingClientRect();
            var initial = view.DesiredSize;
            foreach (var severity in Enum.GetValues<ToastSeverity>())
            {
                view.Toast(new("Test", severity));
                host.RunFrame();
                host.RunFrame();
                var toast = Find(root, n => n.HasClass("xt-toast"));
                Assert.NotNull(toast);
                Assert.True(toast.HasClass("is-" + severity.ToString().ToLowerInvariant()));
                var rect = toast.GetBoundingClientRect();
                Assert.InRange(surface.Right - rect.Right, 12, 20);
                Assert.InRange(surface.Bottom - rect.Bottom, 12, 20);
                Assert.Equal(initial, view.DesiredSize);
            }
            host.Root.Input.DispatchClick(Find(root, n => n.HasClass("xt-toast-close"))!);
            host.RunFrame();
            Assert.Null(Find(root, n => n.HasClass("xt-toast")));
        });
    }

    [Fact]
    public async Task RecordingFollowsTheLastCommandAndEscapeRestoresTheRow()
    {
        await using var env = new UiTestEnvironment();
        using var services = CreateHost(env);
        for (var i = 0; i < 15; i++)
        {
            await env.Plugins.RegisterBuiltinAsync(new PluginDescriptor
            {
                Manifest = new PluginManifest { Id = $"probe{i:00}", Name = $"Probe {i:00}", Version = "1.0.0" },
                Directory = env.Root, EntryAssemblyPath = string.Empty,
                Commands = [new CommandDefinition
                {
                    Id = "show", Name = $"Show {i:00}", ReturnType = CommandReturnType.Ui,
                    Match = new MatchRule { InputTypes = [InputType.Text] },
                }],
            }, new LayoutPlugin());
        }

        WithHost(new SettingsView { App = new LauncherApplication(services) }, host =>
        {
            var root = host.Root.RootElement;
            host.Root.Input.DispatchClick(Find(root, "nav-hotkey")!);
            host.RunFrame();
            host.RunFrame();
            var page = Find(root, n => n.HasClass("xt-page-body"))!;
            var commands = Find(page, n => n.HasClass("xt-hotkey-commands"))!;
            var last = commands.Children[^1];
            var button = Find(last, n => n.HasClass("xt-btn-small"))!;
            var scroll = page.ScrollController!;
            var viewport = page.GetBoundingClientRect();
            // Place the last button on the lower edge, where expanding the row would clip the prompt.
            _ = scroll.ScrollTo(0, button.GetBoundingClientRect().Bottom - viewport.Bottom, ScrollAnimation.Instant);
            host.RunFrame();
            Assert.True(scroll.OffsetY > 0);
            host.Root.Input.DispatchClick(button);
            host.RunFrame();
            host.RunFrame();
            var hint = Find(last, n => n.HasClass("xt-recording"));
            Assert.NotNull(hint);
            var bounds = hint.GetBoundingClientRect();
            Assert.True(bounds.Top >= viewport.Top && bounds.Bottom <= viewport.Bottom - 80, bounds.ToString());
            Press(host, PhysicalKey.Escape, "Escape");
            Assert.Null(Find(root, n => n.HasClass("xt-recording")));
            Assert.NotNull(Find(last, n => n.HasClass("xt-btn-small")));
        });
    }

    [Theory]
    [InlineData(760)]
    [InlineData(600)]
    public async Task MultiFilePasteShowsOneChipAndEscapeClearsIt(int width)
    {
        await using var env = new UiTestEnvironment();
        using var services = CreateHost(env);
        var vm = env.ViewModel;
        var files = Enumerable.Range(0, 7)
            .Select(i => new FileItem(Path.Combine(env.Root, $"project notes with a long file name {i}.txt"), false))
            .ToArray();
        await vm.AddPastedInputAsync(LauncherInput.FromFiles("filter", files));
        WithHost(new LauncherView { App = new LauncherApplication(services) }, host =>
        {
            var root = host.Root.RootElement;
            var input = Assert.IsType<InputElement>(Find(root, "search"));
            Assert.Empty(input.Value);
            Assert.True(input.GetBoundingClientRect().Width >= 160);
            Assert.Same(files[0], Assert.Single(vm.InputChips).Item);
            Assert.Single(Find(root, n => n.HasClass("xt-search-leading"))!.Children);
            Assert.NotNull(Find(root, n => n.HasClass("xt-empty-clear")));
            Press(host, PhysicalKey.Escape, "Escape");
            Assert.Empty(vm.InputChips);
            Assert.True(vm.IsHomeVisible);
            Assert.True(input.IsFocused);
        }, width);
    }

    [Fact]
    public async Task EmptyResultButtonClearsInputAndRestoresSearchFocus()
    {
        await using var env = new UiTestEnvironment();
        using var services = CreateHost(env);
        await env.ViewModel.AddPastedInputAsync(LauncherInput.FromPastedText("one\ntwo"));
        WithHost(new LauncherView { App = new LauncherApplication(services) }, host =>
        {
            var root = host.Root.RootElement;
            host.Root.Input.DispatchClick(Find(root, n => n.HasClass("xt-empty-clear"))!);
            host.RunFrame();
            Assert.Empty(env.ViewModel.InputChips);
            Assert.True(env.ViewModel.IsHomeVisible);
            Assert.True(Find(root, "search")!.IsFocused);
        });
    }

    [Fact]
    public async Task LauncherClearRemovesPastedItemsAndReturnsFocusToSearch()
    {
        await using var env = new UiTestEnvironment();
        using var services = CreateHost(env);
        await env.ViewModel.AddPastedInputAsync(LauncherInput.FromPastedText("first\nsecond"));
        WithHost(new LauncherView { App = new LauncherApplication(services) }, host =>
        {
            var root = host.Root.RootElement;
            var input = Assert.IsType<InputElement>(Find(root, "search"));
            Assert.NotEmpty(env.ViewModel.SearchChips);
            var clear = Find(root, n => n.HasClass("xt-launcher-clear"));
            Assert.NotNull(clear);
            host.Root.Input.DispatchClick(clear);
            host.RunFrame();
            host.RunFrame();
            Assert.True(input.IsFocused);
            Assert.Empty(input.Value);
            Assert.Empty(env.ViewModel.SearchChips);
            Assert.Null(Find(root, n => n.HasClass("xt-launcher-clear")));
            Assert.True(env.ViewModel.IsHomeVisible);
        });
    }

    [Fact]
    public async Task KeyboardNavigationAndClearKeepTheActiveSettingsPage()
    {
        await using var env = new UiTestEnvironment();
        using var services = CreateHost(env);
        WithHost(new SettingsView { App = new LauncherApplication(services) }, host =>
        {
            var root = host.Root.RootElement;
            Find(root, "nav-hotkey")!.Focus();
            Press(host, PhysicalKey.Enter, "Enter");
            Assert.True(Find(root, "nav-hotkey")!.HasClass("is-active"));
            var local = Assert.IsType<InputElement>(Find(root, n => n is InputElement && n.Id != "settings-search"));
            local.Focus();
            host.Root.Input.DispatchTextInput("abc");
            host.RunFrame();
            var clear = Find(root, n => n.HasClass("xt-search-clear"));
            Assert.NotNull(clear);
            host.Root.Input.DispatchClick(clear);
            host.RunFrame();
            Assert.Empty(local.Value);
            Assert.True(local.IsFocused);
            host.Root.Input.DispatchTextInput("no matches");
            host.RunFrame();
            Press(host, PhysicalKey.Escape, "Escape");
            Assert.Empty(local.Value);
            Assert.True(local.IsFocused);
            Press(host, PhysicalKey.KeyF, "f", KeyModifiers.Control);
            host.Root.Input.DispatchTextInput("abc");
            host.RunFrame();
            host.Root.Input.DispatchClick(Find(root, n => n.HasClass("xt-search-clear"))!);
            host.RunFrame();
            Assert.True(Find(root, "nav-hotkey")!.HasClass("is-active"));
            Assert.True(Find(root, "settings-search")!.IsFocused);
        });
    }

    [Theory]
    [InlineData(800)]
    [InlineData(1000)]
    public async Task SettingsSidebarKeepsSearchAccessibleWhileChangingPages(int width)
    {
        await using var env = new UiTestEnvironment();
        using var services = CreateHost(env);
        WithHost(new SettingsView { App = new LauncherApplication(services) }, host =>
        {
            var root = host.Root.RootElement;
            var field = Find(root, "settings-search")!;
            var main = Find(root, n => n.HasClass("xt-settings-main"))!.GetBoundingClientRect();
            var nav = Find(root, "nav-general")!.GetBoundingClientRect();
            Assert.True(field.GetBoundingClientRect().Right < main.Left);
            Assert.True(field.GetBoundingClientRect().Bottom < nav.Top);
            var shortcut = Find(root, n => n.HasClass("xt-shortcut-link"));
            Assert.NotNull(shortcut);
            Assert.NotNull(Find(shortcut, n => n.HasClass("xt-keycap")));
            host.Root.Input.DispatchClick(shortcut);
            host.RunFrame();
            Assert.True(Find(root, "nav-hotkey")!.HasClass("is-active"));
            Press(host, PhysicalKey.KeyF, "f", KeyModifiers.Control);
            Assert.True(field.IsFocused);
        }, width);
    }

    [Fact]
    public async Task SettingsSearchTracksArrowSelectionAndResetsForANewQuery()
    {
        await using var env = new UiTestEnvironment();
        using var services = CreateHost(env);
        WithHost(new SettingsView { App = new LauncherApplication(services) }, host =>
        {
            var root = host.Root.RootElement;
            var field = Assert.IsType<InputElement>(Find(root, "settings-search"));
            field.Focus();
            host.Root.Input.DispatchTextInput(Strings.settings_nav_general.CurrentValue);
            host.RunFrame();
            Press(host, PhysicalKey.ArrowUp, "ArrowUp");
            Assert.True(Find(root, "search-result-0")!.HasClass("is-selected"));
            Press(host, PhysicalKey.ArrowDown, "ArrowDown");
            Assert.False(Find(root, "search-result-0")!.HasClass("is-selected"));
            Assert.True(Find(root, "search-result-1")!.HasClass("is-selected"));
            Assert.True(field.IsFocused);
            field.SelectAll();
            host.Root.Input.DispatchTextInput(Strings.settings_nav_data.CurrentValue);
            host.RunFrame();
            Assert.True(Find(root, "search-result-0")!.HasClass("is-selected"));
        });
    }

    [Fact]
    public async Task SettingsEnterOpensTheFirstSearchResult()
    {
        await using var env = new UiTestEnvironment();
        using var services = CreateHost(env);
        WithHost(new SettingsView { App = new LauncherApplication(services) }, host =>
        {
            var root = host.Root.RootElement;
            var field = Assert.IsType<InputElement>(Find(root, "settings-search"));
            Press(host, PhysicalKey.KeyF, "f", KeyModifiers.Control);
            Assert.True(field.IsFocused);
            host.Root.Input.DispatchTextInput("no-match-404");
            Press(host, PhysicalKey.Enter, "Enter");
            Assert.Equal("no-match-404", field.Value);
            field.SelectAll();
            host.Root.Input.DispatchTextInput(Strings.settings_nav_data.CurrentValue);
            host.RunFrame();
            Assert.NotNull(Find(root, "search-result-0"));
            Press(host, PhysicalKey.Enter, "Enter");
            Assert.True(Find(root, "nav-data")!.HasClass("is-active"));
            Assert.Empty(field.Value);
        });
    }

    [Fact]
    public async Task VersionsDialogEnablesTheCurrentVersionButRejectsIncompatibleReleases()
    {
        await using var env = new UiTestEnvironment();
        var current = new StoreVersion { Id = "sample", Name = "Sample", Version = "2.0.0", FilesSha256 = new string('a', 64) };
        var item = new StoreItemViewModel(new StorePluginInfo
        {
            Id = current.Id, Name = current.Name, Version = current.Version, FolderPath = env.Root,
            Index = new IndexedPlugin(env.Root, new string('b', 64), current),
        }, new IconService(NullLogger<IconService>.Instance));
        item.SetInstalledVersion(current.Version);
        WithHost(new XTools.Desktop.Views.Dialogs.VersionsDialogView
        {
            Item = item, Versions = [current, current with { Version = "3.0.0", MinHostVersion = "99.0.0" }],
        }, host =>
        {
            var list = Find(host.Root.RootElement, n => n.HasClass("xt-dialog-body"))!;
            Element Button(int index) => Find(list.Children[index], n => n.HasClass("xt-btn-small"))!;
            Assert.False(Button(0).IsDisabled);
            Assert.True(Button(1).IsDisabled);
            Assert.True(list.Children[0].HasClass("is-recommended"));
            Assert.NotNull(Find(list.Children[0], n => n.HasClass("xt-installed-label")));
            Assert.Null(Find(list.Children[1], n => n.HasClass("xt-installed-label")));
        }, width: 584, height: 410);
    }

    [Fact]
    public async Task SettingsUsesPluginIconsInNavigationAndSearchWithFallback()
    {
        await using var env = new UiTestEnvironment();
        using var services = CreateHost(env);
        var app = new LauncherApplication(services);
        var ids = new[] { "illustrated", "plain", "broken" };
        foreach (var id in ids)
        {
            var folder = Directory.CreateDirectory(Path.Combine(env.Paths.PluginsDirectory, id)).FullName;
            File.WriteAllText(Path.Combine(folder, "README.md"), id);
            File.WriteAllBytes(Path.Combine(folder, "probe.dll"), []);
            File.WriteAllText(Path.Combine(folder, "plugin.json"), $$"""
                {
                  "schemaVersion": 1, "contractVersion": "2.0.0", "id": "{{id}}", "name": "{{id}}",
                  "version": "1.0.0", "entryAssembly": "probe.dll", "entryType": "Probe.Plugin", "icon": "icon.svg",
                  "commands": [{ "id": "run", "name": "Run", "returnType": "ui",
                    "match": { "inputTypes": ["text"], "keywords": ["run"] } }]
                }
                """);
        }
        var icon = Path.Combine(env.Paths.PluginsDirectory, ids[0], "icon.svg");
        File.WriteAllText(icon, """<svg xmlns="http://www.w3.org/2000/svg" width="20" height="20"><circle cx="10" cy="10" r="9"/></svg>""");
        var broken = Path.Combine(env.Paths.PluginsDirectory, "broken", "icon.svg");
        File.WriteAllText(broken, "invalid svg");
        File.WriteAllText(env.Paths.InstalledPluginsFile, System.Text.Json.JsonSerializer.Serialize(new
        {
            version = 1, plugins = ids.Select(id => new { id, version = "1.0.0", enabled = false, directory = id }),
        }));
        await env.Plugins.InitializeAsync();
        Assert.NotNull(await app.Icons.GetAsync(icon, 24));
        Assert.NotNull(await app.Icons.GetAsync(broken, 24));
        WithHost(new SettingsView { App = app }, host =>
        {
            var root = host.Root.RootElement;
            var illustrated = Find(root, "nav-plugin/illustrated");
            var plain = Find(root, "nav-plugin/plain");
            Assert.NotNull(illustrated);
            Assert.NotNull(plain);
            Assert.NotNull(Find(illustrated, n => n.HasClass("xt-icon-image")));
            Assert.Null(Find(plain, n => n.HasClass("xt-icon-image")));
            Assert.NotNull(Find(plain, n => n.HasClass("xt-icon-glyph")));
            Assert.NotNull(Find(Find(root, "nav-plugin/broken")!, n => n.HasClass("xt-icon-glyph")));
            Assert.NotNull(Find(Find(root, "nav-extensions")!, n => n.HasClass("xt-nav-glyph")));
            Press(host, PhysicalKey.KeyF, "f", KeyModifiers.Control);
            host.Root.Input.DispatchTextInput("illustrated");
            host.RunFrame();
            Assert.NotNull(Find(Find(root, "search-result-0")!, n => n.HasClass("xt-icon-image")));
        });
    }

    [Fact]
    public async Task SettingsSearchFindsTheSpecificRowAndScrollsItIntoView()
    {
        await using var env = new UiTestEnvironment();
        using var services = CreateHost(env);
        WithHost(new SettingsView { App = new LauncherApplication(services) }, host =>
        {
            var root = host.Root.RootElement;
            var field = Assert.IsType<InputElement>(Find(root, "settings-search"));
            field.Focus();
            host.Root.Input.DispatchTextInput("no-match-404");
            host.RunFrame();
            Press(host, PhysicalKey.KeyF, "f", KeyModifiers.Control);
            host.Root.Input.DispatchTextInput(Strings.general_clipboard_title.CurrentValue + " cb");
            host.RunFrame();
            Assert.NotNull(Find(root, "search-result-0"));
            Press(host, PhysicalKey.Enter, "Enter");
            var match = Find(root, n => n.HasClass("is-search-target"));
            Assert.NotNull(match);
            Assert.NotNull(Find(match, n => n.HasClass("xt-clipboard-controls")));
            var page = Find(root, n => n.HasClass("xt-page-body"))!.GetBoundingClientRect();
            var row = match.GetBoundingClientRect();
            Assert.True(row.Top >= page.Top && row.Bottom <= page.Bottom + 1);
            Assert.Empty(field.Value);
            host.Root.Input.DispatchClick(Find(root, "nav-hotkey")!);
            host.RunFrame();
            Assert.Null(Find(root, n => n.HasClass("is-search-target")));
        });
    }

    [Fact]
    public async Task SettingsSearchOpensKeyboardHelpByKeyNameAndHandlesEmptyResults()
    {
        await using var env = new UiTestEnvironment();
        using var services = CreateHost(env);
        WithHost(new SettingsView { App = new LauncherApplication(services) }, host =>
        {
            var root = host.Root.RootElement;
            var field = Assert.IsType<InputElement>(Find(root, "settings-search"));
            field.Focus();
            host.Root.Input.DispatchTextInput("no-match-404");
            host.RunFrame();
            var empty = Find(root, n => n.HasClass("xt-empty-card"));
            Assert.NotNull(empty);
            host.Root.Input.DispatchClick(Find(empty, n => n.HasClass("aw-button"))!);
            host.RunFrame();
            Assert.True(field.IsFocused);
            Assert.Empty(field.Value);
            host.Root.Input.DispatchTextInput("PageDown");
            host.RunFrame();
            host.Root.Input.DispatchClick(Find(root, "search-result-0")!);
            host.RunFrame();
            host.RunFrame();
            Assert.True(Find(root, "nav-hotkey")!.HasClass("is-active"));
            var row = Find(root, n => n.HasClass("is-search-target"));
            Assert.NotNull(row);
            Assert.NotNull(Find(row, n => n.HasClass("xt-keycap")));
        });
    }

    [Fact]
    public async Task SettingsSidebarMovesFocusWithoutOpeningPagesUntilEnter()
    {
        await using var env = new UiTestEnvironment();
        using var services = CreateHost(env);
        WithHost(new SettingsView { App = new LauncherApplication(services) }, host =>
        {
            var root = host.Root.RootElement;
            Find(root, "nav-general")!.Focus();
            Press(host, PhysicalKey.ArrowDown, "ArrowDown");
            Assert.True(Find(root, "nav-hotkey")!.IsFocused);
            Assert.True(Find(root, "nav-general")!.HasClass("is-active"));
            Press(host, PhysicalKey.End, "End");
            Assert.True(Find(root, "nav-about")!.IsFocused);
            Press(host, PhysicalKey.ArrowUp, "ArrowUp");
            Press(host, PhysicalKey.Enter, "Enter");
            Assert.True(Find(root, "nav-data")!.HasClass("is-active"));
        });
    }

    [Fact]
    public async Task DataFoldersAndSystemInformationStayReachableFromSearch()
    {
        await using var env = new UiTestEnvironment();
        using var services = CreateHost(env);
        WithHost(new SettingsView { App = new LauncherApplication(services) }, host =>
        {
            var root = host.Root.RootElement;
            void OpenSetting(string title)
            {
                Press(host, PhysicalKey.KeyF, "f", KeyModifiers.Control);
                host.Root.Input.DispatchTextInput(title);
                host.RunFrame();
                Press(host, PhysicalKey.Enter, "Enter");
            }

            OpenSetting(Strings.data_temp.CurrentValue);
            var folders = Find(root, n => n.HasClass("xt-folder-list"));
            Assert.NotNull(folders);
            Assert.Equal(5, folders.ChildCount);
            Assert.True(folders.Children[^1].HasClass("is-search-target"));
            foreach (var folder in folders.Children)
            {
                Assert.NotNull(Find(folder, n => n.HasClass("xt-folder-name")));
                Assert.NotNull(Find(folder, n => n.HasClass("xt-btn-titlebar")));
                Assert.NotNull(Find(folder, n => n.HasClass("xt-btn-small")));
            }

            OpenSetting(Strings.about_framework.CurrentValue);
            var specs = Find(root, n => n.HasClass("xt-spec-grid"));
            Assert.NotNull(specs);
            Assert.Equal(4, specs.ChildCount);
            var highlighted = Assert.Single(specs.Children, n => n.HasClass("is-search-target"));
            Assert.NotNull(Find(highlighted, n => n.HasClass("xt-spec-value")));
        });
    }

    [Fact]
    public void ShortcutKeysRenderOneKeycapPerKeyAndStayInsideTheirContainer()
    {
        WithHost(new ShortcutKeys { Gesture = "Ctrl+Alt+Shift+Space" }, host =>
        {
            var keys = Find(host.Root.RootElement, n => n.HasClass("xt-shortcut-keys"));
            Assert.NotNull(keys);
            var bounds = keys.GetBoundingClientRect();
            Assert.Equal(4, keys.Children.Count(n => n.HasClass("xt-keycap")));
            Assert.Equal(3, keys.Children.Count(n => n.HasClass("xt-key-join")));
            Assert.All(keys.Children, key => Assert.True(key.GetBoundingClientRect().Right <= bounds.Right + 1));
        });
    }

    [Theory]
    [InlineData("#6474C7", "#ffffff", "#000000")]
    [InlineData("#949494", "#ffffff", "#000000")]
    [InlineData("#959595", "#000000", "#000000")]
    [InlineData("#FFFF00", "#000000", "#000000")]
    [InlineData("#0067C0", "#ffffff", "#ffffff")]
    public async Task CheckedSwitchThumbUsesItsOwnContrastThreshold(string accent, string thumb, string text)
    {
        await using var env = new UiTestEnvironment();
        using var services = CreateHost(env);
        WithHost(new SettingsView { App = new LauncherApplication(services) }, host =>
        {
            var root = host.Root.RootElement;
            var color = ColorMath.Parse(accent);
            var snapshot = DesktopTheme.CreateSnapshot(false, color);
            DesktopTheme.ApplyVariables(root, snapshot);
            host.RunFrame();
            var toggle = Find(root, n => n.HasClass("aw-toggle-switch") && n.GetAttribute("data-state") == "checked");
            Assert.NotNull(toggle);
            var indicator = Find(toggle, n => n.GetAttribute("part") == "indicator")!;
            var dot = Find(indicator, n => n.GetAttribute("part") == "thumb")!;
            Assert.Equal(text, root.GetStyleOverride("--aw-accent-text"));

            CheckState(PseudoStates.None, accent);
            CheckState(PseudoStates.Hover, snapshot.Toggle.Hover);
            CheckState(PseudoStates.Hover | PseudoStates.Active, snapshot.Toggle.Pressed);

            void CheckState(PseudoStates state, string fill)
            {
                toggle.ForcedStates = state;
                host.RunFrame();
                var trackStyle = indicator.ComputedStyle!;
                var thumbStyle = dot.ComputedStyle!;
                Assert.Equal(AwAUI.Color.Parse(fill), trackStyle.ResolveColor(trackStyle.BackgroundColor));
                Assert.Equal(AwAUI.Color.Parse(thumb), thumbStyle.ResolveColor(thumbStyle.BackgroundColor));
                var luminance = ColorMath.Luminance(ColorMath.Parse(fill));
                Assert.True((thumb == "#ffffff" ? 1.05 / (luminance + 0.05) : (luminance + 0.05) / 0.05) >= 3);
            }
        });
    }

    [Fact]
    public async Task GeneralSettingsKeepTheAccentWheelBesideTheCustomColorButton()
    {
        await using var env = new UiTestEnvironment();
        using var services = CreateHost(env);
        WithHost(new SettingsView { App = new LauncherApplication(services) }, host =>
        {
            var root = host.Root.RootElement;
            host.Root.Input.DispatchClick(Find(root, "theme-2")!);
            host.RunFrame();
            Assert.Equal("dark", env.Settings.Snapshot().Theme);
            Assert.True(Find(root, "theme-2")!.HasClass("is-selected"));
            var wheel = Find(root, "accent-wheel");
            Assert.NotNull(wheel);
            var custom = Find(root, "custom-accent");
            Assert.NotNull(custom);
            Assert.True(wheel.GetBoundingClientRect().Left >= custom.GetBoundingClientRect().Right);
            host.Root.Input.DispatchClick(custom);
            host.RunFrame();
            var popup = Find(root, node => node.HasClass("xt-accent-popover-card"));
            Assert.NotNull(popup);
            Assert.Null(Find(popup, "accent-wheel"));
            Assert.NotNull(Find(popup, node => node.HasClass("xt-accent-preview")));
        });
    }

    [Fact]
    public async Task HexEditsUpdatePreviewAndSavedAccent()
    {
        await using var env = new UiTestEnvironment();
        using var services = CreateHost(env);
        env.Settings.Update(s => s.ThemeColor = "#0078D4");
        WithHost(new SettingsView { App = new LauncherApplication(services) }, host =>
        {
            var root = host.Root.RootElement;
            host.Root.Input.DispatchClick(Find(root, "custom-accent")!);
            host.RunFrame();
            var hex = Assert.IsType<InputElement>(Find(root, node => node.HasClass("xt-input-mono")));
            hex.Focus();
            hex.SelectAll();
            host.Root.Input.DispatchTextInput("#ff0000");
            host.RunFrame();
            host.RunFrame();
            Assert.Equal("#FF0000", env.Settings.Snapshot().ThemeColor);
            Assert.Equal("#FF0000", Find(root, node => node.HasClass("xt-accent-preview"))!.GetStyleOverride("background-color"));

            hex.SelectAll();
            host.Root.Input.DispatchTextInput("#12");
            Press(host, PhysicalKey.Enter, "Enter");
            Assert.Equal("#FF0000", hex.Value);
            Assert.Equal("#FF0000", env.Settings.Snapshot().ThemeColor);
        });
    }

    private static Element? Find(Element node, string id) => Find(node, element => element.Id == id);

    private static Element? Find(Element node, Predicate<Element> match)
    {
        if (match(node)) return node;
        foreach (var child in node.Children)
            if (Find(child, match) is { } found) return found;
        return null;
    }

    private static void WithHost(Node root, Action<UIHost> verify, int width = 800, int height = 600)
    {
        var platform = new HeadlessPlatform();
        var options = new WindowOptions { Size = new AwAUI.Size(width, height) };
        var window = (HeadlessWindow)platform.CreateWindow(options);
        using var host = new UIHost(window, new SoftwareRenderBackend(), new DefaultTextEngine(new FontCollection()), platform.Dispatcher, platform.HeadlessSettings, options);
        host.UseFluentTheme();
        window.Show();
        host.Mount(root);
        host.RunFrame();
        host.RunFrame();
        try { verify(host); }
        finally { host.Unmount(); }
    }
}
