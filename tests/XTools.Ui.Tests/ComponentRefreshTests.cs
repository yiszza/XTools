using System.Collections.ObjectModel;
using System.ComponentModel;
using XTools.Desktop.Views;
using Xunit;

namespace XTools.Ui.Tests;

public sealed class ComponentRefreshTests
{
    private sealed class QueueContext : SynchronizationContext
    {
        public Queue<Action> Pending { get; } = new();
        public override void Post(SendOrPostCallback d, object? state) => Pending.Enqueue(() => d(state));
    }

    private sealed class Model : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler? PropertyChanged;
        public bool Observed => PropertyChanged is not null;
        public void Raise(string? name) => PropertyChanged?.Invoke(this, new(name));
    }

    [Fact]
    public void RebindingAndUnmountDropOldSubscriptionsAndQueuedRefreshes()
    {
        var queue = new QueueContext();
        var original = SynchronizationContext.Current;
        var count = 0;
        ComponentRefresh refresh;
        SynchronizationContext.SetSynchronizationContext(queue);
        try { refresh = new ComponentRefresh(() => count++); }
        finally { SynchronizationContext.SetSynchronizationContext(original); }

        var first = new Model();
        var second = new Model();
        var items = new ObservableCollection<int>();
        refresh.Observe(first);
        refresh.Observe(second, name => name == "Icon");
        refresh.ObserveCollections(items);
        Assert.False(first.Observed);
        second.Raise("Ignored");
        Assert.Empty(queue.Pending);
        second.Raise("Icon");
        second.Raise(null);
        items.Add(1);
        Assert.Single(queue.Pending);
        queue.Pending.Dequeue()();
        Assert.Equal(1, count);

        second.Raise("");
        refresh.Dispatch(() => count++);
        Assert.Equal(2, queue.Pending.Count);
        refresh.Dispose();
        Assert.False(second.Observed);
        while (queue.Pending.TryDequeue(out var callback)) callback();
        items.Add(2);
        refresh.Request();
        refresh.Dispatch(() => count++);
        Assert.Empty(queue.Pending);
        Assert.Equal(1, count);
    }
}
