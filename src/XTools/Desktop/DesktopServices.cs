using AwAUI.Platform;
using AwAUI.Threading;
using XTools.Contracts;
using XTools.Core.Settings;
using XTools.Localization;

namespace XTools.Desktop;

internal sealed class DesktopDispatcher(IDispatcher dispatcher) : IUiDispatcher
{
    public bool CheckAccess() => dispatcher.CheckAccess();
    public void Post(Action action) => dispatcher.Post(action);
    public Task InvokeAsync(Action action)
    {
        if (CheckAccess())
        {
            action();
            return Task.CompletedTask;
        }

        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Post(() =>
        {
            try { action(); completion.SetResult(); }
            catch (Exception e) { completion.SetException(e); }
        });
        return completion.Task;
    }
}
