using LibGit2Sharp;
using Microsoft.Extensions.Logging;
using XTools.Contracts;
using XTools.Core.Manifest;
using XTools.Localization;

namespace XTools.Core.Store;

/// <summary>
/// 商店中的一个扩展。
/// A plugin in the store.
/// </summary>
public sealed class StorePluginInfo
{
    /// <summary>
    /// 扩展标识。
    /// The plugin identifier.
    /// </summary>
    public required string Id { get; init; }

    /// <summary>
    /// 名称。
    /// The name.
    /// </summary>
    public required string Name { get; init; }

    /// <summary>
    /// 版本。
    /// The version.
    /// </summary>
    public required string Version { get; init; }

    /// <summary>
    /// 描述。
    /// The description.
    /// </summary>
    public string? Description { get; init; }

    /// <summary>
    /// 作者。
    /// The author.
    /// </summary>
    public string? Author { get; init; }

    /// <summary>
    /// 清单声明的展示标签，最多 5 个。
    /// Display tags declared in the manifest, at most five.
    /// </summary>
    public IReadOnlyList<string> Tags { get; init; } = [];

    /// <summary>
    /// 按语言的展示文案覆盖层。
    /// Per-language display text overlays.
    /// </summary>
    public Dictionary<string, LocalizedManifestText>? Locales { get; init; }

    /// <summary>
    /// 按当前界面语言解析名称。
    /// Resolves the name for the current UI language.
    /// </summary>
    /// <returns>
    /// 当前语言的名称。
    /// The name for the current language.
    /// </returns>
    public string GetName() => ManifestLocalization.ResolveName(Name, Locales);

    /// <summary>
    /// 按当前界面语言解析描述。
    /// Resolves the description for the current UI language.
    /// </summary>
    /// <returns>
    /// 当前语言的描述。
    /// The description for the current language.
    /// </returns>
    public string? GetDescription() => ManifestLocalization.ResolveDescription(Description, Locales);

    /// <summary>
    /// 按当前界面语言解析标签。
    /// Resolves the tags for the current UI language.
    /// </summary>
    /// <returns>
    /// 当前语言的标签。
    /// The tags for the current language.
    /// </returns>
    public IReadOnlyList<string> GetTags() => ManifestLocalization.ResolveTags(Tags, Locales);

    /// <summary>
    /// 图标绝对路径。
    /// The absolute path to the icon.
    /// </summary>
    public string? IconPath { get; init; }

    /// <summary>
    /// 插件文件夹绝对路径。
    /// The absolute path to the plugin folder.
    /// </summary>
    public required string FolderPath { get; init; }

    public IndexedPlugin? Index { get; init; }

    /// <summary>
    /// 包含的命令返回类型。
    /// The return types of the contained commands.
    /// </summary>
    public IReadOnlyList<CommandReturnType> ReturnTypes { get; init; } = [];
}

/// <summary>
/// 仓库目录快照。
/// A snapshot of the repository catalog.
/// </summary>
public sealed class StoreCatalog
{
    /// <summary>
    /// 同步时间。
    /// The synchronization time.
    /// </summary>
    public DateTimeOffset SyncedAt { get; init; }

    /// <summary>
    /// 仓库地址或本地目录。
    /// The repository URL or local directory.
    /// </summary>
    public string Location { get; init; } = string.Empty;

    /// <summary>
    /// 同步到的 git commit（本地非 git 目录为 null）。
    /// The git commit that was synced (null for a local non-git directory).
    /// </summary>
    public string? Commit { get; init; }

    public bool IsIndexed { get; init; }

    /// <summary>
    /// 扩展列表。
    /// The plugin list.
    /// </summary>
    public List<StorePluginInfo> Plugins { get; init; } = [];

    /// <summary>
    /// 同步过程中的非致命问题。
    /// Non-fatal issues encountered during synchronization.
    /// </summary>
    public List<string> Warnings { get; init; } = [];
}

/// <summary>
/// 同步结果。
/// The result of a synchronization.
/// </summary>
public sealed class StoreSyncResult
{
    /// <summary>
    /// 是否成功。
    /// Whether the synchronization succeeded.
    /// </summary>
    public required bool Success { get; init; }

    /// <summary>
    /// 结果说明。
    /// A description of the result.
    /// </summary>
    public required string Message { get; init; }

