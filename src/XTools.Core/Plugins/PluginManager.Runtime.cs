using Microsoft.Extensions.Logging;
using XTools.Contracts;
using XTools.Core.Manifest;

namespace XTools.Core.Plugins;

public sealed partial class PluginManager
{
    /// <summary>
    /// 注册内置扩展。内置扩展不经过可回收加载上下文，但走同一条命令索引与调用流程。
    /// Registers a built-in plugin. Built-ins skip the collectible load context but share the same command index and invocation flow.
    /// </summary>
    /// <param name="descriptor">
    /// 清单描述。
    /// Manifest descriptor.
    /// </param>
    /// <param name="plugin">
    /// 插件实例。
    /// Plugin instance.
    /// </param>
    /// <param name="cancellationToken">
    /// 取消标记。
    /// Cancellation token.
    /// </param>
    /// <returns>
    /// 表示注册完成的任务。
    /// A task representing registration.
    /// </returns>
    public async Task RegisterBuiltinAsync(
        PluginDescriptor descriptor,
        IPlugin plugin,
        CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_runtimes.ContainsKey(descriptor.Id))
            {
                return;
            }

            var runtime = await _lifecycle.LoadBuiltinAsync(descriptor, plugin, cancellationToken).ConfigureAwait(false);
            if (runtime is null) return;

            _runtimes[descriptor.Id] = runtime;
            RebuildIndex();
            _logger.LogInformation("内置扩展 {PluginId} 已注册，命令数 {Count}。", descriptor.Id, runtime.Entries.Count);
        }
        finally
        {
            _gate.Release();
        }

        RaiseCommandsChanged();
    }
}
