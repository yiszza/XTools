namespace XTools.Core.Input;

/// <summary>
/// 与 UI 框架无关的按键，只包含启动器需要处理的键。
/// UI-framework-independent keys, limited to those the launcher needs to handle.
/// </summary>
public enum LauncherKey
{
    /// <summary>
    /// 不处理。
    /// Not handled.
    /// </summary>
    None = 0,

    /// <summary>
    /// Esc。
    /// Escape.
    /// </summary>
    Escape,

    /// <summary>
    /// 方向上。
    /// Up arrow.
    /// </summary>
    Up,

    /// <summary>
    /// 方向下。
    /// Down arrow.
    /// </summary>
    Down,

    /// <summary>
    /// 方向左。
    /// Left arrow.
    /// </summary>
    Left,

    /// <summary>
    /// 方向右。
    /// Right arrow.
    /// </summary>
    Right,

    /// <summary>
    /// 回车。
    /// Enter.
    /// </summary>
    Enter,

    /// <summary>
    /// Tab。
    /// Tab.
    /// </summary>
    Tab,

    /// <summary>向上翻页键。 Page Up.</summary>
    PageUp,

    /// <summary>向下翻页键。 Page Down.</summary>
    PageDown,
}

/// <summary>
/// 当前键盘焦点所在的区域。
/// The area that currently has keyboard focus.
/// </summary>
public enum FocusArea
{
    /// <summary>
    /// 搜索框。
    /// The search box.
    /// </summary>
    SearchBox,

    /// <summary>
    /// 命令条。
    /// The command strip.
    /// </summary>
    CommandStrip,

    /// <summary>
    /// 结果列表。
    /// The result list.
    /// </summary>
    Results,

    /// <summary>
    /// 插件布局。
    /// The plugin layout.
    /// </summary>
    Layout,

    /// <summary>
    /// 其他控件。
    /// Other controls.
    /// </summary>
    Other,
}

/// <summary>
/// 路由后的语义动作，由宿主映射到具体控件操作。
/// Semantic action produced by routing, mapped by the host to a concrete control operation.
/// </summary>
public enum LauncherKeyAction
{
    /// <summary>
    /// 不处理，交给焦点控件。
    /// Not handled; passed to the focused control.
    /// </summary>
    None = 0,

    /// <summary>
    /// 结束布局或清空输入。
    /// Closes the layout or clears the input.
    /// </summary>
    Escape,

    /// <summary>
    /// 激活首页选中项。
    /// Activates the selected item on the home page.
    /// </summary>
    ActivateHome,

    /// <summary>
    /// 激活命令条选中项。
    /// Activates the selected item in the command strip.
    /// </summary>
    ActivateCommand,

    /// <summary>
    /// 激活结果行选中项。
    /// Activates the selected result row.
    /// </summary>
    ActivateResult,

    /// <summary>
    /// 首页向左移动。
    /// Moves left on the home page.
    /// </summary>
    MoveHomeLeft,

    /// <summary>
    /// 首页向右移动。
    /// Moves right on the home page.
    /// </summary>
    MoveHomeRight,

    /// <summary>
    /// 首页向上移动。
    /// Moves up on the home page.
    /// </summary>
    MoveHomeUp,

    /// <summary>
    /// 首页向下移动。
    /// Moves down on the home page.
    /// </summary>
    MoveHomeDown,

    /// <summary>
    /// 结果列表向上移动。
    /// Moves up in the result list.
    /// </summary>
    MoveResultUp,

    /// <summary>
    /// 结果列表向下移动。
    /// Moves down in the result list.
    /// </summary>
    MoveResultDown,

    /// <summary>
    /// 命令条向左移动。
    /// Moves left in the command strip.
    /// </summary>
    MoveCommandLeft,

    /// <summary>
    /// 命令条向右移动。
    /// Moves right in the command strip.
    /// </summary>
    MoveCommandRight,

    /// <summary>
    /// 焦点移到下一个区域。
    /// Moves focus to the next area.
    /// </summary>
    FocusNext,

    /// <summary>
    /// 焦点移到上一个区域。
    /// Moves focus to the previous area.
    /// </summary>
    FocusPrevious,