    /// <summary>
    /// 目录快照；失败时为 <see langword="null"/>。
    /// The catalog snapshot; <see langword="null"/> on failure.
    /// </summary>
    public StoreCatalog? Catalog { get; init; }
}

/// <summary>
/// 同步静态索引或扫描旧版插件仓库。
/// 所有方法都在后台线程调用。
/// Reads a static index or scans a legacy repository.
/// All methods are called on background threads.
/// </summary>
public sealed partial class StoreService
{
    private readonly SemaphoreSlim _syncGate = new(1, 1);
    private readonly AppPaths _paths;
    private readonly ILogger<StoreService> _logger;

    /// <summary>
    /// 创建商店服务。
    /// Creates the store service.
    /// </summary>
    /// <param name="paths">
    /// 数据目录。
    /// Data directories.
    /// </param>
    /// <param name="logger">
    /// 日志记录器。
    /// The logger.
    /// </param>
    public StoreService(AppPaths paths, ILogger<StoreService> logger)
    {
        _paths = paths;
        _logger = logger;
    }

    /// <summary>
    /// 读取上次成功同步的目录缓存。
    /// Reads the cached catalog from the last successful sync.
    /// </summary>
    /// <returns>
    /// 目录快照；没有缓存时为 <see langword="null"/>。
    /// The catalog snapshot; <see langword="null"/> when there is no cache.
    /// </returns>
    public StoreCatalog? LoadCached()
    {
        var catalog = JsonFiles.Read<StoreCatalog>(_paths.StoreCatalogFile, _logger);
        if (catalog is null || catalog.IsIndexed || !Uri.TryCreate(catalog.Location, UriKind.Absolute, out var uri) ||
            uri.Scheme != Uri.UriSchemeHttps)
            return catalog;

        // 旧版本切换仓库后，目录可能记录了新地址，而工作树仍来自旧仓库。
        // Older versions could pair a new catalog URL with a checkout from the previous origin.
        try
        {
            using var repository = new Repository(_paths.StoreRepoDirectory);
            return repository.Network.Remotes["origin"]?.Url == catalog.Location &&
                repository.Head.Tip is { } tip && tip.Sha == catalog.Commit
                ? catalog
                : null;
        }
        catch (Exception ex) when (ex is LibGit2SharpException or IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(ex, "读取商店缓存仓库失败。");
            return null;
        }
    }

    /// <summary>
    /// 同步仓库并扫描插件目录。
    /// Synchronizes the repository and scans plugin directories.
    /// </summary>
    /// <param name="location">
    /// Git 地址或本地目录。
    /// A Git URL or local directory.
    /// </param>
    /// <param name="cancellationToken">
    /// 取消标记。
    /// The cancellation token.
    /// </param>
    /// <returns>
    /// 同步结果。
    /// The synchronization result.
    /// </returns>
    public async Task<StoreSyncResult> SyncAsync(string location, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(location))
        {
            return new StoreSyncResult { Success = false, Message = Strings.store_need_repo.CurrentValue };
        }

