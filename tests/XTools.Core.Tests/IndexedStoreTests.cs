using System.Collections.Concurrent;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using XTools.Contracts;
using XTools.Core.Plugins;
using XTools.Core.Store;
using XTools.Core.Usage;
using Xunit;

namespace XTools.Core.Tests;

public sealed class IndexedStoreTests : IAsyncLifetime
{
    private readonly TestProfile _profile = new();
    private readonly UsageTracker _usage;
    private readonly PluginManager _manager;
    private readonly StoreService _store;
    private readonly HttpClient _client;
    private readonly ConcurrentQueue<string> _requests = new();
    private static readonly string Github = new Settings.AppSettings().StoreRepositoryUrl;
    private const string Raw = "https://raw.githubusercontent.com/yiszza/XTools.Store/HEAD/";
    private string Root => Path.Combine(_profile.Paths.Root, "source");

    public IndexedStoreTests()
    {
        _usage = new UsageTracker(_profile.Paths.UsageFile);
        _manager = new PluginManager(_profile.Paths, NullLogger<PluginManager>.Instance, _usage, new InlineDispatcher());
        _client = new HttpClient(new Handler(Root, _requests));
        _store = new StoreService(_profile.Paths, NullLogger<StoreService>.Instance) { Client = _client };
    }

    [Fact]
    public async Task RawStoreIsLazyAndReusesOnlyMatchingFilesThroughUpgradeAndExplicitDowngrade()
    {
        var first = Publish("1.0.0");
        var next = Publish("1.1.0");
        WriteIndex(next, first);
        var item = await Sync(Github);
        Assert.Equal([Raw + "index.json"], _requests);
        Assert.False(Directory.Exists(_profile.Paths.StoreRepoDirectory));
        Assert.True((await _store.InstallAsync(_manager, item, "1.0.0")).Success);
        var installed = _manager.GetPluginInfo("sample")!.InstallDirectory;
        File.WriteAllText(Path.Combine(installed, "sub", "资源 #1.txt"), "bad");
        _requests.Clear();
        Assert.True((await _store.InstallAsync(_manager, item)).Success);
        Assert.DoesNotContain(_requests, url => url.EndsWith("sample.dll"));
        Assert.Contains(_requests, url => url.EndsWith("%E8%B5%84%E6%BA%90%20%231.txt"));
        Assert.Equal("1.1.0", _manager.GetPluginInfo("sample")!.Version);
        Assert.False((await _store.InstallAsync(_manager, item, "1.0.0")).Success);
        Assert.False((await _store.InstallAsync(_manager, item, "1.0.0", "1.2.0")).Success);
        Assert.True((await _store.InstallAsync(_manager, item, "1.0.0", "1.1.0")).Success);
        Assert.Equal("1.0.0", _manager.GetPluginInfo("sample")!.Version);
        Assert.Null(await _manager.RollbackAsync("sample"));
        Assert.Equal("1.1.0", _manager.GetPluginInfo("sample")!.Version);
        Assert.Empty(Directory.GetDirectories(_profile.Paths.StoreDirectory, "install-*"));
    }

    [Fact]
    public async Task OnlyExplicitVersionSelectionReinstallsAndRepairsTheCurrentRelease()
    {
        var current = Publish("1.1.0");
        WriteIndex(current);
        var item = await Sync(Root);
        Assert.True((await _store.InstallAsync(_manager, item)).Success);
        var original = _manager.GetPluginInfo(item.Id)!;
        var relative = Path.Combine("sub", "资源 #1.txt");
        File.WriteAllText(Path.Combine(original.InstallDirectory, relative), "bad");

        var unchanged = await _store.InstallAsync(_manager, item);
        Assert.True(unchanged.Success);
        Assert.False(unchanged.IsUpdate);
        Assert.Equal(original.InstallDirectory, _manager.GetPluginInfo(item.Id)!.InstallDirectory);

        var result = await _store.InstallAsync(_manager, item, current.Version);
        Assert.True(result.Success, result.Message);
        Assert.True(result.IsUpdate);
        Assert.Equal(XTools.Localization.Strings.install_reinstalled.CurrentValue, result.Message);
        var reinstalled = _manager.GetPluginInfo(item.Id)!;
        Assert.NotEqual(original.InstallDirectory, reinstalled.InstallDirectory);
        Assert.Equal("abc", File.ReadAllText(Path.Combine(reinstalled.InstallDirectory, relative)));
        Assert.True(reinstalled.Enabled);
        Assert.Null(reinstalled.PreviousVersion);
        Assert.Single(_manager.Commands);
    }

