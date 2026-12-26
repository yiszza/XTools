using XTools.Contracts;

namespace XTools.Builtin.Tests;

internal sealed class HandlerContext : IPluginContext, IUiDispatcher
{
    public string PluginId => "builtin";
    public string PluginDirectory => string.Empty;
    public string DataDirectory => string.Empty;
    public IPluginStorage Storage => throw new NotSupportedException();
    public IPluginLogger Log => throw new NotSupportedException();
    public Version HostVersion => new(1, 0);
    public IUiDispatcher Dispatcher => this;
    public int InvocationCount { get; private set; }

    public CommandContext For(string id) => new()
    {
        Plugin = this,
        CommandId = id,
        CancellationToken = CancellationToken.None,
        Dispatcher = this,
    };

    public bool CheckAccess() => true;
    public void Post(Action action) => action();

    public Task InvokeAsync(Action action)
    {
        InvocationCount++;
        action();
        return Task.CompletedTask;
    }
}
