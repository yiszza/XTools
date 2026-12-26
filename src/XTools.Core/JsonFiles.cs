using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;

using XTools.Localization;

namespace XTools.Core;

/// <summary>
/// JSON 文件读写辅助。写入采用“唯一临时文件 + 原子替换”，并在覆盖前保留上一份有效文件的备份；
/// 读取遇到损坏文件时先隔离再回退到备份，避免下一次写入把用户数据永久覆盖掉。
/// Helpers for reading and writing JSON files. Writes use a unique temporary file plus an atomic move, and keep
/// the previous valid file as a backup. Reads quarantine a corrupt file and fall back to that backup, so a later
/// write cannot silently overwrite user data.
/// </summary>
public static class JsonFiles
{
    /// <summary>
    /// 保留的损坏文件副本数量上限。
    /// Maximum number of quarantined copies kept per file.
    /// </summary>
    private const int MaxQuarantineCopies = 3;

    /// <summary>
    /// 临时文件的最小保留时间：更老的 <c>*.tmp</c> 视为上次崩溃的残留并在下次写入时清理。
    /// Minimum age of a temporary file; older <c>*.tmp</c> files are treated as leftovers from a crash and are removed on the next write.
    /// </summary>
    private static readonly TimeSpan StaleTempAge = TimeSpan.FromMinutes(10);

