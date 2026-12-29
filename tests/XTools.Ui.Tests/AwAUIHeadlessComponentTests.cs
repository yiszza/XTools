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
            Press(host, PhysicalKey.ArrowDown, "ArrowDown");
            Assert.False(Row(0).HasClass("is-selected"));
            Assert.True(Row(1).HasClass("is-selected"));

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
        public bool HasInterceptableContent() => item is not null || text?.Contains('\n') == true;
        public Task<LauncherInput?> TryCreateInputAsync(string currentText)
        {
            Reads++;
            if (item is not null) return Task.FromResult<LauncherInput?>(LauncherInput.FromItems(currentText, [item]));
            return Task.FromResult(text is not null && HasInterceptableContent() ? LauncherInput.FromPastedText(text) : null);
        }
    }

    private static IHost CreateHost(UiTestEnvironment env, IPasteSource? source = null)
    {
        var builder = Host.CreateEmptyApplicationBuilder(null);
        builder.Services.AddSingleton(env.ViewModel);
        builder.Services.AddSingleton(env.Plugins);
        builder.Services.AddSingleton(env.Settings);
        builder.Services.AddSingleton(env.Paths);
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
    public async Task PasteReplacesSelectionOrCreatesOneChip(string text)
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
            field.SelectAll();
            Press(host, PhysicalKey.KeyV, "v", KeyModifiers.Control);
            if (board.HasInterceptableContent())
            {
                Assert.Equal(1, board.Reads);
                Assert.True(Assert.Single(env.ViewModel.SearchChips).IsTextChip);
            }
            else
            {
                Assert.Equal(text, env.ViewModel.QueryText);
                Assert.Equal(0, board.Reads);
                Assert.Empty(env.ViewModel.SearchChips);
            }
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task PasteWithoutTextPreservesQueryAndAddsOneAttachment(bool image)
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
            Assert.Equal("abc", env.ViewModel.QueryText);
            Assert.Same(item, Assert.Single(env.ViewModel.InputChips).Item);
        });
    }

    [Theory]
    [InlineData(PhysicalKey.ArrowLeft)]
    [InlineData(PhysicalKey.ArrowRight)]
    [InlineData(PhysicalKey.ArrowUp)]
    [InlineData(PhysicalKey.ArrowDown)]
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

    private static void WithHost(Node root, Action<UIHost> verify)
    {
        var platform = new HeadlessPlatform();
        var options = new WindowOptions { Size = new AwAUI.Size(800, 600) };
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
