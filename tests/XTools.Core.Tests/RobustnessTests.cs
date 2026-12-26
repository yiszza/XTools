using Microsoft.Extensions.Logging.Abstractions;
using XTools.Contracts;
using XTools.Core;
using XTools.Core.Input;
using XTools.Core.Manifest;
using XTools.Core.Search;
using XTools.Core.Plugins;
using XTools.Core.Store;
using XTools.Core.Settings;
using XTools.Core.Usage;
using Xunit;

namespace XTools.Core.Tests;

public sealed class RobustnessTests
{
    [Theory]
    [InlineData("Ctrl++", 0xBB)]
    [InlineData("Ctrl+Num+", 0x6B)]
    [InlineData("Ctrl+Shift+num+", 0x6B)]
    public void PlusHotkeysRoundTrip(string text, uint key)
    {
        Assert.True(HotkeyGesture.TryParse(text, out var definition, out _));
        Assert.Equal(key, definition!.VirtualKey);
        Assert.True(HotkeyGesture.TryParse(definition.Normalized, out var parsed, out _));
        Assert.Equal(definition, parsed);
    }

    [Fact]
    public void 超长数字预发布标识按数值而不是字符串比较()
    {
        Assert.True(SemVer.TryParse("1.0.0-99999999999", out var lower));
        Assert.True(SemVer.TryParse("1.0.0-100000000000", out var higher));

        Assert.True(lower.CompareTo(higher) < 0);
        Assert.True(higher.CompareTo(lower) > 0);
        Assert.False(lower == higher);
    }

    [Fact]
    public void 数字预发布标识长度不同时先比长度()
    {
        Assert.True(SemVer.TryParse("1.0.0-2", out var two));
        Assert.True(SemVer.TryParse("1.0.0-10", out var ten));

        Assert.True(two.CompareTo(ten) < 0);
    }

