using XTools.Platform;
using AwAUI.UI;

namespace XTools.Desktop.Views.Dialogs;

public partial class ReadmeWindowView
{
    private void CloseWindow() => HostWindow?.Close();
    private void OnKeyDown(KeyEvent e) { if (e.Key == "Escape") { e.PreventDefault(); CloseWindow(); } }
}
