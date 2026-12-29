using System.Text.RegularExpressions;
using XTools.Contracts;
using XTools.Core.Settings;
using XTools.Localization;

namespace XTools.Core.Manifest;

/// <summary>
/// 清单校验器。所有规则与 <c>docs/plugin-manifest.schema.json</c> 保持一致。
/// Manifest validator. All rules stay in sync with <c>docs/plugin-manifest.schema.json</c>.
/// </summary>
public static partial class ManifestValidator
{
    /// <summary>
    /// 宿主支持的清单结构版本。
    /// Schema version of the manifest supported by the host.
    /// </summary>
    public const int SupportedSchemaVersion = 1;

    /// <summary>
    /// 清单文件大小上限（256 KB）。
    /// Maximum manifest file size (256 KB).
    /// </summary>
    public const long MaxManifestBytes = 256 * 1024;

    /// <summary>
    /// 图标文件大小上限（1 MB）。
    /// Maximum icon file size (1 MB).
    /// </summary>
    public const long MaxIconBytes = 1024 * 1024;

    /// <summary>
    /// 每个插件的展示标签数量上限。
    /// Maximum number of display tags per plugin.
    /// </summary>
    public const int MaxTags = 5;

    /// <summary>默认及每种语言分别计数。 Limit per base or localized keyword list.</summary>
    public const int MaxKeywords = 5;

