using Avalonia.Controls;

namespace XTools.Contracts;

/// <summary>
/// 有界面命令一次激活的上下文：从布局挂载开始，到布局结束为止。由宿主实现，每次激活创建一个新实例。
/// Context for a single activation of a UI command, from layout mounting to layout teardown. Implemented by the host, with a new instance created for each activation.
/// </summary>
public interface ILayoutContext
{
    /// <summary>
    /// 插件级上下文。
    /// The plugin-level context.
    /// </summary>
    IPluginContext Plugin { get; }

    /// <summary>
    /// 命令标识（不含插件前缀）。
    /// The command id, without the plugin prefix.
    /// </summary>
    string CommandId { get; }

    /// <summary>
    /// 布局结束时取消：用户按 Esc、插件被禁用或卸载时。
    /// Cancelled when the layout ends: the user presses Esc, or the plugin is disabled or uninstalled.
    /// </summary>
    CancellationToken CancellationToken { get; }

    /// <summary>
    /// 主窗口 UI 线程的调度器。
    /// The dispatcher for the main window's UI thread.
    /// </summary>
    IUiDispatcher Dispatcher { get; }

    /// <summary>
    /// 结束本次布局，并由宿主执行 <paramref name="action"/>，例如复制文本后隐藏窗口。
    /// 宿主随后调用 <see cref="IAsyncDisposable.DisposeAsync"/>。
    /// Ends this layout and has the host run <paramref name="action"/>, for example copying text and then hiding the window.
    /// The host then calls <see cref="IAsyncDisposable.DisposeAsync"/>.
    /// </summary>
    /// <param name="action">
    /// 结束布局后要执行的收尾动作。
    /// The wrap-up action to run after the layout ends.
    /// </param>
    void Close(CommandAction action);
}

/// <summary>
/// <c>returnType = "ui"</c> 的命令返回的布局。宿主把 <see cref="Root"/> 挂载到主窗口搜索框的正下方；
/// 布局不是窗口，不能离开主窗口显示。
/// The layout returned by a <c>returnType = "ui"</c> command. The host mounts <see cref="Root"/> directly below the main window's search box;
/// a layout is not a window and cannot be shown outside the main window.
/// </summary>
public interface ILayout : IAsyncDisposable
{
    /// <summary>
    /// 布局的根元素，不能为 <see langword="null"/>。宿主按内容测量并在布局变化时调整高度，超出屏幕限制的内容应支持滚动。
    /// The root element of the layout; must not be <see langword="null"/>. The host measures the content and tracks height changes. Provide scrolling for content beyond the screen limit.
    /// </summary>
    Control Root { get; }

    /// <summary>
    /// 不为 <see langword="null"/> 时，搜索框作为本布局的输入框：宿主保留进入前的文本，
    /// 显示此占位文字，文本变化时调用 <see cref="OnSearchTextChanged"/>。
    /// 为 <see langword="null"/> 时，搜索框只读，命令名称显示在左侧标签中。
    /// When not <see langword="null"/>, the search box acts as this layout's input: the host preserves the text entered before,
    /// shows this placeholder, and calls <see cref="OnSearchTextChanged"/> when the text changes.
    /// When <see langword="null"/>, the search box is read-only and the command name appears in the chip on the left.
    /// </summary>
    string? SearchBoxPlaceholder { get; }

    /// <summary>
    /// 搜索框文本变化时由宿主在 UI 线程调用；<paramref name="text"/> 已去除首尾空白。
    /// Called by the host on the UI thread when the search box text changes; <paramref name="text"/> is already trimmed.
    /// </summary>
    /// <param name="text">
    /// 当前文本。
    /// The current text.
    /// </param>
    void OnSearchTextChanged(string text)
    {
    }
}
