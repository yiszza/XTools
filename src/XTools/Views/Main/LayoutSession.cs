using XTools.Contracts;
using XTools.Core.Search;
using XTools.Platform;

namespace XTools.Views.Main;

/// <summary>
/// 一次布局会话：命令、布局、上下文与取消源。
/// A single layout session: the command, layout, context, and cancellation source.
/// </summary>
internal sealed class LayoutSession
{
    public LayoutSession(CommandEntry entry, ILayout layout, LayoutContext context, CancellationTokenSource cancellation)
    {
        Entry = entry;
        Layout = layout;
        Context = context;
        Cancellation = cancellation;
    }

    public CommandEntry Entry { get; }

    public ILayout Layout { get; }

    public LayoutContext Context { get; }

    public CancellationTokenSource Cancellation { get; }

    public TaskCompletionSource? Closing { get; set; }
    public bool ForcedClose { get; set; }

    public double Width { get; set; }

    public double Height { get; set; }
}

/// <summary>
/// M1 验证用的布局上下文，不依赖主窗口布局状态。
/// A layout context for M1 validation that does not depend on the main window's layout state.
/// </summary>
internal sealed class ProbeLayoutContext : ILayoutContext
{
    public ProbeLayoutContext(CommandEntry entry, IUiDispatcher dispatcher, CancellationToken cancellationToken)
    {
        Plugin = entry.PluginContext ?? throw new InvalidOperationException("扩展上下文不可用。");
        CommandId = entry.CommandId;
        Dispatcher = dispatcher;
        CancellationToken = cancellationToken;
    }

    public IPluginContext Plugin { get; }

    public string CommandId { get; }

    public CancellationToken CancellationToken { get; }

    public IUiDispatcher Dispatcher { get; }

    public CommandAction? ClosedWith { get; private set; }

    public double? LastWidth { get; private set; }

    public double? LastHeight { get; private set; }

    public void Resize(double height) => LastHeight = height;

    public void Resize(double width, double height)
    {
        LastWidth = width;
        LastHeight = height;
    }

    public void Close(CommandAction action) => ClosedWith = action;
}

/// <summary>
/// 布局上下文实现。插件调用 <see cref="Close"/> 或 <see cref="Resize"/> 时转交给主窗口。
/// The layout context implementation. It forwards to the main window when a plugin calls <see cref="Close"/> or <see cref="Resize"/>.
/// </summary>
internal sealed class LayoutContext : ILayoutContext
{
    private readonly MainWindow _owner;
    private int _closed;

    public LayoutContext(MainWindow owner, CommandEntry entry, CancellationToken cancellationToken)
    {
        _owner = owner;
        Plugin = entry.PluginContext ?? throw new InvalidOperationException("扩展上下文不可用。");
        CommandId = entry.CommandId;
        CancellationToken = cancellationToken;
        Dispatcher = AvaloniaUiDispatcher.Instance;
    }

    public IPluginContext Plugin { get; }

    public string CommandId { get; }

    public CancellationToken CancellationToken { get; }

    public IUiDispatcher Dispatcher { get; }

    /// <summary>
    /// 插件最近一次请求的宽度；为 null 时沿用布局当前宽度。
    /// The width most recently requested by the plugin; null keeps the layout's current width.
    /// </summary>
    public double? RequestedWidth { get; private set; }

    /// <summary>
    /// 插件最近一次请求的高度；为 null 时沿用布局当前高度。
    /// The height most recently requested by the plugin; null keeps the layout's current height.
    /// </summary>
    public double? RequestedHeight { get; private set; }

    /// <inheritdoc />
    public void Resize(double height)
    {
        if (!double.IsFinite(height) || height <= 0)
        {
            return;
        }

        RequestedHeight = height;
        _owner.ResizeLayout(this, width: null, height);
    }

    /// <inheritdoc />
    public void Resize(double width, double height)
    {
        var hasWidth = double.IsFinite(width) && width > 0;
        var hasHeight = double.IsFinite(height) && height > 0;
        if (!hasWidth && !hasHeight)
        {
            return;
        }

        if (hasWidth)
        {
            RequestedWidth = width;
        }

        if (hasHeight)
        {
            RequestedHeight = height;
        }

        _owner.ResizeLayout(this, hasWidth ? width : null, hasHeight ? height : null);
    }

    /// <inheritdoc />
    public void Close(CommandAction action)
    {
        if (Interlocked.Exchange(ref _closed, 1) == 0)
        {
            _owner.RequestCloseLayout(this, action);
        }
    }
}
