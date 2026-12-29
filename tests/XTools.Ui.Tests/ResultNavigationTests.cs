using XTools.Contracts;
using XTools.Core.Manifest;
using XTools.Core.Search;
using Xunit;

namespace XTools.Ui.Tests;

public sealed class ResultNavigationTests
{
    [Fact]
    public async Task QuickAppsAndRowsHaveExclusiveSelectionAndClampAtBothEnds()
    {
        await using var env = new UiTestEnvironment();
        var vm = env.ViewModel;
        vm.BuildRows([Group("apps", 12), Group("results", 3)]);
        Assert.Equal(9, vm.TopItems.Count);
        Assert.Equal(9, vm.QuickApps.Count);
        Assert.Equal(3, vm.ResultRows.Count);
        Assert.Same(vm.QuickApps[0], vm.SelectedTopItem);
        Assert.Null(vm.SelectedRow);

        vm.MoveTopSelection(-1);
        Assert.Same(vm.QuickApps[0], vm.SelectedTopItem);
        vm.MoveTopSelection(20);
        Assert.Same(vm.QuickApps[8], vm.SelectedTopItem);
        Assert.Single(vm.TopItems, item => item.IsSelected);

        vm.SelectFirstResult();
        Assert.Null(vm.SelectedTopItem);
        Assert.DoesNotContain(vm.TopItems, item => item.IsSelected);
        Assert.Same(vm.ResultRows[0], vm.SelectedRow);
        vm.MoveSelection(10);
        Assert.Same(vm.ResultRows[2], vm.SelectedRow);
        vm.MoveSelection(-10);
        Assert.Same(vm.ResultRows[0], vm.SelectedRow);
        Assert.Single(vm.ResultRows, row => row.IsSelected);

        vm.SelectTopItem(2);
        Assert.Null(vm.SelectedRow);
        Assert.DoesNotContain(vm.ResultRows, row => row.IsSelected);
        vm.BuildRows([]);
        vm.MoveSelection(1);
        vm.MoveTopSelection(1);
        Assert.Null(vm.SelectedRow);
        Assert.False(vm.HasTopSelection);
        Assert.False(vm.HasSearchActions);
    }

    [Fact]
    public async Task RowReuseTracksIdAcrossReorderAndRefreshesHeaderTitleAndSubtitle()
    {
        await using var env = new UiTestEnvironment();
        var vm = env.ViewModel;
        var original = Group("notes", 2);
        vm.BuildRows([original]);
        var first = vm.ResultRows[0];
        var second = vm.ResultRows[1];
        Assert.True(first.IsSelected);
        Assert.True(first.ShowGroupHeader);
        Assert.False(second.HasSubtitle);

        vm.BuildRows([new CommandGroup
        {
            Entry = original.Entry, Score = 1,
            Items = [original.Items[1] with { Title = "Updated", Subtitle = "Details" }, original.Items[0]],
        }]);

        Assert.Same(second, vm.SelectedRow);
        Assert.True(second.ShowGroupHeader);
        Assert.Equal("Updated", second.Title);
        Assert.True(second.HasSubtitle);
        Assert.Equal("Details", second.Subtitle);
        Assert.Same(first, vm.ResultRows[1]);
        Assert.False(first.IsSelected);
        Assert.False(first.ShowGroupHeader);

        vm.BuildRows([original]);
        Assert.False(second.HasSubtitle);
        Assert.Empty(second.Subtitle);
    }

    [Fact]
    public async Task RowRefreshesIconWithoutLosingSelectionOrReusingStaleImage()
    {
        await using var env = new UiTestEnvironment();
        var vm = env.ViewModel;
        var group = Group("dynamic", 2);
        vm.BuildRows([group]);
        vm.MoveSelection(1);
        var row = vm.ResultRows[1];
        Assert.True(row.HasImage);

        vm.BuildRows([new CommandGroup
        {
            Entry = group.Entry, Score = 1,
            Items = [group.Items[0], group.Items[1] with { Icon = IconSpec.FromEmoji("A") }],
        }]);
        Assert.Same(row, vm.SelectedRow);
        Assert.False(row.HasImage);
        Assert.Equal("A", row.Emoji);
        vm.BuildRows([group]);
        Assert.Same(row, vm.SelectedRow);
        Assert.True(row.HasImage);
        Assert.False(row.HasEmoji);
    }

    [Fact]
    public async Task MoreRowAndUnnamedResultsHaveDistinctIdentities()
    {
        await using var env = new UiTestEnvironment();
        var vm = env.ViewModel;
        var group = Group("results", 6);
        var items = group.Items.ToArray();
        items[0] = items[0] with { Id = "\0more" };
        items[1] = items[1] with { Id = "" };
        items[2] = items[2] with { Id = "" };
        var batch = new CommandGroup { Entry = group.Entry, Score = 1, Items = items };
        vm.BuildRows([batch]);
        Assert.Equal(5, vm.ResultRows.Distinct().Count());
        Assert.Equal(items.Take(4).Select(item => item.Title), vm.ResultRows.Take(4).Select(row => row.Title));
        Assert.True(vm.ResultRows[^1].IsMoreRow);
        await vm.ActivateRowAsync(vm.ResultRows[^1]);
        Assert.Equal(items.Select(item => item.Title), vm.ResultRows.Select(row => row.Title));
    }

