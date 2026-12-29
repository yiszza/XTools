using XTools.Platform;
using AwAUI.UI;

namespace XTools.Desktop.Views.Dialogs;

public partial class InstallConfirmDialogView
{
    private void Confirm() => HostWindow?.Close(true);
    private void Cancel() => HostWindow?.Close(false);
    private void OnKeyDown(KeyEvent e)
    {
        if (e.Key == "Escape") { e.PreventDefault(); Cancel(); }
        else if (e.Key == "Enter" && !IsError) { e.PreventDefault(); Confirm(); }
    }
}
