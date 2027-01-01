using AwAUI.Platform;
using AwAUI.UI;
using XTools.Core.Input;
using XTools.Desktop.Views.Components;
using XTools.Localization;
using XTools.Platform;
using XTools.ViewModels;

namespace XTools.Desktop.Views;

public partial class LauncherView
{
    private LauncherApplication AppCore => (LauncherApplication)App;
    private MainViewModel Model => AppCore.Model;
    // Keep command identity and activation order in the model. Only move a lone web
    // command to the footer when there are local matches to show above it.
    private CommandStripItemViewModel? WebAlternative =>
        Model.TopItems is [CommandStripItemViewModel { Entry.PluginId: "builtin", Entry.CommandId: "websearch" } web, ..]
        && Model.CommandItems.Count == 1 && (Model.TopItems.Count > 1 || Model.ResultRows.Count > 0) ? web : null;
    private int FirstTile => WebAlternative is null ? 0 : 1;
    private int TileCount => Model.TopItems.Count - FirstTile;
    private bool SingleAction => TileCount == 1;
    private string StripClass => !SingleAction ? "xt-command-strip"
        : Model.ResultRows.Count > 0 ? "xt-command-strip is-compact" : "xt-command-strip is-compact is-standalone";
    private string SearchPlaceholder => !Model.IsLayoutOpen && Model.HasInputItems
        ? Strings.search_with_input.CurrentValue : Model.PlaceholderText;
    private string EmptyHint => Model.HasQueryText
        ? string.Format(Strings.search_no_match.CurrentValue, Model.QueryText)
        : Strings.search_no_input_match.CurrentValue;

    private readonly Ref<Element> _inputRef = new();
    private readonly Ref<Element> _homeInner = new();
    private readonly Ref<Element> _homeGrid = new();
    private readonly ScrollController _homeScroll = new();
    private bool _homeExpanded;
    private bool _alignHomePage;
    private float _homeViewportHeight;
    private bool HasMoreHome => Model.RecentItems.Count > MainViewModel.QuickAccessItems;
    private string ExpandLabel => _homeExpanded ? Strings.home_collapse.CurrentValue
        : string.Format(Strings.home_show_all.CurrentValue, Model.RecentItems.Count);
    private readonly Ref<Element> _resultsInner = new();
    private readonly Ref<Element> _layoutInner = new();
    private readonly ScrollController _resultScroll = new();
    private ComponentRefresh? _refresh;
    internal Task LayoutDetached { get; private set; } = Task.CompletedTask;
    private void TrackLayout(Task detached) => LayoutDetached = detached;
    private ToastMessage? _message;
    private bool _horizontalOverflow;
    private bool _measuredPlugin;
    private bool _scrollPending;

    protected override void OnMount()
    {
        base.OnMount();
        _refresh = new ComponentRefresh(RefreshModel);
        _refresh.Observe(Model, AffectsLauncher);
        _refresh.ObserveCollections(Model.RecentItems, Model.TopItems, Model.ResultRows);
        FocusSearch();
        if (Root is { } root) root.LayoutCompleted += OnLayoutCompleted;
    }

    protected override void OnUnmount()
    {
        if (Root is { } root) root.LayoutCompleted -= OnLayoutCompleted;
        _scrollPending = false;
        _refresh?.Dispose();
        _refresh = null;
        base.OnUnmount();
    }

    public void FocusSearch(bool select = false)
    {
        if (_inputRef.Current is InputElement field)
        {
            field.Focus();
            if (select) field.SelectAll();
        }
    }

    internal string? ThemeValue(string token) => Root?.RootElement.GetStyleOverride(token);

    internal Task WaitForLayoutDetachAsync()
    {
        if (LayoutDetached.IsCompleted) return Task.CompletedTask;
        Invalidate();
        return PluginLayoutHost.WaitForDetachAsync(LayoutDetached, HostWindow);
    }

    public void RefreshFromHost() => Invalidate();

    public void Toast(ToastMessage message)
    {
        _message = message;
        if (IsMounted) Invalidate();
    }