    /// <summary>
    /// 每个文件路径一把写锁：设置/使用统计的防抖定时器与退出 Flush 可能同时写入同一文件。
    /// 这里有意不做淘汰：路径来自固定的几份状态文件（设置、使用统计、剪贴板历史、安装记录、商店状态），
    /// 数量不随用户操作增长；换成带淘汰的实现反而要处理“锁被持有期间被移除”的竞态。
    /// One write gate per file path: the debounce timer and the exit flush of settings/usage may write the same file at once.
    /// Entries are deliberately never evicted: the paths come from a fixed set of state files (settings, usage, clipboard
    /// history, installed records, store state) that do not grow with user activity, and an evicting implementation would
    /// have to handle a gate being removed while it is held.
    /// </summary>
    private static readonly ConcurrentDictionary<string, SemaphoreSlim> WriteGates = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// 记录本进程内已清理过过期临时文件的路径，避免每次写入都扫描目录。
    /// Tracks file paths already swept for stale temporary files during this process so writes do not enumerate directories every time.
    /// </summary>
    private static readonly ConcurrentDictionary<string, byte> CleanedPaths = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// 统一的序列化选项：驼峰命名、不忽略只读属性、缩进输出、区分大小写。
    /// Shared serialization options: camelCase naming, read-only properties not ignored, indented output, and case-sensitive matching.
    /// </summary>
    public static JsonSerializerOptions Options { get; } = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = false,
        WriteIndented = true,
        ReadCommentHandling = JsonCommentHandling.Disallow,
        AllowTrailingCommas = false,
    };

    /// <summary>
    /// 备份文件路径：主文件路径加 <c>.bak</c>。
    /// The backup file path: the main path with a <c>.bak</c> suffix.
    /// </summary>
    /// <param name="path">
    /// 主文件路径。
    /// The main file path.
    /// </param>
    /// <returns>
    /// 备份路径。
    /// The backup path.
    /// </returns>
    public static string GetBackupPath(string path) => path + ".bak";

    /// <summary>
    /// 同步读取 JSON 文件。文件不存在时返回 <see langword="null"/>；文件损坏时先隔离该文件，
    /// 再回退到上一次成功写入的 <c>.bak</c>。
    /// Reads a JSON file synchronously. Returns <see langword="null"/> when the file is missing; when the file is
    /// corrupt it is quarantined first and the last successfully written <c>.bak</c> is used instead.
    /// </summary>
    /// <typeparam name="T">
    /// 目标类型。
    /// The target type.
    /// </typeparam>
    /// <param name="path">
    /// 文件路径。
    /// The file path.
    /// </param>
    /// <param name="logger">
    /// 可选的日志记录器。
    /// An optional logger.
    /// </param>
    /// <returns>
    /// 反序列化结果。
    /// The deserialized result.
    /// </returns>
    public static T? Read<T>(string path, ILogger? logger = null)
        where T : class
    {
        if (!File.Exists(path))
        {
            return null;
        }

        try
        {
            var text = File.ReadAllText(path);
            if (string.IsNullOrWhiteSpace(text))
            {
                return QuarantineThenReadBackup<T>(path, logger, Strings.json_file_empty.CurrentValue);
            }

            return JsonSerializer.Deserialize<T>(text, Options);
        }
        catch (JsonException ex)
        {
            return QuarantineThenReadBackup<T>(path, logger, ex.Message);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // 读不到不代表内容损坏（例如被其他进程独占）：不要隔离，也不要让调用方拿到备份里的旧数据。
            // Failing to read does not prove corruption (for example the file is locked), so do not quarantine
            // and do not hand the caller stale data from the backup.
            logger?.LogWarning(ex, "读取 JSON 文件失败：{Path}", path);
            return null;
        }
    }

    /// <summary>
    /// 同步写入 JSON 文件。同一路径的并发写入会串行执行；覆盖前把上一份有效文件保存为 <c>.bak</c>。
    /// Writes a JSON file synchronously. Concurrent writes to the same path are serialized, and the previous valid
    /// file is saved as <c>.bak</c> before it is replaced.
    /// </summary>
    /// <typeparam name="T">
    /// 数据类型。
    /// The data type.
    /// </typeparam>
    /// <param name="path">
    /// 文件路径。
    /// The file path.
    /// </param>
    /// <param name="value">
    /// 要写入的值。
    /// The value to write.
    /// </param>
    /// <param name="logger">
    /// 可选的日志记录器。
    /// An optional logger.
    /// </param>
    public static void Write<T>(string path, T value, ILogger? logger = null)
    {
        var gate = WriteGates.GetOrAdd(path, static _ => new SemaphoreSlim(1, 1));
        gate.Wait();
        try
        {
            WriteCore(path, JsonSerializer.Serialize(value, Options), logger);
        }
        finally
        {
            gate.Release();
        }
    }

    /// <summary>
    /// 异步读取 JSON 文件，语义与 <see cref="Read{T}"/> 相同。
    /// Reads a JSON file asynchronously; the semantics match <see cref="Read{T}"/>.
    /// </summary>
    /// <typeparam name="T">
    /// 目标类型。
    /// The target type.
    /// </typeparam>
    /// <param name="path">
    /// 文件路径。
    /// The file path.
    /// </param>
    /// <param name="cancellationToken">
    /// 取消标记。
    /// The cancellation token.
    /// </param>
    /// <param name="logger">
    /// 可选的日志记录器。
    /// An optional logger.
    /// </param>
    /// <returns>
    /// 反序列化结果。
    /// The deserialized result.
    /// </returns>
    public static async Task<T?> ReadAsync<T>(
        string path,
        CancellationToken cancellationToken = default,
        ILogger? logger = null)
        where T : class
    {
        if (!File.Exists(path))
        {
            return null;
        }

        try
        {
            var text = await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false);
            if (string.IsNullOrWhiteSpace(text))
            {
                return QuarantineThenReadBackup<T>(path, logger, Strings.json_file_empty.CurrentValue);
            }

            return JsonSerializer.Deserialize<T>(text, Options);
        }
        catch (JsonException ex)
        {
            return QuarantineThenReadBackup<T>(path, logger, ex.Message);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger?.LogWarning(ex, "读取 JSON 文件失败：{Path}", path);
            return null;
        }
    }

    /// <summary>
    /// 异步写入 JSON 文件，语义与 <see cref="Write{T}"/> 相同。
    /// Writes a JSON file asynchronously; the semantics match <see cref="Write{T}"/>.
    /// </summary>
    /// <typeparam name="T">
    /// 数据类型。
    /// The data type.
    /// </typeparam>
    /// <param name="path">
    /// 文件路径。
    /// The file path.
    /// </param>
    /// <param name="value">
    /// 要写入的值。
    /// The value to write.
    /// </param>
    /// <param name="cancellationToken">
    /// 取消标记。
    /// The cancellation token.
    /// </param>
    /// <param name="logger">
    /// 可选的日志记录器。
    /// An optional logger.
    /// </param>
    /// <returns>
    /// 表示写入完成的任务。
    /// A task that completes when the write finishes.
    /// </returns>
    public static Task WriteAsync<T>(
        string path,
        T value,
        CancellationToken cancellationToken = default,
        ILogger? logger = null) =>
        WriteAsync(path, value, cancellationToken, logger, discardHistory: false);

    // An explicit clear must not rotate the old contents into a recoverable backup.
    public static Task ReplaceWithoutHistoryAsync<T>(string path, T value, ILogger? logger = null) =>
        WriteAsync(path, value, CancellationToken.None, logger, discardHistory: true);

    private static async Task WriteAsync<T>(string path, T value, CancellationToken cancellationToken,
        ILogger? logger, bool discardHistory)
    {
        var gate = WriteGates.GetOrAdd(path, static _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var json = JsonSerializer.Serialize(value, Options);
            await WriteCoreAsync(path, json, cancellationToken, logger, discardHistory).ConfigureAwait(false);
            if (discardHistory)
            {
                File.Delete(GetBackupPath(path));
                var directory = Path.GetDirectoryName(Path.GetFullPath(path))!;
                var name = Path.GetFileName(path);
                var prefix = name + ".corrupt-";
                foreach (var copy in Directory.EnumerateFiles(directory, prefix + "*"))
                {
                    var fileName = Path.GetFileName(copy);
                    if (fileName.Length == prefix.Length + 15 &&
                        DateTime.TryParseExact(fileName[prefix.Length..], "yyyyMMdd-HHmmss",
                            System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out _))
                        File.Delete(copy);
                }
                foreach (var temp in Directory.EnumerateFiles(directory, name + ".*.tmp"))
                {
                    var stem = Path.GetFileNameWithoutExtension(temp);
                    if (stem.Length == name.Length + 33 && Guid.TryParseExact(stem[(name.Length + 1)..], "N", out _))
                        File.Delete(temp);
                }
            }
        }
        finally
        {
            gate.Release();
        }
    }

    private static void WriteCore(string path, string json, ILogger? logger)
    {
        string? temp = null;
        try
        {
            var directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            RotateBackup(path, logger);
            if (CleanedPaths.TryAdd(path, 0))
            {
                CleanupStaleTemps(path);
            }
            temp = CreateTempPath(path);
            File.WriteAllText(temp, json, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            File.Move(temp, path, overwrite: true);
            temp = null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger?.LogWarning(ex, "写入 JSON 文件失败：{Path}", path);
            throw;
        }
        finally
        {
            TryDelete(temp);
        }
    }

    private static async Task WriteCoreAsync(
        string path,
        string json,
        CancellationToken cancellationToken,
        ILogger? logger,
        bool discardHistory)
    {
        string? temp = null;
        try
        {
            var directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            if (!discardHistory)
            {
                RotateBackup(path, logger);
                if (CleanedPaths.TryAdd(path, 0))
                    CleanupStaleTemps(path);
            }
            temp = CreateTempPath(path);
            await File.WriteAllTextAsync(temp, json, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false), cancellationToken)
                .ConfigureAwait(false);
            File.Move(temp, path, overwrite: true);
            temp = null;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger?.LogWarning(ex, "写入 JSON 文件失败：{Path}", path);
            throw;
        }
        finally
        {
            TryDelete(temp);
        }
    }

    private static string CreateTempPath(string path) =>
        string.Concat(path, ".", Guid.NewGuid().ToString("N"), ".tmp");

    /// <summary>
    /// 把上一份有效文件复制为 <c>.bak</c>。只有能解析成 JSON 的文件才值得备份：
    /// 已被外部改坏的文件直接隔离，避免覆盖掉最后一份可用备份。
    /// Copies the previous valid file to <c>.bak</c>. Only files that still parse as JSON are worth backing up;
    /// a file already damaged by something else is quarantined instead so the last usable backup survives.
    /// </summary>
    private static void RotateBackup(string path, ILogger? logger)
    {
        if (!File.Exists(path))
        {
            return;
        }

        try
        {
            // 用 Utf8JsonReader 流式扫一遍即可判断合法性：不构造 JsonDocument，节点级分配从“文件大小的数倍”降到一份字节数组。
            // A streaming Utf8JsonReader pass proves validity without building a JsonDocument, cutting allocations from
            // several times the file size to a single byte buffer.
            var bytes = File.ReadAllBytes(path);
            if (!IsValidJson(bytes, out var empty))
            {
                Quarantine(
                    path,
                    logger,
                    empty ? Strings.json_file_empty.CurrentValue : Strings.json_content_invalid.CurrentValue);
                return;
            }

            File.Copy(path, GetBackupPath(path), overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger?.LogWarning(ex, "备份 JSON 文件失败：{Path}", path);
        }
    }

    /// <summary>
    /// 判断字节内容是否为单个合法 JSON 值；<paramref name="empty"/> 表示只有空白。
    /// Checks whether the bytes hold a single valid JSON value; <paramref name="empty"/> is set when only whitespace is present.
    /// </summary>
    private static bool IsValidJson(ReadOnlySpan<byte> utf8, out bool empty)
    {
        empty = true;
        foreach (var value in utf8)
        {
            if (value is not ((byte)' ' or (byte)'\t' or (byte)'\r' or (byte)'\n'))
            {
                empty = false;
                break;
            }
        }

        if (empty)
        {
            return false;
        }

        try
        {
            var reader = new Utf8JsonReader(utf8);
            while (reader.Read())
            {
            }

            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static T? QuarantineThenReadBackup<T>(string path, ILogger? logger, string reason)
        where T : class
    {
        // A writer (including an explicit clear) may have replaced the primary since the failed read.
        var gate = WriteGates.GetOrAdd(path, static _ => new SemaphoreSlim(1, 1));
        gate.Wait();
        try
        {
            if (File.Exists(path))
            {
                try
                {
                    return JsonSerializer.Deserialize<T>(File.ReadAllText(path), Options);
                }
                catch (JsonException)
                {
                    // Still invalid. Recover while the writer lock is held.
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    logger?.LogWarning(ex, "无法重新读取 JSON 文件：{Path}", path);
                    return null;
                }
            }

            return RecoverBackupLocked<T>(path, logger, reason);
        }
        finally
        {
            gate.Release();
        }
    }

    private static T? RecoverBackupLocked<T>(string path, ILogger? logger, string reason)
        where T : class
    {
        Quarantine(path, logger, reason);

        var backup = GetBackupPath(path);
        string text;
        try
        {
            if (!File.Exists(backup))
            {
                return null;
            }

            text = File.ReadAllText(backup);
            if (string.IsNullOrWhiteSpace(text))
            {
                return null;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger?.LogWarning(ex, "读取 JSON 备份失败：{Path}", backup);
            return null;
        }

        T? value;
        try
        {
            value = JsonSerializer.Deserialize<T>(text, Options);
        }
        catch (JsonException ex)
        {
            logger?.LogWarning(ex, "JSON 备份同样无法解析：{Path}", backup);
            return null;
        }

        if (value is null)
        {
            return null;
        }

        // 把备份内容写回主文件，后续读取与下一次写入都基于恢复后的数据，而不是重新从默认值开始。
        // Write the backup back to the main path so later reads and writes start from the recovered data instead
        // of resetting to defaults.
        try
        {
            WriteCore(path, text, logger);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The backup remains readable even if the primary could not be restored.
            return value;
        }

        logger?.LogWarning("JSON 文件已从备份恢复：{Path}", path);
        return value;
    }

    /// <summary>
    /// 把损坏文件改名为 <c>&lt;文件&gt;.corrupt-&lt;时间戳&gt;</c> 保留现场，只保留最近几份。
    /// Renames a corrupt file to <c>&lt;file&gt;.corrupt-&lt;timestamp&gt;</c>, keeping only the newest few copies.
    /// </summary>
    private static void Quarantine(string path, ILogger? logger, string reason)
    {
        try
        {
            if (!File.Exists(path))
            {
                return;
            }

            var target = string.Concat(
                path,
                ".corrupt-",
                DateTime.Now.ToString("yyyyMMdd-HHmmss"));
            File.Move(path, target, overwrite: true);
            logger?.LogWarning("JSON 文件已隔离（{Reason}）：{Path} -> {Target}", reason, path, target);
            PruneQuarantineCopies(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger?.LogWarning(ex, "隔离损坏的 JSON 文件失败：{Path}", path);
        }
    }

    private static void PruneQuarantineCopies(string path)
    {
        try
        {
            var directory = Path.GetDirectoryName(path);
            if (string.IsNullOrEmpty(directory) || !Directory.Exists(directory))
            {
                return;
            }

            var name = Path.GetFileName(path);
            var copies = Directory
                .EnumerateFiles(directory, name + ".corrupt-*")
                .OrderByDescending(static file => file, StringComparer.Ordinal)
                .Skip(MaxQuarantineCopies)
                .ToArray();
            foreach (var copy in copies)
            {
                TryDelete(copy);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _ = ex;
        }
    }

    private static void CleanupStaleTemps(string path)
    {
        try
        {
            var directory = Path.GetDirectoryName(path);
            if (string.IsNullOrEmpty(directory) || !Directory.Exists(directory))
            {
                return;
            }

            var name = Path.GetFileName(path);
            foreach (var temp in Directory.EnumerateFiles(directory, name + ".*.tmp"))
            {
                var age = DateTime.UtcNow - File.GetLastWriteTimeUtc(temp);
                if (age > StaleTempAge)
                {
                    TryDelete(temp);
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _ = ex;
        }
    }

    private static void TryDelete(string? path)
    {
        if (path is null)
        {
            return;
        }

        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _ = ex;
        }
    }
}
