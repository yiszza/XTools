using System.Collections.Specialized;
using System.ComponentModel;

namespace XTools.Desktop.Views;

/// <summary>One subscription scope per mount. Queued callbacks belong only to that mount.</summary>
internal sealed class ComponentRefresh(Action refresh) : IDisposable
{
    private readonly SynchronizationContext? _context = SynchronizationContext.Current;
    private volatile Action? _refresh = refresh;
    private INotifyPropertyChanged? _model;
    private Func<string?, bool>? _filter;
    private INotifyCollectionChanged[]? _collections;
    private int _scheduled;

    internal void Observe(INotifyPropertyChanged model, Func<string?, bool>? filter = null)
    {
        ObjectDisposedException.ThrowIf(_refresh is null, this);
        if (_model is not null) _model.PropertyChanged -= OnPropertyChanged;
        _model = model;
        _filter = filter;
        model.PropertyChanged += OnPropertyChanged;
    }

    internal void ObserveCollections(params INotifyCollectionChanged[] collections)
    {
        ObjectDisposedException.ThrowIf(_refresh is null, this);
        if (_collections is not null)
            foreach (var previous in _collections) previous.CollectionChanged -= OnCollectionChanged;
        _collections = collections;
        foreach (var collection in collections) collection.CollectionChanged += OnCollectionChanged;
    }

    private void OnPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (string.IsNullOrEmpty(e.PropertyName) || _filter is null || _filter(e.PropertyName))
            Request();
    }

    private void OnCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e) => Request();

    internal void Request()
    {
        if (_refresh is null) return;
        if (_context is null)
        {
            _refresh?.Invoke();
            return;
        }

        if (Interlocked.Exchange(ref _scheduled, 1) != 0) return;
        _context.Post(static state =>
        {
            var scope = (ComponentRefresh)state!;
            Interlocked.Exchange(ref scope._scheduled, 0);
            scope._refresh?.Invoke();
        }, this);
    }

    // Model mutations triggered by plugin events also belong on the UI thread.
    internal void Dispatch(Action action)
    {
        if (_refresh is null) return;
        if (_context is null || SynchronizationContext.Current == _context)
        {
            action();
        }
        else _context.Post(_ => { if (_refresh is not null) action(); }, null);
    }

    public void Dispose()
    {
        _refresh = null;
        if (_model is not null) _model.PropertyChanged -= OnPropertyChanged;
        _model = null;
        _filter = null;
        if (_collections is null) return;
        foreach (var collection in _collections) collection.CollectionChanged -= OnCollectionChanged;
        _collections = null;
    }
}