    private void DismissToast(ToastMessage message)
    {
        if (!ReferenceEquals(_message, message)) return;
        _message = null;
        Invalidate();
    }

    // Selection and icon changes are rendered by their keyed children.
    private static bool AffectsLauncher(string? name) =>
        name is nameof(MainViewModel.QueryText) or nameof(MainViewModel.PlaceholderText)
            or nameof(MainViewModel.IsSearchReadOnly) or nameof(MainViewModel.IsLayoutOpen)
            or nameof(MainViewModel.ActiveLayout) or nameof(MainViewModel.IsHomeVisible)
            or nameof(MainViewModel.ShowingOnlyRecentItems)
            or nameof(MainViewModel.SearchChips) or nameof(MainViewModel.IsEmptyHintVisible);

    private void RefreshModel()
    {
        Invalidate();
        Root?.RequestAfterLayout(CollapseOverflowIfNeeded);
        // New groups can move the selection even when the selected object is unchanged.
        ScrollSelectedIntoView();
    }

    internal AwAUI.Size DesiredSize { get; private set; }

    private void OnLayoutCompleted(UIRoot root)
    {
        if (!IsMounted) return;
        var inner = Model.IsLayoutOpen ? _layoutInner.Current
            : Model.IsHomeVisible ? _homeInner.Current : _resultsInner.Current;
        if (inner?.Parent is not { } viewport || !inner.IsAttached) return;

        // 内容不参与滚动容器的高度压缩。用实际内容替换可视区，保留搜索栏、命令条、边框与间距。
        // Replace the viewport with its unshrunk content, keeping the measured header, strip, borders and gaps.
        var content = inner.GetBoundingClientRect();
        var visible = viewport.GetBoundingClientRect();
        if (!content.IsFinite || !visible.IsFinite) return;

        // 两个方向都用 auto 时，滚动条会彼此挤占空间，窗口变大后也无法消失。
        // Enable horizontal scrolling only for overflow so two scrollbars cannot keep each other visible.
        var overflow = Model.IsLayoutOpen && content.Width > visible.Width;
        if (_horizontalOverflow != overflow)
        {
            _horizontalOverflow = overflow;
            Invalidate();
        }

        var frame = root.ViewportSize;
        var height = frame.Height - visible.Height + content.Height;
        if (Model.IsHomeVisible && !Model.IsLayoutOpen && _homeGrid.Current is { } grid)
        {
            // 沿第三行的实际下沿收起，所有入口仍在同一个滚动区中。
            // Measure through the third row, keeping all shortcuts in one scrollable grid.
            const int count = MainViewModel.QuickAccessItems;
            if (!_homeExpanded && grid.ChildCount > count)
                height -= grid.GetBoundingClientRect().Bottom - grid.Children[count - 1].GetBoundingClientRect().Bottom;
            if (_homeViewportHeight != visible.Height)
            {
                _homeViewportHeight = visible.Height;
                ScrollSelectedIntoView();
            }
        }
        var width = Model.IsLayoutOpen ? frame.Width - visible.Width + content.Width : 0;
        if (_inputRef.Current is InputElement input)
        {
            // 给输入块旁的编辑框保留输入空间。
            // Keep room to type beside the input chip.
            const int typingSpace = 160;
            width = Math.Max(width, frame.Width - input.GetBoundingClientRect().Width + typingSpace);
        }

        var desired = new AwAUI.Size(width, height);
        if (desired == DesiredSize && _measuredPlugin == Model.IsLayoutOpen) return;
        _measuredPlugin = Model.IsLayoutOpen;
        DesiredSize = desired;
        AppCore.RequestLauncherResize();
    }

    private void ClearSearch()
    {
        Model.ClearAll();
        FocusSearch();
    }

    private void OnSearchInput(InputEvent e)
    {
        Model.QueryText = e.Value;
        if (Root is { } root) root.RequestAfterLayout(() => { if (IsMounted) CollapseOverflowIfNeeded(); });
    }

