namespace XTools.Contracts;
/// <summary>
/// 插件级上下文，由宿主实现，每个插件一个实例。插件在 <see cref="IPlugin.InitializeAsync"/> 中接收它。
/// Plugin-level context, implemented by the host, with one instance per plugin. Plugins receive it in <see cref="IPlugin.InitializeAsync"/>.
/// </summary>
public interface IPluginContext
{
    /// <summary>
    /// 插件标识，与清单中的 <c>id</c> 一致。
    /// The plugin id, matching <c>id</c> in the manifest.
    /// </summary>
    string PluginId { get; }

    /// <summary>
    /// 插件安装目录。只读使用，不要写入。
    /// The plugin installation directory. Read-only; do not write to it.
    /// </summary>
    string PluginDirectory { get; }

    /// <summary>
    /// 插件专属数据目录，可读写，宿主保证目录存在。
    /// The plugin's private data directory, readable and writable; the host guarantees that it exists.
    /// </summary>
    string DataDirectory { get; }

    /// <summary>
    /// 插件专属键值存储。
    /// The plugin's private key-value store.
    /// </summary>
    IPluginStorage Storage { get; }

    /// <summary>
    /// 带插件标识的日志记录器。
    /// A logger tagged with the plugin id.
    /// </summary>
    IPluginLogger Log { get; }

    /// <summary>
    /// 宿主版本。
    /// The host version.
    /// </summary>
    Version HostVersion { get; }

    /// <summary>
    /// 主窗口 UI 线程的调度器。所有命令类型和插件的生命周期方法都可以用它把工作切回 UI 线程。
    /// The dispatcher for the main window's UI thread. Every command type and plugin lifecycle method can use it to marshal work back to the UI thread.
    /// </summary>
    IUiDispatcher Dispatcher =>
        throw new NotSupportedException("当前宿主未提供主窗口 UI 调度器。");
}

/// <summary>
/// 插件键值存储，持久化为数据目录下的 <c>storage.json</c>，实现必须线程安全。
/// Plugin key-value store, persisted as <c>storage.json</c> in the data directory; implementations must be thread-safe.
/// </summary>
public interface IPluginStorage
{
    /// <summary>
    /// 读取键对应的值。
    /// Reads the value for a key.
    /// </summary>
    /// <param name="key">
    /// 键。
    /// The key.
    /// </param>
    /// <returns>
    /// 值；键不存在时返回 <see langword="null"/>。
    /// The value, or <see langword="null"/> if the key does not exist.
    /// </returns>
    string? Get(string key);

    /// <summary>
    /// 写入键值；<paramref name="value"/> 为 <see langword="null"/> 时删除该键。
    /// Writes a key-value pair; a <see langword="null"/> <paramref name="value"/> removes the key.
    /// </summary>
    /// <param name="key">
    /// 键。
    /// The key.
    /// </param>
    /// <param name="value">
    /// 值。
    /// The value.
    /// </param>
    void Set(string key, string? value);

    /// <summary>
    /// 删除键。
    /// Removes a key.
    /// </summary>
    /// <param name="key">
    /// 键。
    /// The key.
    /// </param>
    /// <returns>
    /// 确实删除了键时为 <see langword="true"/>。
    /// <see langword="true"/> if a key was actually removed.
    /// </returns>
    bool Remove(string key);

    /// <summary>
    /// 获取全部键值对的快照。
    /// Gets a snapshot of all key-value pairs.
    /// </summary>
    /// <returns>
    /// 键值对快照。
    /// A snapshot of the key-value pairs.
    /// </returns>
    IReadOnlyDictionary<string, string> GetAll();
}

/// <summary>
/// 插件日志记录器，每条记录都会带上插件标识。
/// Plugin logger; every entry is tagged with the plugin id.
/// </summary>
public interface IPluginLogger
{
    /// <summary>
    /// 记录调试信息。
    /// Logs a debug message.
    /// </summary>
    /// <param name="message">
    /// 消息。
    /// The message.
    /// </param>
    void Debug(string message);

    /// <summary>
    /// 记录普通信息。
    /// Logs an informational message.
    /// </summary>
    /// <param name="message">
    /// 消息。
    /// The message.
    /// </param>
    void Info(string message);

    /// <summary>
    /// 记录警告。
    /// Logs a warning.
    /// </summary>
    /// <param name="message">
    /// 消息。
    /// The message.
    /// </param>
    void Warn(string message);

