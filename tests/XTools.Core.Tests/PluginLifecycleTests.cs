using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using Microsoft.Extensions.Logging.Abstractions;
using XTools.Contracts;
using XTools.Core.Plugins;
using XTools.Core.Usage;
using XTools.Localization;
using Xunit;

namespace XTools.Core.Tests;

public sealed class PluginLifecycleTests : IAsyncLifetime
{
    private readonly TestProfile _profile = new();
    private readonly InlineDispatcher _dispatcher = new();
    private readonly UsageTracker _usage;
    private readonly PluginManager _manager;
    private AppPaths Paths => _profile.Paths;
    private string Source => Path.Combine(Paths.Root, "source");

    public PluginLifecycleTests()
    {
        _usage = new UsageTracker(Paths.UsageFile);
        _manager = CreateManager();
    }

    private PluginManager CreateManager() => new(Paths, NullLogger<PluginManager>.Instance, _usage, _dispatcher);

    private async Task<PluginInfo> InstallAsync(string version, string? previous = null)
    {
        var result = await _manager.InstallFromStoreAsync(TestPackage.Write(Source, version));
        Assert.True(result.Success, result.Message);
        Assert.Equal(version, result.Version);
        Assert.Equal(previous is not null, result.IsUpdate);
        return AssertActive(_manager, version, previous);
    }

    private PluginInfo AssertActive(PluginManager manager, string version, string? previous = null)
    {
        var info = Assert.Single(manager.GetPluginInfos());
        Assert.Equal(PluginState.Loaded, info.State);
        Assert.Equal(version, info.Version);
        Assert.Equal($"Run {version}", Assert.Single(manager.Commands).Name);
        Assert.Equal(1, manager.IndexedHandlerCount);
        var store = _profile.ReadInstalled();
        var record = Assert.Single(store.Records);
        Assert.True(record.Enabled);
        Assert.Equal(version, record.Version);
        Assert.Equal(info.InstallDirectory, store.GetFullDirectory(record));
        Assert.True(File.Exists(Path.Combine(info.InstallDirectory, "sample.dll")));
        Assert.Equal(previous, record.PreviousVersion);
        Assert.Equal(previous, info.PreviousVersion);
        return info;
    }

    [Fact]
    public async Task PreviewReadsMetadataWithoutInstallingOrPublishingCommands()
    {
        var changed = 0;
        _manager.CommandsChanged += (_, _) => changed++;
        var preview = _manager.InspectLocalInstall(TestPackage.Write(Source));
        Assert.True(preview.IsValid);
        Assert.Equal("Sample", preview.Name);
        Assert.Equal("1.0.0", preview.Version);
        Assert.Equal(["utilities", "test"], preview.Tags);
        Assert.Empty(preview.Errors);
        Assert.Empty(_manager.Commands);
        Assert.False(File.Exists(Paths.InstalledPluginsFile));
        Assert.Equal(0, changed);

        File.Delete(Path.Combine(Source, "sample.dll"));
        var invalid = _manager.InspectLocalInstall(Source);
        Assert.False(invalid.IsValid);
        Assert.NotEmpty(invalid.Errors);
        Assert.False((await _manager.InstallLocalAsync(Source)).Success);
        Assert.Empty(_manager.GetPluginInfos());
        Assert.Equal(0, changed);
    }