    // 文本超过 256 字或排版宽度超出输入框时折叠成文本块。
    private const int MaxInlineLength = 256;
    internal static bool ShouldCollapseOverflow(string text, double measuredWidth, double inputWidth) =>
        text.Length > 0 && (text.Length > MaxInlineLength || measuredWidth > inputWidth - 2);

    private void CollapseOverflowIfNeeded()
    {
        if (Model.IsLayoutOpen || _inputRef.Current is not InputElement field || Root is not { } root || field.ComputedStyle is not { } cs || root.TextEngine is not { } textEngine) return;
        var rect = field.GetBoundingClientRect();
        if (rect.Width <= 0 || field.Value is not { Length: > 0 } text || text != Model.QueryText) return;
        double MeasureWidth()
        {
            var style = new AwAUI.Text.ParagraphStyle
            {
                WhiteSpace = AwAUI.Text.WhiteSpace.NoWrap,
                TextStyle = new AwAUI.Text.TextStyle
                {
                    FontFamilies = cs.FontFamily?.Families.Select(f => f.Name).OfType<string>().ToArray() ?? [],
                    FontSize = cs.FontSize,
                    FontWeight = new AwAUI.Graphics.Text.FontWeight((int)MathF.Round(cs.FontWeight)),
                    FontStyle = cs.FontStyle switch
                    {
                        AwAUI.Css.Values.CssFontStyle.Italic => AwAUI.Graphics.Text.FontStyle.Italic,
                        AwAUI.Css.Values.CssFontStyle.Oblique => AwAUI.Graphics.Text.FontStyle.Oblique,
                        _ => AwAUI.Graphics.Text.FontStyle.Normal,
                    },
                },
            };
            var layout = textEngine.CreateLayout(text, style, 100000f);
            return Math.Max(layout.Width, layout.MaxIntrinsicWidth);
        }

        var measured = text.Length > MaxInlineLength ? 0 : MeasureWidth();
        if (ShouldCollapseOverflow(text, measured, rect.Width))
        {
            Model.CollapseQueryToChip();
            FocusSearch();
        }
    }

    private void OnSurfacePointerDown(PointerEvent e)
    {
        if (e.Button != 0 || e.ClickCount > 1) return;
        for (Element? current = e.Target as Element; current is not null; current = current.Parent)
        {
            if (current.Tag is "input" or "button" or "a" || current.HasClass("xt-tile") ||
                current.HasClass("xt-result-item") || current.HasClass("xt-chip") ||
                current.HasClass("xt-toast"))
                return;
            if (ReferenceEquals(current, Root?.RootElement)) break;
        }
        HostWindow?.BeginDragMove();
    }

    private async void OnPaste(ClipboardEvent e)
    {
        if (Model.IsLayoutOpen) return;
        e.PreventDefault();
        await PasteFromClipboardAsync();
    }

    private void ToggleHome()
    {
        _homeExpanded = !_homeExpanded;
        Invalidate();
        FocusSearch();
        ScrollSelectedIntoView();
    }

    private async void ShowClipboard()
    {
        if (!Model.IsHomeVisible) return;
        Model.QueryText = "cb ";
        FocusSearch();
        await Model.RefreshAsync();
    }

    private void OpenSettings() => AppCore.OpenSettings();

    private async void ActivateTile(IconCarrierViewModel item)
    {
        FocusSearch();
        if (item is HomeItemViewModel home)
        {
            await Model.ActivateHomeItemAsync(home);
        }
        else if (item is TopItemViewModel top)
        {
            var index = Model.TopItems.IndexOf(top);
            if (index < 0) return;
            Model.SelectTopItem(index);
            await Model.ActivateTopSelectionAsync();
        }
    }

    private async void ActivateRow(ResultRowViewModel row)
    {
        FocusSearch();
        await Model.ActivateRowAsync(row);
    }

