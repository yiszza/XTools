using Microsoft.Extensions.Logging.Abstractions;
using XTools.Core.Plugins;

namespace XTools.Core.Tests;

/// <summary>每个用例独占一个配置目录，重启服务时保留磁盘状态。</summary>
internal sealed class TestProfile : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("xtools-tests-");

    public TestProfile()
    {
        Paths = new AppPaths(_root.FullName);
        Paths.EnsureCreated();
    }

    public AppPaths Paths { get; }

    public InstalledPluginsStore ReadInstalled()
    {
        var store = new InstalledPluginsStore(Paths.InstalledPluginsFile, Paths.PluginsDirectory, NullLogger.Instance);
        store.Load();
        return store;
    }

    public void Dispose() => _root.Delete(recursive: true);
}