    /// <summary>
    /// 记录错误。
    /// Logs an error.
    /// </summary>
    /// <param name="message">
    /// 消息。
    /// The message.
    /// </param>
    /// <param name="exception">
    /// 异常，可为 <see langword="null"/>。
    /// The exception, which may be <see langword="null"/>.
    /// </param>
    void Error(string message, Exception? exception = null);
}

/// <summary>
/// 单次命令调用的上下文，用于 action 和 results 命令。由宿主创建。
/// Context for a single command invocation, used by action and results commands. Created by the host.
/// </summary>
public sealed class CommandContext
{
    /// <summary>
    /// 插件级上下文。
    /// The plugin-level context.
    /// </summary>
    public required IPluginContext Plugin { get; init; }

    /// <summary>
    /// 命令标识（不含插件前缀）。
    /// The command id, without the plugin prefix.
    /// </summary>
    public required string CommandId { get; init; }

    /// <summary>
    /// 调用完成（含成功、失败）、超时、调用方取消或插件卸载时取消。回调可能异步完成。
    /// Cancelled on completion (including success or failure), timeout, caller cancellation or unload.
    /// Cancellation callbacks may finish asynchronously.
    /// </summary>
    public required CancellationToken CancellationToken { get; init; }

    /// <summary>
    /// 主窗口 UI 线程的调度器，供插件把工作切回 UI 线程。
    /// The dispatcher for the main window's UI thread, used by plugins to marshal work back to it.
    /// </summary>
    public required IUiDispatcher Dispatcher { get; init; }
}

/// <summary>
/// 插件入口。实现类必须有无参构造函数。
/// Plugin entry point. Implementing classes must have a parameterless constructor.
/// </summary>
public interface IPlugin : IAsyncDisposable
{
    /// <summary>
    /// 初始化插件。宿主在加载时于线程池调用一次。
    /// Initializes the plugin. The host calls this once on a thread-pool thread when loading.
    /// </summary>
    /// <param name="context">
    /// 插件级上下文。
    /// The plugin-level context.
    /// </param>
    /// <param name="cancellationToken">
    /// 取消标记，超时或卸载时取消。
    /// The cancellation token, cancelled on timeout or uninstall.
    /// </param>
    /// <returns>
    /// 表示初始化完成的任务。
    /// A task that completes when initialization finishes.
    /// </returns>
    Task InitializeAsync(IPluginContext context, CancellationToken cancellationToken);

    /// <summary>
    /// 获取命令处理器。键为命令 id，必须覆盖清单中的全部命令。
    /// Gets the command handlers. Keys are command ids and must cover every command in the manifest.
    /// </summary>
    /// <returns>
    /// 宿主在加载期间按清单中的命令 id 读取处理器。后续修改映射不会重新注册命令。
    /// The host looks up declared command ids during loading. Later changes do not re-register handlers.
    /// </returns>
    IReadOnlyDictionary<string, ICommandHandler> GetHandlers();

    /// <summary>
    /// 在 UI 线程创建独立的设置布局，宿主负责挂载和释放。默认没有设置页。
    /// Creates a fresh settings layout on the UI thread. The host mounts and disposes it.
    /// </summary>
    /// <returns>设置布局或空值。A settings layout, or null if unavailable.</returns>
    ILayout? GetSettingsPage() => null;
}

/// <summary>
/// 命令处理器标记接口。
/// Marker interface for command handlers.
/// </summary>
public interface ICommandHandler
{
}

/// <summary>
/// 可选的内容匹配。在后台检查完整输入，可能与其他调用重叠。只做快速、无副作用的内存判断，禁止 I/O 和访问 UI。
/// Optional content matching on a worker thread. Calls can overlap. Inspect the full input in memory
/// without side effects, I/O or UI access.
/// </summary>
public interface IInputMatcher : ICommandHandler
{
    /// <summary>
    /// 判断是否为当前输入提供此命令。宿主已检查输入类型和文件扩展名。
    /// Returns whether to offer the command after the host checks input types and file extensions.
    /// </summary>
    bool CanMatch(LauncherInput input);

    /// <summary>
    /// 通用搜索等兜底操作排在针对特定内容的匹配之后。此标记只影响排序。
    /// Rank general actions such as web search below specific matches. Affects ranking only.
    /// </summary>
    bool IsFallback => false;
}

