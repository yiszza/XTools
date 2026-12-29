using Microsoft.Extensions.Logging.Abstractions;
using XTools.Contracts;
using XTools.Core.Search;
using XTools.Platform;
using XTools.ViewModels;
using Xunit;

namespace XTools.Ui.Tests;

public sealed class IconServiceTests
{
    [Fact]
    public void BuiltinSearchKeepsItsMagnifierWhenThereIsNoFileIcon()
    {
        var icons = new IconService(NullLogger<IconService>.Instance);
        var entry = new CommandEntry
        {
            PluginId = "builtin", PluginName = "Built-in", CommandId = "websearch", Name = "Search",
            ReturnType = CommandReturnType.Action, Match = new() { InputTypes = [InputType.Text] },
        };
        var item = new CommandStripItemViewModel(entry, icons);
        Assert.True(item.HasEmoji);
        Assert.False(item.HasImage);
    }

    [Fact]
    public async Task DocumentIconsUseShellImagesInsteadOfDecodingDocumentBytes()
    {
        var icons = new IconService(NullLogger<IconService>.Instance);
        var file = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".chm");
        try
        {
            await File.WriteAllTextAsync(file, "not an image");
            var icon = await icons.GetAsync(file);
            Assert.NotNull(icon);
            Assert.NotEqual(AwAUI.UI.ImageSource.FromFile(file).Key, icon.Key);
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Fact]
    public async Task CacheSharesEquivalentPathsAndPhysicalSizesIncludingMisses()
    {
        var icons = new IconService(NullLogger<IconService>.Instance) { ScalingProvider = () => 2 };
        var path = Path.Combine(AppContext.BaseDirectory, "Assets", "XTools.ico");
        var image = await icons.GetAsync(path, 16);
        Assert.NotNull(image);
        icons.ScalingProvider = () => 1;
        Assert.True(icons.TryGetCached(path.ToUpperInvariant(), 32, out var cached));
        Assert.Same(image, cached);
        Assert.False(icons.TryGetCached(path, 16, out _));
        Assert.Null(await icons.GetAsync(path + ".missing"));
        Assert.True(icons.TryGetCached(path + ".missing", 32, out var missing));
        Assert.Null(missing);
    }

    [Fact]
    public async Task TrimKeepsRecentlyUsedIconsAndBoundsNewLoadsUntilResume()
    {
        var icons = new IconService(NullLogger<IconService>.Instance);
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        await Task.WhenAll(Enumerable.Range(0, 240).Select(i => icons.GetAsync(path + i)));
        // Establish a deterministic access order independently of worker completion order.
        for (var i = 0; i < 240; i++)
            Assert.True(icons.TryGetCached(path + i, 32, out _));
        Assert.True(icons.TryGetCached(path + 0, 32, out _));
        await icons.GetAsync(path + 240);
        Assert.False(icons.TryGetCached(path + 1, 32, out _));
        icons.Trim();
        Assert.False(icons.TryGetCached(path + 121, 32, out _));
        Assert.True(icons.TryGetCached(path + 0, 32, out _));
        await icons.GetAsync(path + 241);
        Assert.False(icons.TryGetCached(path + 122, 32, out _));
        icons.Resume();
        await icons.GetAsync(path + 242);
        Assert.True(icons.TryGetCached(path + 123, 32, out _));
        Assert.True(icons.TryGetCached(path + 242, 32, out _));
    }
}
