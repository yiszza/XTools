using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Security.Cryptography;
using XTools.Core.Manifest;
using XTools.Localization;

namespace XTools.Core.Plugins;

/// <summary>读取、校验和复制磁盘上的插件包，不创建插件实例。</summary>
internal static class PluginPackage
{
    internal static ManifestLoadResult ReadInstallCandidate(string directory)
    {
        var result = ManifestLoader.Load(directory, AppInfo.HostSemVer);
        if (result.Descriptor is not { } descriptor) return result;

        try
        {
            using var file = File.OpenRead(descriptor.EntryAssemblyPath);
            using var pe = new PEReader(file);
            if (!pe.HasMetadata) throw new BadImageFormatException();
            var metadata = pe.GetMetadataReader();
            if (!metadata.IsAssembly) throw new BadImageFormatException();
            foreach (var handle in metadata.AssemblyReferences)
            {
                var reference = metadata.GetAssemblyReference(handle);
                var name = metadata.GetString(reference.Name);
                if (PluginLoadContext.CheckReference(name, reference.Version) is { } error)
                    return new ManifestLoadResult { Errors = [error] };
            }
        }
        catch (Exception ex) when (ex is BadImageFormatException or IOException or UnauthorizedAccessException)
        {
            return new ManifestLoadResult
            {
                Errors = [string.Format(Strings.manifest_entry_path_invalid.CurrentValue, descriptor.Manifest.EntryAssembly, ex.Message)],
            };
        }

        return result;
    }

    internal static void CopyDirectory(string source, string target)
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

    internal static string? ComputeFileHash(string path)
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
}
