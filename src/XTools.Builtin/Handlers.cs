using XTools.Contracts;
using XTools.Localization;

namespace XTools.Builtin;

/// <summary>
/// 网页搜索动作命令。
/// Web search action command.
/// </summary>
internal sealed class WebSearchHandler : IActionCommandHandler, IInputMatcher
{
    public bool IsFallback => true;

    public bool CanMatch(LauncherInput input) => !string.IsNullOrWhiteSpace(input.Text);

    public Task<CommandAction> ExecuteAsync(CommandContext context, LauncherInput input)
    {
        var text = input.Text;
        if (string.IsNullOrWhiteSpace(text))
        {
            return Task.FromResult<CommandAction>(new CommandAction.KeepOpen(null));
        }

        var url = "https://www.bing.com/search?q=" + Uri.EscapeDataString(text);
        return Task.FromResult<CommandAction>(new CommandAction.OpenUrl(url));
    }
}

/// <summary>
/// 打开设置窗口的动作命令。
/// Action command that opens the settings window.
/// </summary>
internal sealed class SettingsHandler : ICommandHandler, IActionCommandHandler
{
    private readonly Action? _openSettings;

    public SettingsHandler(Action? openSettings)
    {
        _openSettings = openSettings;
    }

    public async Task<CommandAction> ExecuteAsync(CommandContext context, LauncherInput input)
    {
        if (_openSettings is null)
        {
            return new CommandAction.KeepOpen(Strings.settings_unavailable.CurrentValue);
        }

        await context.Dispatcher.InvokeAsync(_openSettings).ConfigureAwait(false);
        return new CommandAction.Hide();
    }
}