    [Theory]
    [InlineData("XTools.Contracts", "1.0.0.0")]
    [InlineData("XTools.Contracts", "2.1.0.0")]
    [InlineData("XTools.Contracts", "3.0.0.0")]
    [InlineData("AwAUI.UI", "99.0.0.0")]
    public async Task BinaryMismatchFailsBeforeReplacingTheLoadedPlugin(string dependency, string requested)
    {
        await InstallAsync("1.0.0");
        var original = Assert.Single(_manager.Commands);
        TestPackage.Write(Source, "2.0.0");

        // A valid managed PE with a reference that disagrees with the v2 manifest.
        var metadata = new MetadataBuilder();
        metadata.AddModule(0, metadata.GetOrAddString("sample.dll"), metadata.GetOrAddGuid(Guid.NewGuid()), default, default);
        metadata.AddAssembly(metadata.GetOrAddString("sample"), new Version(2, 0, 0, 0), default, default,
            (AssemblyFlags)0, AssemblyHashAlgorithm.None);
        metadata.AddAssemblyReference(metadata.GetOrAddString(dependency), Version.Parse(requested),
            default, default, (AssemblyFlags)0, default);
        var pe = new ManagedPEBuilder(PEHeaderBuilder.CreateLibraryHeader(), new MetadataRootBuilder(metadata), new BlobBuilder());
        var bytes = new BlobBuilder();
        pe.Serialize(bytes);
        File.WriteAllBytes(Path.Combine(Source, "sample.dll"), bytes.ToArray());

        var preview = _manager.InspectLocalInstall(Source);
        Assert.False(preview.IsValid);
        Assert.Contains(dependency, Assert.Single(preview.Errors));
        Assert.False((await _manager.InstallLocalAsync(Source)).Success);
        Assert.Same(original, Assert.Single(_manager.Commands));
        AssertActive(_manager, "1.0.0");
    }

    [Fact]
    public void NativeEntryAssemblyIsRejectedDuringPreview()
    {
        if (!OperatingSystem.IsWindows()) return;
        TestPackage.Write(Source);
        File.Copy(Path.Combine(Environment.SystemDirectory, "kernel32.dll"), Path.Combine(Source, "sample.dll"), true);

        var preview = _manager.InspectLocalInstall(Source);
        Assert.False(preview.IsValid);
        Assert.NotEmpty(preview.Errors);
    }

    [Fact]
    public async Task ThrowingHandlerLookupIsReportedAsAFailedUpdate()
    {
        await InstallAsync("1.0.0");
        TestPackage.Write(Source, "2.0.0");
        var manifest = Path.Combine(Source, "plugin.json");
        File.WriteAllText(manifest, File.ReadAllText(manifest)
            .Replace(typeof(PackagePlugin).FullName!, typeof(BrokenLookupPlugin).FullName!));

        var result = await _manager.InstallLocalAsync(Source);
        Assert.False(result.Success);
        Assert.Contains("lookup failed", result.Message);
        AssertActive(_manager, "1.0.0");
    }

    public sealed class BrokenLookupPlugin : IPlugin
    {
        public Task InitializeAsync(IPluginContext context, CancellationToken token) => Task.CompletedTask;
        public IReadOnlyDictionary<string, ICommandHandler> GetHandlers() => new BrokenLookup();
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;

        private sealed class BrokenLookup : Dictionary<string, ICommandHandler>, IReadOnlyDictionary<string, ICommandHandler>
        {
            bool IReadOnlyDictionary<string, ICommandHandler>.TryGetValue(string key, out ICommandHandler value) =>
                throw new InvalidOperationException("lookup failed");
        }
    }

    [Fact]
    public async Task ConcurrentStoreInstallsPublishOneVersionWithoutCreatingRollback()
    {
        TestPackage.Write(Source);
        var installs = await Task.WhenAll(Enumerable.Range(0, 4)
            .Select(_ => _manager.InstallFromStoreAsync(Source)));
        Assert.All(installs, result =>
        {
            Assert.True(result.Success, result.Message);
            Assert.False(result.IsUpdate);
        });
        AssertActive(_manager, "1.0.0");
        Assert.NotNull(await _manager.RollbackAsync("sample"));
    }

