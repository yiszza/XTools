using XTools.Core.Input;
using Xunit;

namespace XTools.Core.Tests;

public sealed class KeyboardRouterTests
{
    [Theory]
    [InlineData(LauncherKey.None, LauncherKeyAction.None)]
    [InlineData(LauncherKey.Left, LauncherKeyAction.MoveHomeLeft)]
    [InlineData(LauncherKey.Right, LauncherKeyAction.MoveHomeRight)]
    [InlineData(LauncherKey.Up, LauncherKeyAction.MoveHomeUp)]
    [InlineData(LauncherKey.Down, LauncherKeyAction.MoveHomeDown)]
    [InlineData(LauncherKey.Enter, LauncherKeyAction.ActivateHome)]
    [InlineData(LauncherKey.Escape, LauncherKeyAction.Escape)]
    public void HomeNavigationTakesPrecedenceOverFocus(LauncherKey key, LauncherKeyAction expected)
    {
        foreach (var focus in Enum.GetValues<FocusArea>())
            Assert.Equal(expected, KeyboardRouter.Route(key, new(true, false, focus, false)));
    }

    [Theory]
    [InlineData(LauncherKey.Left, FocusArea.SearchBox, LauncherKeyAction.None)]
    [InlineData(LauncherKey.Right, FocusArea.SearchBox, LauncherKeyAction.None)]
    [InlineData(LauncherKey.Left, FocusArea.Results, LauncherKeyAction.None)]
    [InlineData(LauncherKey.Right, FocusArea.Other, LauncherKeyAction.None)]
    [InlineData(LauncherKey.Left, FocusArea.CommandStrip, LauncherKeyAction.MoveCommandLeft)]
    [InlineData(LauncherKey.Right, FocusArea.CommandStrip, LauncherKeyAction.MoveCommandRight)]
    [InlineData(LauncherKey.Up, FocusArea.CommandStrip, LauncherKeyAction.MoveResultUp)]
    [InlineData(LauncherKey.Down, FocusArea.SearchBox, LauncherKeyAction.MoveResultDown)]
    [InlineData(LauncherKey.Enter, FocusArea.SearchBox, LauncherKeyAction.ActivateResult)]
    [InlineData(LauncherKey.Escape, FocusArea.Results, LauncherKeyAction.Escape)]
    public void ResultNavigationPreservesHorizontalCaretMovement(
        LauncherKey key, FocusArea focus, LauncherKeyAction expected) =>
        Assert.Equal(expected, KeyboardRouter.Route(key, new(false, false, focus, false)));

    [Theory]
    [InlineData(LauncherKey.PageUp, LauncherKeyAction.MoveResultPageUp)]
    [InlineData(LauncherKey.PageDown, LauncherKeyAction.MoveResultPageDown)]
    public void PageKeysOnlyNavigateLauncherResults(LauncherKey key, LauncherKeyAction action)
    {
        Assert.Equal(action, KeyboardRouter.Route(key, new(false, false, FocusArea.SearchBox, false)));
        Assert.Equal(LauncherKeyAction.None, KeyboardRouter.Route(key, new(true, false, FocusArea.SearchBox, false)));
        Assert.Equal(LauncherKeyAction.None, KeyboardRouter.Route(key, new(false, true, FocusArea.Layout, false)));
    }

    [Theory]
    [InlineData(false, LauncherKeyAction.FocusNext)]
    [InlineData(true, LauncherKeyAction.FocusPrevious)]
    public void TabCyclesAreasUnlessLayoutOwnsFocus(bool shift, LauncherKeyAction expected)
    {
        foreach (var focus in Enum.GetValues<FocusArea>())
        {
            Assert.Equal(expected, KeyboardRouter.Route(LauncherKey.Tab, new(false, false, focus, shift)));
            Assert.Equal(LauncherKeyAction.None, KeyboardRouter.Route(LauncherKey.Tab, new(false, true, focus, shift)));
        }
    }
}
