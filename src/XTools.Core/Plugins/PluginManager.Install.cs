using System.Security.Cryptography;
using Microsoft.Extensions.Logging;
using XTools.Core.Manifest;
using XTools.Localization;

namespace XTools.Core.Plugins;

/// <summary>
/// PluginManager 的安装、更新、回滚与目录清理部分。
/// Install, update, rollback, and directory cleanup for PluginManager.
/// </summary>
public sealed partial class PluginManager
{
    /// <summary>
    /// 回滚到上一个版本。
    /// Rolls back to the previous version.
    /// </summary>
    /// <param name="id">
    /// 扩展标识。
    /// Plugin identifier.
    /// </param>
    /// <returns>
    /// 成功时为 <see langword="null"/>，否则为失败原因。
    /// <see langword="null"/> on success; otherwise the failure reason.
    /// </returns>
    public async Task<string?> RollbackAsync(string id)
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (!_runtimes.TryGetValue(id, out var runtime) || runtime.IsBuiltin)
            {
                return Strings.uninstall_missing.CurrentValue;
            }

            var record = runtime.Record;
            if (string.IsNullOrEmpty(record.PreviousVersion) || string.IsNullOrEmpty(record.PreviousDirectory))
            {
                return Strings.rollback_none.CurrentValue;
            }

            if (!_store.TryResolveDirectory(record.PreviousDirectory, out var targetDirectory) ||
                !Directory.Exists(targetDirectory))
            {
                return Strings.rollback_dir_missing.CurrentValue;
            }

            var loaded = ManifestLoader.Load(targetDirectory, AppInfo.HostSemVer);
            if (!loaded.IsValid || loaded.Descriptor is null)
            {
                return string.Format(
                    Strings.rollback_manifest_invalid.CurrentValue,
                    string.Join(LocalizationText.SentenceSeparator, loaded.Errors));
            }

            if (loaded.Descriptor.Id != record.Id || loaded.Descriptor.Version != record.PreviousVersion)
                return Strings.rollback_mismatch.CurrentValue;

            var current = CloneRecord(record);
            var previous = new InstalledPluginRecord
            {
                Id = record.Id,
                Version = loaded.Descriptor.Version,
                Enabled = true,
                Directory = record.PreviousDirectory,
                InstalledAt = record.InstalledAt,
                EntryHash = ComputeFileHash(loaded.Descriptor.EntryAssemblyPath),
                PreviousVersion = current.Version,
                PreviousDirectory = current.Directory,
            };

            await UnloadRuntimeAsync(runtime).ConfigureAwait(false);
            _store.AddOrUpdate(previous);
            await _store.SaveAsync().ConfigureAwait(false);

            var rolledBack = new PluginRuntime(previous, targetDirectory);
            _runtimes[id] = rolledBack;
            if (await LoadRuntimeAsync(rolledBack, CancellationToken.None).ConfigureAwait(false))
            {
                RebuildIndex();
                RaiseCommandsChanged();
                return null;
            }

