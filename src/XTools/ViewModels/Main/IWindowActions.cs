using XTools.Contracts;

namespace XTools.ViewModels;

/// <summary>
/// 主窗口需要的收尾动作。
/// Final actions required by the main window.
/// </summary>
public interface IWindowActions
{
    /// <summary>
    /// 显示轻提示。
    /// Shows a light toast.
    /// </summary>
    /// <param name="message">
    /// 提示文字。
    /// Toast text.
    /// </param>
    void ShowToast(ToastMessage message);

    /// <summary>
    /// 执行命令返回的动作。
    /// Executes the action returned by a command.
    /// </summary>
    /// <param name="action">
    /// 动作。
    /// Action.
    /// </param>
    /// <returns>
    /// 表示执行完成的任务。
    /// A task that represents the execution.
    /// </returns>
    Task ApplyActionAsync(CommandAction? action);
}