    [Fact]
    public async Task ReinstallPreservesDisabledStateAndRollbackAcrossFailedAndSuccessfulRepairs()
    {
        var first = Publish("1.0.0");
        var current = Publish("1.1.0");
        WriteIndex(current, first);
        var item = await Sync(Root);
        Assert.True((await _store.InstallAsync(_manager, item, first.Version)).Success);
        Assert.True((await _store.InstallAsync(_manager, item)).Success);
        await _manager.DisableAsync(item.Id);
        var original = _manager.GetPluginInfo(item.Id)!;
        File.Delete(Path.Combine(original.InstallDirectory, "README.md"));
        var readme = Path.Combine(Root, "plugins", item.Id, current.Version, "README.md");
        File.WriteAllText(readme, "broken");
        await Assert.ThrowsAsync<InvalidDataException>(() => _store.InstallAsync(_manager, item, current.Version));
        Assert.Equal(original.InstallDirectory, _manager.GetPluginInfo(item.Id)!.InstallDirectory);

        File.WriteAllText(readme, "Sample");
        var result = await _store.InstallAsync(_manager, item, current.Version);
        Assert.True(result.Success, result.Message);
        var repaired = _manager.GetPluginInfo(item.Id)!;
        Assert.True(File.Exists(Path.Combine(repaired.InstallDirectory, "README.md")));
        Assert.False(repaired.Enabled);
        Assert.Empty(_manager.Commands);
        Assert.Equal(first.Version, repaired.PreviousVersion);
        Assert.Null(await _manager.RollbackAsync(item.Id));
        Assert.Equal(first.Version, _manager.GetPluginInfo(item.Id)!.Version);
        Assert.Empty(Directory.GetDirectories(_profile.Paths.StoreDirectory, "install-*"));
    }

    [Fact]
    public async Task DefaultStoreCanRefreshAfterItsIndexIsPublished()
    {
        var missing = await _store.SyncAsync(Github);
        Assert.False(missing.Success);
        Assert.Null(_store.LoadCached());
        Assert.Equal([Raw + "index.json"], _requests);

        Directory.CreateDirectory(Root);
        Write(Path.Combine(Root, "index.json"), new StoreIndex(1, []));
        var refreshed = await _store.SyncAsync(Github);
        Assert.True(refreshed.Success, refreshed.Message);
        Assert.Empty(refreshed.Catalog!.Plugins);
    }

    [Fact]
    public async Task TemporaryFailureRetriesWithoutFetchingOtherPlugins()
    {
        WriteIndex(Publish("1.0.0"));
        using var client = new HttpClient(new Handler(Root, _requests, failOnce: true));
        var service = new StoreService(_profile.Paths, NullLogger<StoreService>.Instance) { Client = client };
        var result = await service.SyncAsync(Github);
        Assert.True(result.Success, result.Message);
        Assert.Equal([Raw + "index.json", Raw + "index.json"], _requests);
    }

    [Fact]
    public async Task IncompatibleLatestSelectsHighestCompatibleAndVerifiesCachedAssets()
    {
        var older = Publish("1.0.0");
        var newest = Publish("2.0.0") with { MinHostVersion = "99.0.0" };
        var best = Publish("1.10.0");
        WriteIndex(newest, older, best);
        var item = await Sync("https://mirror.example/store/index.json");
        Assert.Equal("1.10.0", item.Version);
        Assert.False((await _store.GetVersionsAsync(item.Index!))[0].Compatible);
        Assert.Equal("1.10.0", (await _store.InstallAsync(_manager, item)).Version);
        var path = await _store.GetIconAsync(item);
        Assert.True(File.Exists(path));
        await _store.PrepareReadmeAsync(item);
        Assert.NotNull(PluginReadme.Find(item.FolderPath));
        _requests.Clear();
        await _store.PrepareReadmeAsync(item);
        await _store.GetIconAsync(item);
        Assert.Empty(_requests);
        File.WriteAllText(path!, "changed");
        await _store.GetIconAsync(item);
        Assert.Single(_requests);
    }

