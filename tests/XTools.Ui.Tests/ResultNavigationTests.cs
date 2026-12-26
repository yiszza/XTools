using Avalonia.Headless.XUnit;
using XTools.Contracts;
using XTools.Core.Manifest;
using XTools.Core.Search;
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
