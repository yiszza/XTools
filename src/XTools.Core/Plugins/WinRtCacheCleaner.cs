using System.Collections;
using System.Reflection;
using System.Runtime.Loader;

namespace XTools.Core.Plugins;

/// <summary>
/// 清理 WinRT（CsWinRT）静态缓存中来自可回收插件程序集的委托。
/// Removes delegates from the WinRT (CsWinRT) static cache that originate in collectible plugin assemblies.
/// </summary>
/// <remarks>
/// CsWinRT 会为包含 WinRT 投影类型的程序集生成 <c>GlobalVtableLookup</c> 辅助类型，
/// 并把查找方法登记到 <c>WinRT.ComWrappersSupport</c> 等类型的静态列表中。这些列表位于
/// 默认加载上下文，会让插件程序集无法被 <see cref="System.Runtime.Loader.AssemblyLoadContext.Unload"/> 回收。
/// 这里在卸载时按程序集精确移除对应条目，其余插件的条目保持不变。
/// CsWinRT generates a <c>GlobalVtableLookup</c> helper type for assemblies with WinRT projected types
/// and registers its lookup method in static lists on types such as <c>WinRT.ComWrappersSupport</c>. These lists live in
/// the default load context and keep plugin assemblies from being collected by <see cref="System.Runtime.Loader.AssemblyLoadContext.Unload"/>.
/// On unload, only the entries belonging to the target assembly are removed; entries for other plugins stay intact.
/// </remarks>
internal static class WinRtCacheCleaner
{
    private const string WinRtAssemblyName = "WinRT.Runtime";

    private static readonly string[] CandidateTypeNames =
    [
        "WinRT.ComWrappersSupport",
        "WinRT.TypeExtensions",
    ];

    /// <summary>
    /// 从 WinRT 静态缓存中移除指定插件程序集登记的委托。
    /// Removes delegates registered by a plugin assembly from the WinRT static cache.
    /// </summary>
    /// <param name="pluginAssembly">
    /// 即将卸载的插件程序集。
    /// Plugin assembly about to be unloaded.
    /// </param>
    /// <returns>
    /// 移除的条目数量。
    /// Number of entries removed.
    /// </returns>
    public static int ReleaseDelegatesFrom(Assembly? pluginAssembly)
    {
        if (pluginAssembly is null || AssemblyLoadContext.GetLoadContext(pluginAssembly) is not { IsCollectible: true } context)
        {
            return 0;
        }

        // 只有 WinRT 已经加载时才需要清理，避免在纯控制台环境里额外加载程序集。
        // Clean up only when WinRT is already loaded, avoiding extra assembly loads in a pure console environment.
        var winrtLoaded = AppDomain.CurrentDomain.GetAssemblies().Any(
            assembly => string.Equals(assembly.GetName().Name, WinRtAssemblyName, StringComparison.OrdinalIgnoreCase));
        if (!winrtLoaded)
        {
            return 0;
        }

        var removed = 0;
        foreach (var typeName in CandidateTypeNames)
        {
            var type = Type.GetType($"{typeName}, {WinRtAssemblyName}", throwOnError: false);
            if (type is null)
            {
                continue;
            }

            foreach (var field in type.GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic))
            {
                if (!field.FieldType.IsGenericType ||
                    field.FieldType.GetGenericTypeDefinition() != typeof(List<>))
                {
                    continue;
                }

                if (field.GetValue(null) is not IList list)
                {
                    continue;
                }

                lock (list.SyncRoot)
                {
                    for (var index = list.Count - 1; index >= 0; index--)
                    {
                        if (list[index] is Delegate callback &&
                            AssemblyLoadContext.GetLoadContext(callback.Method.Module.Assembly) == context)
                        {
                            list.RemoveAt(index);
                            removed++;
                        }
                    }
                }
            }
        }

        return removed;
    }
}
