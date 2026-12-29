using AwA.Arc;
using AwAUI;
using AwAUI.Platform;
using AwAUI.UI;
using XTools.Core.Settings;
using XTools.Localization;

namespace XTools.Desktop;

/// <summary>主题色轮：外圈 12 点、内圈 6 点、中心跟随 Windows 白点与外环。</summary>
public sealed class AccentWheel : Component
{
    private const int SystemIndex = AccentColors.OuterCount + AccentColors.InnerCount;
    private const float Radius = 8;
    private static readonly Color[] Palette = [.. AccentColors.All.Select(c => Color.Parse(c.Key)), Color.White];
    private static readonly Point[] Centers = [.. Enumerable.Range(0, SystemIndex + 1).Select(Center)];
    private string _accent = "#0067c0";
    private string _surface = "#fbfbfb";
    private string _divider = "#e2e2e2";
    private Action<string>? _choose;
    private int _hovered = -1;

    public string Accent { get => _accent; set => _accent = value; }
    public string Surface { get => _surface; set => _surface = value; }
    public string Divider { get => _divider; set => _divider = value; }
    public Action<string>? OnChoose { get => _choose; set => _choose = value; }

    protected override bool PropsEqual(Component other) =>
        other is AccentWheel next && _accent == next.Accent && _surface == next.Surface && _divider == next.Divider;

    protected override void AdoptProps(Component other)
    {
        var next = (AccentWheel)other;
        _accent = next.Accent; _surface = next.Surface; _divider = next.Divider; _choose = next.OnChoose;
    }

    // 色点名称随界面语言变化，色值本身与语言无关。
    // Swatch names follow the UI language; the colors themselves are language-independent.
    private static string AccentName(string hex) => hex switch
    {
        "#4263A5" => Strings.accent_steel_blue.CurrentValue,
        "#6474C7" => Strings.accent_periwinkle.CurrentValue,
        "#8065AE" => Strings.accent_violet.CurrentValue,
        "#A46594" => Strings.accent_wisteria.CurrentValue,
        "#B56570" => Strings.accent_rose.CurrentValue,
        "#B67653" => Strings.accent_terracotta.CurrentValue,
        "#9B833F" => Strings.accent_ochre.CurrentValue,
        "#738750" => Strings.accent_olive.CurrentValue,
        "#4D8B73" => Strings.accent_sea_green.CurrentValue,
        "#3D8C91" => Strings.accent_teal.CurrentValue,
        "#477FA8" => Strings.accent_lake_blue.CurrentValue,
        "#69788F" => Strings.accent_slate.CurrentValue,
        "#5867C8" => Strings.accent_indigo.CurrentValue,
        "#527D70" => Strings.accent_pine.CurrentValue,
        "#8861AA" => Strings.accent_amethyst.CurrentValue,
        "#387F8C" => Strings.accent_deep_teal.CurrentValue,
        "#AF7E39" => Strings.accent_amber.CurrentValue,
        "#AE6177" => Strings.accent_madder_rose.CurrentValue,
        _ => hex,
    };

    private static Point Center(int index)
    {
        if (index == SystemIndex) return new Point(40, 40);
        var outer = index < AccentColors.OuterCount;
        var step = outer ? index : index - AccentColors.OuterCount;
        var count = outer ? AccentColors.OuterCount : AccentColors.InnerCount;
        var angle = step * Math.Tau / count;
        var distance = outer ? 20 : 10;
        return new Point(40 + (float)(distance * Math.Cos(angle)), 40 + (float)(distance * Math.Sin(angle)));
    }

    internal static int Hit(float x, float y)
    {
        bool Inside(int i, float radius)
        {
            var dx = x - Centers[i].X; var dy = y - Centers[i].Y;
            return dx * dx + dy * dy <= radius * radius;
        }
        if (Inside(SystemIndex, Radius)) return SystemIndex;
        for (var i = AccentColors.OuterCount; i < SystemIndex; ++i) if (Inside(i, Radius + .5f)) return i;
        for (var i = 0; i < AccentColors.OuterCount; ++i) if (Inside(i, Radius + .5f)) return i;
        return -1;
    }

    private static int Hit(PointerEvent e)
    {
        var box = e.CurrentTarget!.GetBoundingClientRect();
        return Hit(e.Position.X - box.X, e.Position.Y - box.Y);
    }

    private void Hover(int index)
    {
        if (_hovered == index) return;
        _hovered = index;
        Invalidate();
    }

    protected override Node Build()
    {
        var name = _hovered switch
        {
            -1 => Strings.general_accent_title.CurrentValue,
            SystemIndex => Strings.accent_follow_windows.CurrentValue,
            _ => AccentName(AccentColors.All[_hovered].Key)
        };
        var disc = new DrawingSurface(Draw)
        {
            Id = "accent-wheel", Width = 80, Height = 80, AriaLabel = name, Class = "xt-accent-wheel",
            PaintVersion = HashCode.Combine(_accent, _surface, _divider, _hovered),
            OnPointerMove = e => Hover(Hit(e)),
            OnPointerLeave = _ => Hover(-1),
            OnPointerDown = e =>
            {
                if (e.Button != PointerButtons.Left) return;
                var index = Hit(e);
                if (index < 0) return;
                e.PreventDefault();
                _choose?.Invoke(index == SystemIndex ? AccentColors.FollowSystemKey : AccentColors.All[index].Key);
            }
        };
        return new Tooltip { Content = name, Children = [disc] };
    }

    private void Draw(DrawingSurfacePaintContext context)
    {
        var dc = context.DrawingContext;
        var box = context.ContentBox;
        Point At(int i) => new(box.X + Centers[i].X, box.Y + Centers[i].Y);
        var center = At(SystemIndex);
        dc.FillCircle(center, 39.5f, Color.Parse(_accent));
        dc.FillCircle(center, 31.5f, Color.Parse(_surface));
        for (var i = AccentColors.OuterCount - 1; i >= 0; --i) dc.FillCircle(At(i), Radius, Palette[i]);
        for (var i = SystemIndex - 1; i >= AccentColors.OuterCount; --i) dc.FillCircle(At(i), Radius, Palette[i]);
        dc.FillCircle(center, Radius + .5f, Color.Parse(_divider));
        dc.FillCircle(center, Radius - .5f, Color.White);
        if (_hovered < 0) return;
        var radius = Radius * 1.4f;
        var p = At(_hovered);
        dc.FillCircle(p, radius + .75f, Color.FromRgba(255, 255, 255, 230));
        dc.FillCircle(p, radius - .75f, Palette[_hovered]);
    }
}
