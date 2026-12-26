using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using XTools.Localization;

namespace XTools.Views.Settings;

/// <summary>
/// 设置页共用的轻量对话框。
/// A lightweight dialog shared by the settings pages.
/// </summary>
internal static class DialogHelper
{
    /// <summary>
    /// 显示只有一个“确定”按钮的提示框。
    /// Shows an alert with a single OK button.
    /// </summary>
    /// <param name="anchor">
    /// 用于定位父窗口的控件。
    /// The control used to locate the owner window.
    /// </param>
    /// <param name="title">
    /// 标题。
    /// The title.
    /// </param>
    /// <param name="message">
    /// 内容。
    /// The message content.
    /// </param>
    /// <returns>
    /// 表示关闭完成的任务。
    /// A task that completes when the dialog closes.
    /// </returns>
    public static async Task ShowAsync(Visual anchor, string title, string message)
    {
        var owner = TopLevel.GetTopLevel(anchor) as Window;
        if (owner is null)
        {
            return;
        }

        var dialog = CreateWindow(title);
        var close = new Button { Content = Strings.common_ok.CurrentValue };
        close.Click += (_, _) => dialog.Close();
        dialog.Content = CreateContent(message, [close]);
        await dialog.ShowDialog(owner);
    }

    /// <summary>
    /// 显示确认框。
    /// Shows a confirmation dialog.
    /// </summary>
    /// <param name="anchor">
    /// 用于定位父窗口的控件。
    /// The control used to locate the owner window.
    /// </param>
    /// <param name="title">
    /// 标题。
    /// The title.
    /// </param>
    /// <param name="message">
    /// 内容。
    /// The message content.
    /// </param>
    /// <param name="confirmText">
    /// 确认按钮文字。
    /// The text of the confirm button.
    /// </param>
    /// <returns>
    /// 用户确认时为 <see langword="true"/>。
    /// Is <see langword="true"/> when the user confirms.
    /// </returns>
    public static async Task<bool> ConfirmAsync(
        Visual anchor,
        string title,
        string message,
        string? confirmText = null)
    {
        var owner = TopLevel.GetTopLevel(anchor) as Window;
        if (owner is null)
        {
            return false;
        }

        var completion = new TaskCompletionSource<bool>();
        var dialog = CreateWindow(title);
        var confirm = new Button { Content = confirmText ?? Strings.common_ok.CurrentValue };
        var cancel = new Button { Content = Strings.common_cancel.CurrentValue };
        confirm.Click += (_, _) =>
        {
            completion.TrySetResult(true);
            dialog.Close();
        };
        cancel.Click += (_, _) =>
        {
            completion.TrySetResult(false);
            dialog.Close();
        };
        dialog.Closed += (_, _) => completion.TrySetResult(false);
        dialog.Content = CreateContent(message, [cancel, confirm]);
        await dialog.ShowDialog(owner);
        return await completion.Task;
    }

    private static Window CreateWindow(string title) => new()
    {
        Title = title,
        Width = 480,
        Height = 230,
        CanResize = false,
        WindowStartupLocation = WindowStartupLocation.CenterOwner,
    };

    private static Control CreateContent(string message, IReadOnlyList<Button> buttons)
    {
        var row = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            HorizontalAlignment = HorizontalAlignment.Right,
        };

        foreach (var button in buttons)
        {
            row.Children.Add(button);
        }

        return new StackPanel
        {
            Margin = new Thickness(20),
            Spacing = 18,
            Children =
            {
                new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap },
                row,
            },
        };
    }
}
