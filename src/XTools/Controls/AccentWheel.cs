using System.Collections.Specialized;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using XTools.Core.Settings;
using XTools.ViewModels;

namespace XTools.Controls;

/// <summary>
/// 主题色色轮：外圈 12 个、内圈 6 个相互叠压的色点（圆角花瓣形），中心白点跟随 Windows；
/// 外环显示当前生效的主题色，悬停色点会放大并加亮描边。几何比例对齐 Windows 11 参考图：
/// 外环外径 79 / 环宽 8，外圈色点圆心半径 20、内圈 10，所有色点半径 8，中心白点半径 8。
/// The accent wheel: 12 outer and 6 inner overlapping swatches (a rounded rosette) with a white center dot
/// that follows Windows; the outer ring previews the effective accent, and the hovered swatch grows with a
/// light outline. Geometry follows the Windows 11 reference: ring outer radius 39.5 / stroke 8, swatch radii
/// 20 (outer) and 10 (inner), all swatches radius 8 with an 8-radius white center dot.
/// </summary>
public sealed class AccentWheel : Control
{
    private const double DesignSize = 80;
    private const double RingRadius = 35.5;
    private const double RingThickness = 8;
    private const double OuterDotRadius = 20;
    private const double InnerDotRadius = 10;
    private const double DotRadius = 8;
    private const double CenterDotRadius = 8;
    private const double HoverScale = 1.4;

    /// <summary>
    /// 调色板色点集合（前 12 个外圈、后 6 个内圈）。
    /// Palette swatches (the first 12 on the outer ring, the last 6 on the inner ring).
    /// </summary>
    public static readonly StyledProperty<IEnumerable<AccentOptionViewModel>?> PaletteProperty =
        AvaloniaProperty.Register<AccentWheel, IEnumerable<AccentOptionViewModel>?>(nameof(Palette));

    /// <summary>
    /// 中心白点对应的“跟随 Windows”选项。
    /// The "follow Windows" option shown as the white center dot.
    /// </summary>
    public static readonly StyledProperty<AccentOptionViewModel?> SystemOptionProperty =
        AvaloniaProperty.Register<AccentWheel, AccentOptionViewModel?>(nameof(SystemOption));

    /// <summary>
    /// 外环预览画刷，通常是当前生效的主题色。
    /// Brush used to preview the outer ring, normally the effective accent color.
    /// </summary>
    public static readonly StyledProperty<IBrush?> AccentBrushProperty =
        AvaloniaProperty.Register<AccentWheel, IBrush?>(nameof(AccentBrush));

    /// <summary>
    /// 中心白点的描边画刷。
    /// Outline brush for the white center dot.
    /// </summary>
    public static readonly StyledProperty<IBrush?> OutlineBrushProperty =
        AvaloniaProperty.Register<AccentWheel, IBrush?>(nameof(OutlineBrush));

    private static readonly IBrush HoverOutline = new SolidColorBrush(Color.FromArgb(220, 255, 255, 255));

    private INotifyCollectionChanged? _observedPalette;
    private AccentOptionViewModel? _hovered;

    /// <summary>
    /// 创建色轮控件：不参与键盘焦点（禁用焦点框），指针移入时显示手形光标。
    /// Creates the wheel: it never takes keyboard focus (no focus frame) and shows a hand cursor.
    /// </summary>
    public AccentWheel()
    {
        Focusable = false;
        Cursor = new Cursor(StandardCursorType.Hand);
    }

    /// <summary>
    /// 点击选择了某个色点；“跟随 Windows”的键为 <c>system</c>。
    /// Raised when a swatch is chosen by pointer; the "follow Windows" key is <c>system</c>.
    /// </summary>
    public event EventHandler<string>? ColorChosen;

    /// <summary>
    /// 调色板色点集合。
    /// Palette swatches.
    /// </summary>
    public IEnumerable<AccentOptionViewModel>? Palette
    {
        get => GetValue(PaletteProperty);
        set => SetValue(PaletteProperty, value);
    }

    /// <summary>
    /// 跟随 Windows 的中心白点选项。
    /// The follow-Windows center option.
    /// </summary>
    public AccentOptionViewModel? SystemOption
    {
        get => GetValue(SystemOptionProperty);
        set => SetValue(SystemOptionProperty, value);
    }

