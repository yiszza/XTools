using XTools.Contracts;
using XTools.Core.Search;
using XTools.ViewModels;
using Xunit;

namespace XTools.Ui.Tests;

public sealed class SearchCoordinatorTests
{
    [Fact]
    public async Task NewQueryPublishesFastGroupsEvenWhenOldRenderIsQueued()
    {
        var dispatcher = new QueuedDispatcher();
        var slow = new TaskCompletionSource<IReadOnlyList<CommandResultItem>>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var coordinator = new SearchCoordinator(dispatcher, (entry, input, _) =>
            entry.CommandId == "slow"
                ? slow.Task
                : Task.FromResult<IReadOnlyList<CommandResultItem>>(
                    [new() { Id = entry.CommandId, Title = input.Text }]));
        CommandGroup[] groups = [Group("slow"), Group("fast"), Group("other")];
        var snapshots = new List<IReadOnlyList<CommandGroup>>();

        var oldToken = coordinator.BeginQuery();
        var first = coordinator.QueryGroupsAsync(groups, LauncherInput.FromText("old"), oldToken, snapshots.Add);
        var second = coordinator.QueryGroupsAsync(groups, LauncherInput.FromText("new"),
            coordinator.BeginQuery(), snapshots.Add);

        dispatcher.Drain();
        Assert.True(oldToken.IsCancellationRequested);
        var partial = Assert.Single(snapshots);
        Assert.Equal(["fast", "other"], partial.Select(g => g.Entry.CommandId));
        Assert.All(partial, g => Assert.Equal("new", Assert.Single(g.Items).Title));

        slow.SetResult([]);
        await Task.WhenAll(first, second);
        dispatcher.Drain();
        Assert.Equal(2, snapshots.Count);
        Assert.Equal(["slow", "fast", "other"], snapshots.Last().Select(g => g.Entry.CommandId));
    }

    [Fact]
    public async Task CancelDiscardsBothQueuedAndLateResults()
    {
        var dispatcher = new QueuedDispatcher();
        var slow = new TaskCompletionSource<IReadOnlyList<CommandResultItem>>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var coordinator = new SearchCoordinator(dispatcher, (entry, _, _) =>
            entry.CommandId == "slow" ? slow.Task : Task.FromResult<IReadOnlyList<CommandResultItem>>([]));
        var snapshots = new List<IReadOnlyList<CommandGroup>>();
        var task = coordinator.QueryGroupsAsync([Group("fast"), Group("slow")],
            LauncherInput.FromText("query"), coordinator.BeginQuery(), snapshots.Add);

        coordinator.Cancel();
        dispatcher.Drain();
        slow.SetResult([]);
        await task;
        Assert.Empty(snapshots);
    }

    [Fact]
    public async Task CancellationStopsStartingFurtherProviders()
    {
        var calls = 0;
        using var cancel = new CancellationTokenSource();
        var coordinator = new SearchCoordinator(new QueuedDispatcher(), (_, _, _) =>
        {
            calls++;
            cancel.Cancel();
            return Task.FromResult<IReadOnlyList<CommandResultItem>>([]);
        });

        await coordinator.QueryGroupsAsync([Group("first"), Group("second")],
            LauncherInput.FromText("query"), cancel.Token, _ => Assert.Fail("Published a cancelled batch"));
        await coordinator.QueryGroupsAsync([Group("third")],
            LauncherInput.FromText("query"), cancel.Token, _ => Assert.Fail("Published a cancelled query"));
        Assert.Equal(1, calls);
    }

    [Fact]
    public async Task MalformedResultRowsDoNotHideValidResults()
    {
        var dispatcher = new QueuedDispatcher();
        var coordinator = new SearchCoordinator(dispatcher, (_, _, _) =>
            Task.FromResult<IReadOnlyList<CommandResultItem>>([
                null!,
                new() { Id = "", Title = "missing id" },
                new() { Id = "a", Title = null! },
                new() { Id = "a", Title = "valid" },
            ]));
        var snapshots = new List<IReadOnlyList<CommandGroup>>();
        await coordinator.QueryGroupsAsync([Group("one")],
            LauncherInput.FromText("query"), coordinator.BeginQuery(), snapshots.Add);
        dispatcher.Drain();

        var group = Assert.Single(Assert.Single(snapshots));
        Assert.Equal("valid", Assert.Single(group.Items).Title);
    }

    [Fact]
    public async Task CompletedQueryPublishesOnceWithStableScoresAndFirstDuplicate()
    {
        var dispatcher = new QueuedDispatcher();
        var coordinator = new SearchCoordinator(dispatcher, (_, _, _) =>
            Task.FromResult<IReadOnlyList<CommandResultItem>>([
                new() { Id = "a", Title = "first" },
                new() { Id = "b", Title = "second", Score = 0.5 },
                new() { Id = "c", Title = "third", Score = 0.5 },
                new() { Id = "a", Title = "duplicate", Score = 1 },
            ]));
        var snapshots = new List<IReadOnlyList<CommandGroup>>();
        await coordinator.QueryGroupsAsync([Group("one"), Group("two")],
            LauncherInput.FromText("query"), coordinator.BeginQuery(), snapshots.Add);
        dispatcher.Drain();

        Assert.All(Assert.Single(snapshots), group =>
            Assert.Equal(["second", "third", "first"], group.Items.Select(item => item.Title)));
    }

    [Fact]
    public async Task ResultGroupsCollapseIndependently()
    {
        await using var env = new UiTestEnvironment();
        var vm = env.ViewModel;
        CommandGroup[] groups = [Group("first", 5), Group("second", 8), Group("third", 4)];
        vm.BuildRows(groups);
        var more = vm.ResultRows.Where(row => row.IsMoreRow).ToArray();
        Assert.Equal(["first", "second"], more.Select(row => row.GroupEntry.CommandId));
        Assert.Equal(12, vm.ResultRows.Count(row => !row.IsMoreRow));

        await vm.ActivateRowAsync(more[0]);
        Assert.Equal(5, vm.ResultRows.Count(row => row.GroupEntry.CommandId == "first"));
        Assert.Same(more[1], Assert.Single(vm.ResultRows, row => row.IsMoreRow));

        vm.QueryText = "next";
        vm.BuildRows(groups);
        Assert.Equal(2, vm.ResultRows.Count(row => row.IsMoreRow));
    }


    private static CommandGroup Group(string id, int count = 0) => new()
    {
        Entry = new CommandEntry
        {
            PluginId = "test", PluginName = "Test", CommandId = id, Name = id,
            ReturnType = CommandReturnType.Results, Match = new() { InputTypes = [InputType.Text] },
        },
        Score = 1,
        Items = Enumerable.Range(1, count).Select(i => new CommandResultItem { Id = $"{i}", Title = $"{id}-{i}" }).ToArray(),
    };

    private sealed class QueuedDispatcher : IUiDispatcher
    {
        private readonly Queue<Action> _callbacks = new();
        public bool CheckAccess() => true;
        public void Post(Action action) => _callbacks.Enqueue(action);
        public Task InvokeAsync(Action action) => throw new NotSupportedException();
        public void Drain()
        {
            while (_callbacks.TryDequeue(out var callback))
            {
                callback();
            }
        }
    }
}
