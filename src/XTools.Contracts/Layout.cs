using AwAUI.UI;

namespace XTools.Contracts;

/// <summary>
/// 有界面命令一次激活的上下文：从布局挂载开始，到布局结束为止。由宿主实现，每次激活创建一个新实例。
/// Context for a single activation of a UI command, from layout mounting to layout teardown.
/// </summary>
public interface ILayoutContext
{
    IPluginContext Plugin { get; }
    string CommandId { get; }
    CancellationToken CancellationToken { get; }
    IUiDispatcher Dispatcher { get; }

    /// <summary>
    /// 读取宿主当前主题令牌（CSS 变量名，如 <c>--xt-ink</c>、<c>--xt-accent-ink</c>）；未知令牌返回 <paramref name="fallback"/>。
    /// 用于插件中需按主题动态生成的 SVG/图片填充色，避免依赖未挂载 Component 的 Root。
    /// Resolves a host theme token (CSS variable name such as <c>--xt-ink</c>) for dynamically generated SVG/image fills.
    /// </summary>
    string ResolveThemeColor(string token, string fallback) => fallback;

    void Close(CommandAction action);
}

/// <summary>
/// returnType = "ui" 的命令返回的 AwAUI 布局。根节点挂载在搜索框下方，生命周期由宿主管理。
/// A UI command layout built from AwAUI nodes, mounted below the launcher search box.
/// Dynamic layouts should use a custom Component root that calls Invalidate(), or raise LayoutInvalidated.
/// </summary>
public interface ILayout : IAsyncDisposable
{
    /// <summary>布局根节点（ElementNode、Component 等 AwAUI Node），不能为 null。</summary>
    Node Root { get; }

    /// <summary>
    /// 由宿主托管外壳每次渲染时调用的节点树构建方法。默认返回 <see cref="Root"/>，兼容直接挂载组件根节点的布局。
    /// 插件若将 .awaui 生成的 Component 仅作为节点构建器（不在宿主窗口挂载插件 Component 子树），可覆写此方法返回普通节点树，
    /// 并通过 <see cref="LayoutInvalidated"/> 通知宿主重渲染：这样窗口 UIRoot 的组件类型样式缓存只记录宿主外壳类型，
    /// 不会在插件热重载后强引用旧插件的 ComponentType，保证插件 AssemblyLoadContext 可完整回收。
    /// </summary>
    Node BuildNode() => Root;

    string? SearchBoxPlaceholder { get; }

    void OnSearchTextChanged(string text)
    {
    }

    /// <summary>Root 被替换或内容需要重新构建时触发。自定义 Component 根节点也可直接调用自身的 Invalidate()。</summary>
    event Action? LayoutInvalidated
    {
        add { }
        remove { }
    }
}
