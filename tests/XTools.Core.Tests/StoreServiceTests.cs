using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using XTools.Contracts;
using XTools.Core.Store;
using Xunit;

namespace XTools.Core.Tests;

public sealed class StoreServiceTests : IDisposable
{
    private readonly TestProfile _profile = new();
    private readonly StoreService _store;
    private readonly string _repo;
    private AppPaths Paths => _profile.Paths;

    public StoreServiceTests()
    {
        _repo = Path.Combine(Paths.Root, "local repo");
        Directory.CreateDirectory(Path.Combine(_repo, "plugins"));
        _store = new StoreService(Paths, NullLogger<StoreService>.Instance);
    }

    private string Package(string id) => Path.Combine(_repo, "plugins", id);

    [Fact]
    public async Task SyncPublishesSortedValidPackagesAndPersistsWarningsAndMetadata()
    {
        Assert.Null(_store.LoadCached());
        TestPackage.Write(Package("first"), id: "first", name: "Zulu");
        TestPackage.Write(Package("second"), "2.0.0-beta.2", "second", "Alpha");
        TestPackage.Write(Package("misnamed"), id: "other");
        Directory.CreateDirectory(Package("broken"));
        File.WriteAllText(Path.Combine(Package("broken"), "plugin.json"), "{");

        var result = await _store.SyncAsync($"  {_repo}  ");
        Assert.True(result.Success, result.Message);
        var catalog = Assert.IsType<StoreCatalog>(result.Catalog);
        Assert.Equal(_repo, catalog.Location);
        Assert.Equal(["second", "first"], catalog.Plugins.Select(p => p.Id));
        Assert.Equal(2, catalog.Warnings.Count);
        Assert.Contains(catalog.Warnings, w => w.Contains("broken"));
        Assert.Contains(catalog.Warnings, w => w.Contains("misnamed"));

        var cached = Assert.IsType<StoreCatalog>(_store.LoadCached());
        Assert.Equal(catalog.SyncedAt, cached.SyncedAt);
        Assert.Equal(catalog.Warnings, cached.Warnings);
        var plugin = cached.Plugins[0];
        Assert.Equal("2.0.0-beta.2", plugin.Version);
        Assert.Equal(Package("second"), plugin.FolderPath);
        Assert.Equal(["utilities", "test"], plugin.GetTags());
        Assert.Equal([CommandReturnType.Action], plugin.ReturnTypes);
        using var state = JsonDocument.Parse(File.ReadAllText(Paths.StoreStateFile));
        Assert.Equal(_repo, state.RootElement.GetProperty("location").GetString());
        Assert.Equal(catalog.SyncedAt, state.RootElement.GetProperty("lastSync").GetDateTimeOffset());
    }

    [Theory]
    [InlineData("blank")]
    [InlineData("missing-directory")]
    [InlineData("missing-plugins")]
    [InlineData("cancelled")]
    public async Task FailedSyncKeepsLastGoodSnapshotAndAllowsNextSync(string failure)
    {
        TestPackage.Write(Package("sample"));
        Assert.True((await _store.SyncAsync(_repo)).Success);
        var state = File.ReadAllBytes(Paths.StoreStateFile);
        TestPackage.Write(Package("sample"), "2.0.0");
        var result = failure switch
        {
            "blank" => await _store.SyncAsync("   "),
            "missing-directory" => await _store.SyncAsync(Path.Combine(Paths.Root, "absent")),
            "missing-plugins" => await _store.SyncAsync(Paths.DataDirectory),
            "cancelled" => await _store.SyncAsync(_repo, new CancellationToken(canceled: true)),
            _ => throw new ArgumentOutOfRangeException(nameof(failure)),
        };

        Assert.False(result.Success);
        Assert.Null(result.Catalog);
        Assert.False(string.IsNullOrWhiteSpace(result.Message));
        Assert.Equal("1.0.0", Assert.Single(_store.LoadCached()!.Plugins).Version);
        Assert.Equal(state, File.ReadAllBytes(Paths.StoreStateFile));

        var retry = await _store.SyncAsync(_repo).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.True(retry.Success, retry.Message);
        Assert.Equal("2.0.0", Assert.Single(_store.LoadCached()!.Plugins).Version);
    }

    [Fact]
    public async Task EmptyRepositoryReplacesStaleItemsAndWarnings()
    {
        TestPackage.Write(Package("sample"));
        Directory.CreateDirectory(Package("invalid"));
        Assert.True((await _store.SyncAsync(_repo)).Success);
        var empty = Path.Combine(Paths.Root, "empty");
        Directory.CreateDirectory(Path.Combine(empty, "plugins"));

        Assert.True((await _store.SyncAsync(empty)).Success);
        var cached = Assert.IsType<StoreCatalog>(_store.LoadCached());
        Assert.Equal(empty, cached.Location);
        Assert.Empty(cached.Plugins);
        Assert.Empty(cached.Warnings);
    }

    [Fact]
    public void RemoteCatalogWithoutMatchingCheckoutIsIgnored()
    {
        JsonFiles.Write(Paths.StoreCatalogFile, new StoreCatalog
        {
            Location = "https://example.invalid/plugins.git", Commit = "stale",
        });
        Assert.Null(_store.LoadCached());
    }

    public void Dispose() => _profile.Dispose();
}
