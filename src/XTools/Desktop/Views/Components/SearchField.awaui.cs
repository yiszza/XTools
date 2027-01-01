using AwAUI.UI;

namespace XTools.Desktop.Views.Components;

public partial class SearchField
{
    private readonly Ref<Element> _localField = new();
    private Ref<Element> Field => InputRef ?? _localField;

    private void OnInput(InputEvent e) => Changed(e.Value);

    private void OnFieldKeyDown(KeyEvent e)
    {
        if (!e.IsComposing && e.Key == "Escape" && Value.Length > 0)
        {
            e.PreventDefault();
            e.StopPropagation();
            Clear();
            return;
        }
        KeyDown?.Invoke(e);
    }

    private void Clear()
    {
        Changed("");
        Field.Current?.Focus();
    }
}
