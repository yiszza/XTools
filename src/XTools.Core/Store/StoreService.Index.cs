using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using XTools.Core.Plugins;
using XTools.Localization;

namespace XTools.Core.Store;

public sealed partial class StoreService
{
    private static readonly HttpClient SharedClient = new(new SocketsHttpHandler
    {
        AllowAutoRedirect = false,
        UseCookies = false,
        MaxConnectionsPerServer = 6,
        PooledConnectionLifetime = TimeSpan.FromMinutes(5),
        AutomaticDecompression = DecompressionMethods.All,
    });

    internal HttpClient Client { get; init; } = SharedClient;
    private static readonly JsonSerializerOptions IndexJson = new(JsonFiles.Options)
    {
        Converters = { new JsonStringEnumConverter() },
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
    };

    // An explicit index URL also supports non-default branches and static HTTPS mirrors.
    private static string? IndexRoot(string location)
    {
        if (Directory.Exists(location))
            return File.Exists(Path.Combine(location, "index.json")) ? Path.GetFullPath(location) : null;
        if (!Uri.TryCreate(location, UriKind.Absolute, out var url) || url.Scheme != Uri.UriSchemeHttps ||
            url.UserInfo.Length != 0 || url.Query.Length != 0 || url.Fragment.Length != 0)
            return null;
        if (url.AbsolutePath.EndsWith("/index.json", StringComparison.Ordinal))
            return new Uri(url, ".").AbsoluteUri;
        if (url.Host == "github.com" && url.IsDefaultPort &&
            Regex.IsMatch(url.AbsolutePath, @"^/[\w.-]+/[\w.-]+/?$"))
        {
            var repo = url.AbsolutePath.TrimEnd('/');
            if (repo.EndsWith(".git", StringComparison.OrdinalIgnoreCase))
                repo = repo[..^4];
            return $"https://raw.githubusercontent.com{repo}/HEAD/";
        }
        return null;
    }

    private async Task<StoreCatalog?> ReadIndexedCatalogAsync(string location, CancellationToken token)
    {
        var root = IndexRoot(location);
        if (root is null)
            return null;

        StoreIndex index;
        try
        {
            index = await ReadIndexAsync<StoreIndex>(root, "index.json", null, token).ConfigureAwait(false);
        }
        catch (HttpRequestException ex) when (ex.StatusCode == HttpStatusCode.NotFound &&
            location.EndsWith(".git", StringComparison.OrdinalIgnoreCase))
        {
            return null; // Explicit legacy Git URL.
        }

        if (index.SchemaVersion != 1 || index.Plugins is null)
            throw new InvalidDataException("index.json");

        var catalog = new StoreCatalog { Location = location, SyncedAt = DateTimeOffset.Now, IsIndexed = true };
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var entry in index.Plugins)
        {
            token.ThrowIfCancellationRequested();
            if (entry is null || !StoreFile.IsHash(entry.VersionsSha256) || !seen.Add(entry.Id))
                throw new InvalidDataException("index.json");
            entry.Validate();
            var source = new IndexedPlugin(root, entry.VersionsSha256!, entry);
            var release = entry;
            if (!entry.Compatible)
            {
                var versions = await GetVersionsAsync(source, token).ConfigureAwait(false);
                release = versions.FirstOrDefault(v => v.Compatible);
                if (release is null)
                {
                    catalog.Warnings.Add($"{entry.Id} · {Strings.store_incompatible.CurrentValue}");
                    continue;
                }
            }

            catalog.Plugins.Add(new StorePluginInfo
            {
                Id = release.Id, Name = release.Name, Version = release.Version,
                Author = release.Author, Description = release.Description, Tags = release.Tags,
                Locales = release.Locales, ReturnTypes = release.ReturnTypes,
                Index = source with { Release = release },
                FolderPath = Path.Combine(_paths.StoreDirectory, "assets", release.FilesSha256),
            });
        }
        return catalog;
    }

    public async Task<IReadOnlyList<StoreVersion>> GetVersionsAsync(IndexedPlugin source, CancellationToken token = default)
    {
        var id = source.Release.Id;
        var index = await ReadIndexAsync<VersionIndex>(source.Root, $"plugins/{id}/versions.json",
            source.VersionsSha256, token).ConfigureAwait(false);
        if (index.SchemaVersion != 1 || index.Id != id || index.Versions is null ||
            index.Versions.Any(v => v is null || v.Id != id) ||
            !index.Versions.Any(v => v.Version == source.Release.Version && v.FilesSha256 == source.Release.FilesSha256))
            throw new InvalidDataException("versions.json");
        var versions = new SortedDictionary<SemVer, StoreVersion>();
        foreach (var version in index.Versions)
            if (!versions.TryAdd(version.Validate(), version))
                throw new InvalidDataException("versions.json");
        return versions.Values.Reverse().ToArray();
    }

    private async Task<T> ReadIndexAsync<T>(string root, string path, string? hash, CancellationToken token)
    {
        using var bytes = new MemoryStream();
        await ReadAsync(root, path, bytes, 8 * 1024 * 1024, token).ConfigureAwait(false);
        if (hash is not null && !Matches(SHA256.HashData(bytes.GetBuffer().AsSpan(0, (int)bytes.Length)), hash))
            throw VerificationFailed(path);
        bytes.Position = 0;
        return JsonSerializer.Deserialize<T>(bytes, IndexJson) ?? throw new InvalidDataException(path);
    }

    private static bool Matches(byte[] hash, string expected) =>
        Convert.ToHexString(hash).Equals(expected, StringComparison.OrdinalIgnoreCase);

    private static InvalidDataException VerificationFailed(string path) =>
        new(string.Format(Strings.store_verification_failed.CurrentValue, path));

    private async Task ReadAsync(string root, string path, Stream destination, long limit, CancellationToken token)
    {
        StoreFile.ValidatePath(path);
        if (Path.IsPathFullyQualified(root))
        {
            await using var local = File.OpenRead(Path.Combine(root, path));
            await CopyLimitedAsync(local, destination, limit, path, token).ConfigureAwait(false);
            return;
        }

        var url = new Uri(new Uri(root), string.Join("/", path.Split('/').Select(Uri.EscapeDataString)));
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromMinutes(3));
        var ct = timeout.Token;
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                await using var input = await Client.GetStreamAsync(url, ct).ConfigureAwait(false);
                await CopyLimitedAsync(input, destination, limit, path, ct).ConfigureAwait(false);
                return;
            }
            catch (Exception ex) when (attempt < 2 && ex is HttpIOException or
                HttpRequestException { StatusCode: null or HttpStatusCode.RequestTimeout or
                    HttpStatusCode.BadGateway or HttpStatusCode.ServiceUnavailable or HttpStatusCode.GatewayTimeout })
            {
                destination.SetLength(0);
                destination.Position = 0;
                await Task.Delay(250 << attempt, ct).ConfigureAwait(false);
            }
        }
    }

    private static async Task CopyLimitedAsync(Stream input, Stream destination, long limit, string path, CancellationToken ct)
    {
        var buffer = new byte[81920];
        int count;
        while ((count = await input.ReadAsync(buffer, ct).ConfigureAwait(false)) != 0)
        {
            limit -= count;
            if (limit < 0)
                throw VerificationFailed(path);
            await destination.WriteAsync(buffer.AsMemory(0, count), ct).ConfigureAwait(false);
        }
    }
}
