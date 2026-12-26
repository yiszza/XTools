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

    public void Close(CommandAction action) => ClosedWith = action;
}

/// <summary>
/// 布局上下文实现。插件调用 <see cref="Close"/> 时转交给主窗口。
/// The layout context implementation. It forwards to the main window when a plugin calls <see cref="Close"/>.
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

    /// <inheritdoc />
    public void Close(CommandAction action)
    {
        if (Interlocked.Exchange(ref _closed, 1) == 0)
        {
            _owner.RequestCloseLayout(this, action);
        }
    }
}