    private FocusArea GetFocusArea()
    {
        if (Model.IsLayoutOpen) return FocusArea.Layout;
        if (_inputRef.Current is InputElement input && input.IsFocused) return FocusArea.SearchBox;
        return FocusArea.Other;
    }

    private void EnsureSearchFocus()
    {
        if (_inputRef.Current is InputElement { IsFocused: false } field) field.Focus();
    }

    private async void OnKeyDown(KeyEvent e)
    {
        if (e.IsComposing) return;
        var key = MapKey(e.Key);
        var isBack = key == LauncherKey.None && e.Key == "Backspace";
        var isPaste = !Model.IsLayoutOpen && (e.Key is "v" or "V" && e.Modifiers == KeyModifiers.Control ||
            e.Key == "Insert" && e.Modifiers == KeyModifiers.Shift);

        if (key == LauncherKey.None && !isBack && !isPaste) return;

        if (isPaste)
        {
            e.PreventDefault();
            e.StopPropagation();
            await PasteFromClipboardAsync();
            return;
        }

        if (isBack)
        {
            if (Model.IsLayoutOpen && string.IsNullOrEmpty(Model.QueryText) && IsEventFromLauncherInput(e))
            {
                e.PreventDefault();
                e.StopPropagation();
                await AppCore.CloseLayoutAsync(true, true);
                return;
            }
            if (!Model.IsLayoutOpen && string.IsNullOrEmpty(Model.QueryText) && Model.RemoveLastInput())
            {
                e.PreventDefault();
                e.StopPropagation();
            }
            return;
        }

        if (!Model.IsLayoutOpen) EnsureSearchFocus();
        var context = new KeyboardContext(Model.IsHomeVisible, Model.IsLayoutOpen, GetFocusArea(), (e.Modifiers & KeyModifiers.Shift) != 0);

        if (context.IsHomeVisible && !context.IsLayoutOpen && HasMoreHome &&
            e.Modifiers == KeyModifiers.None && key is LauncherKey.PageUp or LauncherKey.PageDown)
        {
            e.PreventDefault();
            e.StopPropagation();
            const int rows = MainViewModel.QuickAccessItems / MainViewModel.HomeColumns;
            _alignHomePage = true;
            Model.MoveHomeSelection(0, key == LauncherKey.PageDown ? rows : -rows);
            ScrollSelectedIntoView();
            return;
        }

        if (!context.IsHomeVisible && !context.IsLayoutOpen && e.Modifiers == KeyModifiers.None &&
            e.Key is "ArrowLeft" or "ArrowRight" or "ArrowUp" or "ArrowDown" && TryMoveLogicalFocus(e.Key))
        {
            e.PreventDefault();
            e.StopPropagation();
            ScrollSelectedIntoView();
            return;
        }

        var action = KeyboardRouter.Route(key, context);
        if (action == LauncherKeyAction.None) return;
        e.PreventDefault();
        e.StopPropagation();
        switch (action)
        {
            case LauncherKeyAction.Escape:
                if (Model.IsLayoutOpen) { await AppCore.CloseLayoutAsync(true, true); return; }
                if (Model.HasQueryText || Model.HasInputItems) Model.ClearAll();
                else AppCore.Hide();
                break;
            case LauncherKeyAction.ActivateHome:
                await Model.ActivateHomeSelectionAsync();
                break;
            case LauncherKeyAction.ActivateCommand:
                await Model.ActivateTopSelectionAsync();
                break;
            case LauncherKeyAction.ActivateResult:
                if (Model.SelectedRow is { } row) await Model.ActivateRowAsync(row);
                else if (Model.HasTopSelection) await Model.ActivateTopSelectionAsync();
                break;
            case LauncherKeyAction.MoveHomeLeft: Model.MoveHomeSelection(-1, 0); break;
            case LauncherKeyAction.MoveHomeRight: Model.MoveHomeSelection(1, 0); break;
            case LauncherKeyAction.MoveHomeUp: Model.MoveHomeSelection(0, -1); break;
            case LauncherKeyAction.MoveHomeDown: Model.MoveHomeSelection(0, 1); break;
            case LauncherKeyAction.MoveResultUp: MoveResults(-1); break;
            case LauncherKeyAction.MoveResultDown: MoveResults(1); break;
            case LauncherKeyAction.MoveResultPageUp: MovePage(-1); break;
            case LauncherKeyAction.MoveResultPageDown: MovePage(1); break;
            case LauncherKeyAction.MoveCommandLeft: Model.MoveTopSelection(-1); break;
            case LauncherKeyAction.MoveCommandRight: Model.MoveTopSelection(1); break;
            case LauncherKeyAction.FocusNext:
            case LauncherKeyAction.FocusPrevious:
                CycleFocus(action == LauncherKeyAction.FocusPrevious);
                break;
        }
        ScrollSelectedIntoView();
    }

