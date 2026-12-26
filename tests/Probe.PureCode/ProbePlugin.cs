using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using XTools.Contracts;

namespace Probe.PureCode;

/// <summary>
/// M1 探针插件：验证三种命令与纯代码布局的可卸载性。
/// M1 probe plugin: verifies that the three commands and the pure-code layout can be unloaded.
/// </summary>
public sealed class ProbePlugin : IPlugin
{
    private IPluginContext? _context;

    /// <inheritdoc />
    public Task InitializeAsync(IPluginContext context, CancellationToken cancellationToken)
    {
        _context = context;
        context.Storage.Set("initialized", DateTimeOffset.UtcNow.ToString("O"));
        context.Log.Info($"探针插件已初始化。插件级 UI 调度器可用，CheckAccess={context.Dispatcher.CheckAccess()}。");
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public IReadOnlyDictionary<string, ICommandHandler> GetHandlers() => new Dictionary<string, ICommandHandler>(StringComparer.Ordinal)
    {
        ["ui"] = new UiHandler(),
        ["action"] = new ActionHandler(),
        ["results"] = new ResultsHandler(),
    };

    /// <inheritdoc />
    public ValueTask DisposeAsync()
    {
        _context = null;
        return ValueTask.CompletedTask;
    }
}

internal sealed class UiHandler : ICommandHandler, IUiCommandHandler
{
    public ILayout? CreateLayout(ILayoutContext context, LauncherInput input)
    {
        return new ProbeLayout(context);
    }
}

internal sealed class ActionHandler : ICommandHandler, IActionCommandHandler
{
    public async Task<CommandAction> ExecuteAsync(CommandContext context, LauncherInput input)
    {
        await context.Dispatcher.InvokeAsync(() => { }).ConfigureAwait(false);
        return new CommandAction.KeepOpen("探针动作已执行");
    }
}

internal sealed class ResultsHandler : ICommandHandler, IResultsCommandHandler
{
    public Task<IReadOnlyList<CommandResultItem>> QueryAsync(CommandContext context, LauncherInput input) =>
        Task.FromResult<IReadOnlyList<CommandResultItem>>(
        [
            new CommandResultItem { Id = "one", Title = "探针结果", Subtitle = "来自纯代码探针插件" },
        ]);

    public Task<CommandAction> ActivateAsync(CommandContext context, LauncherInput input, string itemId) =>
        Task.FromResult<CommandAction>(new CommandAction.KeepOpen("探针结果已激活"));
}

/// <summary>
/// 纯代码构建的布局。
/// A layout built entirely in code.
/// </summary>
internal sealed class ProbeLayout : ILayout
{
    private readonly ILayoutContext _context;
    private readonly Grid _root = new();
    private readonly TextBlock _text;
    private Button? _button;
    private Button? _exitButton;

    public ProbeLayout(ILayoutContext context)
    {
        _context = context;
        _text = new TextBlock { Text = "纯代码布局", FontSize = 18, Margin = new Thickness(20) };
        _button = new Button { Content = "探针按钮", Margin = new Thickness(20, 0, 0, 0) };
        _button.Click += OnClick;
        _exitButton = new Button { Content = "退出", Margin = new Thickness(20, 8, 0, 0) };
        _exitButton.Click += OnExitClick;

        var panel = new StackPanel { Spacing = 8 };
        panel.Children.Add(_text);
        panel.Children.Add(_button);
        panel.Children.Add(_exitButton);
        _root.Children.Add(panel);
    }

    public Control Root => _root;

    public double? InitialWidth => 900;

    public double InitialHeight => 200;

    public string? SearchBoxPlaceholder => "输入探针文本";

    public void OnSearchTextChanged(string text)
    {
        _text.Text = "纯代码布局：" + text;

        // 输入 wide / huge 时演示运行期宽高请求；宿主会把尺寸限制在自己的上限内。
        // "wide" and "huge" demonstrate runtime size requests; the host clamps them to its own limits.
        if (text.StartsWith("wide", StringComparison.OrdinalIgnoreCase))
        {
            _context.Resize(1000, 260);
        }
        else if (text.StartsWith("huge", StringComparison.OrdinalIgnoreCase))
        {
            _context.Resize(5000, 5000);
        }
    }

    public ValueTask DisposeAsync()
    {
        if (_button is not null)
        {
            _button.Click -= OnClick;
            _button = null;
        }

        if (_exitButton is not null)
        {
            _exitButton.Click -= OnExitClick;
            _exitButton = null;
        }

        _root.Children.Clear();
        return ValueTask.CompletedTask;
    }

    private void OnClick(object? sender, RoutedEventArgs e)
    {
        _text.Text = "按钮已点击";
    }

    private void OnExitClick(object? sender, RoutedEventArgs e)
    {
        _context.Close(new CommandAction.KeepOpen(null));
    }
}
