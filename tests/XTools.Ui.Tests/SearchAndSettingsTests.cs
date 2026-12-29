using Microsoft.Extensions.Logging.Abstractions;
using XTools.Contracts;
using XTools.Core.Manifest;
using XTools.Platform;
using XTools.Desktop.Views;
using XTools.ViewModels;
using Xunit;

namespace XTools.Ui.Tests;

public sealed class SearchAndSettingsTests
{
    [Fact]
    public async Task LongSingleLineBecomesOneChipWithoutLosingText()
    {
        await using var env = new UiTestEnvironment();
        var vm = env.ViewModel;
        vm.QueryText = "short";
        Assert.Equal("short", vm.QueryText);
        Assert.Empty(vm.InputChips);

        Assert.False(LauncherView.ShouldCollapseOverflow("short", 40, 600));
        Assert.True(LauncherView.ShouldCollapseOverflow("a", 601, 600));
        Assert.True(LauncherView.ShouldCollapseOverflow(new string('x', 257), 10, 600));
        Assert.False(LauncherView.ShouldCollapseOverflow(new string('x', 256), 10, 600));

        var text = new string('宽', 45);
        vm.QueryText = text;
        Assert.Empty(vm.InputChips);
        Assert.False(LauncherView.ShouldCollapseOverflow(text, 500, 600));
        Assert.True(LauncherView.ShouldCollapseOverflow(text, 605, 600));
        vm.CollapseQueryToChip();
        Assert.Equal(text, Assert.Single(vm.InputChips).DisplayName);
        Assert.True(string.IsNullOrEmpty(vm.QueryText));
        Assert.True(vm.RemoveLastInput());

        var pasted = new string('x', 600);
        vm.QueryText = pasted;
        vm.CollapseQueryToChip();
        Assert.Equal(pasted, Assert.Single(vm.InputChips).Text);
        Assert.True(vm.RemoveLastInput());

        var path = Path.Combine(env.Root, new string('w', 70) + ".png");
        using (var bitmap = new System.Drawing.Bitmap(2, 2)) bitmap.Save(path, System.Drawing.Imaging.ImageFormat.Png);
        vm.QueryText = path;
        await vm.RefreshAsync();
        var image = Assert.Single(vm.InputChips);
        Assert.IsType<ImageItem>(image.Item);
        Assert.Equal(Path.GetFileName(path), image.DisplayName);
        Assert.Empty(vm.QueryText);
    }


    [Fact]
    public async Task SearchConvertsImagePathsAndPreservesMixedInputOrder()
    {
        await using var env = new UiTestEnvironment();
        var vm = env.ViewModel;
        var path = Path.Combine(env.Root, "test image.PNG");
        using (var bitmap = new System.Drawing.Bitmap(2, 2))
        {
            bitmap.Save(path, System.Drawing.Imaging.ImageFormat.Png);
        }

        vm.QueryText = $"\"{path}\"";
        await vm.RefreshAsync();
        Assert.Empty(vm.QueryText);
        Assert.Equal(path, Assert.IsType<ImageItem>(Assert.Single(vm.InputChips).Item).ImagePath);

        var fake = Path.Combine(env.Root, "fake.png");
        File.WriteAllText(fake, "text");
        await vm.AddPastedInputAsync(LauncherInput.FromFiles("query",
            [new(path, false), new(env.Root, true), new(fake, false), new(path, false)]));
        Assert.Equal("query", vm.QueryText);
        Assert.Collection(vm.InputChips,
            chip => Assert.IsType<ImageItem>(chip.Item),
            chip => Assert.IsType<FileItem>(chip.Item));
        await vm.AddPastedInputAsync(LauncherInput.FromText(fake));
        Assert.Empty(vm.InputChips);
        Assert.Equal(fake, vm.QueryText);
        await vm.AddPastedInputAsync(LauncherInput.FromFiles("", [new(env.Root, true)]));
        Assert.Equal(fake, vm.QueryText);
    }