    private bool IsEventFromLauncherInput(KeyEvent e)
    {
        for (Element? current = e.Target as Element; current is not null; current = current.Parent)
        {
            if (ReferenceEquals(current, _inputRef.Current)) return true;
        }
        return _inputRef.Current is InputElement launcherInput && launcherInput.IsFocused;
    }

    private static LauncherKey MapKey(string key) => key switch
    {
        "Escape" => LauncherKey.Escape,
        "ArrowUp" => LauncherKey.Up,
        "ArrowDown" => LauncherKey.Down,
        "ArrowLeft" => LauncherKey.Left,
        "ArrowRight" => LauncherKey.Right,
        "PageUp" => LauncherKey.PageUp,
        "PageDown" => LauncherKey.PageDown,
        "Enter" => LauncherKey.Enter,
        "Tab" => LauncherKey.Tab,
        _ => LauncherKey.None,
    };

    private bool TryMoveLogicalFocus(string key)
    {
        var hasRows = Model.ResultRows.Count > 0;
        var first = FirstTile;
        var count = TileCount;
        if (Model.TopItems.Count == 0 && !hasRows) return false;

        if (Model.SelectedTopItem is { } top)
        {
            var index = Model.TopItems.IndexOf(top) - first;
            if (index < 0)
            {
                // Web search is below the results, with wraparound to the first section.
                CycleFocus(key is "ArrowUp" or "ArrowLeft");
                return true;
            }

            const int columns = MainViewModel.HomeColumns;
            if (key is "ArrowLeft" or "ArrowRight")
            {
                Model.SelectTopItem(first + Math.Clamp(index + (key == "ArrowLeft" ? -1 : 1), 0, count - 1));
            }
            else if (key == "ArrowDown")
            {
                if ((index / columns + 1) * columns < count)
                    Model.SelectTopItem(first + Math.Min(index + columns, count - 1));
                else if (hasRows || first > 0) CycleFocus(false);
            }
            else if (index >= columns) Model.SelectTopItem(first + index - columns);
            else if (first > 0) Model.SelectTopItem(0);
            return true;
        }

        if (Model.SelectedRow is { } selected)
        {
            if (key is "ArrowLeft" or "ArrowRight")
            {
                if (!Model.HasSearchActions) return false;
                CycleFocus(key == "ArrowLeft");
                return true;
            }
            var up = key == "ArrowUp";
            var boundary = up ? 0 : Model.ResultRows.Count - 1;
            if (Model.ResultRows.IndexOf(selected) == boundary && Model.HasSearchActions) CycleFocus(up);
            else Model.MoveSelection(up ? -1 : 1);
            return true;
        }

        CycleFocus(false);
        return true;
    }

    private void MoveResults(int delta)
    {
        Model.ClearTopSelection();
        if (Model.SelectedRow is null) Model.SelectFirstResult();
        else Model.MoveSelection(delta);
    }

