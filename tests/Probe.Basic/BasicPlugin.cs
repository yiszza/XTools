using XTools.Contracts;

namespace Probe.Basic;

/// <summary>
/// 最小探针插件，不引用任何 Avalonia 界面类型。
/// A minimal probe plugin that references no Avalonia UI types.
/// </summary>
public sealed class BasicPlugin : IPlugin
{
    public Task InitializeAsync(IPluginContext context, CancellationToken cancellationToken) => Task.CompletedTask;

    public IReadOnlyDictionary<string, ICommandHandler> GetHandlers() =>
        new Dictionary<string, ICommandHandler>(StringComparer.Ordinal) { ["run"] = new Handler() };

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private sealed class Handler : IActionCommandHandler
    {
        public Task<CommandAction> ExecuteAsync(CommandContext context, LauncherInput input) =>
            Task.FromResult<CommandAction>(new CommandAction.Hide());
    }
}
