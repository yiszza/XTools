using XTools.Contracts;
using XTools.Core.Clipboard;
using XTools.Localization;
using Xunit;

namespace XTools.Builtin.Tests;

public sealed class ClipboardCommandTests
{
    private readonly HandlerContext _host = new();
    private readonly History _history = new();
    private CommandContext Context => _host.For("clipboard");

    [Fact]
    public async Task LimitIsAppliedAfterFilteringAndClearAppearsOnlyInUnfilteredList()
    {
        for (var i = 0; i < 65; i++)
            _history.Items.Add(Text($"entry-{i}", i < 32 ? "skip" : "needle"));
        var handler = new ClipboardHistoryHandler(_history);
        var all = await handler.QueryAsync(Context, LauncherInput.FromText("cb"));
        Assert.Equal(31, all.Count);
        Assert.Equal(_history.Items.Take(30).Select(i => i.Id), all.Take(30).Select(i => i.Id));
        Assert.Equal("__clear_clipboard_history__", all[^1].Id);

        var filtered = await handler.QueryAsync(Context, LauncherInput.FromText("CB\tNEEDLE"));
        Assert.Equal(_history.Items.Skip(32).Take(30).Select(i => i.Id), filtered.Select(i => i.Id));
    }

    [Theory]
    [InlineData("剪贴板")]
    [InlineData("粘贴板")]
    [InlineData("历史")]
    [InlineData("CLIPBOARD")]
    [InlineData("cb")]
    public async Task SearchIncludesFullTextAndBaseFileNamesButNotParentFolders(string trigger)
    {
        _history.Items.Add(Text("body", "more content: target") with { Title = "preview" });
        _history.Items.Add(new("file", ClipboardHistoryKind.Files, "files", DateTimeOffset.Now,
            null, null, ["docs/TARGET.txt"]));
        _history.Items.Add(new("folder", ClipboardHistoryKind.Files, "files", DateTimeOffset.Now,
            null, null, ["target/other.txt"]));
        var handler = new ClipboardHistoryHandler(_history);
        var input = LauncherInput.FromText(trigger + "  target");
        Assert.True(handler.CanMatch(input));
        Assert.Equal(["body", "file"], (await handler.QueryAsync(Context, input)).Select(i => i.Id));
    }

    [Fact]
    public async Task UnavailableEmptyAndNoMatchHaveDistinctFeedbackWithoutClearAction()
    {
        var input = LauncherInput.FromText("cb");
        var unavailable = new ClipboardHistoryHandler(null);
        Assert.Equal("unavailable", Assert.Single(await unavailable.QueryAsync(Context, input)).Id);
        Assert.Equal(new CommandAction.KeepOpen(Strings.clipboard_unavailable_toast.CurrentValue),
            await unavailable.ActivateAsync(Context, input, "unavailable"));

        var handler = new ClipboardHistoryHandler(_history);
        var empty = Assert.Single(await handler.QueryAsync(Context, input));
        Assert.Equal(Strings.clipboard_empty.CurrentValue, empty.Title);
        Assert.Equal(new CommandAction.KeepOpen(null), await handler.ActivateAsync(Context, input, empty.Id));
        _history.Items.Add(Text("one", "hello"));
        var filter = LauncherInput.FromText("cb missing");
        var noMatch = Assert.Single(await handler.QueryAsync(Context, filter));
        Assert.Equal(Strings.clipboard_no_match.CurrentValue, noMatch.Title);
        Assert.Equal(new CommandAction.KeepOpen(null), await handler.ActivateAsync(Context, filter, noMatch.Id));
        Assert.Null(_history.Attempted);
        Assert.Equal(0, _host.InvocationCount);
    }

    [Fact]
    public async Task ClearingUsesDispatcherAndOldSelectionsCannotCopyDeletedItems()
    {
        _history.Items.Add(Text("one", "hello"));
        var handler = new ClipboardHistoryHandler(_history);
        var input = LauncherInput.FromText("cb");
        var results = await handler.QueryAsync(Context, input);

        Assert.Equal(new CommandAction.KeepOpen(Strings.clipboard_cleared.CurrentValue),
            await handler.ActivateAsync(Context, input, results[^1].Id));
        Assert.Empty(_history.Items);
        Assert.Equal(1, _host.InvocationCount);
        Assert.Equal(new CommandAction.KeepOpen(Strings.clipboard_entry_missing.CurrentValue),
            await handler.ActivateAsync(Context, input, results[0].Id));
        Assert.Null(_history.Attempted);
        Assert.Equal(1, _host.InvocationCount);
    }

    [Fact]
    public async Task FailedCopyUsesSelectedIdAfterHistoryReorders()
    {
        var selected = Text("two", "same title");
        _history.Items.AddRange([Text("one", "same title"), selected]);
        var handler = new ClipboardHistoryHandler(_history);
        var input = LauncherInput.FromText("cb");
        var results = await handler.QueryAsync(Context, input);
        _history.Items.Reverse();

        var action = await handler.ActivateAsync(Context, input, results[1].Id);
        Assert.Same(selected, _history.Attempted);
        Assert.Equal(1, _host.InvocationCount);
        Assert.Equal(new CommandAction.KeepOpen(Strings.clipboard_copy_failed.CurrentValue), action);
    }

    [Fact]
    public async Task FileAndImageIconsFallBackWhenFilesDisappear()
    {
        var directory = Directory.CreateTempSubdirectory("xtools-icons-");
        try
        {
            var path = Path.Combine(directory.FullName, "photo.png");
            File.WriteAllBytes(path, [1]);
            _history.Items.Add(new("image", ClipboardHistoryKind.Image, "", DateTimeOffset.Now, null, path, []));
            _history.Items.Add(new("files", ClipboardHistoryKind.Files, "files", DateTimeOffset.Now,
                null, null, [path + ".missing", path]));
            var handler = new ClipboardHistoryHandler(_history);
            var input = LauncherInput.FromText("cb");
            var before = await handler.QueryAsync(Context, input);
            Assert.Equal(IconSpec.FromFile(path), before[0].Icon);
            Assert.Equal(IconSpec.FromFile(path), before[1].Icon);

            File.Delete(path);
            var after = await handler.QueryAsync(Context, input);
            Assert.Equal(IconKind.Emoji, after[0].Icon!.Kind);
            Assert.Equal(IconKind.Emoji, after[1].Icon!.Kind);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    private static ClipboardHistoryItem Text(string id, string text) =>
        new(id, ClipboardHistoryKind.Text, text, DateTimeOffset.Now, text, null, []);

    private sealed class History : IClipboardHistoryAccessor
    {
        public List<ClipboardHistoryItem> Items { get; } = [];
        public ClipboardHistoryItem? Attempted { get; private set; }
        public IReadOnlyList<ClipboardHistoryItem> Snapshot() => Items;
        public void Clear() => Items.Clear();

        public bool Copy(ClipboardHistoryItem item)
        {
            Attempted = item;
            return false;
        }
    }
}