    /// <summary>
    /// 校验清单并解析路径。
    /// Validates a manifest and resolves its paths.
    /// </summary>
    /// <param name="manifest">
    /// 清单模型；为 <see langword="null"/> 时返回解析错误。
    /// Manifest model; returns a parse error when <see langword="null"/>.
    /// </param>
    /// <param name="pluginDirectory">
    /// 插件目录绝对路径。
    /// Absolute path to the plugin directory.
    /// </param>
    /// <param name="hostVersion">
    /// 宿主版本，用于 <c>minHostVersion</c> 判断。
    /// Host version, used for the <c>minHostVersion</c> check.
    /// </param>
    /// <returns>
    /// 校验结果。
    /// The validation result.
    /// </returns>
    public static ManifestLoadResult Validate(PluginManifest? manifest, string pluginDirectory, SemVer hostVersion)
    {
        var errors = new List<string>();
        var warnings = new List<string>();

        if (manifest is null)
        {
            return new ManifestLoadResult { Errors = new[] { Strings.manifest_not_object.CurrentValue } };
        }

        if (manifest.SchemaVersion != SupportedSchemaVersion)
        {
            errors.Add(manifest.SchemaVersion > SupportedSchemaVersion
                ? string.Format(Strings.manifest_schema_too_new.CurrentValue, manifest.SchemaVersion, SupportedSchemaVersion)
                : string.Format(Strings.manifest_schema_exact.CurrentValue, SupportedSchemaVersion));
        }

        if (string.IsNullOrWhiteSpace(manifest.Id))
        {
            errors.Add(Strings.manifest_id_missing.CurrentValue);
        }
        else if (!PluginIdRegex().IsMatch(manifest.Id))
        {
            errors.Add(string.Format(Strings.manifest_id_invalid.CurrentValue));
        }

        if (string.IsNullOrWhiteSpace(manifest.Name))
        {
            errors.Add(Strings.manifest_name_missing.CurrentValue);
        }
        else if (manifest.Name.Length > 50)
        {
            errors.Add(Strings.manifest_name_too_long.CurrentValue);
        }

        if (manifest.Description is { Length: > 200 })
        {
            errors.Add(Strings.manifest_desc_too_long.CurrentValue);
        }

        var tags = ParseTags(manifest.Tags, warnings);
        manifest.Locales = SanitizeLocales(manifest.Locales, "locales", errors, warnings, isCommand: false);

        if (string.IsNullOrWhiteSpace(manifest.Version))
        {
            errors.Add(Strings.manifest_version_missing.CurrentValue);
        }
        else if (!SemVer.TryParse(manifest.Version, out _))
        {
            errors.Add(Strings.manifest_version_invalid.CurrentValue);
        }

        if (manifest.ContractVersion is { Length: > 0 })
        {
            if (!SemVer.TryParse(manifest.ContractVersion, out var contract))
            {
                errors.Add(Strings.manifest_contract_invalid.CurrentValue);
            }
            else if (contract.Major != ContractVersion.Major)
            {
                errors.Add(string.Format(
                    Strings.manifest_contract_too_new.CurrentValue,
                    contract.Major,
                    ContractVersion.Major,
                    ContractVersion.Current));
            }
        }
        else
        {
            warnings.Add(Strings.manifest_contract_missing.CurrentValue);
        }

        if (manifest.MinHostVersion is { Length: > 0 })
        {
            if (!SemVer.TryParse(manifest.MinHostVersion, out var minHost))
            {
                errors.Add(Strings.manifest_minhost_invalid.CurrentValue);
            }
            else if (hostVersion < minHost)
            {
                errors.Add(string.Format(Strings.manifest_minhost_too_low.CurrentValue, minHost, hostVersion));
            }
        }

        if (string.IsNullOrWhiteSpace(manifest.EntryAssembly))
        {
            errors.Add(Strings.manifest_entry_missing.CurrentValue);
        }
        else if (!TryResolveRelativePath(pluginDirectory, manifest.EntryAssembly, out _, out var entryError))
        {
            errors.Add(string.Format(Strings.manifest_entry_path_invalid.CurrentValue, manifest.EntryAssembly, entryError));
        }
        else if (!manifest.EntryAssembly.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
        {
            errors.Add(Strings.manifest_entry_not_dll.CurrentValue);
        }

        if (string.IsNullOrWhiteSpace(manifest.EntryType))
        {
            errors.Add(Strings.manifest_entry_type_missing.CurrentValue);
        }

        var pluginIconPath = ResolveIcon(manifest.Icon, pluginDirectory, Strings.manifest_icon_label.CurrentValue, errors, warnings);

        if (manifest.Commands is null || manifest.Commands.Count == 0)
        {
            errors.Add(Strings.manifest_commands_empty.CurrentValue);
            return new ManifestLoadResult { Manifest = manifest, Errors = errors, Warnings = warnings };
        }

        var commands = new List<CommandDefinition>(manifest.Commands.Count);
        var seenIds = new HashSet<string>(StringComparer.Ordinal);
        for (var index = 0; index < manifest.Commands.Count; index++)
        {
            var command = manifest.Commands[index];
            var prefix = $"commands[{index}]";
            if (command is null || string.IsNullOrWhiteSpace(command.Id))
            {
                errors.Add(string.Format(Strings.manifest_command_id_missing.CurrentValue, prefix));
                continue;
            }

            command.Locales = SanitizeLocales(command.Locales, $"{prefix}.locales", errors, warnings, isCommand: true);

            if (!CommandIdRegex().IsMatch(command.Id))
            {
                errors.Add(string.Format(Strings.manifest_command_id_invalid.CurrentValue, prefix));
            }

            if (!seenIds.Add(command.Id))
            {
                errors.Add(string.Format(Strings.manifest_command_id_duplicate.CurrentValue, command.Id));
            }

            if (string.IsNullOrWhiteSpace(command.Name))
            {
                errors.Add(string.Format(Strings.manifest_command_name_missing.CurrentValue, prefix));
            }
            else if (command.Name.Length > 50)
            {
                errors.Add(string.Format(Strings.manifest_command_name_too_long.CurrentValue, prefix));
            }

            if (command.Description is { Length: > 200 })
            {
                errors.Add(string.Format(Strings.manifest_command_desc_too_long.CurrentValue, prefix));
            }

            if (!TryParseReturnType(command.ReturnType, out var returnType))
            {
                errors.Add(string.Format(Strings.manifest_command_returntype_invalid.CurrentValue, prefix));
                continue;
            }

            if (command.Match is null)
            {
                errors.Add(string.Format(Strings.manifest_command_match_missing.CurrentValue, prefix));
                continue;
            }

            var match = ParseMatch(command.Match, prefix, errors, warnings);
            if (match is null)
            {
                continue;
            }

            var commandIconPath = ResolveIcon(command.Icon, pluginDirectory, string.Format(Strings.manifest_command_icon_label.CurrentValue, prefix), errors, warnings);

            HotkeyDefinition? hotkey = null;
            if (command.Hotkey is not null && !HotkeyGesture.TryParse(command.Hotkey, out hotkey, out var error))
            {
                errors.Add($"{prefix}.hotkey: {error}");
                continue;
            }

            commands.Add(new CommandDefinition
            {
                Id = command.Id,
                Hotkey = hotkey?.Normalized,
                Name = command.Name!,
                Description = command.Description,
                ReturnType = returnType,
                Match = match,
                IconPath = commandIconPath ?? pluginIconPath,
                Locales = command.Locales,
            });
        }

        if (errors.Count > 0)
        {
            return new ManifestLoadResult { Manifest = manifest, Errors = errors, Warnings = warnings };
        }

        var entryAssembly = Path.Combine(pluginDirectory, manifest.EntryAssembly!);
        if (!File.Exists(entryAssembly))
        {
            errors.Add(string.Format(Strings.manifest_entry_not_found.CurrentValue, manifest.EntryAssembly));
        }

        if (errors.Count > 0)
        {
            return new ManifestLoadResult { Manifest = manifest, Errors = errors, Warnings = warnings };
        }

        var descriptor = new PluginDescriptor
        {
            Manifest = manifest,
            Directory = pluginDirectory,
            EntryAssemblyPath = entryAssembly,
            IconPath = pluginIconPath,
            Commands = commands,
            Tags = tags,
        };

        return new ManifestLoadResult
        {
            Manifest = manifest,
            Descriptor = descriptor,
            Errors = errors,
            Warnings = warnings,
        };
    }

    /// <summary>
    /// 归一化语言键，校验名称、说明、插件标签和命令关键字。
    /// Normalize locale keys and validate names, descriptions, plugin tags and command keywords.
    /// </summary>
    private static Dictionary<string, LocalizedManifestText>? SanitizeLocales(
        Dictionary<string, LocalizedManifestText>? locales,
        string label,
        List<string> errors,
        List<string> warnings,
        bool isCommand)
    {
        if (locales is not { Count: > 0 })
        {
            return null;
        }

        var cleaned = new Dictionary<string, LocalizedManifestText>(StringComparer.OrdinalIgnoreCase);
        foreach (var (rawKey, text) in locales)
        {
            var key = ManifestLocalization.NormalizeKey(rawKey);
            if (key is null)
            {
                warnings.Add(string.Format(Strings.locale_key_invalid.CurrentValue, rawKey, label));
                continue;
            }

            if (cleaned.ContainsKey(key))
            {
                warnings.Add(string.Format(Strings.locale_duplicate.CurrentValue, key, label));
                continue;
            }

            var entry = new LocalizedManifestText();
            var entryLabel = $"{label}.{key}";
            var name = text?.Name?.Trim();
            if (!string.IsNullOrEmpty(name))
            {
                if (name.Length > 50)
                {
                    errors.Add(string.Format(Strings.locale_name_too_long.CurrentValue, entryLabel));
                }
                else
                {
                    entry.Name = name;
                }
            }

            var description = text?.Description?.Trim();
            if (!string.IsNullOrEmpty(description))
            {
                if (description.Length > 200)
                {
                    errors.Add(string.Format(Strings.locale_desc_too_long.CurrentValue, entryLabel));
                }
                else
                {
                    entry.Description = description;
                }
            }

            if (isCommand && text?.Keywords is { Count: > 0 })
            {
                var keywords = ParseKeywords(text.Keywords, entryLabel, warnings);
                if (keywords.Count > 0)
                    entry.Keywords = keywords;
            }
            else if (!isCommand && text?.Tags is { Count: > 0 })
            {
                var tags = ParseTags(text.Tags, warnings, entryLabel);
                if (tags.Count > 0)
                {
                    entry.Tags = tags;
                }
            }

            if (entry.Name is null && entry.Description is null && entry.Tags is null && entry.Keywords is null)
            {
                warnings.Add(string.Format(Strings.locale_empty.CurrentValue, entryLabel));
                continue;
            }

            cleaned[key] = entry;
        }

        return cleaned.Count == 0 ? null : cleaned;
    }

    private static List<string> ParseKeywords(List<string>? rawKeywords, string label, List<string> warnings)
    {
        if (rawKeywords is not { Count: > 0 })
            return [];

        var keywords = new List<string>(MaxKeywords);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var raw in rawKeywords)
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                warnings.Add(string.Format(Strings.manifest_keywords_empty.CurrentValue, label));
                continue;
            }

