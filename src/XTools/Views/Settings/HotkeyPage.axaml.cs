using Avalonia.Controls;
using Avalonia;
using Avalonia.Input;
using Avalonia.Interactivity;
using XTools.Core.Settings;
using XTools.Localization;
using XTools.ViewModels;

namespace XTools.Views.Settings;

/// <summary>
/// 热键设置页。
/// The hotkey settings page.
/// </summary>
public partial class HotkeyPage : UserControl
{
    /// <summary>
    /// 创建热键页。
    /// Creates the hotkey page.
    /// </summary>
    /// <param name="viewModel">
    /// 视图模型。
    /// The view model.
    /// </param>
    public HotkeyPage(HotkeyPageViewModel viewModel)
    {
        InitializeComponent();
        ViewModel = viewModel;
        DataContext = viewModel;
    }

    /// <summary>
    /// 视图模型。
    /// The view model.
    /// </summary>
    public HotkeyPageViewModel ViewModel { get; }

    private void OnChangeClick(object? sender, RoutedEventArgs e)
    {
        ViewModel.BeginRecording((sender as Button)?.DataContext as CommandHotkeyRow);
        RecordArea.Focus();
        RecordArea.BringIntoView();
    }

    private void OnRemoveClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: CommandHotkeyRow row })
            ViewModel.Change(row, "");
    }

    private void OnResetClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: CommandHotkeyRow row })
            ViewModel.Change(row, null);
    }

    private void OnRestoreDefaultClick(object? sender, RoutedEventArgs e) => ViewModel.RestoreDefaultCommand.Execute(null);

    private void OnRecordKeyDown(object? sender, KeyEventArgs e)
    {
        if (!ViewModel.IsRecording)
        {
            return;
        }

        e.Handled = true;

        if (e.Key == Key.Escape)
        {
            ViewModel.CancelRecording();
            return;
        }

        var virtualKey = ToVirtualKey(e.Key);
        if (virtualKey == 0)
        {
            ViewModel.UpdateRecordingPreview(Strings.hotkey_recording.CurrentValue);
            return;
        }

        var parts = new List<string>(5);
        if (e.KeyModifiers.HasFlag(KeyModifiers.Control))
        {
            parts.Add("Ctrl");
        }

        if (e.KeyModifiers.HasFlag(KeyModifiers.Alt))
        {
            parts.Add("Alt");
        }

        if (e.KeyModifiers.HasFlag(KeyModifiers.Shift))
        {
            parts.Add("Shift");
        }

        if (e.KeyModifiers.HasFlag(KeyModifiers.Meta))
        {
            parts.Add("Win");
        }

        parts.Add(HotkeyGesture.FormatKey(virtualKey));
        ViewModel.CommitRecording(string.Join('+', parts));
    }

    private static uint ToVirtualKey(Key key) => key switch
    {
        >= Key.A and <= Key.Z => (uint)('A' + (key - Key.A)),
        >= Key.D0 and <= Key.D9 => (uint)('0' + (key - Key.D0)),
        >= Key.NumPad0 and <= Key.NumPad9 => (uint)(0x60 + (key - Key.NumPad0)),
        >= Key.F1 and <= Key.F24 => (uint)(0x70 + (key - Key.F1)),
        Key.Space => 0x20,
        Key.Tab => 0x09,
        Key.Enter => 0x0D,
        Key.Escape => 0x1B,
        Key.Back => 0x08,
        Key.Delete => 0x2E,
        Key.Insert => 0x2D,
        Key.Home => 0x24,
        Key.End => 0x23,
        Key.PageUp => 0x21,
        Key.PageDown => 0x22,
        Key.Left => 0x25,
        Key.Up => 0x26,
        Key.Right => 0x27,
        Key.Down => 0x28,
        Key.OemMinus => 0xBD,
        Key.OemPlus => 0xBB,
        Key.OemComma => 0xBC,
        Key.OemPeriod => 0xBE,
        Key.OemQuestion => 0xBF,
        Key.OemSemicolon => 0xBA,
        Key.OemQuotes => 0xDE,
        Key.OemOpenBrackets => 0xDB,
        Key.OemCloseBrackets => 0xDD,
        Key.OemPipe => 0xDC,
        Key.OemTilde => 0xC0,
        _ => 0,
    };
}
