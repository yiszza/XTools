using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using XTools.Localization;

namespace XTools.ViewModels;

public abstract partial class PluginListViewModel<T> : ObservableObject
{
    [ObservableProperty]
    private string _query = string.Empty;

    [ObservableProperty]
    private int _filterIndex;

    [ObservableProperty]
    private IReadOnlyList<T> _visibleItems = [];

    [ObservableProperty]
    private string _resultCount = string.Empty;

    [ObservableProperty]
    private bool _noMatches;

    protected abstract IReadOnlyList<T> Source { get; }
    protected abstract bool Matches(T item, string query);

    partial void OnQueryChanged(string value) => ApplyFilter();
    partial void OnFilterIndexChanged(int value) => ApplyFilter();

    protected static bool Contains(string query, params string[] fields) =>
        query.Length == 0 || fields.Any(field => field.Contains(query, StringComparison.CurrentCultureIgnoreCase));

    protected void ApplyFilter()
    {
        var query = Query.Trim();
        VisibleItems = Source.Where(item => Matches(item, query)).ToArray();
        ResultCount = string.Format(Strings.plugins_results.CurrentValue, VisibleItems.Count, Source.Count);
        NoMatches = Source.Count > 0 && VisibleItems.Count == 0;
    }

    [RelayCommand]
    private void ClearFilters()
    {
        Query = string.Empty;
        FilterIndex = 0;
    }
}
