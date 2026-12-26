using Avalonia.Controls;
using XTools.Contracts;

namespace Probe.XamlControl;

/// <summary>
/// M1 探针：返回 XAML UserControl 布局。
/// M1 probe: returns a layout backed by a XAML UserControl.
/// </summary>
public sealed class XamlProbePlugin : IPlugin
{
    /// <inheritdoc />
    public Task InitializeAsync(IPluginContext context, CancellationToken cancellationToken) =>
        Task.CompletedTask;

    /// <inheritdoc />
    public IReadOnlyDictionary<string, ICommandHandler> GetHandlers() => new Dictionary<string, ICommandHandler>(StringComparer.Ordinal)
    {
        ["ui"] = new XamlUiHandler(),
    };

    /// <inheritdoc />
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}

internal sealed class XamlUiHandler : ICommandHandler, IUiCommandHandler
{
    public ILayout? CreateLayout(ILayoutContext context, LauncherInput input) => new XamlProbeLayout();
}

/// <summary>
/// 以 XAML UserControl 为根元素的布局。
/// A layout whose root element is a XAML UserControl.
/// </summary>
internal sealed class XamlProbeLayout : ILayout
{
    private readonly ProbeLayoutControl _control = new();

    public Control Root => _control;

    public double InitialHeight => 180;

    public string? SearchBoxPlaceholder => "输入 XAML 探针文本";

    public void OnSearchTextChanged(string text) => _control.SetText("XAML 布局：" + text);

    public ValueTask DisposeAsync()
    {
        _control.Content = null;
        return ValueTask.CompletedTask;
    }
}
