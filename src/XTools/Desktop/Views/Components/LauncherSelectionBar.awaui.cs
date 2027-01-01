using XTools.ViewModels;

namespace XTools.Desktop.Views.Components;

public partial class LauncherSelectionBar
{
    private ComponentRefresh? _refresh;

    protected override void OnMount()
    {
        base.OnMount();
        _refresh = new ComponentRefresh(Invalidate);
        _refresh.ObserveCollections(Model.RecentItems, Model.TopItems);
        _refresh.Observe(Model, name => name == nameof(MainViewModel.SelectionCaption));
    }

    protected override void OnUnmount()
    {
        _refresh?.Dispose();
        _refresh = null;
        base.OnUnmount();
    }
}
