using System.Collections.Concurrent;
using System.Globalization;
using System.Reflection;
using System.Runtime.Loader;
using Microsoft.Extensions.Logging.Abstractions;
using XTools.Contracts;
using XTools.Core.Manifest;
using XTools.Core.Plugins;
using XTools.Core.Search;
using XTools.Core.Usage;
using Xunit;

namespace XTools.Core.Tests;

public sealed class PluginInvocationTests
{
    private static DirectoryInfo CopyPluginAssembly(DirectoryInfo directory)
    {
        var source = directory.CreateSubdirectory("source");
        File.Copy(typeof(SlowPlugin).Assembly.Location, Path.Combine(source.FullName, "slow.dll"));
        return source;
    }

    private static DirectoryInfo CreateSource(DirectoryInfo directory)
    {
        var source = CopyPluginAssembly(directory);
        File.WriteAllText(Path.Combine(source.FullName, "plugin.json"), $$$"""
            {
              "schemaVersion": 1, "contractVersion": "{{{ContractVersion.Current}}}", "id": "slow",
              "name": "Slow", "version": "1.0.0", "entryAssembly": "slow.dll",
              "entryType": "{{{typeof(SlowPlugin).FullName}}}",
              "commands": [{"id":"results","name":"Results","returnType":"results",
                            "match":{"inputTypes":["text"],"keywords":["slow"]}}]
            }
            """);
        return source;
    }