    [Theory]
    [InlineData("versions.json")]
    [InlineData("2.0.0/files.json")]
    [InlineData("2.0.0/plugin.json")]
    public async Task TamperedLocalStoreCannotReplaceWorkingPlugin(string path)
    {
        var first = Publish("1.0.0");
        var next = Publish("2.0.0");
        WriteIndex(next, first);
        var item = await Sync(Root);
        Assert.True((await _store.InstallAsync(_manager, item, first.Version)).Success);
        File.AppendAllText(Path.Combine(Root, "plugins/sample", path), " ");
        await Assert.ThrowsAsync<InvalidDataException>(() => _store.InstallAsync(_manager, item));
        Assert.Equal("1.0.0", _manager.GetPluginInfo("sample")!.Version);
        Assert.Empty(Directory.GetDirectories(_profile.Paths.StoreDirectory, "install-*"));
        File.WriteAllText(Path.Combine(Root, "index.json"), "{}");
        Assert.False((await _store.SyncAsync(Root)).Success);
        Assert.Equal(item.Version, Assert.Single(_store.LoadCached()!.Plugins).Version);
    }

    [Theory]
    [InlineData("../escape.dll")]
    [InlineData("C:/bad")]
    [InlineData("asset:stream")]
    [InlineData("sub\\file")]
    [InlineData("sub//file")]
    [InlineData("nul.txt")]
    [InlineData("SAMPLE.dll")]
    public async Task InvalidAndDuplicatePathsFailBeforeDownloadingPayload(string path)
    {
        WriteIndex(Publish("1.0.0", path));
        var item = await Sync(Github);
        await Assert.ThrowsAsync<InvalidDataException>(() => _store.InstallAsync(_manager, item));
        Assert.Equal(3, _requests.Count);
        Assert.Empty(_manager.GetPluginInfos());
    }

    private async Task<StorePluginInfo> Sync(string location)
    {
        var sync = await _store.SyncAsync(location);
        Assert.True(sync.Success, sync.Message);
        return Assert.Single(_store.LoadCached()!.Plugins);
    }

    private StoreVersion Publish(string version, string? extraPath = null)
    {
        var dir = TestPackage.Write(Path.Combine(Root, "plugins/sample", version), version);
        Directory.CreateDirectory(Path.Combine(dir, "sub"));
        File.WriteAllText(Path.Combine(dir, "sub", "资源 #1.txt"), "abc");
        File.WriteAllText(Path.Combine(dir, "icon.svg"), "<svg/>");
        File.WriteAllText(Path.Combine(dir, "README.md"), "Sample");
        var files = Directory.GetFiles(dir, "*", SearchOption.AllDirectories)
            .Select(p => new StoreFile(Path.GetRelativePath(dir, p).Replace('\\', '/'), new FileInfo(p).Length,
                Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(p))))).ToList();
        if (extraPath is not null)
            files.Add(new StoreFile(extraPath, 1, new string('a', 64)));
        return new StoreVersion
        {
            Id = "sample", Name = "Sample", Version = version,
            Icon = files.Single(f => f.Path == "icon.svg"),
            Readmes = [files.Single(f => f.Path == "README.md")],
            FilesSha256 = Write(Path.Combine(dir, "files.json"), new FileIndex(1, "sample", version, files.ToArray())),
        };
    }

    private void WriteIndex(params StoreVersion[] versions)
    {
        var hash = Write(Path.Combine(Root, "plugins/sample/versions.json"), new VersionIndex(1, "sample", versions));
        Write(Path.Combine(Root, "index.json"), new StoreIndex(1, [versions[0] with { VersionsSha256 = hash }]));
    }

    private static string Write(string path, object data)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(data, JsonFiles.Options);
        File.WriteAllBytes(path, bytes);
        return Convert.ToHexString(SHA256.HashData(bytes));
    }

    private sealed class Handler(string root, ConcurrentQueue<string> requests, bool failOnce = false) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            var url = request.RequestUri!.AbsoluteUri;
            requests.Enqueue(url);
            if (failOnce && requests.Count == 1)
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
            var prefix = url.StartsWith(Raw, StringComparison.Ordinal) ? Raw : "https://mirror.example/store/";
            Assert.StartsWith(prefix, url);
            var path = Path.Combine(root, Uri.UnescapeDataString(url[prefix.Length..]));
            if (!File.Exists(path))
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(File.ReadAllBytes(path)) });
        }
    }

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _manager.DisposeAsync();
        await _usage.DisposeAsync();
        _profile.Dispose();
    }

    private sealed class InlineDispatcher : IUiDispatcher
    {
        public bool CheckAccess() => true;
        public void Post(Action action) => action();
        public Task InvokeAsync(Action action) { action(); return Task.CompletedTask; }
    }
}
