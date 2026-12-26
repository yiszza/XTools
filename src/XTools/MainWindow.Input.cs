using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using XTools.Core.Input;

namespace XTools;

public partial class MainWindow
{
    /// <summary>
    /// 在非交互区域按住左键时拖动窗口；交互控件（文本、按钮、列表、滚动条等）保持原行为。
    /// Drags the window when the left button is pressed on a non-interactive area; interactive controls
    /// (text, buttons, lists, scrollbars, and so on) keep their normal behavior.
    /// </summary>
    private void OnWindowPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.ClickCount != 1 || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            return;
        }

        if (IsInteractiveDragSource(e.Source))
        {
            return;
        }

        BeginMoveDrag(e);
    }

    private static bool IsInteractiveDragSource(object? source)
    {
        for (var control = source as Control; control is not null; control = control.GetVisualParent() as Control)
        {
            if (
                control is TextBox
                    or Button
                    or ToggleButton
                    or ComboBox
                    or ComboBoxItem
                    or ItemsControl
                    or ScrollBar
                    or Slider
                    or MenuItem
                    or TabItem
                    or NumericUpDown
            )
            {
                return true;
            }
        }

        return false;
    }

    private async void OnWindowKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key is Key.LeftCtrl or Key.RightCtrl or Key.LeftShift or Key.RightShift
            or Key.LeftAlt or Key.RightAlt or Key.LWin or Key.RWin)
            return;

        if (_layoutSession is null)
        {
            EnsureSearchFocus();
        }

        var context = new KeyboardContext(
            _viewModel.IsHomeVisible,
            _layoutSession is not null,
            GetFocusArea(),
            e.KeyModifiers.HasFlag(KeyModifiers.Shift)
        );

        // 搜索框为空时按 Back：移除当前布局命令块，回到进入布局前的搜索状态。
        // Back on an empty search box removes the current layout command block and returns to the search state from before entering the layout.
        if (
            _layoutSession is not null
            && e.Key == Key.Back
            && string.IsNullOrEmpty(_viewModel.QueryText)
            && SearchBar.SearchInput.IsKeyboardFocusWithin
        )
        {
            e.Handled = true;
            await CloseLayoutAsync(restoreText: true, refresh: true).ConfigureAwait(true);
            return;
        }

        // 在窗口隧道阶段处理 Ctrl+V：TextBox 的类处理器会先吞掉 Ctrl+V，
        // 导致挂在 TextBox 上的 KeyDown 永远收不到 Key.V。
        // Ctrl+V is handled in the window tunnel phase: the TextBox class handler swallows Ctrl+V first,
        // so a KeyDown handler attached to the TextBox never receives Key.V.
        if (!context.IsLayoutOpen && e.Key == Key.V && e.KeyModifiers == KeyModifiers.Control)
        {
            e.Handled = true;
            await PasteFromClipboardAsync().ConfigureAwait(true);
            return;
        }

        // 键盘焦点固定留在搜索框；方向键只移动逻辑选中项。
        // Keyboard focus stays on the search box; arrow keys only move the logical selection.
        if (
            !context.IsHomeVisible
            && !context.IsLayoutOpen
            && e.KeyModifiers == KeyModifiers.None
            && e.Key is Key.Left or Key.Right or Key.Up or Key.Down
            && TryMoveLogicalFocus(e.Key)
        )
        {
            e.Handled = true;
            return;
        }

        var action = KeyboardRouter.Route(MapKey(e.Key), context);
        if (action == LauncherKeyAction.None)
        {
            return;
        }

        e.Handled = true;
        switch (action)
        {
            case LauncherKeyAction.Escape:
                await HandleEscapeAsync().ConfigureAwait(true);
                break;

            case LauncherKeyAction.ActivateHome:
                await _viewModel.ActivateHomeSelectionAsync().ConfigureAwait(true);
                break;

            case LauncherKeyAction.ActivateCommand:
                await _viewModel.ActivateTopSelectionAsync().ConfigureAwait(true);
                break;

            case LauncherKeyAction.ActivateResult:
                await ActivateSelectedAsync().ConfigureAwait(true);
                break;

            case LauncherKeyAction.MoveHomeLeft:
                _viewModel.MoveHomeSelection(-1, 0);
                break;

            case LauncherKeyAction.MoveHomeRight:
                _viewModel.MoveHomeSelection(1, 0);
                break;

            case LauncherKeyAction.MoveHomeUp:
                _viewModel.MoveHomeSelection(0, -1);
                break;

            case LauncherKeyAction.MoveHomeDown:
                _viewModel.MoveHomeSelection(0, 1);
                break;

            case LauncherKeyAction.MoveResultUp:
                MoveResults(-1);
                break;

            case LauncherKeyAction.MoveResultDown:
                MoveResults(1);
                break;

            case LauncherKeyAction.MoveCommandLeft:
                _viewModel.MoveTopSelection(-1);
                break;

            case LauncherKeyAction.MoveCommandRight:
                _viewModel.MoveTopSelection(1);
                break;

            case LauncherKeyAction.FocusNext:
                CycleFocus(forward: true);
                break;

            case LauncherKeyAction.FocusPrevious:
                CycleFocus(forward: false);
                break;
        }
    }

    private async Task PasteFromClipboardAsync()
    {
        var pasted = await _clipboard
            .TryCreateInputAsync(_viewModel.QueryText)
            .ConfigureAwait(true);
        if (pasted is not null)
        {
            await _viewModel.AddPastedInputAsync(pasted).ConfigureAwait(true);
            return;
        }

        // 剪贴板里只有单行文本时交还给 TextBox 默认粘贴。
        // When the clipboard holds single-line text only, hand off to the TextBox default paste.
        _bypassPasteIntercept = true;
        try
        {
            SearchBar.SearchInput.Paste();
        }
        finally
        {
            _bypassPasteIntercept = false;
        }
    }

    private void OnSearchPastingFromClipboard(object? sender, RoutedEventArgs e)
    {
        if (_bypassPasteIntercept || _viewModel.IsLayoutOpen || !_clipboard.HasInterceptableContent())
        {
            return;
        }

        // 先标记事件已处理，阻止 TextBox 把文件、图片或多行文本当普通文本插入。
        // Mark the event handled first so the TextBox does not insert files, images, or multi-line text as plain text.
        e.Handled = true;
        _ = PasteInterceptedAsync();
    }

    private async Task PasteInterceptedAsync()
    {
        var pasted = await _clipboard
            .TryCreateInputAsync(_viewModel.QueryText)
            .ConfigureAwait(true);
        if (pasted is not null)
        {
            await _viewModel.AddPastedInputAsync(pasted).ConfigureAwait(true);
        }
    }

    private bool _bypassPasteIntercept;

    private static LauncherKey MapKey(Key key) =>
        key switch
        {
            Key.Escape => LauncherKey.Escape,
            Key.Up => LauncherKey.Up,
            Key.Down => LauncherKey.Down,
            Key.Left => LauncherKey.Left,
            Key.Right => LauncherKey.Right,
            Key.Enter => LauncherKey.Enter,
            Key.Tab => LauncherKey.Tab,
            _ => LauncherKey.None,
        };

    private FocusArea GetFocusArea()
    {
        if (_layoutSession is not null)
        {
            return FocusArea.Layout;
        }

        if (SearchBar.SearchInput.IsKeyboardFocusWithin)
        {
            return FocusArea.SearchBox;
        }

        if (CommandStrip.IsKeyboardFocusWithin)
        {
            return FocusArea.CommandStrip;
        }

        return Results.IsKeyboardFocusWithin ? FocusArea.Results : FocusArea.Other;
    }

    private void EnsureSearchFocus()
    {
        if (!SearchBar.SearchInput.IsKeyboardFocusWithin)
        {
            SearchBar.FocusSearchBox(selectAll: false);
        }
    }

    /// <summary>
    /// 只移动逻辑选中项，不移动键盘焦点。
    /// Moves only the logical selection without moving keyboard focus.
    /// </summary>
    private bool TryMoveLogicalFocus(Key key)
    {
        var hasTop = _viewModel.HasSearchActions;
        var hasResults = _viewModel.ResultRows.Count > 0;
        if (!hasTop && !hasResults)
        {
            return false;
        }

        if (_viewModel.HasTopSelection)
        {
            switch (key)
            {
                case Key.Left:
                case Key.Up:
                    _viewModel.MoveTopSelection(-1);
                    CommandStrip.BringSelectedIntoView(_viewModel.SelectedTopItem);
                    return true;

                case Key.Right:
                    _viewModel.MoveTopSelection(1);
                    CommandStrip.BringSelectedIntoView(_viewModel.SelectedTopItem);
                    return true;

                case Key.Down:
                    if (hasResults)
                    {
                        FocusResults();
                    }
                    else
                    {
                        _viewModel.MoveTopSelection(1);
                        CommandStrip.BringSelectedIntoView(_viewModel.SelectedTopItem);
                    }

                    return true;
            }
        }

        if (_viewModel.SelectedRow is { } selected)
        {
            var rows = _viewModel.ResultRows;
            var index = rows.IndexOf(selected);

            if (key is Key.Left or Key.Right)
            {
                if (!hasTop)
                {
                    return false;
                }

                FocusTopRow();
                return true;
            }

            if (key == Key.Up)
            {
                if (index <= 0 && hasTop)
                {
                    FocusTopRow();
                }
                else
                {
                    _viewModel.MoveSelection(-1);
                    Results.ScrollToSelected();
                }

                return true;
            }

            if (key == Key.Down)
            {
                if (index >= rows.Count - 1 && hasTop)
                {
                    FocusTopRow();
                }
                else
                {
                    _viewModel.MoveSelection(1);
                    Results.ScrollToSelected();
                }

                return true;
            }
        }

        if (hasTop)
        {
            FocusTopRow();
            return true;
        }

        if (hasResults)
        {
            FocusResults();
            return true;
        }

        return false;
    }

    private void MoveResults(int delta)
    {
        EnsureSearchFocus();
        _viewModel.ClearTopSelection();
        if (_viewModel.SelectedRow is null)
        {
            _viewModel.SelectFirstResult();
        }
        else
        {
            _viewModel.MoveSelection(delta);
        }

        Results.ScrollToSelected();
    }

    private void CycleFocus(bool forward)
    {
        EnsureSearchFocus();
        var hasResults = _viewModel.ResultRows.Count > 0;
        var hasTop = _viewModel.HasSearchActions;

        if (!hasTop && !hasResults)
        {
            return;
        }

        // 搜索框始终拥有键盘焦点；Tab 只在逻辑上切换顶部行和结果列表。
        // The search box always holds keyboard focus; Tab only switches the logical selection between the top row and the result list.
        if (_viewModel.HasTopSelection)
        {
            if (hasResults)
            {
                FocusResults();
            }

            return;
        }

        if (_viewModel.SelectedRow is not null)
        {
            if (hasTop)
            {
                FocusTopRow();
            }

            return;
        }

        if (hasTop)
        {
            FocusTopRow();
        }
        else
        {
            FocusResults();
        }
    }

    private void FocusTopRow()
    {
        _viewModel.SelectTopItem(0);
        EnsureSearchFocus();
        CommandStrip.BringSelectedIntoView(_viewModel.SelectedTopItem);
    }

    private void FocusResults()
    {
        _viewModel.SelectFirstResult();
        EnsureSearchFocus();
        Results.ScrollToSelected();
    }

    private async Task HandleEscapeAsync()
    {
        if (_layoutSession is not null)
        {
            await CloseLayoutAsync(restoreText: true, refresh: true).ConfigureAwait(true);
            return;
        }

        if (_viewModel.RemoveLastInput())
        {
            return;
        }

        if (_viewModel.HasQueryText)
        {
            _viewModel.ClearAll();
            return;
        }

        HideWindow();
    }

    private async Task ActivateSelectedAsync()
    {
        if (_layoutSession is not null)
        {
            return;
        }

        if (_viewModel.SelectedRow is { } row)
        {
            await _viewModel.ActivateRowAsync(row).ConfigureAwait(true);
            return;
        }

        if (_viewModel.HasTopSelection)
        {
            await _viewModel.ActivateTopSelectionAsync().ConfigureAwait(true);
        }
    }
}
