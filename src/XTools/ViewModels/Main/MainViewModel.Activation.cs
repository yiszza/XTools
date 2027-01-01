using XTools.Contracts;
using XTools.Core.Search;
using XTools.Localization;
using XTools.Platform;

namespace XTools.ViewModels;

public sealed partial class MainViewModel
{
    private long? _lastActivation;

    /// <summary>
    /// 界面命令被激活。
    /// Raised when a UI command is activated.
    /// </summary>
    public event EventHandler<UiCommandRequestedEventArgs>? UiCommandRequested;

    /// <summary>
    /// 激活命令条中的入口。
    /// Activates an entry in the command strip.
    /// </summary>
    /// <param name="item">
    /// 入口。
    /// Entry.
    /// </param>
    /// <returns>
    /// 表示激活完成的任务。
    /// A task that represents the activation.
    /// </returns>
    public async Task ActivateCommandAsync(CommandStripItemViewModel item)
    {
        if (!_commandsCurrent || !TopItems.Contains(item) || !TryBeginActivation())
        {
            return;
        }

        await ActivateEntryAsync(item.Entry).ConfigureAwait(true);
    }

    /// <summary>
    /// 激活结果行。
    /// Activates a result row.
    /// </summary>
    /// <param name="row">
    /// 结果行。
    /// Result row.
    /// </param>
    /// <returns>
    /// 表示激活完成的任务。
    /// A task that represents the activation.
    /// </returns>
    public async Task ActivateRowAsync(ResultRowViewModel row)
    {
        var index = ResultRows.IndexOf(row);
        if (!_resultsCurrent || index < 0 || !TryBeginActivation())
        {
            return;
        }

        if (row.IsMoreRow)
        {
            _expandedGroups.Add(row.GroupEntry.Key);
            BuildRows(_lastGroups);
            // The first newly revealed result takes the place of the expansion row.
            SelectedRow = ResultRows[index];
            return;
        }

        await ActivateResultAsync(row.GroupEntry, row.ItemId).ConfigureAwait(true);
    }

    /// <summary>
    /// 激活顶部行当前选中项（命令或应用）。
    /// Activates the current selection in the top row (a command or an app).
    /// </summary>
    /// <returns>
    /// 表示激活完成的任务。
    /// A task that represents the activation.
    /// </returns>
    public Task ActivateTopSelectionAsync() => SelectedTopItem switch
    {
        QuickAppItemViewModel app => ActivateQuickAppAsync(app),
        CommandStripItemViewModel command => ActivateCommandAsync(command),
        _ => Task.CompletedTask,
    };

    /// <summary>
    /// 激活应用快捷行中的一项。
    /// Activates an item in the quick app row.
    /// </summary>
    /// <param name="item">
    /// 应用项。
    /// App item.
    /// </param>
    /// <returns>
    /// 表示激活完成的任务。
    /// A task that represents the activation.
    /// </returns>
    public async Task ActivateQuickAppAsync(QuickAppItemViewModel item)
    {
        if (!_resultsCurrent || !TopItems.Contains(item) || !TryBeginActivation())
        {
            return;
        }

        await ActivateResultAsync(item.Entry, item.ItemId).ConfigureAwait(true);
    }

    /// <summary>按命令入口直接激活命令（供快捷键、外部入口与诊断调用）。</summary>
    public Task ActivateCommandAsync(CommandEntry entry) => ActivateEntryAsync(entry);

    internal Task ActivateHotkeyAsync(CommandEntry entry)
    {
        if (entry.ReturnType == CommandReturnType.Results)
        {
            InvalidateSearch();
            ApplyInput(LauncherInput.FromText(entry.Match.Keywords.FirstOrDefault() ?? entry.Name));
            return RefreshAsync(entry);
        }

        return ActivateEntryAsync(entry, LauncherInput.FromText(string.Empty), isHotkey: true);
    }

    private Task ActivateEntryAsync(CommandEntry entry) => ActivateEntryAsync(entry, BuildInput());

    private Task ActivateEntryAsync(CommandEntry entry, LauncherInput input, bool isHotkey = false)
    {
        if (entry.ReturnType == CommandReturnType.Ui)
        {
            UiCommandRequested?.Invoke(this, new UiCommandRequestedEventArgs(entry, input));
            return Task.CompletedTask;
        }

        return RunCommandAsync(entry, () =>
            _plugins.ExecuteActionAsync(entry, input, _dispatcher, CancellationToken.None, isHotkey),
            preserveLauncher: isHotkey && entry.Handler is IActionCommandHandler { PreserveLauncherOnHotkey: true });
    }

    private Task ActivateResultAsync(CommandEntry entry, string itemId) =>
        RunCommandAsync(entry, () =>
            _plugins.ActivateResultAsync(entry, _lastInput, itemId, _dispatcher, CancellationToken.None),
            appLaunchPath: entry is { PluginId: "builtin", CommandId: "apps" } ? itemId : null);

    private async Task RunCommandAsync(CommandEntry entry, Func<Task<CommandAction>> invoke,
        bool preserveLauncher = false, string? appLaunchPath = null)
    {
        try
        {
            var action = await invoke().ConfigureAwait(true);
            // The built-in app handler returns Hide only after Process.Start succeeds.
            if (action is CommandAction.Hide && !string.IsNullOrEmpty(appLaunchPath))
                _usage.Record(AppShortcut.KeyFor(appLaunchPath));
            _usage.Record(entry.Key);
            if (Actions is { } actions)
            {
                await actions.ApplyActionAsync(action).ConfigureAwait(true);
            }

            if (!preserveLauncher && action is (CommandAction.KeepOpen or CommandAction.CopyText))
                await RefreshAsync().ConfigureAwait(true);
        }
        catch (Exception)
        {
            ShowPluginError(entry);
        }
    }

    private bool TryBeginActivation()
    {
        var now = Environment.TickCount64;
        if (_lastActivation is { } previous && now - previous < 250)
        {
            return false;
        }

        _lastActivation = now;
        return true;
    }

    private void ShowPluginError(CommandEntry entry) =>
        Actions?.ShowToast(new(string.Format(Strings.toast_plugin_error.CurrentValue, entry.PluginName), ToastSeverity.Error));
}
