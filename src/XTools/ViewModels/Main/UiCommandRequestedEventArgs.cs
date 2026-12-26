using XTools.Contracts;
using XTools.Core.Search;

namespace XTools.ViewModels;

/// <summary>
/// 请求宿主为界面命令创建布局。
/// Requests the host to create a layout for a UI command.
/// </summary>
public sealed class UiCommandRequestedEventArgs : EventArgs
{
    /// <summary>
    /// 创建参数。
    /// Creates the arguments.
    /// </summary>
    /// <param name="entry">
    /// 命令。
    /// Command.
    /// </param>
    /// <param name="input">
    /// 当前输入。
    /// Current input.
    /// </param>
    public UiCommandRequestedEventArgs(CommandEntry entry, LauncherInput input)
    {
        Entry = entry;
        Input = input;
    }

    /// <summary>
    /// 命令。
    /// Command.
    /// </summary>
    public CommandEntry Entry { get; }

    /// <summary>
    /// 输入。
    /// Input.
    /// </summary>
    public LauncherInput Input { get; }
}