    [Fact]
    public async Task 多行文本粘贴成为保留完整内容的输入块()
    {
        await using var env = new UiTestEnvironment();
        var vm = env.ViewModel;
        var text = "第一行\n第二行\n" + new string('长', 400);
        await vm.AddPastedInputAsync(LauncherInput.FromText(text));

        Assert.Equal(string.Empty, vm.QueryText);
        Assert.True(vm.HasInputItems);
        Assert.False(vm.IsHomeVisible);
        var chip = Assert.Single(vm.InputChips);
        Assert.Null(chip.Item);
        Assert.Equal(text, chip.Text);
        Assert.Same(chip, Assert.Single(vm.SearchChips));

        Assert.True(vm.RemoveLastInput());
        Assert.Empty(vm.InputChips);
        Assert.False(vm.HasInputItems);
        Assert.True(vm.IsHomeVisible);
    }
    [Fact]
    public async Task 多行文本块可通过退格移除()
    {
        await using var env = new UiTestEnvironment();
        var vm = env.ViewModel;
        await vm.AddPastedInputAsync(LauncherInput.FromText("第一行\n第二行"));
        Assert.Single(vm.SearchChips);
        Assert.True(vm.RemoveLastInput());
        Assert.Empty(vm.InputChips);
        Assert.Equal(string.Empty, vm.QueryText);
        Assert.True(vm.IsHomeVisible);
    }


    [Fact]
    public async Task 图片输入只接受一张且保留普通文件()
    {
        await using var env = new UiTestEnvironment();
        var vm = env.ViewModel;
        var png = Convert.FromBase64String(
            "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAFgwJ/lYQ5WQAAAABJRU5ErkJggg==");
        var file = Path.Combine(env.Root, "note.txt");
        File.WriteAllText(file, "x");

        await vm.AddPastedInputAsync(LauncherInput.FromItems("query",
        [
            new ImageItem(png.AsMemory()),
            new ImageItem(png.AsMemory()),
            new FileItem(file, false),
        ]));

        Assert.Equal("query", vm.QueryText);
        Assert.Collection(vm.InputChips,
            chip => Assert.IsType<ImageItem>(chip.Item),
            chip => Assert.IsType<FileItem>(chip.Item));
    }

    [Fact]
    public async Task 粘贴多张图片文件时只保留第一张图片()
    {
        await using var env = new UiTestEnvironment();
        var vm = env.ViewModel;
        var first = Path.Combine(env.Root, "first.png");
        var second = Path.Combine(env.Root, "second.png");
        using (var bitmap = new System.Drawing.Bitmap(2, 2))
        {
            bitmap.Save(first, System.Drawing.Imaging.ImageFormat.Png);
            bitmap.Save(second, System.Drawing.Imaging.ImageFormat.Png);
        }

        await vm.AddPastedInputAsync(LauncherInput.FromFiles(string.Empty,
            [new(first, false), new(second, false)]));

        var image = Assert.IsType<ImageItem>(Assert.Single(vm.InputChips).Item);
        Assert.Equal(first, image.ImagePath);
    }

    [Theory]
    [InlineData("a\nb", true)]
    [InlineData("a\r\nb", true)]
    [InlineData("a\r\n", false)]
    [InlineData("single", false)]
    public void 多行文本判定(string text, bool expected) =>
        Assert.Equal(expected, MultilineText.IsMultiline(text));
    [Fact]
    public async Task RemoveLastInputRemovesOnlyTheLastChip()
    {
        await using var env = new UiTestEnvironment();
        var vm = env.ViewModel;
        await vm.AddPastedInputAsync(LauncherInput.FromFiles("",
            [new(Path.Combine(env.Root, "first.txt"), false), new(Path.Combine(env.Root, "last.txt"), false)]));
        var first = vm.InputChips[0].Item;
        Assert.Equal(2, vm.SearchChips.Count);

        Assert.True(vm.RemoveLastInput());
        Assert.Same(first, Assert.Single(vm.InputChips).Item);
        Assert.Same(vm.InputChips[0], Assert.Single(vm.SearchChips));
    }


