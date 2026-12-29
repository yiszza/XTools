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

    private readonly Ref<Element> _inputRef = new();
    private readonly Ref<Element> _homeInner = new();
    private readonly Ref<Element> _resultsInner = new();
    private readonly Ref<Element> _layoutInner = new();
    private readonly ScrollController _resultScroll = new();
    private ComponentRefresh? _refresh;
    internal Task LayoutDetached { get; private set; } = Task.CompletedTask;
    private void TrackLayout(Task detached) => LayoutDetached = detached;
    private string? _message;
    private int _toastId;
    private bool _horizontalOverflow;
    private bool _measuredPlugin;

    protected override void OnMount()
    {
        base.OnMount();
        _refresh = new ComponentRefresh(RefreshModel);
        _refresh.Observe(Model, AffectsLauncher);
        _refresh.ObserveCollections(Model.RecentItems, Model.TopItems, Model.ResultRows, Model.SearchChips);
        FocusSearch();
        if (Root is { } root) root.LayoutCompleted += OnLayoutCompleted;
    }

    protected override void OnUnmount()
    {
        if (Root is { } root) root.LayoutCompleted -= OnLayoutCompleted;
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

    public async void Toast(string message)
    {
        var id = ++_toastId;
        _message = message;
        if (IsMounted) Invalidate();
        await Task.Delay(2000);
        if (id == _toastId && IsMounted) { _message = null; Invalidate(); }
    }

    // Selection and icon changes are rendered by their keyed children.
    private static bool AffectsLauncher(string? name) =>
        name is nameof(MainViewModel.QueryText) or nameof(MainViewModel.PlaceholderText)
            or nameof(MainViewModel.IsSearchReadOnly) or nameof(MainViewModel.IsLayoutOpen)
            or nameof(MainViewModel.ActiveLayout) or nameof(MainViewModel.IsHomeVisible)
            or nameof(MainViewModel.IsEmptyHintVisible);

    private void RefreshModel()
    {
        Invalidate();
        Root?.RequestAfterLayout(CollapseOverflowIfNeeded);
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
        var width = Model.IsLayoutOpen ? frame.Width - visible.Width + content.Width : 0;
        if (_inputRef.Current is InputElement input)
        {
            // 给多枚输入块旁的编辑框保留输入空间。
            // Keep room to type alongside multiple input chips.
            const int typingSpace = 160;
            width = Math.Max(width, frame.Width - input.GetBoundingClientRect().Width + typingSpace);
        }

        var desired = new AwAUI.Size(width, height);
        if (desired == DesiredSize && _measuredPlugin == Model.IsLayoutOpen) return;
        _measuredPlugin = Model.IsLayoutOpen;
        DesiredSize = desired;
        AppCore.RequestLauncherResize();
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
                current.HasClass("xt-result-item") || current.HasClass("xt-chip"))
                return;
            if (ReferenceEquals(current, Root?.RootElement)) break;
        }
        HostWindow?.BeginDragMove();
    }

    private async void OnPaste(ClipboardEvent e)
    {
        if (Model.IsLayoutOpen || !AppCore.PasteSource.HasInterceptableContent()) return;
        e.PreventDefault();
        await PasteFromClipboardAsync();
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
        var isCtrlV = !Model.IsLayoutOpen && e.Key is "v" or "V" && e.Modifiers == KeyModifiers.Control;

        if (key == LauncherKey.None && !isBack && !isCtrlV) return;

        if (isCtrlV)
        {
            // Let the native input insert single-line text at the caret or replace the selection.
            // Files and images may have no text, so handle them before the input requests text.
            if (!AppCore.PasteSource.HasInterceptableContent()) return;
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
                if (!Model.RemoveLastInput())
                {
                    if (Model.HasQueryText) Model.ClearAll(); else AppCore.Hide();
                }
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
            case LauncherKeyAction.MoveCommandLeft: Model.MoveTopSelection(-1); break;
            case LauncherKeyAction.MoveCommandRight: Model.MoveTopSelection(1); break;
            case LauncherKeyAction.FocusNext:
            case LauncherKeyAction.FocusPrevious:
                CycleFocus();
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
        "Enter" => LauncherKey.Enter,
        "Tab" => LauncherKey.Tab,
        _ => LauncherKey.None,
    };

    private bool TryMoveLogicalFocus(string key)
    {
        var hasTop = Model.HasSearchActions;
        var hasResults = Model.ResultRows.Count > 0;
        if (!hasTop && !hasResults) return false;

        if (Model.HasTopSelection)
        {
            switch (key)
            {
                case "ArrowLeft":
                case "ArrowUp":
                    Model.MoveTopSelection(-1);
                    return true;
                case "ArrowRight":
                    Model.MoveTopSelection(1);
                    return true;
                case "ArrowDown":
                    if (hasResults) Model.SelectFirstResult();
                    else Model.MoveTopSelection(1);
                    return true;
            }
        }

        if (Model.SelectedRow is { } selected)
        {
            var rows = Model.ResultRows;
            var index = rows.IndexOf(selected);
            if (key is "ArrowLeft" or "ArrowRight")
            {
                if (!hasTop) return false;
                Model.SelectTopItem(0);
                return true;
            }
            if (key == "ArrowUp")
            {
                if (index <= 0 && hasTop) Model.SelectTopItem(0);
                else Model.MoveSelection(-1);
                return true;
            }
            if (key == "ArrowDown")
            {
                if (index >= rows.Count - 1 && hasTop) Model.SelectTopItem(0);
                else Model.MoveSelection(1);
                return true;
            }
        }

        if (hasTop) { Model.SelectTopItem(0); return true; }
        if (hasResults) { Model.SelectFirstResult(); return true; }
        return false;
    }

    private void MoveResults(int delta)
    {
        Model.ClearTopSelection();
        if (Model.SelectedRow is null) Model.SelectFirstResult();
        else Model.MoveSelection(delta);
    }

    private void CycleFocus()
    {
        var hasResults = Model.ResultRows.Count > 0;
        var hasTop = Model.HasSearchActions;
        if (!hasTop && !hasResults) return;
        if (Model.HasTopSelection)
        {
            if (hasResults) Model.SelectFirstResult();
            return;
        }
        if (Model.SelectedRow is not null)
        {
            if (hasTop) Model.SelectTopItem(0);
            return;
        }
        if (hasTop) Model.SelectTopItem(0);
        else Model.SelectFirstResult();
    }

    private async Task PasteFromClipboardAsync()
    {
        var previous = Model.QueryText;
        var pasted = await AppCore.PasteSource.TryCreateInputAsync(previous);
        if (pasted is null || !IsMounted || HostWindow is { IsVisible: false } ||
            Model.IsLayoutOpen || Model.QueryText != previous) return;

        await Model.AddPastedInputAsync(pasted);
    }

    private void ScrollSelectedIntoView()
    {
        Root?.RequestAfterLayout(() =>
        {
            if (!IsMounted || Model.SelectedRow is not { } selected || _resultsInner.Current is not { } rows) return;
            var index = Model.ResultRows.IndexOf(selected);
            if (index >= 0 && index < rows.ChildCount)
                _ = _resultScroll.ScrollIntoView(rows.Children[index], ScrollAlignment.Nearest);
        });
    }
}
