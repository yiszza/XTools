using System.Reflection;
using System.Runtime.Loader;
using XTools.Contracts;
using XTools.Localization;

namespace XTools.Core.Plugins;

/// <summary>
/// 可回收的插件加载上下文。依赖从插件目录解析；宿主已有的程序集（包括 XTools.Contracts）
/// 由插件仅编译引用，运行时在插件目录找不到时回落到默认加载上下文。
/// Collectible load context for a plugin. Dependencies resolve from the plugin directory;
/// host-owned assemblies, including XTools.Contracts, are compile-only references in plugins and
/// fall back to the default load context at runtime when absent from the plugin directory.
/// </summary>
public sealed class PluginLoadContext : AssemblyLoadContext
{
    private readonly AssemblyDependencyResolver? _resolver;
    private readonly string _pluginDirectory;
    private readonly string _nativeDirectory;

    /// <summary>
    /// 创建插件加载上下文。
    /// Creates a plugin load context.
    /// </summary>
    /// <param name="entryAssemblyPath">
    /// 入口程序集绝对路径。
    /// Absolute path to the entry assembly.
    /// </param>
    public PluginLoadContext(string entryAssemblyPath)
        : base($"XTools.Plugin:{Path.GetFileNameWithoutExtension(entryAssemblyPath)}:{Guid.NewGuid():N}", isCollectible: true)
    {
        _pluginDirectory = Path.GetDirectoryName(entryAssemblyPath) ?? AppContext.BaseDirectory;
        _nativeDirectory = Path.Combine(_pluginDirectory, "runtimes", "win-x64", "native");

        try
        {
            _resolver = new AssemblyDependencyResolver(entryAssemblyPath);
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException)
        {
            // 没有 .deps.json 或格式异常时退化为按文件名探测。
            // Fall back to file-name probing when .deps.json is missing or malformed.
            _resolver = null;
        }
    }

    /// <inheritdoc />
    protected override Assembly? Load(AssemblyName assemblyName)
    {
        if (assemblyName.Name is null)
        {
            return null;
        }

        if (assemblyName.Version is { } requested && CheckReference(assemblyName.Name, requested) is { } error)
            throw new FileLoadException(error);

        if (IsHostSharedAssembly(assemblyName.Name))
        {
            try { return AssemblyLoadContext.Default.LoadFromAssemblyName(assemblyName); }
            catch (FileNotFoundException) { return null; }
        }

        var path = _resolver?.ResolveAssemblyToPath(assemblyName);
        if (path is not null && File.Exists(path))
        {
            return LoadManagedAssemblyFromPath(path);
        }

        var local = Path.Combine(_pluginDirectory, assemblyName.Name + ".dll");
        return File.Exists(local) ? LoadManagedAssemblyFromPath(local) : null;
    }

    private static readonly Version ContractAssemblyVersion = typeof(IPlugin).Assembly.GetName().Version!;
    private static readonly Version UiAssemblyVersion = typeof(AwAUI.UI.Node).Assembly.GetName().Version!;

    // Both types appear in public signatures. Validate the actual assembly references independently
    // of plugin.json, including references requested later by private dependencies.
    internal static string? CheckReference(string name, Version requested)
    {
        if (name.Equals("XTools.Contracts", StringComparison.OrdinalIgnoreCase))
        {
            if (requested.Major != ContractAssemblyVersion.Major || requested > ContractAssemblyVersion)
                return string.Format(Strings.plugin_reference_mismatch.CurrentValue, name, requested, ContractAssemblyVersion);
        }
        else if (name.Equals("AwAUI.UI", StringComparison.OrdinalIgnoreCase) && requested > UiAssemblyVersion)
        {
            return string.Format(Strings.plugin_reference_mismatch.CurrentValue, name, requested, UiAssemblyVersion);
        }

        return null;
    }

    internal static bool IsHostSharedAssembly(string? name) =>
        name is not null && (name.Equals("XTools.Contracts", StringComparison.OrdinalIgnoreCase)
            || name.StartsWith("AwAUI", StringComparison.OrdinalIgnoreCase)
            || name.StartsWith("AwA.Arc", StringComparison.OrdinalIgnoreCase));

    // 托管依赖也必须从内存加载：LoadFromAssemblyPath 会映射并锁定 DLL，
    // 即使加载上下文可回收，卸载后也要等 GC 完成才能删除插件目录。
    // Managed dependencies must also be loaded from memory: LoadFromAssemblyPath maps and locks the DLL,
    // so even with a collectible load context the plugin directory cannot be deleted until GC completes after unload.
    private Assembly LoadManagedAssemblyFromPath(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        var pdbPath = Path.ChangeExtension(path, ".pdb");
        if (File.Exists(pdbPath))
        {
            using var pdbStream = new FileStream(pdbPath, FileMode.Open, FileAccess.Read, FileShare.Read);
            return LoadFromStream(stream, pdbStream);
        }

        return LoadFromStream(stream);
    }

    /// <inheritdoc />
    protected override IntPtr LoadUnmanagedDll(string unmanagedDllName)
    {
        var path = _resolver?.ResolveUnmanagedDllToPath(unmanagedDllName);
        if (path is not null && File.Exists(path))
        {
            return LoadUnmanagedDllFromPath(path);
        }

        foreach (var directory in new[] { _pluginDirectory, _nativeDirectory })
        {
            foreach (var candidate in new[] { unmanagedDllName, unmanagedDllName + ".dll" })
            {
                var local = Path.Combine(directory, candidate);
                if (File.Exists(local))
                {
                    return LoadUnmanagedDllFromPath(local);
                }
            }
        }

        return IntPtr.Zero;
    }
}