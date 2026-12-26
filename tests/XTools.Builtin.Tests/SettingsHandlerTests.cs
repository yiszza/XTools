using XTools.Contracts;
using Xunit;

namespace XTools.Builtin.Tests;

public sealed class SettingsHandlerTests
{
    [Fact]
    public async Task ExecuteAsyncDispatchesOpenSettingsToUiThread()
    {
        var invokedOnDispatcher = false;
        var dispatcher = new RecordingDispatcher();
        var handler = new SettingsHandler(() => invokedOnDispatcher = dispatcher.IsDispatching);
        var context = new CommandContext
        {
            Plugin = new FakePluginContext(),
            CommandId = "settings",
            CancellationToken = CancellationToken.None,
            Dispatcher = dispatcher,
        };

        var action = await handler.ExecuteAsync(context, LauncherInput.FromText(string.Empty));

        Assert.IsType<CommandAction.Hide>(action);
        Assert.Equal(1, dispatcher.InvokeCount);
        Assert.True(invokedOnDispatcher);
    }

    private sealed class RecordingDispatcher : IUiDispatcher
    {
        public int InvokeCount { get; private set; }

        public bool IsDispatching { get; private set; }

        public bool CheckAccess() => IsDispatching;

        public void Post(Action action) => action();

        public Task InvokeAsync(Action action)
        {
            InvokeCount++;
            IsDispatching = true;
            try
            {
                action();
            }
            finally
            {
                IsDispatching = false;
            }

            return Task.CompletedTask;
        }
    }

    private sealed class FakePluginContext : IPluginContext
    {
        public string PluginId => "builtin";

        public string PluginDirectory => string.Empty;

        public string DataDirectory => string.Empty;

        public IPluginStorage Storage => throw new NotSupportedException();

        public IPluginLogger Log => throw new NotSupportedException();

        public Version HostVersion => new(1, 0);
    }
}
