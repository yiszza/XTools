using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using XTools.Contracts;
using XTools.Core.Manifest;
using XTools.Core.Search;
using XTools.Views.Main;
using Xunit;

namespace XTools.Ui.Tests;

public sealed class ResultNavigationTests
{
    [AvaloniaFact]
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

    [AvaloniaFact]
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

    [AvaloniaFact]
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

    [AvaloniaFact]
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
        Assert.Equal(560, vm.EstimatedListHeight);
        vm.BuildRows([]);
        Assert.Equal(120, vm.EstimatedListHeight);
    }

    [AvaloniaFact]
    public async Task ExpandedResultsKeepOffscreenSelectionVisibleInBothDirections()
    {
        await using var env = new UiTestEnvironment();
        var vm = env.ViewModel;
        vm.BuildRows([Group("large", 80)]);
        var view = new ResultListView { DataContext = vm };
        var window = new Window { Width = 480, Height = 240, Content = view };
        try
        {
            window.Show();
            await vm.ActivateRowAsync(Assert.Single(vm.ResultRows, row => row.IsMoreRow));
            window.UpdateLayout();
            var list = view.FindControl<ItemsControl>("List")!;
            foreach (var delta in new[] { 35, 1, -36 })
            {
                vm.MoveSelection(delta);
                view.ScrollToSelected();
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                var container = list.ContainerFromItem(vm.SelectedRow!);
                Assert.NotNull(container);
                var top = container.TranslatePoint(default, view)!.Value.Y;
                Assert.InRange(top, 0, view.Bounds.Height - container.Bounds.Height);
            }
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task PartialAppResultsDoNotCollapseRowsWhileFilesArePending()
    {
        await using var env = new UiTestEnvironment();
        var vm = env.ViewModel;
        var files = Group("files", 8);
        var apps = Group("apps", 1);
        var outcome = new SearchOutcome { HasQuery = true, Groups = [apps, files] };
        var input = LauncherInput.FromText("file");
        vm.BuildRows([apps, files]);
        var height = vm.EstimatedListHeight;
        var changes = 0;
        vm.ResultRows.CollectionChanged += (_, _) => changes++;
        var top = vm.SelectedTopItem!;
        top.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(top.IsSelected))
                changes++;
        };

        vm.PublishResults(input, outcome, [apps]);
        Assert.Equal(height, vm.EstimatedListHeight);
        vm.PublishResults(input, outcome, [apps, files]);
        Assert.Equal(0, changes);

        vm.PublishResults(input, outcome, [apps, new CommandGroup { Entry = files.Entry, Score = 1 }]);
        Assert.Empty(vm.ResultRows);
        Assert.Equal(120, vm.EstimatedListHeight);
    }

    [AvaloniaFact]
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

    [AvaloniaFact]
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

    private static CommandGroup Group(string id, int count) => new()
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