    /// <summary>结果列表向上翻页。 Move up one page of results.</summary>
    MoveResultPageUp,

    /// <summary>结果列表向下翻页。 Move down one page of results.</summary>
    MoveResultPageDown,
}

/// <summary>
/// 一次按键路由的上下文。
/// Context for one key-routing decision.
/// </summary>
/// <param name="IsHomeVisible">
/// 首页是否可见。
/// Whether the home page is visible.
/// </param>
/// <param name="IsLayoutOpen">
/// 插件布局是否打开。
/// Whether the plugin layout is open.
/// </param>
/// <param name="Focus">
/// 焦点区域。
/// The focused area.
/// </param>
/// <param name="Shift">
/// 是否按住 Shift。
/// Whether Shift is held down.
/// </param>
public readonly record struct KeyboardContext(
    bool IsHomeVisible,
    bool IsLayoutOpen,
    FocusArea Focus,
    bool Shift);

/// <summary>
/// 启动器键盘路由：决定按键归宿主还是归焦点控件。
/// 布局打开时只保留 Esc，其余按键放行给插件布局，避免宿主劫持插件内的输入。
/// Launcher keyboard routing: decides whether a key belongs to the host or to the focused control.
/// While a layout is open, only Escape is handled by the host and all other keys pass through to the plugin layout, preventing the host from hijacking input inside the plugin.
/// </summary>
public static class KeyboardRouter
{
    /// <summary>
    /// 计算按键对应的语义动作。
    /// Computes the semantic action for a key.
    /// </summary>
    /// <param name="key">
    /// 按键。
    /// The key.
    /// </param>
    /// <param name="context">
    /// 上下文。
    /// The routing context.
    /// </param>
    /// <returns>
    /// 语义动作。
    /// The semantic action.
    /// </returns>
    public static LauncherKeyAction Route(LauncherKey key, KeyboardContext context)
    {
        if (key == LauncherKey.None)
        {
            return LauncherKeyAction.None;
        }

        if (context.IsLayoutOpen)
        {
            // 布局内的 TextBox/ComboBox/ListBox 需要完整的键盘输入，宿主只处理 Esc。
            // TextBox, ComboBox, and ListBox inside a layout need full keyboard input; the host only handles Escape.
            return key == LauncherKey.Escape ? LauncherKeyAction.Escape : LauncherKeyAction.None;
        }

        if (key == LauncherKey.Escape)
        {
            return LauncherKeyAction.Escape;
        }

        if (context.IsHomeVisible)
        {
            return key switch
            {
                LauncherKey.Left => LauncherKeyAction.MoveHomeLeft,
                LauncherKey.Right => LauncherKeyAction.MoveHomeRight,
                LauncherKey.Up => LauncherKeyAction.MoveHomeUp,
                LauncherKey.Down => LauncherKeyAction.MoveHomeDown,
                LauncherKey.Enter => LauncherKeyAction.ActivateHome,
                LauncherKey.Tab => context.Shift ? LauncherKeyAction.MoveHomeLeft : LauncherKeyAction.MoveHomeRight,
                _ => LauncherKeyAction.None,
            };
        }

        switch (key)
        {
            case LauncherKey.Up:
                return LauncherKeyAction.MoveResultUp;

            case LauncherKey.Down:
                return LauncherKeyAction.MoveResultDown;

            case LauncherKey.PageUp:
                return LauncherKeyAction.MoveResultPageUp;

            case LauncherKey.PageDown:
                return LauncherKeyAction.MoveResultPageDown;

            case LauncherKey.Left when context.Focus == FocusArea.CommandStrip:
                return LauncherKeyAction.MoveCommandLeft;

            case LauncherKey.Right when context.Focus == FocusArea.CommandStrip:
                return LauncherKeyAction.MoveCommandRight;

            case LauncherKey.Enter:
                return context.Focus == FocusArea.CommandStrip
                    ? LauncherKeyAction.ActivateCommand
                    : LauncherKeyAction.ActivateResult;

            case LauncherKey.Tab:
                return context.Shift ? LauncherKeyAction.FocusPrevious : LauncherKeyAction.FocusNext;

            default:
                return LauncherKeyAction.None;
        }
    }
}
