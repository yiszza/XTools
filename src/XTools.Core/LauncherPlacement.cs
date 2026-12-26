namespace XTools.Core;

/// <summary>
/// 启动器窗口在屏幕工作区内的定位计算。纯函数，不依赖任何 UI 框架，便于单测。
/// Placement math for the launcher window inside a screen working area. Pure functions with no UI framework
/// dependency, so they can be unit tested.
/// </summary>
public static class LauncherPlacement
{
    /// <summary>
    /// 默认垂直定位比例：窗口顶边落在工作区上方三分之一处。
    /// Default vertical anchor: the window's top edge sits one third down the working area.
    /// </summary>
    public const double DefaultTopAnchorRatio = 1.0 / 3.0;

    /// <summary>
    /// 计算窗口左上角的屏幕坐标：水平居中、垂直按比例定位，并保证窗口完整落在工作区内。
    /// 内容变高再次调用时会把窗口向上推，避免底部被任务栏或屏幕边缘裁掉。
    /// Computes the window's top-left screen position: centered horizontally, anchored vertically by ratio, and
    /// guaranteed to stay inside the working area. Calling it again after the content grows pushes the window up
    /// so the bottom is not cut off by the taskbar or the screen edge.
    /// </summary>
    /// <param name="areaX">
    /// 工作区左边界（物理像素）。
    /// The working area's left edge in physical pixels.
    /// </param>
    /// <param name="areaY">
    /// 工作区上边界（物理像素）。
    /// The working area's top edge in physical pixels.
    /// </param>
    /// <param name="areaWidth">
    /// 工作区宽度（物理像素）。
    /// The working area's width in physical pixels.
    /// </param>
    /// <param name="areaHeight">
    /// 工作区高度（物理像素）。
    /// The working area's height in physical pixels.
    /// </param>
    /// <param name="scaling">
    /// 显示器缩放比例；小于等于 0 时按 1 处理。
    /// The monitor scale factor; values below or equal to zero are treated as 1.
    /// </param>
    /// <param name="widthDip">
    /// 窗口宽度（DIP）。
    /// The window width in DIP.
    /// </param>
    /// <param name="heightDip">
    /// 窗口高度（DIP）。
    /// The window height in DIP.
    /// </param>
    /// <param name="topAnchorRatio">
    /// 垂直定位比例，0 为工作区顶部，1 为底部。
    /// The vertical anchor ratio, where 0 is the top of the working area and 1 the bottom.
    /// </param>
    /// <returns>
    /// 窗口左上角的屏幕坐标。
    /// The window's top-left screen position.
    /// </returns>
    public static (int X, int Y) Compute(
        double areaX,
        double areaY,
        double areaWidth,
        double areaHeight,
        double scaling,
        double widthDip,
        double heightDip,
        double topAnchorRatio = DefaultTopAnchorRatio)
    {
        var scale = scaling <= 0 ? 1.0 : scaling;
        var left = (int)Math.Round(areaX);
        var top = (int)Math.Round(areaY);
        var areaW = Math.Max(1, (int)Math.Round(areaWidth));
        var areaH = Math.Max(1, (int)Math.Round(areaHeight));
        var width = Math.Max(1, (int)Math.Round(widthDip * scale));
        var height = Math.Max(1, (int)Math.Round(heightDip * scale));

        var x = left + ((areaW - width) / 2);
        var maxX = left + Math.Max(0, areaW - width);
        x = Math.Clamp(x, left, maxX);

        var anchor = Math.Clamp(topAnchorRatio, 0, 1);
        var y = top + (int)Math.Round(areaH * anchor);
        var maxY = top + Math.Max(0, areaH - height);
        y = Math.Clamp(y, top, maxY);

        return (x, y);
    }

    /// <summary>
    /// 把已有位置夹紧到工作区内：窗口变高或换屏后底边超出时向上移动，但顶边不再重排，
    /// 避免用户输入过程中窗口上下跳动。
    /// Clamps an existing position into the working area: when the window grew taller or moved to another monitor
    /// the bottom overflow is fixed by moving it up, without re-anchoring the top edge, so the window does not jump
    /// while the user is typing.
    /// </summary>
    /// <param name="areaX">
    /// 工作区左边界（物理像素）。
    /// The working area's left edge in physical pixels.
    /// </param>
    /// <param name="areaY">
    /// 工作区上边界（物理像素）。
    /// The working area's top edge in physical pixels.
    /// </param>
    /// <param name="areaWidth">
    /// 工作区宽度（物理像素）。
    /// The working area's width in physical pixels.
    /// </param>
    /// <param name="areaHeight">
    /// 工作区高度（物理像素）。
    /// The working area's height in physical pixels.
    /// </param>
    /// <param name="scaling">
    /// 显示器缩放比例；小于等于 0 时按 1 处理。
    /// The monitor scale factor; values below or equal to zero are treated as 1.
    /// </param>
    /// <param name="widthDip">
    /// 窗口宽度（DIP）。
    /// The window width in DIP.
    /// </param>
    /// <param name="heightDip">
    /// 窗口高度（DIP）。
    /// The window height in DIP.
    /// </param>
    /// <param name="x">
    /// 当前左上角 X 坐标（物理像素）。
    /// The current top-left X position in physical pixels.
    /// </param>
    /// <param name="y">
    /// 当前左上角 Y 坐标（物理像素）。
    /// The current top-left Y position in physical pixels.
    /// </param>
    /// <returns>
    /// 夹紧后的屏幕坐标。
    /// The clamped screen position.
    /// </returns>
    public static (int X, int Y) Clamp(
        double areaX,
        double areaY,
        double areaWidth,
        double areaHeight,
        double scaling,
        double widthDip,
        double heightDip,
        int x,
        int y)
    {
        var scale = scaling <= 0 ? 1.0 : scaling;
        var left = (int)Math.Round(areaX);
        var top = (int)Math.Round(areaY);
        var areaW = Math.Max(1, (int)Math.Round(areaWidth));
        var areaH = Math.Max(1, (int)Math.Round(areaHeight));
        var width = Math.Max(1, (int)Math.Round(widthDip * scale));
        var height = Math.Max(1, (int)Math.Round(heightDip * scale));

        var clampedX = Math.Clamp(x, left, left + Math.Max(0, areaW - width));
        var clampedY = Math.Clamp(y, top, top + Math.Max(0, areaH - height));
        return (clampedX, clampedY);
    }
}