/// <summary>
/// <c>returnType = "ui"</c> 的命令处理器。
/// Handler for commands with <c>returnType = "ui"</c>.
/// </summary>
public interface IUiCommandHandler : ICommandHandler
{
    /// <summary>
    /// 在 UI 线程调用，返回要挂载的布局；返回 <see langword="null"/> 表示取消本次激活。
    /// Called on the UI thread; returns the layout to mount, or <see langword="null"/> to cancel this activation.
    /// </summary>
    /// <param name="context">
    /// 布局上下文。
    /// The layout context.
    /// </param>
    /// <param name="input">
    /// 当前输入。
    /// The current input.
    /// </param>
    /// <returns>
    /// 布局，或 <see langword="null"/>。
    /// The layout, or <see langword="null"/>.
    /// </returns>
    ILayout? CreateLayout(ILayoutContext context, LauncherInput input);
}

/// <summary>
/// <c>returnType = "action"</c> 的命令处理器。
/// Handler for commands with <c>returnType = "action"</c>.
/// </summary>
public interface IActionCommandHandler : ICommandHandler
{
    /// <summary>快捷键执行期间保留启动器及当前面板。Keep the launcher and current panel visible during hotkey execution.</summary>
    bool PreserveLauncherOnHotkey => false;

    /// <summary>通过全局快捷键执行。Invoked by a global command hotkey.</summary>
    Task<CommandAction> ExecuteHotkeyAsync(CommandContext context, LauncherInput input) => ExecuteAsync(context, input);

    /// <summary>
    /// 执行动作。宿主在线程池调用，不设超时，仅在调用取消或插件卸载时停止等待。
    /// Executes the action. The host calls this on a thread-pool thread without a timeout; it stops waiting only on cancellation or plugin uninstall.
    /// </summary>
    /// <param name="context">
    /// 调用上下文。
    /// The invocation context.
    /// </param>
    /// <param name="input">
    /// 当前输入。
    /// The current input.
    /// </param>
    /// <returns>
    /// 执行完成后宿主需要执行的收尾动作；返回 <see langword="null"/> 时按隐藏窗口处理。
    /// The wrap-up action for the host to run afterwards; <see langword="null"/> is treated as hiding the window.
    /// </returns>
    Task<CommandAction> ExecuteAsync(CommandContext context, LauncherInput input);
}

/// <summary>
/// <c>returnType = "results"</c> 的命令处理器。
/// Handler for commands with <c>returnType = "results"</c>.
/// </summary>
public interface IResultsCommandHandler : ICommandHandler
{
    /// <summary>
    /// 查询结果。宿主在线程池调用，超时 2 秒；多个命令并行查询。
    /// Queries for results. The host calls this on a thread-pool thread with a 2-second timeout; multiple commands query in parallel.
    /// </summary>
    /// <param name="context">
    /// 调用上下文。
    /// The invocation context.
    /// </param>
    /// <param name="input">
    /// 当前输入。
    /// The current input.
    /// </param>
    /// <returns>
    /// 本次查询的结果快照。返回后请勿修改，后续查询应使用独立的结果列表。
    /// A snapshot for this query. Leave it unchanged after returning and use a separate list for later queries.
    /// </returns>
    Task<IReadOnlyList<CommandResultItem>> QueryAsync(CommandContext context, LauncherInput input);

    /// <summary>
    /// 用户选中某个结果项后调用。宿主在线程池调用，超时 10 秒。
    /// Called when the user selects a result item. The host calls this on a thread-pool thread, with a 10-second timeout.
    /// </summary>
    /// <param name="context">
    /// 调用上下文。
    /// The invocation context.
    /// </param>
    /// <param name="input">
    /// 当前输入。
    /// The current input.
    /// </param>
    /// <param name="itemId">
    /// 被选中结果项的 <see cref="CommandResultItem.Id"/>。
    /// The <see cref="CommandResultItem.Id"/> of the selected result item.
    /// </param>
    /// <returns>
    /// 执行完成后宿主需要执行的收尾动作；返回 <see langword="null"/> 时按隐藏窗口处理。
    /// The wrap-up action for the host to run afterwards; <see langword="null"/> is treated as hiding the window.
    /// </returns>
    Task<CommandAction> ActivateAsync(CommandContext context, LauncherInput input, string itemId);
}
