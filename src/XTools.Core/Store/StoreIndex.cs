using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using XTools.Contracts;
using XTools.Core.Manifest;

namespace XTools.Core.Store;

internal sealed record StoreIndex(int SchemaVersion, StoreVersion[] Plugins);
internal sealed record VersionIndex(int SchemaVersion, string Id, StoreVersion[] Versions);
internal sealed record FileIndex(int SchemaVersion, string Id, string Version, StoreFile[] Files);

public sealed record IndexedPlugin(string Root, string VersionsSha256, StoreVersion Release);

public sealed record StoreVersion
{
    public required string Id { get; init; }
    public required string Version { get; init; }
    public required string Name { get; init; }
    public string? Description { get; init; }
    public string? Author { get; init; }
    public string? MinHostVersion { get; init; }
    public string? ContractVersion { get; init; }
    public string? PublishedAt { get; init; }
    public string? Changelog { get; init; }
    public string[] Tags { get; init; } = [];
    public Dictionary<string, LocalizedManifestText>? Locales { get; init; }
    public CommandReturnType[] ReturnTypes { get; init; } = [];
    public StoreFile? Icon { get; init; }
    public StoreFile[] Readmes { get; init; } = [];
    public required string FilesSha256 { get; init; }
    public string? VersionsSha256 { get; init; }

    [JsonIgnore]
    public bool Compatible =>
        (string.IsNullOrEmpty(MinHostVersion) || SemVer.TryParse(MinHostVersion, out var host) && host.CompareTo(AppInfo.HostSemVer) <= 0) &&
        (string.IsNullOrEmpty(ContractVersion) || SemVer.TryParse(ContractVersion, out var contract) &&
            contract.Major == Contracts.ContractVersion.Major);

    internal SemVer Validate()
    {
        if (string.IsNullOrEmpty(Id) || !Regex.IsMatch(Id, @"\A[a-z0-9][a-z0-9-]{1,62}\z") ||
            !SemVer.TryParse(Version, out var parsed) || Version.Trim() != Version || string.IsNullOrWhiteSpace(Name) ||
            Locales?.Values.Any(value => value is null) == true || Tags is null || Readmes is null || ReturnTypes is null || !StoreFile.IsHash(FilesSha256))
            throw new InvalidDataException("index.json");
        StoreFile.ValidatePath(Id);
        Icon?.Validate();
        foreach (var file in Readmes)
        {
            if (file is null || file.Path is null || file.Path.Contains('/') ||
                !file.Path.StartsWith("readme", StringComparison.OrdinalIgnoreCase) ||
                !file.Path.EndsWith(".md", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("README.md");
            file.Validate();
        }
        return parsed;
    }
}

public sealed record StoreFile(string Path, long Size, string Sha256)
{
    internal static bool IsHash(string? value) => value is { Length: 64 } && value.All(char.IsAsciiHexDigit);

    internal void Validate()
    {
        ValidatePath(Path);
        if (Size is < 0 or > 2L * 1024 * 1024 * 1024 || !IsHash(Sha256))
            throw new InvalidDataException($"files.json ({Path})");
    }

    internal static void ValidatePath(string path)
    {
        if (string.IsNullOrEmpty(path) || path.Length > 1024)
            throw new InvalidDataException("files.json");
        foreach (var part in path.Split('/'))
        {
            if (part.Length is 0 or > 255 || part.EndsWith('.') || part.EndsWith(' ') ||
                part.IndexOfAny(System.IO.Path.GetInvalidFileNameChars()) >= 0 ||
                part.Contains('\\') || part.Contains(':') ||
                Regex.IsMatch(part, @"^(?:\.git|con|prn|aux|nul|com[0-9¹²³]|lpt[0-9¹²³]) *(?:\.|$)",
                    RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
                throw new InvalidDataException($"files.json ({path})");
        }
    }
}
