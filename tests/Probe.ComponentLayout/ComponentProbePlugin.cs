using AwAUI.UI;
using XTools.Contracts;

namespace Probe.ComponentLayout;

public sealed class ComponentProbePlugin : IPlugin
{
    public Task InitializeAsync(IPluginContext context, CancellationToken cancellationToken) => Task.CompletedTask;
    public IReadOnlyDictionary<string, ICommandHandler> GetHandlers() => new Dictionary<string, ICommandHandler>(StringComparer.Ordinal)
    {
        ["ui"] = new ComponentUiHandler(),
    };
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}

internal sealed class ComponentUiHandler : IUiCommandHandler
{
    public ILayout? CreateLayout(ILayoutContext context, LauncherInput input) => new ComponentProbeLayout();
}

internal sealed class ComponentProbeLayout : ILayout
{
    private readonly ProbeLayoutComponent _control = new();
    public Node Root => _control;
    public string? SearchBoxPlaceholder => "输入组件探针文本";
    public void OnSearchTextChanged(string text) => _control.SetText("组件布局：" + text);
    public ValueTask DisposeAsync() { _control.SetText(""); return ValueTask.CompletedTask; }
}

public sealed class ProbeLayoutComponent : Component
{
    private string _message = "AwAUI 布局";
    public void SetText(string text) { _message = text; Invalidate(); }
    protected override Node Build() => new Div
    {
        Class = "xt-probe-panel",
        Children = [new Text(_message), new Button("组件按钮") { OnClick = _ => SetText("组件按钮已点击") }],
    };
}
