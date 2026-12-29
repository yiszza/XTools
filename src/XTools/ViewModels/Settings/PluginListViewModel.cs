using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using XTools.Localization;

namespace XTools.ViewModels;

public abstract partial class PluginListViewModel<T> : ObservableObject where T : INotifyPropertyChanged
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

    // 只监听当前可见的行，筛选或替换目录后立即断开旧行。
    // Keep row subscriptions scoped to the current filter and catalog.
    internal IDisposable Observe(Action refresh) => new Observer(this, refresh);

    private sealed class Observer : IDisposable
    {
        private readonly PluginListViewModel<T> _page;
        private readonly Action _refresh;
        private IReadOnlyList<T> _rows = [];

        public Observer(PluginListViewModel<T> page, Action refresh)
        {
            _page = page;
            _refresh = refresh;
            page.PropertyChanged += OnChanged;
            ObserveRows(page.VisibleItems);
        }

        private void ObserveRows(IReadOnlyList<T> rows)
        {
            foreach (var row in _rows) row.PropertyChanged -= OnChanged;
            _rows = rows;
            foreach (var row in rows) row.PropertyChanged += OnChanged;
        }

        private void OnChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (ReferenceEquals(sender, _page) && e.PropertyName == nameof(VisibleItems))
                ObserveRows(_page.VisibleItems);
            _refresh();
        }

        public void Dispose()
        {
            _page.PropertyChanged -= OnChanged;
            ObserveRows([]);
        }
    }

    [RelayCommand]
    private void ClearFilters()
    {
        Query = string.Empty;
        FilterIndex = 0;
    }
}