    [Theory]
    [InlineData(@"C:\Windows\System32\notepad.exe")]
    [InlineData(@"..\..\outside.dll")]
    [InlineData(@"\\server\share\evil.dll")]
    public void 入口程序集必须是插件目录内的相对路径(string entryAssembly)
    {
        var result = Validate(entryAssembly);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Contains("入口程序集", StringComparison.Ordinal));
    }

    [Fact]
    public void 入口程序集必须位于插件目录内()
    {
        var result = Validate("plugin.dll");
        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Contains("不存在", StringComparison.Ordinal));
    }

    [Fact]
    public async Task 仅图片输入时HasQuery为真()
    {
        var usage = new UsageTracker(Path.Combine(Path.GetTempPath(), "xtools-test-" + Guid.NewGuid().ToString("N") + ".json"));
        try
        {
            var service = new SearchService(usage);
            var entry = new CommandEntry
            {
                PluginId = "fileinfo",
                PluginName = "文件信息",
                CommandId = "info",
                Name = "文件信息",
                ReturnType = CommandReturnType.Results,
                Match = new MatchRule { InputTypes = [InputType.Image] },
            };
            CommandIndex.Build(entry);

            var outcome = await service.SearchAsync(LauncherInput.FromImage(string.Empty, @"C:\temp\image.png"), [entry]);

            Assert.True(outcome.HasQuery);
            Assert.False(outcome.IsEmptyQuery);
            Assert.Single(outcome.Groups);
        }
        finally
        {
            await usage.DisposeAsync();
        }
    }

    [Fact]
    public void 布局打开时只处理Esc其余按键放行()
    {
        var context = new KeyboardContext(false, true, FocusArea.Layout, false);

        Assert.Equal(LauncherKeyAction.Escape, KeyboardRouter.Route(LauncherKey.Escape, context));
        Assert.Equal(LauncherKeyAction.None, KeyboardRouter.Route(LauncherKey.Enter, context));
        Assert.Equal(LauncherKeyAction.None, KeyboardRouter.Route(LauncherKey.Tab, context));
        Assert.Equal(LauncherKeyAction.None, KeyboardRouter.Route(LauncherKey.Up, context));
        Assert.Equal(LauncherKeyAction.None, KeyboardRouter.Route(LauncherKey.Left, context));
    }

    [Fact]
    public void 回车按焦点分派命令条与结果()
    {
        Assert.Equal(
            LauncherKeyAction.ActivateCommand,
            KeyboardRouter.Route(
                LauncherKey.Enter,
                new KeyboardContext(false, false, FocusArea.CommandStrip, false)));

        Assert.Equal(
            LauncherKeyAction.ActivateResult,
            KeyboardRouter.Route(
                LauncherKey.Enter,
                new KeyboardContext(false, false, FocusArea.Results, false)));

        Assert.Equal(
            LauncherKeyAction.ActivateResult,
            KeyboardRouter.Route(
                LauncherKey.Enter,
                new KeyboardContext(false, false, FocusArea.SearchBox, false)));
    }

    [Fact]
    public void 首页Tab左右移动且布局打开时不处理()
    {
        var home = new KeyboardContext(true, false, FocusArea.SearchBox, false);
        Assert.Equal(LauncherKeyAction.MoveHomeRight, KeyboardRouter.Route(LauncherKey.Tab, home));
        Assert.Equal(
            LauncherKeyAction.MoveHomeLeft,
            KeyboardRouter.Route(LauncherKey.Tab, home with { Shift = true }));

        var layout = new KeyboardContext(true, true, FocusArea.Layout, false);
        Assert.Equal(LauncherKeyAction.None, KeyboardRouter.Route(LauncherKey.Tab, layout));
    }

    [Fact]
    public async Task 商店拒绝明文HTTP地址()
    {
        var root = Path.Combine(Path.GetTempPath(), "xtools-store-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var service = new StoreService(new AppPaths(root), NullLogger<StoreService>.Instance);

            var result = await service.SyncAsync("http://example.com/plugins");

            Assert.False(result.Success);
            Assert.Contains("https", result.Message, StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static ManifestLoadResult Validate(string entryAssembly)
    {
        var manifest = new PluginManifest
        {
            SchemaVersion = 1,
            ContractVersion = ContractVersion.Current,
            Id = "test-plugin",
            Name = "测试",
            Version = "1.0.0",
            EntryAssembly = entryAssembly,
            EntryType = "Test.Plugin",
            Commands =
            [
                new CommandManifest
                {
                    Id = "cmd",
                    Name = "命令",
                    ReturnType = "action",
                    Match = new CommandMatchManifest { InputTypes = ["text"] },
                },
            ],
        };

        var directory = Path.Combine(Path.GetTempPath(), "xtools-manifest-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            SemVer.TryParse("1.0.0", out var hostVersion);
            return ManifestValidator.Validate(manifest, directory, hostVersion);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Theory]
    [InlineData("../other", false)]
    [InlineData(".", false)]
    [InlineData("demo/1.0.0", true)]
    public async Task InvalidRollbackPathDoesNotDiscardCurrentVersion(string previous, bool valid)
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var paths = new AppPaths(directory.FullName);
            paths.EnsureCreated();
            var store = new InstalledPluginsStore(paths.InstalledPluginsFile, paths.PluginsDirectory, NullLogger.Instance);
            store.AddOrUpdate(new InstalledPluginRecord
            {
                Id = "demo", Version = "2.0.0", Directory = "demo/2.0.0",
                PreviousVersion = "1.0.0", PreviousDirectory = previous,
            });
            await store.SaveAsync();
            store.Load();

            var record = Assert.Single(store.Records);
            Assert.Equal(valid ? previous : null, record.PreviousDirectory);
            Assert.Equal(valid ? "1.0.0" : null, record.PreviousVersion);
        }
        finally
        {
            directory.Delete(true);
        }
    }

    [Theory]
    [InlineData("demo", "demo/v1", true)]
    [InlineData("demo/v1/source", "demo/v1", true)]
    [InlineData("demo/v1/", "demo/v1", true)]
    [InlineData("demo/v10", "demo/v1", false)]
    public void InstallFoldersMustBeDisjoint(string left, string right, bool overlaps)
    {
        Assert.Equal(overlaps, PluginManager.DirectoriesOverlap(left, right));
    }

    [Fact]
    public void SwitchingGitSourcesKeepsLastCheckoutOnFailure()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var paths = new AppPaths(root.FullName);
            var service = new StoreService(paths, NullLogger<StoreService>.Instance);
            string CreateSource(string name)
            {
                var source = root.CreateSubdirectory(name);
                LibGit2Sharp.Repository.Init(source.FullName);
                using var repo = new LibGit2Sharp.Repository(source.FullName);
                File.WriteAllText(Path.Combine(source.CreateSubdirectory("plugins").FullName, "source"), name);
                LibGit2Sharp.Commands.Stage(repo, "plugins/source");
                var author = new LibGit2Sharp.Signature("Test", "test@example.invalid", DateTimeOffset.Now);
                repo.Commit(name, author, author, new LibGit2Sharp.CommitOptions());
                return source.FullName;
            }

            var first = CreateSource("first");
            var second = CreateSource("second");
            var cache = service.PrepareGitRepository(first, default);
            var marker = Path.Combine(cache, "plugins", "source");
            Assert.Equal("first", File.ReadAllText(marker));
            service.PrepareGitRepository(second, default);
            Assert.Equal("second", File.ReadAllText(marker));
            Assert.ThrowsAny<LibGit2Sharp.LibGit2SharpException>(() =>
                service.PrepareGitRepository(Path.Combine(root.FullName, "missing"), default));
            Assert.Equal("second", File.ReadAllText(marker));
            Assert.Single(new DirectoryInfo(Path.GetDirectoryName(cache)!).GetDirectories());

            // Older versions could save a new URL alongside the previous checkout.
            const string remote = "https://example.invalid/catalog.git";
            using var checkout = new LibGit2Sharp.Repository(cache);
            JsonFiles.Write(paths.StoreCatalogFile, new StoreCatalog
            {
                Location = remote, Commit = checkout.Head.Tip.Sha,
            });
            Assert.Null(service.LoadCached());
            checkout.Network.Remotes.Update("origin", options => options.Url = remote);
            Assert.Equal(remote, service.LoadCached()?.Location);
            JsonFiles.Write(paths.StoreCatalogFile, new StoreCatalog { Location = remote, Commit = "stale" });
            Assert.Null(service.LoadCached());
        }
        finally
        {
            foreach (var file in root.EnumerateFiles("*", SearchOption.AllDirectories))
                file.IsReadOnly = false;
            root.Delete(true);
        }
    }
}
