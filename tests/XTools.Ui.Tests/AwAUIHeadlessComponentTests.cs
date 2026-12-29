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