    [Fact]
    public async Task CancelledInstallDoesNotReplaceIndexOrBlockRetry()
    {
        await InstallAsync("1.0.0");
        var original = Assert.Single(_manager.Commands);
        TestPackage.Write(Source, "2.0.0");
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            _manager.InstallLocalAsync(Source, new CancellationToken(canceled: true)));
        Assert.Same(original, Assert.Single(_manager.Commands));
        AssertActive(_manager, "1.0.0");
        await InstallAsync("2.0.0", "1.0.0");
    }

    [Fact]
    public async Task ReloadInvalidatesOldEntryAndPreservesPluginStorage()
    {
        await InstallAsync("1.0.0");
        var stale = Assert.Single(_manager.Commands);
        stale.PluginContext!.Storage.Set("preference", "saved");
        await _manager.ReloadAsync("sample");

        var current = Assert.Single(_manager.Commands);
        Assert.NotSame(stale, current);
        Assert.Equal(stale.Key, current.Key);
        Assert.Null(stale.Handler);
        Assert.Null(stale.PluginContext);
        Assert.Null(stale.Runtime);
        Assert.Equal("saved", current.PluginContext!.Storage.Get("preference"));
        var input = LauncherInput.FromText("new query");
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _manager.ExecuteActionAsync(stale, input, _dispatcher, default));
        Assert.Equal(new CommandAction.CopyText("new query"),
            await _manager.ExecuteActionAsync(current, input, _dispatcher, default));
    }

    [Fact]
    public void UnloadStatusTracksTheWeakReferenceWithoutPolling()
    {
        var context = new WeakReference(this);
        var report = new PluginUnloadReport
        {
            ContextReference = context, Success = true, Message = Strings.host_unload_requested.CurrentValue,
        };
        Assert.Equal(Strings.plugin_unload_deferred.CurrentValue, report.Status);
        context.Target = null;
        Assert.Equal(Strings.plugin_unload_recycled.CurrentValue, report.Status);
    }

    [Fact]
    public void CollectionDoesNotOverwriteDisposalFailure()
    {
        var report = new PluginUnloadReport
        {
            ContextReference = new WeakReference(this), Success = false, Message = Strings.host_dispose_timeout.CurrentValue,
        };
        Assert.Equal(report.Message, report.Status);
        report.ContextReference.Target = null;
        Assert.Equal(report.Message, report.Status);
    }

    [Fact]
    public async Task DisableKeepsHandlersUntilSettingsAndLayoutHaveDetached()
    {
        await InstallAsync("1.0.0");
        var entry = Assert.Single(_manager.Commands);
        var closingSettings = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var settings = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var layout = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var closing = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _manager.ClosingSettings += _ =>
        {
            closingSettings.SetResult();
            return settings.Task;
        };
        _manager.CloseLayoutsAsync = _ =>
        {
            closing.SetResult();
            return layout.Task;
        };

        var disable = _manager.DisableAsync("sample");
        try
        {
            await closingSettings.Task.WaitAsync(TimeSpan.FromSeconds(3));
            Assert.False(closing.Task.IsCompleted);
            Assert.NotNull(entry.Handler);
            settings.SetResult();
            await closing.Task.WaitAsync(TimeSpan.FromSeconds(3));
            Assert.False(disable.IsCompleted);
            Assert.NotNull(entry.Handler);
        }
        finally
        {
            settings.TrySetResult();
            layout.TrySetResult();
            await disable.WaitAsync(TimeSpan.FromSeconds(5));
        }
        Assert.Null(entry.Handler);
        Assert.Empty(_manager.Commands);
    }

    [Fact]
    public async Task FailureInOneCloseCallbackDoesNotBlockOtherCallbacksOrUnload()
    {
        await InstallAsync("1.0.0");
        var calls = new List<string>();
        _manager.ClosingSettings += _ => throw new InvalidOperationException("settings failed");
        _manager.ClosingSettings += id =>
        {
            calls.Add("settings:" + id);
            return Task.CompletedTask;
        };
        _manager.CloseLayoutsAsync = id =>
        {
            calls.Add("layout:" + id);
            return Task.FromException(new InvalidOperationException("layout failed"));
        };

        await _manager.DisableAsync("sample");
        Assert.Equal(["settings:sample", "layout:sample"], calls);
        Assert.Empty(_manager.Commands);
        Assert.False(Assert.Single(_profile.ReadInstalled().Records).Enabled);
    }

    [Fact]
    public async Task DisabledStateSurvivesRestartAndReenabledCommandSupportsBothDispatchPaths()
    {
        await InstallAsync("1.0.0");
        await _manager.DisableAsync("sample");
        Assert.Empty(_manager.Commands);
        Assert.False(Assert.Single(_profile.ReadInstalled().Records).Enabled);

        await using var reopened = CreateManager();
        await reopened.InitializeAsync();
        Assert.Equal(PluginState.Disabled, Assert.Single(reopened.GetPluginInfos()).State);
        Assert.Empty(reopened.Commands);
        await reopened.EnableAsync("sample");
        AssertActive(reopened, "1.0.0");
        var entry = Assert.Single(reopened.Commands);
        var input = LauncherInput.FromText("测试");
        Assert.Equal(new CommandAction.CopyText("测试"),
            await reopened.ExecuteActionAsync(entry, input, _dispatcher, default));
        Assert.Equal(new CommandAction.CopyText("hotkey:测试"),
            await reopened.ExecuteActionAsync(entry, input, _dispatcher, default, isHotkey: true));
    }

    [Fact]
    public async Task UpgradeRetainsOneRollbackAndUninstallRemovesBothVersionsButKeepsUserData()
    {
        var first = await InstallAsync("1.0.0");
        var data = Path.Combine(Paths.GetPluginDataDirectory("sample"), "notes.txt");
        File.WriteAllText(data, "keep");
        var second = await InstallAsync("1.1.0", "1.0.0");
        var third = await InstallAsync("2.0.0", "1.1.0");
        Assert.False(Directory.Exists(first.InstallDirectory));
        Assert.Equal(first.InstalledAt, third.InstalledAt);

        Assert.Null(await _manager.RollbackAsync("sample"));
        Assert.Equal(second.InstallDirectory, AssertActive(_manager, "1.1.0", "2.0.0").InstallDirectory);
        Assert.Null(await _manager.RollbackAsync("sample"));
        AssertActive(_manager, "2.0.0", "1.1.0");

        await _manager.UninstallAsync("sample");
        Assert.Empty(_manager.Commands);
        Assert.Empty(_manager.GetPluginInfos());
        Assert.Empty(_profile.ReadInstalled().Records);
        Assert.False(Directory.Exists(second.InstallDirectory));
        Assert.False(Directory.Exists(third.InstallDirectory));
        Assert.Equal("keep", File.ReadAllText(data));
        Assert.True(File.Exists(Path.Combine(Source, "plugin.json")));
    }

    [Theory]
    [InlineData("missing", "action")]
    [InlineData("run", "results")]
    [InlineData("run", "ui")]
    public async Task HandlerMismatchCannotReplaceWorkingVersion(string commandId, string returnType)
    {
        var initial = await InstallAsync("1.0.0");
        TestPackage.Write(Source, "2.0.0", commandId: commandId, returnType: returnType);
        Assert.True(_manager.InspectLocalInstall(Source).IsValid);
        var result = await _manager.InstallLocalAsync(Source);
        Assert.False(result.Success);
        Assert.False(string.IsNullOrWhiteSpace(result.Message));
        Assert.Equal(initial.InstallDirectory, AssertActive(_manager, "1.0.0").InstallDirectory);
        Assert.False(Directory.Exists(Path.Combine(Paths.PluginsDirectory, "sample", "2.0.0")));
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("wrong-id")]
    [InlineData("wrong-version")]
    [InlineData("wrong-handler")]
    public async Task BrokenRollbackTargetDoesNotDisplaceCurrentVersion(string fault)
    {
        var first = await InstallAsync("1.0.0");
        var current = await InstallAsync("2.0.0", "1.0.0");
        var folder = first.InstallDirectory;
        switch (fault)
        {
            case "missing": Directory.Delete(folder, recursive: true); break;
            case "wrong-id": TestPackage.Write(folder, id: "other"); break;
            case "wrong-version": TestPackage.Write(folder, "1.0.1"); break;
            case "wrong-handler": TestPackage.Write(folder, commandId: "missing"); break;
        }

        Assert.False(string.IsNullOrWhiteSpace(await _manager.RollbackAsync("sample")));
        Assert.Equal(current.InstallDirectory, AssertActive(_manager, "2.0.0", "1.0.0").InstallDirectory);
    }

    [Fact]
    public async Task DowngradeAndReinstallFromManagedFoldersAreRejectedWithoutLosingRollback()
    {
        var previous = await InstallAsync("1.0.0");
        var current = await InstallAsync("2.0.0", "1.0.0");
        Assert.False((await _manager.InstallLocalAsync(TestPackage.Write(Source, "1.5.0"))).Success);
        Assert.False((await _manager.InstallLocalAsync(current.InstallDirectory)).Success);
        Assert.False((await _manager.InstallLocalAsync(previous.InstallDirectory)).Success);
        AssertActive(_manager, "2.0.0", "1.0.0");
        Assert.Null(await _manager.RollbackAsync("sample"));
        AssertActive(_manager, "1.0.0", "2.0.0");
    }

    [Fact]
    public async Task StartupWarnsAboutChangedHashAndIsolatesMissingPlugin()
    {
        await InstallAsync("1.0.0");
        var store = _profile.ReadInstalled();
        var record = Assert.Single(store.Records);
        Assert.False(string.IsNullOrWhiteSpace(record.EntryHash));
        record.EntryHash = new string('0', 64);
        store.AddOrUpdate(new InstalledPluginRecord
        {
            Id = "missing", Version = "1.0.0", Directory = "missing/1.0.0", Enabled = true,
        });
        await store.SaveAsync();

        await using var reopened = CreateManager();
        await reopened.InitializeAsync();
        await reopened.InitializeAsync();
        Assert.Equal("sample", Assert.Single(reopened.Commands).PluginId);
        var loaded = reopened.GetPluginInfo("sample")!;
        Assert.Equal(PluginState.Loaded, loaded.State);
        Assert.False(string.IsNullOrWhiteSpace(loaded.IntegrityWarning));
        var missing = reopened.GetPluginInfo("missing")!;
        Assert.Equal(PluginState.LoadFailed, missing.State);
        Assert.False(string.IsNullOrWhiteSpace(missing.Error));
    }

    [Fact]
    public async Task ReusedInstallAndRollbackDirectoriesAreNeverProcessedAsStale()
    {
        var first = await InstallAsync("1.0.0");
        await _manager.UninstallAsync("sample");
        JsonFiles.Write(Paths.PendingDeleteFile, new { directories = new[] { first.InstallDirectory } });
        var again = await InstallAsync("1.0.0");
        Assert.Equal(first.InstallDirectory, again.InstallDirectory);
        Assert.DoesNotContain("sample", File.ReadAllText(Paths.PendingDeleteFile));

        var second = await InstallAsync("2.0.0", "1.0.0");
        JsonFiles.Write(Paths.PendingDeleteFile, new
        {
            directories = new[] { first.InstallDirectory, second.InstallDirectory, Path.Combine(Paths.PluginsDirectory, "sample") },
        });
        await using var reopened = CreateManager();
        await reopened.InitializeAsync();
        AssertActive(reopened, "2.0.0", "1.0.0");
        Assert.True(File.Exists(Path.Combine(first.InstallDirectory, "sample.dll")));
        Assert.DoesNotContain("sample", File.ReadAllText(Paths.PendingDeleteFile));
    }

    [Fact]
    public async Task CopyFailureLeavesTheOriginalCommandUsable()
    {
        await InstallAsync("1.0.0");
        var original = Assert.Single(_manager.Commands);
        TestPackage.Write(Source, "2.0.0");
        using var locked = File.Open(Path.Combine(Source, "locked.dat"), FileMode.Create, FileAccess.Write, FileShare.None);
        Assert.False((await _manager.InstallLocalAsync(Source)).Success);
        Assert.Same(original, Assert.Single(_manager.Commands));
        AssertActive(_manager, "1.0.0");
        Assert.Equal(new CommandAction.CopyText("test"),
            await _manager.ExecuteActionAsync(original, LauncherInput.FromText("test"), _dispatcher, default));
    }

    [Fact]
    public async Task IndexWriteFailureRestoresOldVersionAndPreventsUninstall()
    {
        var original = await InstallAsync("1.0.0");
        using (File.Open(Paths.InstalledPluginsFile, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Assert.False((await _manager.InstallLocalAsync(TestPackage.Write(Source, "2.0.0"))).Success);
            AssertActive(_manager, "1.0.0");
            var error = await Record.ExceptionAsync(() => _manager.UninstallAsync("sample"));
            Assert.True(error is IOException or UnauthorizedAccessException);
            Assert.True(Directory.Exists(original.InstallDirectory));
            AssertActive(_manager, "1.0.0");
        }

        await InstallAsync("2.0.0", "1.0.0");
    }

    [Fact]
    public async Task UpdatingADisabledPluginDefersLoadingUntilEnabled()
    {
        await InstallAsync("1.0.0");
        await _manager.DisableAsync("sample");
        var result = await _manager.InstallLocalAsync(TestPackage.Write(Source, "2.0.0"));
        Assert.True(result.Success, result.Message);
        Assert.Equal(PluginState.Disabled, Assert.Single(_manager.GetPluginInfos()).State);
        Assert.False(Assert.Single(_profile.ReadInstalled().Records).Enabled);
        Assert.Empty(_manager.Commands);
        await _manager.EnableAsync("sample");
        AssertActive(_manager, "2.0.0", "1.0.0");
    }

    [Fact]
    public async Task DisabledPluginRemainsInactiveAcrossFailedAndSuccessfulRollback()
    {
        await InstallAsync("1.0.0");
        await InstallAsync("2.0.0", "1.0.0");
        await _manager.DisableAsync("sample");
        using (File.Open(Paths.InstalledPluginsFile, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Assert.NotNull(await _manager.RollbackAsync("sample"));
            Assert.Equal("2.0.0", Assert.Single(_manager.GetPluginInfos()).Version);
            Assert.Empty(_manager.Commands);
        }

        Assert.Null(await _manager.RollbackAsync("sample"));
        var info = Assert.Single(_manager.GetPluginInfos());
        Assert.Equal("1.0.0", info.Version);
        Assert.Equal(PluginState.Disabled, info.State);
        Assert.False(info.Enabled);
        Assert.False(Assert.Single(_profile.ReadInstalled().Records).Enabled);
        Assert.Empty(_manager.Commands);
    }

    [Fact]
    public async Task StartupProcessesOnlyPendingDeletesInsidePluginRoot()
    {
        var stale = Directory.CreateDirectory(Path.Combine(Paths.PluginsDirectory, "stale")).FullName;
        var sibling = Directory.CreateDirectory(Path.Combine(Paths.Root, "plugins-old")).FullName;
        File.WriteAllText(Path.Combine(stale, "file"), "stale");
        JsonFiles.Write(Paths.PendingDeleteFile, new { directories = new[] { stale, sibling, Paths.PluginsDirectory } });

        await using var reopened = CreateManager();
        await reopened.InitializeAsync();
        Assert.False(Directory.Exists(stale));
        Assert.True(Directory.Exists(sibling));
        Assert.True(Directory.Exists(Paths.PluginsDirectory));
        Assert.DoesNotContain("stale", File.ReadAllText(Paths.PendingDeleteFile));
    }

    public Task InitializeAsync() => _manager.InitializeAsync();

    public async Task DisposeAsync()
    {
        await _manager.DisposeAsync();
        await _usage.DisposeAsync();
        _profile.Dispose();
    }

    private sealed class InlineDispatcher : IUiDispatcher
    {
        public bool CheckAccess() => true;
        public void Post(Action action) => action();
        public Task InvokeAsync(Action action)
        {
            action();
            return Task.CompletedTask;
        }
    }
}
