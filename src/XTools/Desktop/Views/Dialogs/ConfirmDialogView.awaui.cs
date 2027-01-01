using AwAUI.UI;

namespace XTools.Desktop.Views.Dialogs;

public partial class ConfirmDialogView
{
    private void Confirm() => HostWindow?.Close(true);
    private void Cancel() => HostWindow?.Close(false);
    private void OnKeyDown(KeyEvent e)
    {
        if (e.Key == "Escape") { e.PreventDefault(); Cancel(); }
        // A focused button must receive Enter itself, especially when the user has tabbed to Cancel.
        else if (e.Key == "Enter" && e.Target is not Element { IsFocusable: true })
        {
            e.PreventDefault();
            if (!Destructive) Confirm();
        }
    }
}