    private void MovePage(int direction)
    {
        if (Model.SelectedRow is not { } selected)
        {
            Model.SelectFirstResult();
            return;
        }

        if (_resultsInner.Current is not { Parent: { } viewport } rows) return;
        var index = Model.ResultRows.IndexOf(selected);
        if (index < 0 || index >= rows.ChildCount) return;

        // Count rendered rows, including group headers and the shorter expansion controls.
        var height = viewport.GetBoundingClientRect().Height;
        var start = rows.Children[index].GetBoundingClientRect();
        var target = index;
        for (var i = index + direction; i >= 0 && i < rows.ChildCount; i += direction)
        {
            var next = rows.Children[i].GetBoundingClientRect();
            var span = direction > 0 ? next.Bottom - start.Top : start.Bottom - next.Top;
            if (target != index && span > height) break;
            target = i;
        }
        Model.MoveSelection(target - index);
    }

    private void CycleFocus(bool reverse)
    {
        // Follow the displayed sections in either direction, skipping empty ones.
        const int results = -1;
        Span<int> sections = stackalloc int[3];
        var count = 0;
        if (TileCount > 0) sections[count++] = FirstTile;
        if (Model.ResultRows.Count > 0) sections[count++] = results;
        if (WebAlternative is not null) sections[count++] = 0;
        if (count == 0) return;

        var current = Model.SelectedRow is not null ? results
            : !Model.HasTopSelection ? -2 : Model.SelectedTopItem == WebAlternative ? 0 : FirstTile;
        var index = sections[..count].IndexOf(current);
        if (index >= 0 && count == 1) return;
        var target = index < 0 ? 0 : (index + (reverse ? -1 : 1) + count) % count;
        if (sections[target] == results) Model.SelectFirstResult();
        else Model.SelectTopItem(sections[target]);
    }

    private Task PasteFromClipboardAsync() =>
        Model.PasteAsync(AppCore.PasteSource, () => IsMounted && HostWindow is not { IsVisible: false });

    private void ScrollSelectedIntoView()
    {
        if (_scrollPending || Root is not { } root || Model.IsLayoutOpen) return;
        _scrollPending = true;
        root.RequestAfterLayout(() =>
        {
            _scrollPending = false;
            if (!IsMounted) return;
            var alignPage = _alignHomePage;
            _alignHomePage = false;
            if (Model.IsHomeVisible && _homeGrid.Current is { } grid && _homeInner.Current?.Parent is { } home)
            {
                var active = Model.RecentItems.FirstOrDefault(item => item.IsSelected);
                var tile = active is null ? -1 : Model.RecentItems.IndexOf(active);
                if (tile < 0 || tile >= grid.ChildCount) return;
                if (alignPage)
                {
                    const int count = MainViewModel.QuickAccessItems;
                    var top = grid.Children[tile / count * count].GetBoundingClientRect().Top;
                    var viewport = home.GetBoundingClientRect();
                    if (grid.Children[tile].GetBoundingClientRect().Bottom - top <= viewport.Height)
                    {
                        _ = _homeScroll.ScrollTo(0, _homeScroll.OffsetY + top - viewport.Top, ScrollAnimation.Instant);
                        return;
                    }
                }
                Reveal(home, grid.Children[tile], _homeScroll);
                return;
            }
            if (!Model.IsSearchResultsVisible || _resultsInner.Current is not { } rows) return;
            if (Model.SelectedRow is not { } selected)
            {
                if (_resultScroll.OffsetY > 0) _ = _resultScroll.ScrollTo(0, 0, ScrollAnimation.Instant);
                return;
            }
            var index = Model.ResultRows.IndexOf(selected);
            if (index < 0 || index >= rows.ChildCount || rows.Parent is not { } parent) return;
            Reveal(parent, rows.Children[index], _resultScroll);
        });
    }

    private static void Reveal(Element viewportElement, Element selected, ScrollController controller)
    {
        var viewport = viewportElement.GetBoundingClientRect();
        var bounds = selected.GetBoundingClientRect();
        var delta = bounds.Top < viewport.Top ? bounds.Top - viewport.Top
            : Math.Max(0, bounds.Bottom - viewport.Bottom);
        if (delta != 0) _ = controller.ScrollTo(0, controller.OffsetY + delta, ScrollAnimation.Instant);
    }
}