    [Fact]
    public async Task InstalledCommandSearchUsesOnlyActiveAndBaseKeywordsAfterLanguageSwitch()
    {
        var directory = Directory.CreateTempSubdirectory("xtools-command-keywords-");
        var original = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("zh-CN");
            var paths = new AppPaths(directory.FullName);
            paths.EnsureCreated();
            var source = CopyPluginAssembly(directory);
            File.WriteAllText(Path.Combine(source.FullName, "plugin.json"), $$$"""
                {
                  "schemaVersion": 1, "contractVersion": "{{{ContractVersion.Current}}}", "id": "slow",
                  "name": "Slow", "version": "1.0.0", "entryAssembly": "slow.dll",
                  "entryType": "{{{typeof(SlowPlugin).FullName}}}", "tags": ["pluginonly"],
                  "commands": [{
                    "id": "results", "name": "Results", "returnType": "results",
                    "locales": {
                      "zh": { "keywords": ["快照", "剪贴", "工具", "文件", "备份", "超出上限"] },
                      "fr": { "keywords": ["sauvegarde"] }
                    },
                    "match": {
                      "inputTypes": ["text"],
                      "keywords": ["alpha", "bravo", "charlie", "delta", "echo", "overflow"]
                    }
                  }]
                }
                """);
            await using var usage = new UsageTracker(paths.UsageFile);
            await using var manager = new PluginManager(paths, NullLogger<PluginManager>.Instance, usage, new TestDispatcher());
            var installed = await manager.InstallLocalAsync(source.FullName);
            Assert.True(installed.Success, installed.Message);
            var search = new SearchService(usage);
            async Task<bool> Matches(string query) =>
                (await search.SearchAsync(LauncherInput.FromText(query), manager.Commands)).Groups.Count == 1;

            Assert.Equal(10, Assert.Single(manager.Commands).KeywordIndexes.Length);
            foreach (var query in new[] { "alpha", "bravo", "charlie", "delta", "echo", "快照", "剪贴", "工具", "文件", "备份", "beifen" })
                Assert.True(await Matches(query), query);
            foreach (var query in new[] { "overflow", "超出上限", "sauvegarde", "pluginonly" })
                Assert.False(await Matches(query), query);

            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("fr-FR");
            manager.RefreshLocalization();
            Assert.True(await Matches("sauvegarde"));
            Assert.True(await Matches("echo"));
            Assert.False(await Matches("备份"));

            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en-US");
            manager.RefreshLocalization();
            Assert.True(await Matches("echo"));
            Assert.False(await Matches("sauvegarde"));
        }
        finally
        {
            CultureInfo.CurrentUICulture = original;
            directory.Delete(true);
        }
    }

    [Fact]
    public async Task LocalReinstallReloadsSameVersionAndRestoresItOnFailure()
    {
        var directory = Directory.CreateTempSubdirectory("xtools-reinstall-");
        try
        {
            var paths = new AppPaths(directory.FullName);
            paths.EnsureCreated();
            var source = CreateSource(directory);
            var dispatcher = new TestDispatcher();
            await using var usage = new UsageTracker(paths.UsageFile);
            await using var manager = new PluginManager(paths, NullLogger<PluginManager>.Instance, usage, dispatcher);
            var installed = await manager.InstallLocalAsync(source.FullName);
            Assert.True(installed.Success, installed.Message);

            var manifest = Path.Combine(source.FullName, "plugin.json");
            var updated = File.ReadAllText(manifest).Replace("Results", "Updated");
            File.WriteAllText(manifest, updated);
            var store = await manager.InstallFromStoreAsync(source.FullName);
            Assert.True(store.Success, store.Message);
            Assert.False(store.IsUpdate);
            Assert.Equal("Results", Assert.Single(manager.Commands).Name);

            var result = await manager.InstallLocalAsync(source.FullName);
            Assert.True(result.Success, result.Message);
            Assert.True(result.IsUpdate);
            Assert.Equal("Updated", Assert.Single(manager.Commands).Name);
            Assert.Null(manager.GetPluginInfo("slow")!.PreviousVersion);

            File.WriteAllText(manifest, updated.Replace("Updated", "Broken").Replace("SlowPlugin", "MissingPlugin"));
            var failed = await manager.InstallLocalAsync(source.FullName);
            Assert.False(failed.Success);
            Assert.Equal("Updated", Assert.Single(manager.Commands).Name);

            var upgrade = updated.Replace("1.0.0", "1.1.0").Replace("Updated", "Upgrade");
            File.WriteAllText(manifest, upgrade);
            Assert.True((await manager.InstallLocalAsync(source.FullName)).Success);
            File.WriteAllText(manifest, upgrade.Replace("Upgrade", "Rebuilt"));
            Assert.True((await manager.InstallLocalAsync(source.FullName)).Success);
            Assert.Equal("Rebuilt", Assert.Single(manager.Commands).Name);
            Assert.Equal("1.0.0", manager.GetPluginInfo("slow")!.PreviousVersion);
            Assert.Null(await manager.RollbackAsync("slow"));
            Assert.Equal("Updated", Assert.Single(manager.Commands).Name);
        }
        finally
        {
            directory.Delete(true);
        }
    }
    [Fact]
    public async Task TimeoutCancelsQueryAndLateCompletionCannotReleaseANewQuerySlot()
    {
        var directory = Directory.CreateTempSubdirectory("xtools-timeout-");
        try
        {
            var paths = new AppPaths(directory.FullName);
            paths.EnsureCreated();
            var source = CreateSource(directory);

            var dispatcher = new TestDispatcher();
            await using var usage = new UsageTracker(paths.UsageFile);
            await using var manager = new PluginManager(paths, NullLogger<PluginManager>.Instance, usage, dispatcher);
            var installed = await manager.InstallLocalAsync(source.FullName);
            Assert.True(installed.Success, installed.Message);
            var first = Assert.Single(manager.Commands);
            var runtime = first.Runtime!;
            var lifetime = runtime.Lifetime!;
            var input = LauncherInput.FromText("slow");
            var oldHandler = first.Handler!;
            var release = GetSignal(oldHandler, nameof(SlowPlugin.Release));
            try
            {
                Assert.Empty(await manager.QueryAsync(first, input, dispatcher, default));
                await GetSignal(oldHandler, nameof(SlowPlugin.Cancelled)).Task.WaitAsync(TimeSpan.FromSeconds(3));
                Assert.Equal(1, lifetime.FailureCount);
                Assert.Equal(1, lifetime.InFlightCalls);

                await manager.DisableAsync("slow");
                Assert.Empty(manager.Commands);
                await manager.EnableAsync("slow");
                var next = Assert.Single(manager.Commands);
                Assert.Same(runtime, next.Runtime);
                Assert.NotSame(lifetime, runtime.Lifetime);
                var nextRelease = GetSignal(next.Handler!, nameof(SlowPlugin.Release));
                var pending = manager.QueryAsync(next, input, dispatcher, default);
                try
                {
                    Assert.Equal(1, runtime.InFlightCalls);
                    release.TrySetResult();
                    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
                    while (lifetime.InFlightCalls != 0)
                        await Task.Delay(10, timeout.Token);
                    Assert.Equal(1, runtime.InFlightCalls);
                    Assert.Equal(0, runtime.FailureCount);
                }
                finally
                {
                    nextRelease.TrySetResult();
                    await pending;
                }
                Assert.Equal(0, runtime.InFlightCalls);
            }
            finally
            {
                release.TrySetResult();
            }
        }
        finally
        {
            directory.Delete(true);
        }

        // The plugin lives in a separate collectible context. Only share framework types.
        static TaskCompletionSource GetSignal(object plugin, string name) =>
            (TaskCompletionSource)plugin.GetType().GetProperty(name)!.GetValue(plugin)!;
    }

    public sealed class SlowPlugin : IPlugin, IResultsCommandHandler
    {
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Cancelled { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task InitializeAsync(IPluginContext context, CancellationToken token) => Task.CompletedTask;
        public IReadOnlyDictionary<string, ICommandHandler> GetHandlers() =>
            new Dictionary<string, ICommandHandler> { ["results"] = this };
        public async Task<IReadOnlyList<CommandResultItem>> QueryAsync(CommandContext context, LauncherInput input)
        {
            using var registration = context.CancellationToken.Register(() => Cancelled.TrySetResult());
            await Release.Task;
            return [];
        }
        public Task<CommandAction> ActivateAsync(CommandContext context, LauncherInput input, string itemId) =>
            Task.FromResult<CommandAction>(new CommandAction.Hide());
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    [Theory]
    [InlineData("initialize")]
    [InlineData("handlers")]
    [InlineData("missing")]
    public async Task FailedBuiltinRegistrationReleasesTheInstanceAndAllowsRetry(string failure)
    {
        using var profile = new TestProfile();
        await using var usage = new UsageTracker(profile.Paths.UsageFile);
        await using var manager = new PluginManager(profile.Paths, NullLogger<PluginManager>.Instance,
            usage, new TestDispatcher());
        var plugin = new BrokenBuiltin(failure);
        var descriptor = Descriptor(profile.Paths);

        await manager.RegisterBuiltinAsync(descriptor, plugin);
        Assert.Equal(1, plugin.DisposeCount);
        Assert.Empty(manager.Commands);
        Assert.Empty(manager.GetPluginInfos());

        await manager.RegisterBuiltinAsync(descriptor, new TestPlugin());
        Assert.Equal(2, manager.IndexedHandlerCount);
        Assert.Equal(1, plugin.DisposeCount);
    }

    [Fact]
    public async Task CancelledRegistrationReleasesPluginOnlyAfterInitializationEnds()
    {
        using var profile = new TestProfile();
        await using var usage = new UsageTracker(profile.Paths.UsageFile);
        await using var manager = new PluginManager(profile.Paths, NullLogger<PluginManager>.Instance,
            usage, new TestDispatcher());
        using var cancellation = new CancellationTokenSource();
        var plugin = new BlockingBuiltin();
        var registration = manager.RegisterBuiltinAsync(Descriptor(profile.Paths), plugin, cancellation.Token);
        var timeout = TimeSpan.FromSeconds(3);
        try
        {
            await plugin.Started.Task.WaitAsync(timeout);
            cancellation.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => registration.WaitAsync(timeout));
            Assert.False(plugin.Disposed.Task.IsCompleted);
            Assert.Empty(manager.GetPluginInfos());
        }
        finally
        {
            plugin.Release.TrySetResult();
        }

        await plugin.Disposed.Task.WaitAsync(timeout);
        Assert.Empty(manager.Commands);
    }

    private sealed class BlockingBuiltin : IPlugin
    {
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Disposed { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task InitializeAsync(IPluginContext context, CancellationToken token)
        {
            Started.SetResult();
            return Release.Task;
        }

        public IReadOnlyDictionary<string, ICommandHandler> GetHandlers() => new Dictionary<string, ICommandHandler>();

        public ValueTask DisposeAsync()
        {
            Disposed.SetResult();
            return ValueTask.CompletedTask;
        }
    }

    private sealed class BrokenBuiltin(string failure) : IPlugin
    {
        public int DisposeCount { get; private set; }

        public Task InitializeAsync(IPluginContext context, CancellationToken token) =>
            failure == "initialize" ? Task.FromException(new InvalidOperationException()) : Task.CompletedTask;

        public IReadOnlyDictionary<string, ICommandHandler> GetHandlers() =>
            failure == "handlers" ? throw new InvalidOperationException() : new Dictionary<string, ICommandHandler>();

        public ValueTask DisposeAsync()
        {
            DisposeCount++;
            return ValueTask.CompletedTask;
        }
    }

    [Fact]
    public async Task CommandsShareFailureCountAndCancellationDoesNotCountAsFailure()
    {
        var directory = Directory.CreateTempSubdirectory("xtools-invocation-");
        try
        {
            var paths = new AppPaths(directory.FullName);
            paths.EnsureCreated();
            var dispatcher = new TestDispatcher();
            await using var usage = new UsageTracker(paths.UsageFile);
            await using var manager = new PluginManager(paths, NullLogger<PluginManager>.Instance, usage, dispatcher);
            await manager.RegisterBuiltinAsync(Descriptor(paths), new TestPlugin());
            await manager.DisableAsync("test");
            await manager.ReloadAsync("test");
            await manager.UninstallAsync("test");
            Assert.Equal(PluginState.Loaded, manager.GetPluginInfo("test")!.State);
            var action = manager.Commands.Single(entry => entry.CommandId == "action");
            var results = manager.Commands.Single(entry => entry.CommandId == "results");
            var input = LauncherInput.FromText("query");
            var canceled = new CancellationToken(canceled: true);

            Assert.Empty(await manager.QueryAsync(results, input, dispatcher, CancellationToken.None));
            Assert.Equal(1, manager.GetPluginInfo("test")!.FailureCount);
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                manager.ExecuteActionAsync(action, input, dispatcher, canceled));
            Assert.Equal(1, manager.GetPluginInfo("test")!.FailureCount);

            var activated = await manager.ActivateResultAsync(results, input, "item", dispatcher, CancellationToken.None);
            Assert.Equal(new CommandAction.CopyText("results:item"), activated);
            Assert.Equal(0, manager.GetPluginInfo("test")!.FailureCount);
            Assert.IsType<CommandAction.Hide>(await manager.ExecuteActionAsync(action, input, dispatcher, CancellationToken.None));

            var disabled = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
            manager.PluginAutoDisabled += (_, args) => disabled.TrySetResult(args.FailureCount);
            for (var i = 0; i < 3; i++)
            {
                Assert.Empty(await manager.QueryAsync(results, input, dispatcher, CancellationToken.None));
            }

            Assert.Equal(3, await disabled.Task.WaitAsync(TimeSpan.FromSeconds(5)));
            Assert.Equal(PluginState.Disabled, manager.GetPluginInfo("test")!.State);
            Assert.Empty(manager.Commands);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Theory]
    [InlineData("1.0.0.0")]
    [InlineData("2.1.0.0")]
    [InlineData("3.0.0.0")]
    public void IncompatibleContractBindingFailsEvenWithoutAManifest(string requested)
    {
        var context = new PluginLoadContext(Path.Combine(Path.GetTempPath(), "probe.dll"));
        try
        {
            var name = new AssemblyName("XTools.Contracts") { Version = Version.Parse(requested) };
            Assert.Throws<FileLoadException>(() => context.LoadFromAssemblyName(name));
        }
        finally
        {
            context.Unload();
        }
    }

    [Fact]
    public async Task QueryReturnsSnapshotBeforePluginReusesItsList()
    {
        using var profile = new TestProfile();
        var dispatcher = new TestDispatcher();
        await using var usage = new UsageTracker(profile.Paths.UsageFile);
        await using var manager = new PluginManager(profile.Paths, NullLogger<PluginManager>.Instance, usage, dispatcher);
        var buffer = new List<CommandResultItem> { new() { Id = "one", Title = "first" } };
        var plugin = new TestPlugin { Results = buffer };
        await manager.RegisterBuiltinAsync(Descriptor(profile.Paths), plugin);
        var entry = manager.Commands.Single(command => command.CommandId == "results");

        var results = await manager.QueryAsync(entry, LauncherInput.FromText("q"), dispatcher, default);
        buffer.Clear();
        Assert.Equal("one", Assert.Single(results).Id);
    }

    [Fact]
    public async Task InvocationTokenCallbackCannotThrowIntoTheCallersCancellation()
    {
        using var profile = new TestProfile();
        var dispatcher = new TestDispatcher();
        await using var usage = new UsageTracker(profile.Paths.UsageFile);
        await using var manager = new PluginManager(profile.Paths, NullLogger<PluginManager>.Instance, usage, dispatcher);
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var finished = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var plugin = new TestPlugin
        {
            OnInvoke = context =>
            {
                context.CancellationToken.Register(() =>
                {
                    finished.TrySetResult();
                    throw new InvalidOperationException("test callback");
                });
                started.TrySetResult();
                context.CancellationToken.WaitHandle.WaitOne(TimeSpan.FromSeconds(5));
            },
        };
        await manager.RegisterBuiltinAsync(Descriptor(profile.Paths), plugin);

        var action = manager.Commands.Single(entry => entry.CommandId == "action");
        using var caller = new CancellationTokenSource();
        var task = manager.ExecuteActionAsync(action, LauncherInput.FromText(""), dispatcher, caller.Token);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(3));
        caller.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => task);
        await finished.Task.WaitAsync(TimeSpan.FromSeconds(3));
        Assert.Equal(0, manager.GetPluginInfo("test")!.FailureCount);
    }

    [Fact]
    public async Task InvocationTokenExpiresOnCompletionEvenWhenCleanupThrows()
    {
        using var profile = new TestProfile();
        var dispatcher = new TestDispatcher();
        await using var usage = new UsageTracker(profile.Paths.UsageFile);
        await using var manager = new PluginManager(profile.Paths, NullLogger<PluginManager>.Instance, usage, dispatcher);
        var plugin = new TestPlugin();
        await manager.RegisterBuiltinAsync(Descriptor(profile.Paths), plugin);
        var input = LauncherInput.FromText("query");
        var results = manager.Commands.Single(entry => entry.CommandId == "results");
        var action = manager.Commands.Single(entry => entry.CommandId == "action");
        using var caller = new CancellationTokenSource();
        plugin.OnInvoke = context => plugin.LastToken = context.CancellationToken;

        Assert.Empty(await manager.QueryAsync(results, input, dispatcher, caller.Token));
        Assert.True(plugin.LastToken.IsCancellationRequested);
        plugin.LastToken = default;
        await manager.ActivateResultAsync(results, input, "id", dispatcher, caller.Token);
        Assert.True(plugin.LastToken.IsCancellationRequested);

        var cleanup = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        plugin.OnInvoke = context =>
        {
            plugin.LastToken = context.CancellationToken;
            context.CancellationToken.Register(() =>
            {
                cleanup.TrySetResult();
                throw new InvalidOperationException("test callback");
            });
        };
        Assert.IsType<CommandAction.Hide>(await manager.ExecuteActionAsync(action, input, dispatcher, caller.Token));
        Assert.True(plugin.LastToken.IsCancellationRequested);
        await cleanup.Task.WaitAsync(TimeSpan.FromSeconds(3));
        Assert.False(caller.IsCancellationRequested);
        Assert.Equal(0, manager.GetPluginInfo("test")!.FailureCount);
    }

    [Fact]
    public void HostOwnedAssembliesResolveFromDefaultContextWhenNotPackaged()
    {
        var context = new PluginLoadContext(Path.Combine(Path.GetTempPath(), "xtools-plugin-probe.dll"));
        try
        {
            var contracts = context.LoadFromAssemblyName(new AssemblyName("XTools.Contracts"));
            var echoes = context.LoadFromAssemblyName(new AssemblyName("Echoes"));
            var reactive = context.LoadFromAssemblyName(new AssemblyName("System.Reactive"));

            Assert.Same(AssemblyLoadContext.Default, AssemblyLoadContext.GetLoadContext(contracts));
            Assert.Same(AssemblyLoadContext.Default, AssemblyLoadContext.GetLoadContext(echoes));
            Assert.Same(AssemblyLoadContext.Default, AssemblyLoadContext.GetLoadContext(reactive));
        }
        finally
        {
            context.Unload();
        }
    }

    [Fact]
    public void PrivateManagedDependenciesLoadFromMemoryWithoutLockingPluginFiles()
    {
        var directory = Directory.CreateTempSubdirectory("xtools-load-context-");
        try
        {
            var assemblyName = typeof(PluginLoadContext).Assembly.GetName().Name!;
            var copy = Path.Combine(directory.FullName, assemblyName + ".dll");
            File.Copy(typeof(PluginLoadContext).Assembly.Location, copy);

            var context = new PluginLoadContext(Path.Combine(directory.FullName, "probe.dll"));
            try
            {
                var loaded = context.LoadFromAssemblyName(new AssemblyName(assemblyName));
                Assert.Same(context, AssemblyLoadContext.GetLoadContext(loaded));

                File.Delete(copy);
                Assert.False(File.Exists(copy));
            }
            finally
            {
                context.Unload();
            }
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public void SharedEchoesCleanupRemovesOnlyEntriesOwnedByUnloadingContext()
    {
        var directory = Directory.CreateTempSubdirectory("xtools-echoes-cleanup-");
        try
        {
            var copy = Path.Combine(directory.FullName, "XTools.Core.dll");
            File.Copy(typeof(PluginLoadContext).Assembly.Location, copy);
            var context = new AssemblyLoadContext("xtools-echoes-cleanup", isCollectible: true);
            try
            {
                using var stream = File.OpenRead(copy);
                var pluginAssembly = context.LoadFromStream(stream);
                var hostAssembly = typeof(PluginLoadContext).Assembly;

                FakeTranslationProvider.Reset();
                FakeTranslationProvider.AddProvider("HostStrings.toml", hostAssembly);
                FakeTranslationProvider.AddProvider("TodoStrings.toml", pluginAssembly);
                var hostTarget = new FakeEchoesHandlerTarget(hostAssembly, "Translations\\Strings.toml");
                var pluginTarget = new FakeEchoesHandlerTarget(pluginAssembly, "Translations\\TodoStrings.toml");
                FakeTranslationProvider.AddHandler(hostTarget.Handle);
                FakeTranslationProvider.AddHandler(pluginTarget.Handle);

                // Use a directly subscribed instance method from the collectible assembly.
                using var handlerStream = File.OpenRead(typeof(DirectHandler).Assembly.Location);
                var targetType = context.LoadFromStream(handlerStream).GetType(typeof(DirectHandler).FullName!)!;
                var target = Activator.CreateInstance(targetType);
                FakeTranslationProvider.AddHandler(targetType.GetMethod("Handle")!.CreateDelegate<EventHandler>(target));

                var removed = SharedEchoesCleanup.ReleaseCore(typeof(FakeTranslationProvider), context);

                Assert.Equal(3, removed);
                Assert.True(FakeTranslationProvider.HasProvider("HostStrings.toml"));
                Assert.False(FakeTranslationProvider.HasProvider("TodoStrings.toml"));
                Assert.Equal(1, FakeTranslationProvider.HandlerCount);
            }
            finally
            {
                FakeTranslationProvider.Reset();
                context.Unload();
            }
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }


    public sealed class DirectHandler
    {
        public void Handle(object? sender, EventArgs e) { }
    }

    private static class FakeTranslationProvider
    {
        private static readonly ConcurrentDictionary<string, FakeFileProvider> _providers = new();
        private static event EventHandler? OnCultureChanged;

        public static void Reset()
        {
            _providers.Clear();
            OnCultureChanged = null;
        }

        public static void AddProvider(string file, Assembly assembly) => _providers[file] = new FakeFileProvider(assembly);

        public static void AddHandler(EventHandler handler) => OnCultureChanged += handler;

        public static bool HasProvider(string file) => _providers.ContainsKey(file);

        public static int HandlerCount => OnCultureChanged?.GetInvocationList().Length ?? 0;
    }

    private sealed class FakeFileProvider(Assembly assembly)
    {
        private readonly Assembly _assembly = assembly;
    }

    private sealed class FakeEchoesHandlerTarget(Assembly assembly, string sourceFile)
    {
        private readonly Assembly _assembly = assembly;
        private readonly string _sourceFile = sourceFile;

        public void Handle(object? sender, EventArgs e)
        {
        }
    }

    private static PluginDescriptor Descriptor(AppPaths paths) => new()
    {
        Manifest = new PluginManifest { Id = "test", Name = "Test", Version = "1.0.0" },
        Directory = paths.PluginsDirectory, EntryAssemblyPath = string.Empty,
        Commands = [Command("action", CommandReturnType.Action), Command("results", CommandReturnType.Results)],
    };

    private static CommandDefinition Command(string id, CommandReturnType type) => new()
    {
        Id = id, Name = id, ReturnType = type, Match = new() { InputTypes = [InputType.Text] },
    };

    private sealed class TestPlugin : IPlugin, IActionCommandHandler, IResultsCommandHandler
    {
        public Task InitializeAsync(IPluginContext context, CancellationToken token) => Task.CompletedTask;
        public IReadOnlyDictionary<string, ICommandHandler> GetHandlers() =>
            new Dictionary<string, ICommandHandler> { ["action"] = this, ["results"] = this };
        public IReadOnlyList<CommandResultItem>? Results { get; init; }
        public Action<CommandContext>? OnInvoke { get; set; }
        public CancellationToken LastToken { get; set; }
        public Task<CommandAction> ExecuteAsync(CommandContext context, LauncherInput input)
        {
            OnInvoke?.Invoke(context);
            return Task.FromResult<CommandAction>(null!);
        }
        public Task<IReadOnlyList<CommandResultItem>> QueryAsync(CommandContext context, LauncherInput input)
        {
            OnInvoke?.Invoke(context);
            return Task.FromResult(Results ?? throw new InvalidOperationException("Test query failure"));
        }
        public Task<CommandAction> ActivateAsync(CommandContext context, LauncherInput input, string itemId)
        {
            OnInvoke?.Invoke(context);
            return Task.FromResult<CommandAction>(new CommandAction.CopyText($"{context.CommandId}:{itemId}"));
        }
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }


    private sealed class TestDispatcher : IUiDispatcher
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
