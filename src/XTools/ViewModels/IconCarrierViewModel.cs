using CommunityToolkit.Mvvm.ComponentModel;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Media.Imaging;
using XTools.Contracts;
using XTools.Platform;

namespace XTools.ViewModels;

/// <summary>
/// 带图标的列表项基类：图片、表情符号与默认字形三者取其一。
/// Base class for list items that carry an icon; exactly one of image, emoji or default glyph is shown.
/// </summary>
public abstract partial class IconCarrierViewModel : ObservableObject
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasImage))]
    [NotifyPropertyChangedFor(nameof(ShowGlyph))]
    private Bitmap? _image;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasEmoji))]
    [NotifyPropertyChangedFor(nameof(ShowGlyph))]
    private string? _emoji;

    [ObservableProperty]
    private string _glyph = "\uE8A5";

    /// <summary>
    /// 是否有图片。
    /// Whether an image is present.
    /// </summary>
    public bool HasImage => Image is not null;

    /// <summary>
    /// 是否有表情符号。
    /// Whether an emoji is present.
    /// </summary>
    public bool HasEmoji => !string.IsNullOrEmpty(Emoji);

    /// <summary>
    /// 是否显示默认字形。
    /// Whether the default glyph is shown.
    /// </summary>
    public bool ShowGlyph => !HasImage && !HasEmoji;

    private bool _isSelected;

    /// <summary>
    /// 是否为当前键盘选中项。
    /// Whether this item is the current keyboard selection.
    /// </summary>
    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (SetProperty(ref _isSelected, value))
            {
                OnPropertyChanged(nameof(SelectionBrush));
                OnPropertyChanged(nameof(SelectionBorderBrush));
            }
        }
    }

    private bool _isHovered;

    /// <summary>
    /// 鼠标是否悬停在该项上；键盘选中项与悬停项共用同一套背景反馈。
    /// Whether the pointer hovers this item; hover and keyboard selection share one background treatment.
    /// </summary>
    public bool IsHovered
    {
        get => _isHovered;
        set
        {
            if (SetProperty(ref _isHovered, value))
            {
                OnPropertyChanged(nameof(SelectionBrush));
                OnPropertyChanged(nameof(SelectionBorderBrush));
            }
        }
    }

    /// <summary>
    /// 背景画刷：选中用很淡的强调色染底，悬停用 Fluent 的 subtle fill，其余透明。
    /// 画刷按强调色与主题缓存，避免每次绑定求值都新建对象（结果列表每次滚动/刷新都会重新求值）。
    /// Background brush: a very light accent wash while selected, the Fluent subtle fill on hover, transparent otherwise.
    /// Brushes are cached per accent and theme so binding evaluation (which re-runs on every scroll or refresh) does not allocate.
    /// </summary>
    public IBrush SelectionBrush
    {
        get
        {
            if (IsSelected)
            {
                return SelectedFill();
            }

            return IsHovered ? HoverFill : Brushes.Transparent;
        }
    }

    /// <summary>
    /// 描边画刷：只用于网格/命令条图标块，用强调色细描边压住选中轮廓。
    /// Border brush used by grid and command-strip tiles: a hairline accent outline frames the selection.
    /// </summary>
    public IBrush SelectionBorderBrush =>
        IsSelected ? SelectedStroke() : Brushes.Transparent;

    private static readonly IBrush HoverFill = new ImmutableSolidColorBrush(Color.FromArgb(12, 0, 0, 0));
    private static readonly object BrushGate = new();
    private static IBrush _selectedFill = Brushes.Transparent;
    private static IBrush _selectedStroke = Brushes.Transparent;
    private static Color _selectedAccent;
    private static bool _selectedDark;
    private static bool _selectedValid;

    private static IBrush SelectedFill()
    {
        RefreshSelectedBrushes();
        return _selectedFill;
    }

    private static IBrush SelectedStroke()
    {
        RefreshSelectedBrushes();
        return _selectedStroke;
    }

    private static void RefreshSelectedBrushes()
    {
        var accent = ThemeService.CurrentAccent;
        var dark = ThemeService.IsDark;
        lock (BrushGate)
        {
            if (_selectedValid && _selectedAccent == accent && _selectedDark == dark)
            {
                return;
            }

            _selectedFill = new ImmutableSolidColorBrush(
                Color.FromArgb(dark ? (byte)40 : (byte)24, accent.R, accent.G, accent.B)
            );
            _selectedStroke = new ImmutableSolidColorBrush(
                Color.FromArgb(dark ? (byte)120 : (byte)104, accent.R, accent.G, accent.B)
            );
            _selectedAccent = accent;
            _selectedDark = dark;
            _selectedValid = true;
        }
    }

    /// <summary>
    /// 强调色或主题变化后刷新绑定。
    /// Refreshes the bindings after the accent color or theme changes.
    /// </summary>
    public void RefreshSelectionBrush()
    {
        OnPropertyChanged(nameof(SelectionBrush));
        OnPropertyChanged(nameof(SelectionBorderBrush));
    }

    /// <summary>
    /// 按图标描述加载图片。
    /// Loads an image from the supplied icon spec.
    /// </summary>
    /// <param name="icons">
    /// 图标服务。
    /// Icon service.
    /// </param>
    /// <param name="spec">
    /// 插件提供的图标描述。
    /// Icon spec supplied by the plugin.
    /// </param>
    /// <param name="fallbackPath">
    /// 没有描述时使用的路径。
    /// Path used when no spec is supplied.
    /// </param>
    /// <param name="size">
    /// 像素尺寸。
    /// Pixel size.
    /// </param>
    /// <returns>
    /// 表示加载完成的任务。
    /// A task that represents the load.
    /// </returns>
    protected async Task LoadIconAsync(IconService icons, IconSpec? spec, string? fallbackPath, uint size)
    {
        if (spec?.Kind == IconKind.Emoji)
        {
            Emoji = spec.Value;
            return;
        }

        var path = spec is { Kind: IconKind.File, Value: { } value } ? value : fallbackPath;
        var image = await icons.GetAsync(path, size);
        if (image is not null)
        {
            Image = image;
        }
    }

    /// <summary>
    /// 同步优先的图标加载：命中缓存时直接取位图，未命中才排入异步加载。
    /// 每键重建结果行时，绝大多数图标已在缓存里，这一步省掉大量无谓的任务与线程切换。
    /// Icon loading with a synchronous fast path: a cache hit assigns the bitmap directly and only a miss is queued.
    /// Result rows rebuilt on every keystroke find most icons already cached, which avoids pointless tasks and switches.
    /// </summary>
    /// <param name="icons">
    /// 图标服务。
    /// Icon service.
    /// </param>
    /// <param name="spec">
    /// 插件提供的图标描述。
    /// Icon spec supplied by the plugin.
    /// </param>
    /// <param name="fallbackPath">
    /// 没有描述时使用的路径。
    /// Path used when no spec is supplied.
    /// </param>
    /// <param name="size">
    /// 像素尺寸。
    /// Pixel size.
    /// </param>
    protected void LoadIcon(IconService icons, IconSpec? spec, string? fallbackPath, uint size)
    {
        if (spec?.Kind == IconKind.Emoji)
        {
            Emoji = spec.Value;
            return;
        }

        var path = spec is { Kind: IconKind.File, Value: { } value } ? value : fallbackPath;
        if (icons.TryGetCached(path, size, out var cached))
        {
            if (cached is not null)
            {
                Image = cached;
            }

            return;
        }

        _ = LoadIconAsync(icons, spec, fallbackPath, size);
    }
}