    /// <summary>
    /// 外环预览画刷。
    /// Outer-ring preview brush.
    /// </summary>
    public IBrush? AccentBrush
    {
        get => GetValue(AccentBrushProperty);
        set => SetValue(AccentBrushProperty, value);
    }

    /// <summary>
    /// 中心白点描边画刷。
    /// Center dot outline brush.
    /// </summary>
    public IBrush? OutlineBrush
    {
        get => GetValue(OutlineBrushProperty);
        set => SetValue(OutlineBrushProperty, value);
    }

    /// <inheritdoc />
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == PaletteProperty)
        {
            if (_observedPalette is not null)
            {
                _observedPalette.CollectionChanged -= OnPaletteChanged;
            }

            _observedPalette = change.GetNewValue<IEnumerable<AccentOptionViewModel>?>() as INotifyCollectionChanged;
            if (_observedPalette is not null)
            {
                _observedPalette.CollectionChanged += OnPaletteChanged;
            }

            InvalidateVisual();
        }
        else if (change.Property == SystemOptionProperty ||
                 change.Property == AccentBrushProperty ||
                 change.Property == OutlineBrushProperty)
        {
            InvalidateVisual();
        }
    }

    /// <inheritdoc />
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (_observedPalette is null && Palette is INotifyCollectionChanged observable)
        {
            _observedPalette = observable;
            _observedPalette.CollectionChanged += OnPaletteChanged;
        }
    }

    /// <inheritdoc />
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        if (_observedPalette is not null)
        {
            _observedPalette.CollectionChanged -= OnPaletteChanged;
            _observedPalette = null;
        }
    }

    /// <inheritdoc />
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            return;
        }

        if (HitTest(e.GetPosition(this)) is { } option)
        {
            Choose(option.Key);
            e.Handled = true;
        }
    }

    /// <inheritdoc />
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var hovered = HitTest(e.GetPosition(this));
        if (!ReferenceEquals(hovered, _hovered))
        {
            _hovered = hovered;
            ToolTip.SetTip(this, hovered?.Name);
            InvalidateVisual();
        }
    }

    /// <inheritdoc />
    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        if (_hovered is not null)
        {
            _hovered = null;
            ToolTip.SetTip(this, null);
            InvalidateVisual();
        }
    }

    /// <inheritdoc />
    public override void Render(DrawingContext context)
    {
        base.Render(context);

        var side = Math.Min(Bounds.Width, Bounds.Height);
        if (side <= 0)
        {
            return;
        }

        var scale = side / DesignSize;
        var center = new Point(Bounds.Width / 2, Bounds.Height / 2);
        var accent = AccentBrush ?? Brushes.DodgerBlue;
        var outline = OutlineBrush ?? Brushes.Gray;
        var palette = Palette?.ToList() ?? [];

        var outerCount = Math.Min(palette.Count, AccentColors.OuterCount);
        var innerCount = Math.Min(Math.Max(0, palette.Count - AccentColors.OuterCount), AccentColors.InnerCount);

        // 外环：当前生效主题色。
        context.DrawEllipse(null, new Pen(accent, RingThickness * scale), center, RingRadius * scale, RingRadius * scale);

        // 外圈从最后一个往前画，索引越小越靠上（与参考图的叠压方向一致）。
        // Outer swatches are drawn from last to first so lower indexes sit on top, matching the reference.
        for (var i = outerCount - 1; i >= 0; i--)
        {
            var point = SwatchCenter(center, scale, isOuter: true, i);
            context.DrawEllipse(palette[i].Brush, null, point, DotRadius * scale, DotRadius * scale);
        }

        // 内圈色点叠在外圈之上，同样索引越小越靠上。
        // Inner swatches sit above the outer ring, also with lower indexes on top.
        for (var i = innerCount - 1; i >= 0; i--)
        {
            var point = SwatchCenter(center, scale, isOuter: false, i);
            var option = palette[AccentColors.OuterCount + i];
            context.DrawEllipse(option.Brush, null, point, DotRadius * scale, DotRadius * scale);
        }

        // 中心白点：跟随 Windows。浅色卡片上靠 1px 中性描边保持清晰。
        context.DrawEllipse(Brushes.White, new Pen(outline, 1 * scale), center, CenterDotRadius * scale, CenterDotRadius * scale);

        // 悬停反馈：放大色点并加亮描边（参考图里悬停的玫瑰色点会明显盖住相邻色点）。
        // Hover feedback: enlarge the swatch with a light outline, as in the reference where the hovered rose
        // swatch visibly covers its neighbours.
        if (_hovered is not null && HitTestCenter(_hovered) is { } hoveredCenter)
        {
            var radius = DotRadius * HoverScale * scale;
            context.DrawEllipse(_hovered.Brush, new Pen(HoverOutline, 1.5 * scale), hoveredCenter, radius, radius);
        }

    }

    private static Point SwatchCenter(Point center, double scale, bool isOuter, int index)
    {
        var radius = isOuter ? OuterDotRadius : InnerDotRadius;
        var count = isOuter ? AccentColors.OuterCount : AccentColors.InnerCount;
        return RingPoint(center, radius * scale, index * (360.0 / count));
    }

    private static Point RingPoint(Point center, double radius, double degrees)
    {
        var radians = degrees * Math.PI / 180.0;
        return new Point(center.X + (radius * Math.Cos(radians)), center.Y + (radius * Math.Sin(radians)));
    }

    private void Choose(string key) => ColorChosen?.Invoke(this, AccentColors.Normalize(key));

    private Point? HitTestCenter(AccentOptionViewModel option)
    {
        var side = Math.Min(Bounds.Width, Bounds.Height);
        if (side <= 0)
        {
            return null;
        }

        var scale = side / DesignSize;
        var center = new Point(Bounds.Width / 2, Bounds.Height / 2);
        if (ReferenceEquals(option, SystemOption))
        {
            return center;
        }

        var palette = Palette?.ToList();
        if (palette is null)
        {
            return null;
        }

        for (var i = 0; i < palette.Count && i < AccentColors.OuterCount; i++)
        {
            if (ReferenceEquals(palette[i], option))
            {
                return SwatchCenter(center, scale, isOuter: true, i);
            }
        }

        var innerCount = Math.Min(Math.Max(0, palette.Count - AccentColors.OuterCount), AccentColors.InnerCount);
        for (var i = 0; i < innerCount; i++)
        {
            if (ReferenceEquals(palette[AccentColors.OuterCount + i], option))
            {
                return SwatchCenter(center, scale, isOuter: false, i);
            }
        }

        return null;
    }

    private AccentOptionViewModel? HitTest(Point position)
    {
        var side = Math.Min(Bounds.Width, Bounds.Height);
        if (side <= 0)
        {
            return null;
        }

        var scale = side / DesignSize;
        var center = new Point(Bounds.Width / 2, Bounds.Height / 2);
        var limit = (DotRadius + 0.5) * scale;

        // 按叠压顺序命中：中心白点 → 内圈（索引小的在上）→ 外圈。
        // Hit-test in stacking order: center dot, then the inner ring (lower index on top), then the outer ring.
        if (SystemOption is { } system && Distance(position, center) <= CenterDotRadius * scale)
        {
            return system;
        }

        var palette = Palette?.ToList() ?? [];
        var innerCount = Math.Min(Math.Max(0, palette.Count - AccentColors.OuterCount), AccentColors.InnerCount);
        for (var i = 0; i < innerCount; i++)
        {
            var point = SwatchCenter(center, scale, isOuter: false, i);
            if (Distance(position, point) <= limit)
            {
                return palette[AccentColors.OuterCount + i];
            }
        }

        var outerCount = Math.Min(palette.Count, AccentColors.OuterCount);
        for (var i = 0; i < outerCount; i++)
        {
            var point = SwatchCenter(center, scale, isOuter: true, i);
            if (Distance(position, point) <= limit)
            {
                return palette[i];
            }
        }

        return null;
    }

    private static double Distance(Point a, Point b)
    {
        var dx = a.X - b.X;
        var dy = a.Y - b.Y;
        return Math.Sqrt((dx * dx) + (dy * dy));
    }

    private void OnPaletteChanged(object? sender, NotifyCollectionChangedEventArgs e) => InvalidateVisual();
}