            // 回滚后加载失败：恢复原来的版本与记录。
            // If loading fails after rollback, restore the original version and record.
            var error = rolledBack.Error;
            _store.AddOrUpdate(current);
            await _store.SaveAsync().ConfigureAwait(false);
            var restored = new PluginRuntime(
                current,
                Path.GetFullPath(Path.Combine(_paths.PluginsDirectory, current.Directory)));
            _runtimes[id] = restored;
            await LoadRuntimeAsync(restored, CancellationToken.None).ConfigureAwait(false);
            RebuildIndex();
            RaiseCommandsChanged();
            return string.Format(Strings.rollback_load_failed.CurrentValue, error);
        }
        finally
        {
            _gate.Release();
        }
    }

    private static InstalledPluginRecord CloneRecord(InstalledPluginRecord record) => new()
    {
        Id = record.Id,
        Version = record.Version,
        Enabled = record.Enabled,
        Directory = record.Directory,
        InstalledAt = record.InstalledAt,
        EntryHash = record.EntryHash,
        PreviousVersion = record.PreviousVersion,
        PreviousDirectory = record.PreviousDirectory,
    };

    /// <summary>
    /// 卸载扩展：卸载程序集后删除安装目录。
    /// Uninstalls a plugin: unloads its assemblies, then deletes the install directory.
    /// </summary>
    /// <param name="id">
    /// 扩展标识。
    /// Plugin identifier.
    /// </param>
    /// <returns>
    /// 表示操作完成的任务。
    /// A task representing the operation.
    /// </returns>
    public async Task UninstallAsync(string id)
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (!_runtimes.TryGetValue(id, out var runtime) || runtime.IsBuiltin)
            {
                return;
            }

            await UnloadRuntimeAsync(runtime).ConfigureAwait(false);
            var directory = runtime.FullDirectory;
            var previousDirectory = runtime.Record.PreviousDirectory;

            _store.Remove(id);
            await _store.SaveAsync().ConfigureAwait(false);
            _runtimes.TryRemove(id, out _);

            TryDeleteDirectory(directory);
            if (_store.TryResolveDirectory(previousDirectory, out var previousPath))
            {
                TryDeleteDirectory(previousPath);
            }

            RebuildIndex();
        }
        finally
        {
            _gate.Release();
        }

        RaiseCommandsChanged();
    }

    /// <summary>
    /// 只读取清单，返回安装前预览；不复制、不加载。
    /// Reads only the manifest and returns a pre-install preview; nothing is copied or loaded.
    /// </summary>
    /// <param name="sourceFolder">
    /// 插件文件夹。
    /// Plugin folder.
    /// </param>
    /// <returns>
    /// 安装预览。
    /// The install preview.
    /// </returns>
    public PluginInstallPreview InspectLocalInstall(string sourceFolder)
    {
        string source;
        try
        {
            source = Path.GetFullPath(sourceFolder);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return new PluginInstallPreview
            {
                IsValid = false,
                Errors = [string.Format(Strings.install_path_invalid.CurrentValue, ex.Message)],
            };
        }

        if (!Directory.Exists(source))
        {
            return new PluginInstallPreview
            {
                IsValid = false,
                Errors = [Strings.install_folder_missing.CurrentValue],
            };
        }

        var loaded = ManifestLoader.Load(source, AppInfo.HostSemVer);
        if (!loaded.IsValid || loaded.Descriptor is null)
        {
            return new PluginInstallPreview
            {
                IsValid = false,
                Errors = loaded.Errors,
            };
        }

        return new PluginInstallPreview
        {
            IsValid = true,
            Name = loaded.Descriptor.Name,
            Version = loaded.Descriptor.Version,
            Tags = loaded.Descriptor.Tags,
        };
    }

    /// <summary>
    /// 从本地文件夹安装或更新扩展：复制、卸载、加载、失败回滚、清理旧版本。
    /// Installs or updates a plugin from a local folder: copy, unload, load, roll back on failure, and clean up old versions.
    /// </summary>
    /// <param name="sourceFolder">
    /// 插件文件夹。
    /// Plugin folder.
    /// </param>
    /// <param name="cancellationToken">
    /// 取消标记。
    /// Cancellation token.
    /// </param>
    /// <returns>
    /// 安装结果。
    /// The install result.
    /// </returns>
    public Task<InstallResult> InstallLocalAsync(string sourceFolder, CancellationToken cancellationToken = default) =>
        InstallAsync(sourceFolder, reinstallSameVersion: true, cancellationToken);

    public Task<InstallResult> InstallFromStoreAsync(string sourceFolder, CancellationToken cancellationToken = default) =>
        InstallAsync(sourceFolder, reinstallSameVersion: false, cancellationToken);

    internal Task<InstallResult> InstallSelectedVersionAsync(string sourceFolder, string? downgradeFrom, CancellationToken token) =>
        InstallAsync(sourceFolder, false, token, downgradeFrom);

    private async Task<InstallResult> InstallAsync(
        string sourceFolder, bool reinstallSameVersion, CancellationToken cancellationToken, string? downgradeFrom = null)
    {
        string source;
        try
        {
            source = Path.GetFullPath(sourceFolder);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return new InstallResult { Success = false, Message = string.Format(Strings.install_path_invalid.CurrentValue, ex.Message) };
        }

        if (!Directory.Exists(source))
        {
            return new InstallResult { Success = false, Message = Strings.install_folder_missing.CurrentValue };
        }

        var loaded = ManifestLoader.Load(source, AppInfo.HostSemVer);
        if (!loaded.IsValid || loaded.Descriptor is null)
        {
            return new InstallResult
            {
                Success = false,
                Message = string.Join(LocalizationText.SentenceSeparator, loaded.Errors),
            };
        }

        InstallResult result;
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            result = await InstallLockedAsync(source, loaded.Descriptor, reinstallSameVersion, downgradeFrom, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }

        RaiseCommandsChanged();
        return result;
    }

    private async Task<InstallResult> InstallLockedAsync(
        string source,
        PluginDescriptor descriptor,
        bool reinstallSameVersion,
        string? downgradeFrom,
        CancellationToken cancellationToken)
    {
        var targetDirectory = Path.Combine(_paths.PluginsDirectory, descriptor.Id, descriptor.Version);
        var recordDirectory = Path.Combine(descriptor.Id, descriptor.Version);

        var existing = _store.Find(descriptor.Id);
        var hasRollback = _store.TryResolveDirectory(existing?.PreviousDirectory, out var rollback);
        if (DirectoriesOverlap(source, targetDirectory) ||
            (existing is not null && DirectoriesOverlap(source, _store.GetFullDirectory(existing))) ||
            (hasRollback && DirectoriesOverlap(source, rollback)))
        {
            return new InstallResult
            {
                Success = false,
                Message = Strings.install_same_folder.CurrentValue,
                PluginId = descriptor.Id,
            };
        }

        var sameVersion = false;
        if (existing is not null &&
            SemVer.TryParse(existing.Version, out var installedVersion) &&
            SemVer.TryParse(descriptor.Version, out var incomingVersion))
        {
            sameVersion = incomingVersion == installedVersion;
            if (sameVersion && !reinstallSameVersion)
            {
                return new InstallResult
                {
                    Success = true,
                    Message = Strings.install_up_to_date.CurrentValue,
                    PluginId = descriptor.Id,
                    Version = descriptor.Version,
                };
            }

            if (incomingVersion < installedVersion && downgradeFrom != existing.Version)
            {
                return new InstallResult
                {
                    Success = false,
                    Message = string.Format(Strings.install_downgrade.CurrentValue, installedVersion, incomingVersion),
                    PluginId = descriptor.Id,
                };
            }
        }

        // 新构建加载成功前保留当前文件和回滚文件。
        // Keep both current and rollback files intact until the new build loads.
        if (sameVersion || (hasRollback && DirectoriesOverlap(targetDirectory, rollback)))
        {
            recordDirectory = $"{descriptor.Id}-{descriptor.Version}-{Guid.NewGuid():N}";
            targetDirectory = Path.Combine(_paths.PluginsDirectory, recordDirectory);
        }

        _runtimes.TryGetValue(descriptor.Id, out var runtime);
        if (runtime is { IsBuiltin: true })
        {
            return new InstallResult
            {
                Success = false,
                Message = Strings.install_builtin_id.CurrentValue,
                PluginId = descriptor.Id,
            };
        }
        if (runtime is not null)
        {
            await UnloadRuntimeAsync(runtime).ConfigureAwait(false);
        }

        try
        {
            if (Directory.Exists(targetDirectory))
            {
                TryDeleteDirectory(targetDirectory);
            }

            CopyDirectory(source, targetDirectory);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // 旧版本目录可能仍被加载过的程序集占用，删除失败后会继续复制到同名目录，
            // 从而报 Access denied。改用同版本下的唯一目录安装，旧目录留待下次启动清理。
            _logger.LogWarning(
                ex,
                "复制扩展 {PluginId} 到 {Target} 失败，尝试改用唯一目录。",
                descriptor.Id,
                targetDirectory);
            var failedTarget = targetDirectory;
            var fallbackName = $"{descriptor.Id}-{descriptor.Version}-{Guid.NewGuid():N}";
            targetDirectory = Path.Combine(_paths.PluginsDirectory, fallbackName);
            recordDirectory = fallbackName;
            try
            {
                CopyDirectory(source, targetDirectory);
                TryDeleteDirectory(failedTarget);
            }
            catch (Exception fallbackEx) when (fallbackEx is IOException or UnauthorizedAccessException)
            {
                _logger.LogError(
                    fallbackEx,
                    "复制扩展 {PluginId} 到备用目录 {Target} 也失败。",
                    descriptor.Id,
                    targetDirectory);
                TryDeleteDirectory(targetDirectory);
                await RestoreAsync(runtime, existing).ConfigureAwait(false);
                return new InstallResult
                {
                    Success = false,
                    Message = string.Format(Strings.install_copy_failed.CurrentValue, fallbackEx.Message),
                    PluginId = descriptor.Id,
                };
            }
        }

        var verify = ManifestLoader.Load(targetDirectory, AppInfo.HostSemVer);
        if (!verify.IsValid || verify.Descriptor is null || !File.Exists(verify.Descriptor.EntryAssemblyPath))
        {
            var reason = verify.Errors.Count > 0
                ? string.Join(LocalizationText.SentenceSeparator, verify.Errors)
                : Strings.install_entry_missing.CurrentValue;
            TryDeleteDirectory(targetDirectory);
            await RestoreAsync(runtime, existing).ConfigureAwait(false);
            return new InstallResult
            {
                Success = false,
                Message = string.Format(Strings.install_verify_failed.CurrentValue, reason),
                PluginId = descriptor.Id,
            };
        }

        var record = new InstalledPluginRecord
        {
            Id = descriptor.Id,
            Version = descriptor.Version,
            Enabled = true,
            Directory = recordDirectory,
            InstalledAt = existing?.InstalledAt ?? DateTimeOffset.Now,
            EntryHash = ComputeFileHash(verify.Descriptor.EntryAssemblyPath),
            PreviousVersion = sameVersion ? existing?.PreviousVersion : existing?.Version,
            PreviousDirectory = sameVersion ? existing?.PreviousDirectory : existing?.Directory,
        };

        _store.AddOrUpdate(record);
        await _store.SaveAsync().ConfigureAwait(false);

        var newRuntime = new PluginRuntime(record, targetDirectory);
        _runtimes[descriptor.Id] = newRuntime;
        var loadedOk = await LoadRuntimeAsync(newRuntime, cancellationToken).ConfigureAwait(false);
        if (!loadedOk)
        {
            var error = newRuntime.Error;
            _runtimes.TryRemove(descriptor.Id, out _);
            TryDeleteDirectory(targetDirectory);
            _store.Remove(descriptor.Id);
            if (existing is not null)
            {
                _store.AddOrUpdate(existing);
            }

            await _store.SaveAsync().ConfigureAwait(false);
            await RestoreAsync(null, existing).ConfigureAwait(false);
            RebuildIndex();
            return new InstallResult
            {
                Success = false,
                Message = string.Format(Strings.install_load_failed.CurrentValue, error),
                PluginId = descriptor.Id,
                Version = descriptor.Version,
            };
        }

        if (existing is not null)
        {
            var obsolete = sameVersion ? existing.Directory : existing.PreviousDirectory;
            if (_store.TryResolveDirectory(obsolete, out var older) &&
                !DirectoriesOverlap(older, targetDirectory) &&
                !DirectoriesOverlap(older, source) &&
                (!_store.TryResolveDirectory(record.PreviousDirectory, out var previous) ||
                    !DirectoriesOverlap(older, previous)))
            {
                TryDeleteDirectory(older);
            }
        }

        RebuildIndex();
        return new InstallResult
        {
            Success = true,
            Message = existing is null ? Strings.install_done.CurrentValue : Strings.install_updated.CurrentValue,
            PluginId = descriptor.Id,
            Version = descriptor.Version,
            IsUpdate = existing is not null,
        };
    }

    private async Task RestoreAsync(PluginRuntime? runtime, InstalledPluginRecord? record)
    {
        if (record is null)
        {
            return;
        }

        try
        {
            if (runtime is null || !_runtimes.ContainsKey(record.Id))
            {
                runtime = new PluginRuntime(record, _store.GetFullDirectory(record));
                _runtimes[record.Id] = runtime;
            }
            else if (!PathsEqual(runtime.FullDirectory, _store.GetFullDirectory(record)))
            {
                runtime = new PluginRuntime(record, _store.GetFullDirectory(record));
                _runtimes[record.Id] = runtime;
            }

            if (record.Enabled)
            {
                await LoadRuntimeAsync(runtime, CancellationToken.None).ConfigureAwait(false);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "恢复扩展 {PluginId} 的旧版本失败。", record.Id);
        }
    }

    private void ProcessPendingDeletes()
    {
        var pending = JsonFiles.Read<PendingDeleteFile>(_paths.PendingDeleteFile, _logger);
        if (pending?.Directories is not { Count: > 0 })
        {
            return;
        }

        var remaining = new List<string>();
        foreach (var directory in pending.Directories)
        {
            if (!IsInsidePluginsRoot(directory))
            {
                _logger.LogWarning("待清理目录 {Directory} 不在扩展根目录内，已忽略。", directory);
                continue;
            }

            try
            {
                if (Directory.Exists(directory))
                {
                    Directory.Delete(directory, recursive: true);
                }

                _logger.LogInformation("已删除待清理的扩展目录 {Directory}。", directory);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _logger.LogWarning("待清理的扩展目录 {Directory} 仍被占用，下次启动再试。", directory);
                remaining.Add(directory);
            }
        }

        JsonFiles.Write(_paths.PendingDeleteFile, new PendingDeleteFile { Directories = remaining }, _logger);
    }

    private void TryDeleteDirectory(string directory)
    {
        if (!IsInsidePluginsRoot(directory))
        {
            _logger.LogWarning("拒绝删除扩展根目录之外的路径 {Directory}。", directory);
            return;
        }

        try
        {
            if (!Directory.Exists(directory))
            {
                return;
            }

            Directory.Delete(directory, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning("删除目录 {Directory} 失败，已加入待删除列表：{Message}", directory, ex.Message);
            var pending = JsonFiles.Read<PendingDeleteFile>(_paths.PendingDeleteFile, _logger) ?? new PendingDeleteFile();
            if (!pending.Directories.Contains(directory, StringComparer.OrdinalIgnoreCase))
            {
                pending.Directories.Add(directory);
                JsonFiles.Write(_paths.PendingDeleteFile, pending, _logger);
            }
        }
    }

    private bool IsInsidePluginsRoot(string path)
    {
        try
        {
            return InstalledPluginsStore.IsDescendant(_paths.PluginsDirectory, path);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }
    }

    private static void CopyDirectory(string source, string target)
    {
        Directory.CreateDirectory(target);

        foreach (var directory in Directory.EnumerateDirectories(source, "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(source, directory);
            Directory.CreateDirectory(Path.Combine(target, relative));
        }

        foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(source, file);
            var destination = Path.Combine(target, relative);
            var destinationDirectory = Path.GetDirectoryName(destination);
            if (!string.IsNullOrEmpty(destinationDirectory))
            {
                Directory.CreateDirectory(destinationDirectory);
            }

            File.Copy(file, destination, overwrite: true);
        }
    }

    internal static bool DirectoriesOverlap(string left, string right) =>
        PathsEqual(left, right) || InstalledPluginsStore.IsDescendant(left, right) ||
        InstalledPluginsStore.IsDescendant(right, left);

    private static bool PathsEqual(string left, string right) =>
        string.Equals(
            Path.GetFullPath(left).TrimEnd(Path.DirectorySeparatorChar),
            Path.GetFullPath(right).TrimEnd(Path.DirectorySeparatorChar),
            StringComparison.OrdinalIgnoreCase);

    private static string? ComputeFileHash(string path)
    {
        try
        {
            if (!File.Exists(path))
            {
                return null;
            }

            using var stream = File.OpenRead(path);
            return Convert.ToHexString(SHA256.HashData(stream));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private sealed class PendingDeleteFile
    {
        public int Version { get; set; } = 1;

        public List<string> Directories { get; set; } = [];
    }
}