        location = location.Trim();
        var entered = false;
        try
        {
            await _syncGate.WaitAsync(cancellationToken).ConfigureAwait(false);
            entered = true;
            var catalog = await ReadIndexedCatalogAsync(location, cancellationToken).ConfigureAwait(false)
                ?? await ReadLegacyCatalogAsync(location, cancellationToken).ConfigureAwait(false);
            catalog.Plugins.Sort(static (left, right) => string.Compare(left.Name, right.Name, StringComparison.CurrentCulture));

            await JsonFiles.WriteAsync(_paths.StoreCatalogFile, catalog, cancellationToken, _logger).ConfigureAwait(false);
            await JsonFiles.WriteAsync(
                _paths.StoreStateFile,
                new StoreState
                {
                    LastSync = catalog.SyncedAt,
                    Location = location,
                    Status = catalog.Warnings.Count == 0
                        ? Strings.store_status_ok.CurrentValue
                        : string.Format(Strings.store_status_skipped.CurrentValue, catalog.Warnings.Count),
                },
                cancellationToken,
                _logger).ConfigureAwait(false);

            return new StoreSyncResult
            {
                Success = true,
                Message = string.Format(Strings.store_sync_done.CurrentValue, catalog.Plugins.Count),
                Catalog = catalog,
            };
        }
        catch (Exception ex) when (ex is OperationCanceledException ||
            (cancellationToken.IsCancellationRequested && ex is LibGit2SharpException))
        {
            return new StoreSyncResult { Success = false, Message = Strings.store_sync_cancelled.CurrentValue };
        }
        catch (DirectoryNotFoundException ex)
        {
            return new StoreSyncResult { Success = false, Message = ex.Message };
        }
        catch (Exception ex) when (ex is LibGit2SharpException or IOException or UnauthorizedAccessException
            or InvalidOperationException or InvalidDataException or System.Text.Json.JsonException or HttpRequestException or ArgumentException)
        {
            _logger.LogWarning(ex, "同步扩展仓库失败：{Location}", location);
            return new StoreSyncResult { Success = false, Message = string.Format(Strings.store_unreachable.CurrentValue, ex.Message) };
        }
        finally
        {
            if (entered)
                _syncGate.Release();
        }
    }

    private async Task<StoreCatalog> ReadLegacyCatalogAsync(string location, CancellationToken cancellationToken)
    {
        var repoPath = await Task.Run(() => PrepareRepository(location, cancellationToken), cancellationToken)
            .ConfigureAwait(false);

        var pluginsPath = Path.Combine(repoPath, "plugins");
        if (!Directory.Exists(pluginsPath))
        {
            throw new DirectoryNotFoundException(Strings.store_missing_plugins.CurrentValue);
        }

        var catalog = new StoreCatalog
        {
            SyncedAt = DateTimeOffset.Now,
            Location = location,
            Commit = TryGetCommit(repoPath),
        };

        var seen = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var directory in Directory.EnumerateDirectories(pluginsPath))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var folderName = Path.GetFileName(directory);
            var loaded = ManifestLoader.Load(directory, AppInfo.HostSemVer);
            if (!loaded.IsValid || loaded.Descriptor is null)
            {
                catalog.Warnings.Add(string.Format(
                    Strings.store_skip_entry.CurrentValue,
                    folderName,
                    string.Join(LocalizationText.SentenceSeparator, loaded.Errors)));
                continue;
            }

            if (!string.Equals(loaded.Descriptor.Id, folderName, StringComparison.Ordinal))
            {
                catalog.Warnings.Add(string.Format(Strings.store_skip_mismatch.CurrentValue, folderName, loaded.Descriptor.Id));
                continue;
            }

            seen[loaded.Descriptor.Id] = seen.TryGetValue(loaded.Descriptor.Id, out var count) ? count + 1 : 1;
            catalog.Plugins.Add(new StorePluginInfo
            {
                Id = loaded.Descriptor.Id,
                Name = loaded.Descriptor.Manifest.Name!,
                Version = loaded.Descriptor.Version,
                Description = loaded.Descriptor.Manifest.Description,
                Author = loaded.Descriptor.Manifest.Author,
                Tags = loaded.Descriptor.Tags,
                Locales = loaded.Descriptor.Manifest.Locales,
                IconPath = loaded.Descriptor.IconPath,
                FolderPath = directory,
                ReturnTypes = loaded.Descriptor.Commands.Select(command => command.ReturnType).Distinct().ToList(),
            });
        }

        var duplicates = seen.Where(pair => pair.Value > 1).Select(pair => pair.Key).ToHashSet(StringComparer.Ordinal);
        if (duplicates.Count > 0)
        {
            foreach (var duplicate in duplicates)
            {
                catalog.Warnings.Add(string.Format(Strings.store_duplicate.CurrentValue, duplicate));
            }

            catalog.Plugins.RemoveAll(plugin => duplicates.Contains(plugin.Id));
        }

        return catalog;
    }

    private string PrepareRepository(string location, CancellationToken cancellationToken)
    {
        if (Directory.Exists(location))
        {
            _logger.LogInformation("使用本地插件仓库：{Path}", location);
            return Path.GetFullPath(location);
        }

        if (!Uri.TryCreate(location, UriKind.Absolute, out var uri) ||
            uri.Scheme != Uri.UriSchemeHttps)
        {
            throw new InvalidOperationException("仓库地址必须是 https:// 地址或本地目录（不再支持 http 明文）。");
        }

        return PrepareGitRepository(location, cancellationToken);
    }

    internal string PrepareGitRepository(string location, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Directory.CreateDirectory(_paths.StoreDirectory);
        var repoPath = _paths.StoreRepoDirectory;
        if (Directory.Exists(repoPath) && Repository.IsValid(repoPath))
        {
            using var repository = new Repository(repoPath);
            var remote = repository.Network.Remotes["origin"];
            if (remote is not null && string.Equals(remote.Url, location, StringComparison.Ordinal))
            {
                FetchRepository(repository, remote, cancellationToken);
                return repoPath;
            }
        }

        // 切换源时先验证新仓库，失败则保留原缓存。
        // Keep the old checkout until the new source has been cloned and checked.
        var staging = repoPath + ".clone-" + Guid.NewGuid().ToString("N");
        var previous = repoPath + ".old-" + Guid.NewGuid().ToString("N");
        try
        {
            Repository.Clone(location, staging, new CloneOptions
            {
                FetchOptions =
                {
                    Depth = Path.IsPathFullyQualified(location) ? 0 : 1,
                    OnTransferProgress = _ => !cancellationToken.IsCancellationRequested,
                },
            });
            cancellationToken.ThrowIfCancellationRequested();
            if (!Directory.Exists(Path.Combine(staging, "plugins")))
                throw new InvalidOperationException(Strings.store_missing_plugins.CurrentValue);

            if (Directory.Exists(repoPath))
                Directory.Move(repoPath, previous);
            try
            {
                Directory.Move(staging, repoPath);
            }
            catch
            {
                if (Directory.Exists(previous))
                    Directory.Move(previous, repoPath);
                throw;
            }

            DeleteCheckout(previous);
            return repoPath;
        }
        finally
        {
            DeleteCheckout(staging);
        }
    }

    private void DeleteCheckout(string directory)
    {
        if (!Directory.Exists(directory))
            return;

        try
        {
            var options = new EnumerationOptions
            {
                RecurseSubdirectories = true,
                AttributesToSkip = FileAttributes.ReparsePoint,
                IgnoreInaccessible = false,
            };
            foreach (var file in new DirectoryInfo(directory).EnumerateFiles("*", options))
            {
                if (file.IsReadOnly)
                    file.IsReadOnly = false;
            }
            Directory.Delete(directory, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(ex, "无法清理临时仓库 {Directory}", directory);
        }
    }

    private static void FetchRepository(Repository repository, Remote remote, CancellationToken cancellationToken)
    {
        var refSpecs = remote.FetchRefSpecs.Select(spec => spec.Specification).ToArray();
        try
        {
            Commands.Fetch(
                repository,
                remote.Name,
                refSpecs,
                new FetchOptions
                {
                    Prune = true, Depth = 1, TagFetchMode = TagFetchMode.None,
                    OnTransferProgress = _ => !cancellationToken.IsCancellationRequested,
                },
                null);
        }
        catch (LibGit2SharpException) when (!cancellationToken.IsCancellationRequested)
        {
            // 已存在的非浅克隆不支持 Depth，退化为普通拉取。
            // Existing non-shallow clones do not support Depth, so fall back to a normal fetch.
            Commands.Fetch(repository, remote.Name, refSpecs, new FetchOptions
            {
                Prune = true, OnTransferProgress = _ => !cancellationToken.IsCancellationRequested,
            }, null);
        }

        cancellationToken.ThrowIfCancellationRequested();
        var branch = repository.Branches
            .Where(item => item.IsRemote && item.Tip is not null)
            .OrderBy(item => item.FriendlyName.Contains("HEAD", StringComparison.OrdinalIgnoreCase) ? 0 : 1)
            .ThenBy(item => item.FriendlyName, StringComparer.Ordinal)
            .FirstOrDefault();

        if (branch?.Tip is not null)
        {
            repository.Reset(ResetMode.Hard, branch.Tip);
        }

        cancellationToken.ThrowIfCancellationRequested();
    }

    private static string? TryGetCommit(string repoPath)
    {
        try
        {
            if (!Repository.IsValid(repoPath))
            {
                return null;
            }

            using var repository = new Repository(repoPath);
            return repository.Head.Tip?.Sha;
        }
        catch (LibGit2SharpException)
        {
            return null;
        }
    }

    private sealed class StoreState
    {
        public DateTimeOffset LastSync { get; set; }

        public string Location { get; set; } = string.Empty;

        public string Status { get; set; } = string.Empty;
    }
}
