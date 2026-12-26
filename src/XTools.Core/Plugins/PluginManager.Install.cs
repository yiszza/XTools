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

            var previous = new InstalledPluginRecord
            {
                Id = record.Id,
                Version = loaded.Descriptor.Version,
                Enabled = record.Enabled,
                Directory = record.PreviousDirectory,
                InstalledAt = record.InstalledAt,
                EntryHash = ComputeFileHash(loaded.Descriptor.EntryAssemblyPath),
                PreviousVersion = record.Version,
                PreviousDirectory = record.Directory,
            };

            var error = await ReplaceRuntimeAsync(runtime, new PluginRuntime(previous, targetDirectory),
                CancellationToken.None).ConfigureAwait(false);
            RaiseCommandsChanged();
            return error is null ? null : string.Format(Strings.rollback_load_failed.CurrentValue, error);
        }
        finally
        {
            _gate.Release();
        }
    }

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

            await _store.CommitAsync(id, null).ConfigureAwait(false);
            await UnloadRuntimeAsync(runtime).ConfigureAwait(false);
            var directory = runtime.FullDirectory;
            var previousDirectory = runtime.Record.PreviousDirectory;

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

        try
        {
            if (Directory.Exists(targetDirectory))
            {
                TryDeleteDirectory(targetDirectory);
                if (Directory.Exists(targetDirectory))
                    throw new IOException("安装目录仍在使用中。");
            }

            CopyDirectory(source, targetDirectory);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // 目录被占用时使用全新目录，避免与旧文件混合。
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
                TryDeleteDirectory(failedTarget);
                return new InstallResult
                {
                    Success = false,
                    Message = string.Format(Strings.install_copy_failed.CurrentValue, fallbackEx.Message),
                    PluginId = descriptor.Id,
                };
            }
        }

        var verify = ManifestLoader.Load(targetDirectory, AppInfo.HostSemVer);
        if (!verify.IsValid || verify.Descriptor is null || verify.Descriptor.Id != descriptor.Id ||
            verify.Descriptor.Version != descriptor.Version || !File.Exists(verify.Descriptor.EntryAssemblyPath))
        {
            var reason = verify.Errors.Count > 0
                ? string.Join(LocalizationText.SentenceSeparator, verify.Errors)
                : verify.Descriptor is null || !File.Exists(verify.Descriptor.EntryAssemblyPath)
                    ? Strings.install_entry_missing.CurrentValue
                    : Strings.install_manifest_changed.CurrentValue;
            TryDeleteDirectory(targetDirectory);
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
            Enabled = existing?.Enabled ?? true,
            Directory = recordDirectory,
            InstalledAt = existing?.InstalledAt ?? DateTimeOffset.Now,
            EntryHash = ComputeFileHash(verify.Descriptor.EntryAssemblyPath),
            PreviousVersion = sameVersion ? existing?.PreviousVersion : existing?.Version,
            PreviousDirectory = sameVersion ? existing?.PreviousDirectory : existing?.Directory,
        };

        var error = await ReplaceRuntimeAsync(runtime, new PluginRuntime(record, targetDirectory), cancellationToken)
            .ConfigureAwait(false);
        if (error is not null)
        {
            TryDeleteDirectory(targetDirectory);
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

        ProcessPendingDeletes(deleteUnused: false);
        return new InstallResult
        {
            Success = true,
            Message = existing is null ? Strings.install_done.CurrentValue : Strings.install_updated.CurrentValue,
            PluginId = descriptor.Id,
            Version = descriptor.Version,
            IsUpdate = existing is not null,
        };
    }

    // Copy and verify before taking the old instance offline. The installed index stays unchanged
    // until the new instance is ready. Disabled plugins must never run during a version change.
    private async Task<string?> ReplaceRuntimeAsync(PluginRuntime? current, PluginRuntime next, CancellationToken token)
    {
        var id = next.Record.Id;
        if (current is not null)
            await UnloadRuntimeAsync(current).ConfigureAwait(false);

        var committed = false;
        try
        {
            if (next.Record.Enabled && !await LoadRuntimeAsync(next, token).ConfigureAwait(false))
                return next.Error ?? Strings.plugin_unknown_error.CurrentValue;

            await _store.CommitAsync(id, next.Record).ConfigureAwait(false);
            _runtimes[id] = next;
            committed = true;
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogError(ex, "无法切换扩展 {PluginId} 的版本。", id);
            return ex.Message;
        }
        finally
        {
            if (!committed)
            {
                if (next.Host is not null)
                    await UnloadRuntimeAsync(next).ConfigureAwait(false);
                if (current is not null && current.Record.Enabled)
                    await LoadRuntimeAsync(current, CancellationToken.None).ConfigureAwait(false);
            }

            RebuildIndex();
        }
    }

    private bool IsInUse(string path) => _store.Records.Any(record =>
        DirectoriesOverlap(path, _store.GetFullDirectory(record)) ||
        (_store.TryResolveDirectory(record.PreviousDirectory, out var previous) && DirectoriesOverlap(path, previous)));

    private void ProcessPendingDeletes(bool deleteUnused = true)
    {
        var pending = JsonFiles.Read<PendingDeleteFile>(_paths.PendingDeleteFile, _logger);
        if (pending?.Directories is not { Count: > 0 })
        {
            return;
        }

        var remaining = new List<string>();
        foreach (var directory in pending.Directories)
        {
            if (string.IsNullOrWhiteSpace(directory) || !IsInsidePluginsRoot(directory))
            {
                _logger.LogWarning("待清理目录 {Directory} 不在扩展根目录内，已忽略。", directory);
                continue;
            }

            if (IsInUse(directory))
                continue;

            if (!deleteUnused)
            {
                remaining.Add(directory);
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

        if (remaining.Count != pending.Directories.Count)
            SavePendingDeletes(new PendingDeleteFile { Directories = remaining });
    }

    private void SavePendingDeletes(PendingDeleteFile pending)
    {
        try
        {
            JsonFiles.Write(_paths.PendingDeleteFile, pending, _logger);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(ex, "无法更新待清理目录列表。");
        }
    }

    private void TryDeleteDirectory(string directory)
    {
        if (!IsInsidePluginsRoot(directory) || IsInUse(directory))
        {
            _logger.LogWarning("拒绝删除无效或仍在使用的扩展目录 {Directory}。", directory);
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
                SavePendingDeletes(pending);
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
