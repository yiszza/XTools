using Microsoft.Extensions.Logging.Abstractions;
using XTools.Core.Plugins;
using Xunit;

namespace XTools.Core.Tests;

public sealed class PluginStorageTests : IDisposable
{
    private readonly TestProfile _profile = new();

    private JsonPluginStorage Open(string id = "sample") =>
        new(Path.Combine(_profile.Paths.GetPluginDataDirectory(id), "storage.json"), id, NullLogger.Instance);

    [Fact]
    public void SnapshotIsIndependentAndNullDeletesOnlyTheExactKey()
    {
        var storage = Open();
        storage.Set("Key", "第一行\n\"quoted\"");
        storage.Set("key", "");
        var snapshot = storage.GetAll();
        storage.Set("Key", "changed");
        Assert.Equal("第一行\n\"quoted\"", snapshot["Key"]);
        Assert.Equal("changed", Open().Get("Key"));

        storage.Set("Key", null);
        var reopened = Open();
        Assert.Null(reopened.Get("Key"));
        Assert.Equal("", reopened.Get("key"));
        Assert.True(reopened.Remove("key"));
        Assert.False(reopened.Remove("key"));
        Assert.Empty(Open().GetAll());
    }

    [Fact]
    public void FailedStorageChangesDoNotBecomeVisible()
    {
        var store = Open();
        store.Set("value", "before");
        var path = Path.Combine(_profile.Paths.GetPluginDataDirectory("sample"), "storage.json");
        using var locked = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        var update = Xunit.Record.Exception(() => store.Set("value", "after"));
        var removal = Xunit.Record.Exception(() => { store.Remove("value"); });
        Assert.True(update is IOException or UnauthorizedAccessException);
        Assert.True(removal is IOException or UnauthorizedAccessException);
        Assert.Equal("before", store.Get("value"));
    }

    [Fact]
    public void PluginsUsingTheSameKeyHaveSeparateStores()
    {
        Open("first").Set("shared", "one");
        Open("second").Set("shared", "two");
        Assert.Equal("one", Open("first").Get("shared"));
        Assert.Equal("two", Open("second").Get("shared"));
        Assert.True(Open("first").Remove("shared"));
        Assert.Equal("two", Open("second").Get("shared"));
    }

    [Fact]
    public void CorruptStorageStartsEmptyAndCanBeRewritten()
    {
        var path = Path.Combine(_profile.Paths.GetPluginDataDirectory("sample"), "storage.json");
        File.WriteAllText(path, "{invalid");
        var storage = Open();
        Assert.Empty(storage.GetAll());
        storage.Set("restored", "ok");
        Assert.Equal("ok", Open().Get("restored"));
    }

    [Fact]
    public void ConcurrentWritesToDistinctKeysSurviveReopen()
    {
        var storage = Open();
        Parallel.For(0, 16, i => storage.Set($"key-{i}", $"value-{i}"));
        var values = Open().GetAll();
        Assert.Equal(16, values.Count);
        for (var i = 0; i < 16; i++)
            Assert.Equal($"value-{i}", values[$"key-{i}"]);
    }

    [Fact]
    public void InstalledRecordsReplaceInPlaceAndUseCaseSensitiveIds()
    {
        var store = _profile.ReadInstalled();
        store.AddOrUpdate(Record("first"));
        store.AddOrUpdate(Record("second"));
        store.AddOrUpdate(Record("first", "2.0.0"));
        Assert.Equal(["first", "second"], store.Records.Select(r => r.Id));
        Assert.Null(store.Find("FIRST"));
        Assert.Equal("2.0.0", store.Find("first")!.Version);
        Assert.False(store.Remove("missing"));
        Assert.True(store.Remove("second"));
        Assert.Single(store.Records);
    }

    [Theory]
    [InlineData("", "1.0.0", "a/1")]
    [InlineData("bad", "dev", "a/1")]
    [InlineData("bad", "1.0.0", " ")]
    [InlineData("bad", "1.0.0", ".")]
    [InlineData("bad", "1.0.0", "nested/..")]
    [InlineData("bad", "1.0.0", "../plugins-old/a")]
    [InlineData("bad", "1.0.0", "a/../../outside")]
    [InlineData("bad", "1.0.0", "C:/outside")]
    public async Task InvalidInstallRecordDoesNotPreventLoadingNeighbors(string id, string version, string directory)
    {
        var store = _profile.ReadInstalled();
        store.AddOrUpdate(Record("first"));
        store.AddOrUpdate(new InstalledPluginRecord { Id = id, Version = version, Directory = directory });
        store.AddOrUpdate(Record("last"));
        await store.SaveAsync();

        var reopened = _profile.ReadInstalled();
        Assert.Equal(["first", "last"], reopened.Records.Select(r => r.Id));
    }

    private static InstalledPluginRecord Record(string id, string version = "1.0.0") =>
        new() { Id = id, Version = version, Directory = $"{id}/{version}", Enabled = true };

    public void Dispose() => _profile.Dispose();
}
