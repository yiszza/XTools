using AwAUI.UI;
using XTools.Contracts;

namespace Probe.PureCode;

public sealed class ProbePlugin : IPlugin
{
    public Task InitializeAsync(IPluginContext context, CancellationToken cancellationToken) => Task.CompletedTask;
    public IReadOnlyDictionary<string, ICommandHandler> GetHandlers() => new Dictionary<string, ICommandHandler>(StringComparer.Ordinal)
    {
        ["ui"] = new UiHandler(), ["action"] = new ActionHandler(), ["results"] = new ResultsHandler(),
    };
    public ILayout? GetSettingsPage() => new ProbeSettingsLayout();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private sealed class ProbeSettingsLayout : ILayout
    {
        private readonly SettingsRoot _root = new();
        public Node Root => _root;
        public string? SearchBoxPlaceholder => null;
        public ValueTask DisposeAsync() { _root.MarkDisposed(); return ValueTask.CompletedTask; }
    }

    private sealed class SettingsRoot : Component
    {
        private int _count;
        private bool _disposed;
        public void MarkDisposed() { _disposed = true; }
        protected override Node Build()
        {
            if (_disposed) return new Div();
            var panel = LayoutBuilder.CreatePanel(8, "16px");
            panel.Children.Add(LayoutBuilder.CreateTitle("探针插件设置", 18));
            panel.Children.Add(LayoutBuilder.CreateBody($"当前计数：{_count}"));
            panel.Children.Add(LayoutBuilder.CreateButton("计数 +1", () => { _count++; Invalidate(); }));
            return LayoutBuilder.CreateCard(panel);
        }
    }

    private sealed class UiHandler : IUiCommandHandler
    {
        public ILayout? CreateLayout(ILayoutContext context, LauncherInput input) => new ProbeLayout(context);
    }
    private sealed class ActionHandler : IActionCommandHandler
    {
        public Task<CommandAction> ExecuteAsync(CommandContext context, LauncherInput input) =>
            Task.FromResult<CommandAction>(new CommandAction.KeepOpen("探针动作已执行"));
    }
    private sealed class ResultsHandler : IResultsCommandHandler
    {
        public Task<IReadOnlyList<CommandResultItem>> QueryAsync(CommandContext context, LauncherInput input) =>
            Task.FromResult<IReadOnlyList<CommandResultItem>>([new CommandResultItem { Id = "one", Title = "探针结果", Subtitle = "来自纯代码探针插件" }]);
        public Task<CommandAction> ActivateAsync(CommandContext context, LauncherInput input, string itemId) =>
            Task.FromResult<CommandAction>(new CommandAction.KeepOpen("探针结果已激活"));
    }

    private sealed class ProbeLayout(ILayoutContext context) : ILayout
    {
        private readonly ProbeRoot _root = new(context);
        public Node Root => _root;
        public string? SearchBoxPlaceholder => "输入探针文本";
        public void OnSearchTextChanged(string text) => _root.SetText(text.StartsWith("huge", StringComparison.OrdinalIgnoreCase)
            ? string.Join(Environment.NewLine, Enumerable.Repeat(text, 200)) : "纯代码布局：" + text);
        public ValueTask DisposeAsync() { _root.DisposeContent(); return ValueTask.CompletedTask; }
    }

    private sealed class ProbeRoot(ILayoutContext context) : Component
    {
        private string _text = "纯代码布局";
        private bool _disposed;
        public void SetText(string text) { if (!_disposed) { _text = text; Invalidate(); } }
        public void DisposeContent() { _disposed = true; _text = ""; }
        protected override Node Build() => new Div
        {
            Class = "xt-probe-panel",
            Children =
            [
                LayoutBuilder.CreateTitle(_text, 18),
                LayoutBuilder.CreateButton("探针按钮", () => { if (!_disposed) { _text = "按钮已点击"; Invalidate(); } }),
                LayoutBuilder.CreateButton("退出", () => context.Close(new CommandAction.KeepOpen(null)), false),
            ],
        };
    }
}