    [Fact]
    public async Task ReadOnlyLayoutKeepsCommandNameOutOfSearchText()
    {
        await using var env = new UiTestEnvironment();
        var vm = env.ViewModel;
        await vm.AddPastedInputAsync(LauncherInput.FromFiles("before", [new(Path.Combine(env.Root, "file.txt"), false)]));
        var original = Assert.Single(vm.SearchChips);
        await using var layout = new PageLayout();
        vm.BeginLayout(UiTestEnvironment.CreateLayoutEntry(), layout);

        Assert.True(vm.IsSearchReadOnly);
        Assert.IsType<LayoutChipViewModel>(vm.SearchChips[0]);
        Assert.Empty(vm.QueryText);
        Assert.Empty(vm.PlaceholderText);

        vm.EndLayout(restoreText: true, refresh: false);
        Assert.Equal("before", vm.QueryText);
        Assert.Same(original, Assert.Single(vm.SearchChips));
    }

    [Fact]
    public async Task LayoutReceivesTextAndRestoresTheOriginalInputChips()
    {
        await using var env = new UiTestEnvironment();
        var vm = env.ViewModel;
        await vm.AddPastedInputAsync(LauncherInput.FromFiles("before", [new(Path.Combine(env.Root, "file.txt"), false)]));
        var original = Assert.Single(vm.SearchChips);
        await using var layout = new UiTestEnvironment.FakeLayout();
        vm.BeginLayout(UiTestEnvironment.CreateLayoutEntry(), layout);
        Assert.IsType<LayoutChipViewModel>(vm.SearchChips[0]);
        Assert.Same(original, vm.SearchChips[1]);

        vm.QueryText = "  after  ";
        Assert.Equal("after", layout.LastSearchText);
        vm.EndLayout(restoreText: true, refresh: false);

        Assert.Equal("before", vm.QueryText);
        Assert.Same(original, Assert.Single(vm.SearchChips));
    }
    [Fact]
    public async Task SettingsLayoutDisposesBeforePluginUnload()
    {
        await using var env = new UiTestEnvironment();
        var plugin = new SettingsPlugin();
        await env.Plugins.RegisterBuiltinAsync(new PluginDescriptor
        {
            Manifest = new PluginManifest { Id = "example", Name = "Example", Version = "1.0.0" },
            Directory = env.Root,
            EntryAssemblyPath = string.Empty,
            Commands = [],
        }, plugin);
        var row = new PluginRowViewModel(env.Plugins.GetPluginInfo("example")!,
            new IconService(NullLogger<IconService>.Instance));
        Assert.True(row.Info.HasSettings);
        Assert.Equal(0, plugin.OpenCount);

        var layout = env.Plugins.GetSettingsPage("example");
        Assert.Same(plugin.Page, layout);
        Assert.Equal(1, plugin.OpenCount);
        await layout!.DisposeAsync();
        await env.Plugins.DisposeAsync();

        Assert.True(plugin.ReleasedBeforeUnload);
        Assert.Equal(1, plugin.Page.Disposals);
    }


    private sealed class SettingsPlugin : IPlugin
    {
        public PageLayout Page { get; } = new();
        public bool ReleasedBeforeUnload { get; private set; }
        public Task InitializeAsync(IPluginContext context, CancellationToken token) => Task.CompletedTask;
        public IReadOnlyDictionary<string, ICommandHandler> GetHandlers() => new Dictionary<string, ICommandHandler>();
        public int OpenCount { get; private set; }
        public ILayout GetSettingsPage()
        {
            OpenCount++;
            return Page;
        }
        public ValueTask DisposeAsync()
        {
            ReleasedBeforeUnload = Page.Disposals == 1;
            return ValueTask.CompletedTask;
        }
    }

    private sealed class PageLayout : ILayout
    {
        public int Disposals { get; private set; }
        public AwAUI.UI.Node Root { get; } = new AwAUI.UI.Div();
        public string? SearchBoxPlaceholder => null;
        public async ValueTask DisposeAsync()
        {
            await Task.Yield();
            Disposals++;
        }
    }
}
