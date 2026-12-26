using XTools.Contracts;
using XTools.Core.Search;
using XTools.Core.Usage;
using Xunit;

namespace XTools.Core.Tests;

public sealed class SearchBoundaryTests
{
    [Theory]
    [InlineData("second.TXT", true)]
    [InlineData("archive.tar.GZ", true)]
    [InlineData("second.txt.exe", false)]
    [InlineData("second", false)]
    [InlineData("second.", false)]
    public void EveryFileMustPassTheExtensionFilterRegardlessOfOrder(string name, bool accepted)
    {
        var entry = TestCommands.Create("inspect", inputTypes: [InputType.File], fileExtensions: ["txt", "gz"]);
        var first = new FileItem("notes.Txt", false);
        var second = new FileItem(name, false);
        Assert.Equal(accepted, SearchService.AcceptsInput(entry, LauncherInput.FromFiles("", [first, second])));
        Assert.Equal(accepted, SearchService.AcceptsInput(entry, LauncherInput.FromFiles("", [second, first])));
    }

    [Fact]
    public void MixedInputRequiresSupportForEachItemKindAndRejectsAnyFolder()
    {
        var image = new ImageItem(new byte[] { 1 });
        var file = new FileItem("doc.pdf", false);
        var mixed = LauncherInput.FromItems("inspect", [image, file]);
        var both = TestCommands.Create("inspect", inputTypes: [InputType.Image, InputType.File]);
        Assert.True(SearchService.AcceptsInput(both, mixed));
        Assert.False(SearchService.AcceptsInput(both, LauncherInput.FromText("inspect")));
        foreach (var type in new[] { InputType.Image, InputType.File, InputType.Text })
        {
            var entry = TestCommands.Create("inspect", inputTypes: [type]);
            Assert.False(SearchService.AcceptsInput(entry, mixed));
        }
        var folder = new FileItem("directory", true);
        Assert.False(SearchService.AcceptsInput(both, LauncherInput.FromFiles("", [file, folder])));
    }

    [Theory]
    [InlineData(CommandReturnType.Action)]
    [InlineData(CommandReturnType.Results)]
    public async Task EqualScoresBreakTiesByCountThenRecencyThenNameThenOrdinalKey(CommandReturnType type)
    {
        using var profile = new TestProfile();
        var path = profile.Paths.UsageFile;
        File.WriteAllText(path, """
            {"commands":{
              "p:frequent":{"count":4,"lastUsed":"2025-01-01T00:00:00Z"},
              "p:recent":{"count":2,"lastUsed":"2025-04-01T00:00:00Z"},
              "p:older":{"count":2,"lastUsed":"2025-03-01T00:00:00Z"}
            }}
            """);
        await using var usage = new UsageTracker(path);
        usage.Load();
        var search = new SearchService(usage);
        CommandEntry Entry(string id, string name) =>
            TestCommands.Create(name, type, pluginId: "p", commandId: id, keywords: ["match"]);
        CommandEntry[] entries =
        [
            Entry("z", "Alpha"), Entry("b", "Beta"), Entry("a", "Alpha"),
            Entry("older", "Apple"), Entry("recent", "Zebra"), Entry("frequent", "Orange"),
        ];
        foreach (var inputOrder in new[] { entries, entries.Reverse().ToArray() })
        {
            var result = await search.SearchAsync(LauncherInput.FromText("match"), inputOrder);
            var ids = type == CommandReturnType.Results
                ? result.Groups.Select(g => g.Entry.CommandId)
                : result.Commands.Select(c => c.Entry.CommandId);
            Assert.Equal(["frequent", "recent", "older", "a", "z", "b"], ids);
        }
    }

    [Fact]
    public async Task LongQueriesBoundRegexWorkButPassFullInputToContentMatcher()
    {
        using var profile = new TestProfile();
        await using var usage = new UsageTracker(profile.Paths.UsageFile);
        var search = new SearchService(usage);
        var input = LauncherInput.FromText(new string('x', SearchService.MaxQueryLength) + "suffix");
        var prefix = TestCommands.Create("prefix", CommandReturnType.Results, regex: $"^x{{{SearchService.MaxQueryLength}}}$");
        var suffix = TestCommands.Create("suffix", CommandReturnType.Results, regex: "suffix$");
        var content = TestCommands.Create("content", CommandReturnType.Results,
            matcher: new TestMatcher(candidate => candidate.Text.EndsWith("suffix", StringComparison.Ordinal)));

        var result = await search.SearchAsync(input, [prefix, suffix, content]);
        Assert.Equal([content, prefix], result.Groups.Select(g => g.Entry));
    }

    [Fact]
    public async Task PreCancelledQueryDoesNotInvokePluginOrPoisonNextSearch()
    {
        using var profile = new TestProfile();
        await using var usage = new UsageTracker(profile.Paths.UsageFile);
        var search = new SearchService(usage);
        var calls = 0;
        var entry = TestCommands.Create("results", CommandReturnType.Results,
            matcher: new TestMatcher(_ => { calls++; return true; }));
        var input = LauncherInput.FromText("query");
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            search.SearchAsync(input, [entry], new CancellationToken(canceled: true)));
        Assert.Equal(0, calls);
        Assert.Same(entry, Assert.Single((await search.SearchAsync(input, [entry])).Groups).Entry);
        Assert.Equal(1, calls);
    }
}
