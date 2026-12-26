using System.Text.Json;
using System.Text.Json.Serialization;
using XTools.Localization;

namespace XTools.Core.Manifest;

/// <summary>
/// 从插件目录读取并校验 <c>plugin.json</c>。
/// Reads and validates <c>plugin.json</c> from a plugin directory.
/// </summary>
public static class ManifestLoader
{
    /// <summary>
    /// 清单文件名。
    /// Manifest file name.
    /// </summary>
    public const string ManifestFileName = "plugin.json";

    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNameCaseInsensitive = false,
        ReadCommentHandling = JsonCommentHandling.Disallow,
        AllowTrailingCommas = false,
        NumberHandling = JsonNumberHandling.Strict,
        WriteIndented = true,
    };

    /// <summary>
    /// 加载插件清单。
    /// Loads a plugin manifest.
    /// </summary>
    /// <param name="pluginDirectory">
    /// 插件目录绝对路径。
    /// Absolute path to the plugin directory.
    /// </param>
    /// <param name="hostVersion">
    /// 宿主版本。
    /// Host version.
    /// </param>
    /// <returns>
    /// 加载结果。
    /// The load result.
    /// </returns>
    public static ManifestLoadResult Load(string pluginDirectory, SemVer hostVersion)
    {
        if (!Directory.Exists(pluginDirectory))
        {
            return new ManifestLoadResult { Errors = [string.Format(Strings.manifest_dir_missing.CurrentValue, pluginDirectory)] };
        }

        var manifestPath = Path.Combine(pluginDirectory, ManifestFileName);
        if (!File.Exists(manifestPath))
        {
            return new ManifestLoadResult { Errors = new[] { Strings.manifest_missing_file.CurrentValue } };
        }

        try
        {
            var length = new FileInfo(manifestPath).Length;
            if (length > ManifestValidator.MaxManifestBytes)
            {
                return new ManifestLoadResult { Errors = new[] { Strings.manifest_too_large.CurrentValue } };
            }

            if (length == 0)
            {
                return new ManifestLoadResult { Errors = new[] { Strings.manifest_empty.CurrentValue } };
            }
        }
        catch (IOException ex)
        {
            return new ManifestLoadResult { Errors = [string.Format(Strings.manifest_unreadable.CurrentValue, ex.Message)] };
        }

        string text;
        try
        {
            text = File.ReadAllText(manifestPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new ManifestLoadResult { Errors = [string.Format(Strings.manifest_unreadable.CurrentValue, ex.Message)] };
        }

        PluginManifest? manifest;
        try
        {
            manifest = JsonSerializer.Deserialize<PluginManifest>(text, SerializerOptions);
        }
        catch (JsonException ex)
        {
            var location = ex.LineNumber is null
                ? string.Empty
                : string.Format(Strings.manifest_line_suffix.CurrentValue, ex.LineNumber + 1);
            return new ManifestLoadResult { Errors = [string.Format(Strings.manifest_json_failed.CurrentValue, location, ex.Message)] };
        }

        if (manifest is null)
        {
            return new ManifestLoadResult { Errors = new[] { Strings.manifest_not_object.CurrentValue } };
        }

        return ManifestValidator.Validate(manifest, pluginDirectory, hostVersion);
    }
}
