using System.Security.Cryptography;
using Microsoft.Extensions.Logging;
using XTools.Core.Manifest;
using XTools.Core.Plugins;

namespace XTools.Core.Store;

public sealed partial class StoreService
{
    public async Task<InstallResult> InstallAsync(PluginManager manager, StorePluginInfo item,
        string? selectedVersion = null, string? downgradeFrom = null, CancellationToken token = default)
    {
        if (item.Index is not { } source)
            return await manager.InstallFromStoreAsync(item.FolderPath, token).ConfigureAwait(false);

        var version = selectedVersion ?? item.Version;
        var versions = await GetVersionsAsync(source, token).ConfigureAwait(false);
        var release = versions.SingleOrDefault(v => v.Version == version && v.Compatible)
            ?? throw new InvalidDataException("versions.json");
        var prefix = $"plugins/{item.Id}/{version}/";
        var index = await ReadIndexAsync<FileIndex>(source.Root, prefix + "files.json",
            release.FilesSha256, token).ConfigureAwait(false);
        if (index.SchemaVersion != 1 || index.Id != item.Id || index.Version != version ||
            index.Files is not { Length: > 0 and <= 10000 })
            throw new InvalidDataException("files.json");

        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "files.json" };
        long total = 0;
        foreach (var file in index.Files)
        {
            if (file is null || !paths.Add(file.Path))
                throw new InvalidDataException("files.json");
            file.Validate();
            total += file.Size;
        }
        if (total > 4L * 1024 * 1024 * 1024 || !index.Files.Any(f => f.Path == "plugin.json"))
            throw new InvalidDataException("files.json");

        var installed = manager.GetPluginInfos().FirstOrDefault(p => p.Id == item.Id)?.InstallDirectory;
        var staging = Path.Combine(_paths.StoreDirectory, $"install-{Guid.NewGuid():N}");
        Directory.CreateDirectory(staging);
        try
        {
            var options = new ParallelOptions { MaxDegreeOfParallelism = 4, CancellationToken = token };
            await Parallel.ForEachAsync(index.Files, options, async (file, ct) =>
            {
                var target = Path.Combine(staging, file.Path);
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                var previous = installed is null ? null : Path.Combine(installed, file.Path);
                if (previous is not null && await IsMatchAsync(previous, file, ct).ConfigureAwait(false))
                {
                    File.Copy(previous, target);
                    if (!await IsMatchAsync(target, file, ct).ConfigureAwait(false))
                        throw VerificationFailed(file.Path);
                }
                else
                {
                    await DownloadAsync(source.Root, prefix, file, target, ct).ConfigureAwait(false);
                }
            }).ConfigureAwait(false);

            var loaded = ManifestLoader.Load(staging, AppInfo.HostSemVer);
            if (!loaded.IsValid || loaded.Descriptor?.Id != item.Id || loaded.Descriptor.Version != version)
                throw VerificationFailed("plugin.json");

            // 只有用户明确选择了版本才允许重装，普通商店安装保持幂等。
            // Only an explicit version selection can reinstall. Default store installs stay idempotent.
            return selectedVersion is null
                ? await manager.InstallFromStoreAsync(staging, token).ConfigureAwait(false)
                : await manager.InstallSelectedVersionAsync(staging, downgradeFrom, token).ConfigureAwait(false);
        }
        finally
        {
            DeleteCheckout(staging);
        }
    }

    private static async Task<bool> IsMatchAsync(string path, StoreFile file, CancellationToken token)
    {
        var info = new FileInfo(path);
        if (!info.Exists || info.Length != file.Size)
            return false;
        await using var stream = File.OpenRead(path);
        return Matches(await SHA256.HashDataAsync(stream, token).ConfigureAwait(false), file.Sha256);
    }

    private async Task DownloadAsync(string root, string prefix, StoreFile file, string target, CancellationToken token)
    {
        await using (var output = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, true))
            await ReadAsync(root, prefix + file.Path, output, file.Size, token).ConfigureAwait(false);
        if (!await IsMatchAsync(target, file, token).ConfigureAwait(false))
            throw VerificationFailed(file.Path);
    }

    public async Task<string?> GetIconAsync(StorePluginInfo item, CancellationToken token = default)
    {
        if (item.Index?.Release.Icon is not { } icon)
            return item.IconPath;
        if (icon.Size > 4 * 1024 * 1024 ||
            Path.GetExtension(icon.Path).ToLowerInvariant() is not (".svg" or ".png" or ".ico" or ".jpg" or ".jpeg" or ".bmp" or ".gif" or ".webp"))
            return null;
        try
        {
            return await CacheAssetAsync(item, icon, token).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or HttpRequestException or InvalidDataException
            or UnauthorizedAccessException or OperationCanceledException)
        {
            _logger.LogDebug(ex, "无法读取商店图标 {Id}", item.Id);
            return null;
        }
    }

    public async Task PrepareReadmeAsync(StorePluginInfo item, CancellationToken token = default)
    {
        if (item.Index is null)
            return;
        var files = item.Index.Release.Readmes;
        var selected = PluginReadme.SelectName(files.Select(f => f.Path).ToList());
        if (selected is not null)
        {
            var file = files.First(f => f.Path == selected);
            if (file.Size > PluginReadme.MaxBytes)
                throw VerificationFailed(selected);
            await CacheAssetAsync(item, file, token).ConfigureAwait(false);
        }
    }

    private async Task<string> CacheAssetAsync(StorePluginInfo item, StoreFile file, CancellationToken token)
    {
        var target = Path.Combine(item.FolderPath, file.Path);
        if (await IsMatchAsync(target, file, token).ConfigureAwait(false))
            return target;
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        var temp = target + $".{Guid.NewGuid():N}.tmp";
        try
        {
            await DownloadAsync(item.Index!.Root, $"plugins/{item.Id}/{item.Version}/", file, temp, token)
                .ConfigureAwait(false);
            File.Move(temp, target, true);
            return target;
        }
        finally
        {
            File.Delete(temp);
        }
    }
}