            var keyword = raw.Trim();
            if (!seen.Add(keyword))
                continue;
            if (keywords.Count == MaxKeywords)
            {
                warnings.Add(string.Format(Strings.manifest_keywords_limit.CurrentValue, label, MaxKeywords));
                break;
            }
            keywords.Add(keyword);
        }
        return keywords;
    }

    /// <summary>
    /// 清洗标签：去除首尾空白、忽略空标签与重复标签，并只保留前 5 个。
    /// Sanitizes tags by trimming, dropping blanks and duplicates, and keeping only the first five.
    /// </summary>
    private static List<string> ParseTags(List<string>? rawTags, List<string> warnings, string? label = null)
    {
        if (rawTags is not { Count: > 0 })
        {
            return [];
        }

        var tags = new List<string>(MaxTags);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var ignored = 0;
        foreach (var raw in rawTags)
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                warnings.Add(label is null
                    ? Strings.manifest_tags_empty.CurrentValue
                    : string.Format(Strings.locale_tags_empty.CurrentValue, label));
                continue;
            }

            var tag = raw.Trim();
            if (!seen.Add(tag))
            {
                continue;
            }

            if (tags.Count >= MaxTags)
            {
                ignored++;
                continue;
            }

            tags.Add(tag);
        }

        if (ignored > 0)
        {
            warnings.Add(label is null
                ? string.Format(Strings.manifest_tags_limit.CurrentValue, MaxTags, ignored)
                : string.Format(Strings.locale_tags_limit.CurrentValue, label, MaxTags, ignored));
        }

        return tags;
    }

    private static MatchRule? ParseMatch(
        CommandMatchManifest match,
        string prefix,
        List<string> errors,
        List<string> warnings)
    {
        if (match.InputTypes is null || match.InputTypes.Count == 0)
        {
            errors.Add(string.Format(Strings.manifest_input_empty.CurrentValue, prefix));
            return null;
        }

        var inputTypes = new List<InputType>();
        foreach (var value in match.InputTypes)
        {
            if (!TryParseInputType(value, out var inputType))
            {
                errors.Add(string.Format(Strings.manifest_input_unknown.CurrentValue, prefix, value));
                continue;
            }

            if (!inputTypes.Contains(inputType))
            {
                inputTypes.Add(inputType);
            }
        }

        if (inputTypes.Count == 0)
        {
            return null;
        }

        var keywords = ParseKeywords(match.Keywords, $"{prefix}.match", warnings);

        Regex? regex = null;
        if (!string.IsNullOrEmpty(match.Regex))
        {
            if (match.Regex.Length > 500)
            {
                errors.Add(string.Format(Strings.manifest_regex_too_long.CurrentValue, prefix));
            }
            else
            {
                try
                {
                    regex = CreateTextRegex(match.Regex);
                }
                catch (ArgumentException ex)
                {
                    errors.Add(string.Format(Strings.manifest_regex_invalid.CurrentValue, prefix, ex.Message));
                }
            }

            if (!inputTypes.Contains(InputType.Text))
            {
                warnings.Add(string.Format(Strings.manifest_regex_text_only.CurrentValue, prefix));
            }
        }

        var extensions = new List<string>();
        if (match.FileExtensions is { Count: > 0 })
        {
            if (!inputTypes.Contains(InputType.File))
            {
                warnings.Add(string.Format(Strings.manifest_fileext_only_file.CurrentValue, prefix));
            }
            else
            {
                foreach (var extension in match.FileExtensions)
                {
                    if (extension is null || !FileExtensionRegex().IsMatch(extension))
                    {
                        errors.Add(string.Format(Strings.manifest_fileext_invalid.CurrentValue, extension, prefix));
                        continue;
                    }

                    if (!extensions.Contains(extension, StringComparer.Ordinal))
                    {
                        extensions.Add(extension);
                    }
                }
            }
        }

        return new MatchRule
        {
            InputTypes = inputTypes,
            Keywords = keywords,
            Regex = regex,
            FileExtensions = extensions,
        };
    }

    /// <summary>
    /// 编译清单里的文本正则：优先使用不回溯引擎（线性时间，天然免疫灾难性回溯），
    /// 遇到它不支持的构造（反向引用、环视等）再退回普通引擎并保留 100 毫秒超时。
    /// Compiles a manifest text regex: the non-backtracking engine runs in linear time and is immune to catastrophic
    /// backtracking, so it is preferred; patterns using constructs it does not support (backreferences, lookarounds)
    /// fall back to the regular engine with the 100 ms timeout.
    /// </summary>
    private static Regex CreateTextRegex(string pattern)
    {
        try
        {
            return new Regex(
                pattern,
                RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
                TimeSpan.FromMilliseconds(100));
        }
        catch (NotSupportedException)
        {
            return new Regex(pattern, RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));
        }
    }

    private static string? ResolveIcon(
        string? relativePath,
        string pluginDirectory,
        string label,
        List<string> errors,
        List<string> warnings)
    {
        if (string.IsNullOrWhiteSpace(relativePath))
        {
            return null;
        }

        if (!TryResolveRelativePath(pluginDirectory, relativePath, out var fullPath, out var error))
        {
            errors.Add(string.Format(Strings.manifest_icon_path_invalid.CurrentValue, label, relativePath, error));
            return null;
        }

        if (!File.Exists(fullPath))
        {
            warnings.Add(string.Format(Strings.manifest_icon_missing.CurrentValue, label, relativePath));
            return null;
        }

        try
        {
            var length = new FileInfo(fullPath).Length;
            if (length > MaxIconBytes)
            {
                warnings.Add(string.Format(Strings.manifest_icon_too_large.CurrentValue, label, relativePath));
                return null;
            }
        }
        catch (IOException ex)
        {
            warnings.Add(string.Format(Strings.manifest_icon_unreadable.CurrentValue, label, relativePath, ex.Message));
            return null;
        }

        var extension = Path.GetExtension(fullPath);
        if (!SupportedIconExtensions.Contains(extension))
        {
            warnings.Add(string.Format(
                Strings.manifest_icon_unsupported.CurrentValue,
                label,
                relativePath,
                extension));
        }

        return fullPath;
    }

    /// <summary>
    /// 宿主能够渲染的图标扩展名。插件约定优先使用 SVG，PNG/ICO 继续支持。
    /// Icon extensions the host can render. Plugins are expected to prefer SVG; PNG/ICO stay supported.
    /// </summary>
    private static readonly HashSet<string> SupportedIconExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".svg",
        ".png",
        ".ico",
        ".jpg",
        ".jpeg",
        ".bmp",
        ".gif",
    };

    /// <summary>
    /// 判断相对路径是否位于插件目录内。
    /// Checks whether a relative path stays inside the plugin directory.
    /// </summary>
    /// <param name="root">
    /// 插件目录。
    /// Plugin directory.
    /// </param>
    /// <param name="relativePath">
    /// 相对路径。
    /// Relative path.
    /// </param>
    /// <param name="fullPath">
    /// 解析后的绝对路径。
    /// Resolved absolute path.
    /// </param>
    /// <param name="error">
    /// 错误原因。
    /// Error reason.
    /// </param>
    /// <returns>
    /// 路径合法时为 <see langword="true"/>。
    /// <see langword="true"/> when the path is valid.
    /// </returns>
    public static bool TryResolveRelativePath(string root, string relativePath, out string fullPath, out string error)
    {
        fullPath = string.Empty;
        error = string.Empty;

        if (string.IsNullOrWhiteSpace(relativePath))
        {
            error = Strings.manifest_path_empty.CurrentValue;
            return false;
        }

        if (Path.IsPathRooted(relativePath) ||
            relativePath.StartsWith(@"\\", StringComparison.Ordinal) ||
            relativePath.StartsWith("//", StringComparison.Ordinal))
        {
            error = Strings.manifest_path_absolute.CurrentValue;
            return false;
        }

        var normalized = relativePath.Replace('/', Path.DirectorySeparatorChar);
        var segments = normalized.Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries);
        if (segments.Any(static segment => segment == ".."))
        {
            error = Strings.manifest_path_dotdot.CurrentValue;
            return false;
        }

        var rootFull = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var candidate = Path.GetFullPath(Path.Combine(rootFull, normalized));
        if (!candidate.StartsWith(rootFull, StringComparison.OrdinalIgnoreCase))
        {
            error = Strings.manifest_path_outside.CurrentValue;
            return false;
        }

        fullPath = candidate;
        return true;
    }

    /// <summary>
    /// 把清单中的返回类型字符串转换为枚举。
    /// Converts a return type string from the manifest into an enum.
    /// </summary>
    /// <param name="value">
    /// 清单值。
    /// Manifest value.
    /// </param>
    /// <param name="returnType">
    /// 转换结果。
    /// Conversion result.
    /// </param>
    /// <returns>
    /// 值合法时为 <see langword="true"/>。
    /// <see langword="true"/> when the value is valid.
    /// </returns>
    public static bool TryParseReturnType(string? value, out CommandReturnType returnType)
    {
        switch (value)
        {
            case "ui":
                returnType = CommandReturnType.Ui;
                return true;
            case "action":
                returnType = CommandReturnType.Action;
                return true;
            case "results":
                returnType = CommandReturnType.Results;
                return true;
            default:
                returnType = default;
                return false;
        }
    }

    /// <summary>
    /// 把清单中的输入类型字符串转换为枚举。
    /// Converts an input type string from the manifest into an enum.
    /// </summary>
    /// <param name="value">
    /// 清单值。
    /// Manifest value.
    /// </param>
    /// <param name="inputType">
    /// 转换结果。
    /// Conversion result.
    /// </param>
    /// <returns>
    /// 值合法时为 <see langword="true"/>。
    /// <see langword="true"/> when the value is valid.
    /// </returns>
    public static bool TryParseInputType(string? value, out InputType inputType)
    {
        switch (value)
        {
            case "text":
                inputType = InputType.Text;
                return true;
            case "image":
                inputType = InputType.Image;
                return true;
            case "file":
                inputType = InputType.File;
                return true;
            default:
                inputType = default;
                return false;
        }
    }

    [GeneratedRegex(@"^[a-z0-9][a-z0-9-]{1,62}$", RegexOptions.CultureInvariant)]
    private static partial Regex PluginIdRegex();

    [GeneratedRegex(@"^[a-z0-9][a-z0-9-]{0,62}$", RegexOptions.CultureInvariant)]
    private static partial Regex CommandIdRegex();

    [GeneratedRegex(@"^[a-z0-9][a-z0-9+_-]*$", RegexOptions.CultureInvariant)]
    private static partial Regex FileExtensionRegex();
}