    [Fact]
    public async Task IdenticalItemIdsStaySeparateAcrossGroupsAndPluginReloads()
    {
        await using var env = new UiTestEnvironment();
        var vm = env.ViewModel;
        var first = Group("first", 1);
        var second = Group("second", 1);
        vm.BuildRows([first, second]);
        var stale = vm.ResultRows[0];
        Assert.Equal(stale.ItemId, vm.ResultRows[1].ItemId);
        Assert.Same(first.Entry, stale.GroupEntry);
        Assert.Same(second.Entry, vm.ResultRows[1].GroupEntry);

        var reloaded = Group("first", 1);
        vm.BuildRows([reloaded]);
        var current = Assert.Single(vm.ResultRows);
        Assert.NotSame(stale, current);
        Assert.False(stale.IsSelected);
        Assert.Same(reloaded.Entry, current.GroupEntry);
        Assert.Same(current, vm.SelectedRow);
    }

    [Fact]
    public async Task ExpandingLargeGroupCapsActualResultsWithoutDanglingMoreRow()
    {
        await using var env = new UiTestEnvironment();
        var vm = env.ViewModel;
        var large = Group("large", 130);
        vm.BuildRows([large, Group("next", 2)]);
        var more = Assert.Single(vm.ResultRows, row => row.IsMoreRow);
        await vm.ActivateRowAsync(more);
        Assert.Equal(large.Items.Take(100).Select(i => i.Id), vm.ResultRows.Select(row => row.ItemId));
        Assert.DoesNotContain(vm.ResultRows, row => row.IsMoreRow);
        Assert.Single(vm.ResultRows, row => row.ShowGroupHeader);
        vm.BuildRows([]);
        Assert.Empty(vm.ResultRows);
    }

    [Fact]
    public async Task ExpandedResultsKeepSelectionValidAcrossLargeMoves()
    {
        await using var env = new UiTestEnvironment();
        var vm = env.ViewModel;
        vm.BuildRows([Group("large", 80)]);
        await vm.ActivateRowAsync(Assert.Single(vm.ResultRows, row => row.IsMoreRow));
        foreach (var delta in new[] { 35, 1, -36, 500, -500 })
        {
            vm.MoveSelection(delta);
            Assert.NotNull(vm.SelectedRow);
            Assert.Contains(vm.SelectedRow, vm.ResultRows);
        }
    }


    [Fact]
    public async Task PartialAppResultsDoNotCollapseRowsWhileFilesArePending()
    {
        await using var env = new UiTestEnvironment();
        var vm = env.ViewModel;
        var files = Group("files", 8);
        var apps = Group("apps", 1);
        var outcome = new SearchOutcome { HasQuery = true, Groups = [apps, files] };
        var input = LauncherInput.FromText("file");
        vm.BuildRows([apps, files]);
        var previousRows = vm.ResultRows.ToArray();
        var changes = 0;
        vm.ResultRows.CollectionChanged += (_, _) => changes++;
        var top = vm.SelectedTopItem!;
        top.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(top.IsSelected))
                changes++;
        };

        vm.PublishResults(input, outcome, [apps]);
        Assert.Equal(previousRows, vm.ResultRows);
        vm.PublishResults(input, outcome, [apps, files]);
        Assert.Equal(0, changes);

        vm.PublishResults(input, outcome, [apps, new CommandGroup { Entry = files.Entry, Score = 1 }]);
        Assert.Empty(vm.ResultRows);
        Assert.Single(vm.QuickApps);
    }

    [Fact]
    public async Task LateResultsKeepTheSelectedRowOrAppAcrossReordering()
    {
        await using var env = new UiTestEnvironment();
        var vm = env.ViewModel;
        var fast = Group("fast", 3);
        var slow = Group("slow", 2);
        var apps = Group("apps", 3);
        var outcome = new SearchOutcome { HasQuery = true, Groups = [slow, fast, apps] };
        var input = LauncherInput.FromText("query");
        vm.PublishResults(input, outcome, [fast]);
        vm.MoveSelection(1);
        var selected = vm.SelectedRow;
        Assert.Same(fast.Entry, selected!.GroupEntry);
        Assert.Equal("item-1", selected.ItemId);
        vm.PublishResults(input, outcome, [slow, fast, apps]);
        Assert.Same(selected, vm.SelectedRow);
        Assert.False(vm.HasTopSelection);

        vm.SelectTopItem(2);
        var app = vm.SelectedTopItem;
        var reversed = new CommandGroup { Entry = apps.Entry, Score = 1, Items = apps.Items.Reverse().ToArray() };
        vm.PublishResults(input, outcome, [slow, fast, reversed]);
        Assert.Same(app, vm.SelectedTopItem);
        Assert.Null(vm.SelectedRow);
        Assert.Single(vm.TopItems, item => item.IsSelected);
    }

    [Fact]
    public async Task NarrowingResultsDoesNotClearMatchingRows()
    {
        await using var env = new UiTestEnvironment();
        var vm = env.ViewModel;
        var group = Group("files", 4);
        vm.BuildRows([group]);
        var counts = new List<int>();
        vm.ResultRows.CollectionChanged += (_, _) => counts.Add(vm.ResultRows.Count);
        vm.BuildRows([new CommandGroup { Entry = group.Entry, Score = 1, Items = group.Items.Take(3).ToArray() }]);
        Assert.Equal([3], counts);
    }

    internal static CommandGroup Group(string id, int count) => new()
    {
        Entry = new CommandEntry
        {
            PluginId = "builtin", PluginName = "Built-in", CommandId = id, Name = id,
            ReturnType = CommandReturnType.Results, Match = new MatchRule { InputTypes = [InputType.Text] },
        },
        Score = 1,
        Items = Enumerable.Range(0, count)
            .Select(i => new CommandResultItem { Id = $"item-{i}", Title = $"{id} {i}" }).ToArray(),
    };
}
