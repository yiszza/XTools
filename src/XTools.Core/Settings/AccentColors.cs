namespace XTools.Core.Settings;

/// <summary>
/// 主题色轮上的一个色点。<see cref="Key"/> 即持久化到 <c>settings.json</c> 的 <c>themeColor</c> 值。
/// One swatch on the accent wheel. <see cref="Key"/> is the <c>themeColor</c> value persisted in
/// <c>settings.json</c>.
/// </summary>
/// <param name="Key">
/// 持久化键；调色板色点为 <c>#RRGGBB</c>。
/// The persisted key; palette swatches use <c>#RRGGBB</c>.
/// </param>
public sealed record AccentColorOption(string Key);

/// <summary>
/// 主题色选项与设置值解析：<c>system</c> 跟随 Windows 强调色，调色板色点与自定义色都是 <c>#RRGGBB</c>；
/// 旧的调色板键（blue / purple / mint / orange / red / pink）映射到新色轮上最接近的色点，非法值回退到跟随 Windows。
/// Accent options and setting-value parsing: <c>system</c> follows the Windows accent color, palette swatches and
/// custom colors are <c>#RRGGBB</c>; legacy palette keys (blue / purple / mint / orange / red / pink) map to the
/// nearest swatch on the new wheel, and unknown values fall back to following Windows.
/// </summary>
public static class AccentColors
{
    /// <summary>
    /// 跟随 Windows 强调色的键。
    /// The key that follows the Windows accent color.
    /// </summary>
    public const string FollowSystemKey = "system";

    /// <summary>
    /// 默认主题色键：跟随 Windows。
    /// The default accent key: follow Windows.
    /// </summary>
    public const string DefaultKey = FollowSystemKey;

    /// <summary>
    /// 无法读取系统强调色时使用的 Windows 11 默认强调蓝。
    /// The Windows 11 default accent blue used when the system accent cannot be read.
    /// </summary>
    public const string DefaultSystemHex = "#0067C0";

    /// <summary>
    /// 色轮上的 18 个色点，按顺时针排列：前 12 个是外圈（从右侧 0° 起，每 30° 一个），
    /// 后 6 个是内圈（从右侧 0° 起，每 60° 一个）。颜色取自 Windows 11 设置的主题色色板。
    /// The 18 swatches on the wheel, clockwise: the first 12 form the outer ring (from 0° at the right, every 30°)
    /// and the last 6 form the inner ring (from 0° at the right, every 60°); colors follow the Windows 11 palette.
    /// </summary>
    public static IReadOnlyList<AccentColorOption> All { get; } =
    [
        new("#4263A5"),
        new("#6474C7"),
        new("#8065AE"),
        new("#A46594"),
        new("#B56570"),
        new("#B67653"),
        new("#9B833F"),
        new("#738750"),
        new("#4D8B73"),
        new("#3D8C91"),
        new("#477FA8"),
        new("#69788F"),
        new("#5867C8"),
        new("#527D70"),
        new("#8861AA"),
        new("#387F8C"),
        new("#AF7E39"),
        new("#AE6177"),
    ];

    /// <summary>
    /// 外圈色点数量。
    /// Number of swatches on the outer ring.
    /// </summary>
    public const int OuterCount = 12;

    /// <summary>
    /// 内圈色点数量。
    /// Number of swatches on the inner ring.
    /// </summary>
    public const int InnerCount = 6;

    private static readonly Dictionary<string, string> Legacy = new(StringComparer.OrdinalIgnoreCase)
    {
        ["blue"] = "#477FA8",
        ["purple"] = "#8065AE",
        ["mint"] = "#4D8B73",
        ["green"] = "#4D8B73",
        ["orange"] = "#AF7E39",
        ["red"] = "#B56570",
        ["pink"] = "#A46594",
    };

    /// <summary>
    /// 解析设置值，返回规范化后的持久化键：<c>system</c> 或 <c>#RRGGBB</c>。
    /// Parses a setting value into a normalized persisted key: <c>system</c> or <c>#RRGGBB</c>.
    /// </summary>
    /// <param name="value">
    /// 设置值。
    /// The setting value.
    /// </param>
    /// <returns>
    /// 规范化键。
    /// The normalized key.
    /// </returns>
    public static string Normalize(string? value)
    {
        var raw = value?.Trim();
        if (string.IsNullOrEmpty(raw))
        {
            return DefaultKey;
        }

        if (string.Equals(raw, FollowSystemKey, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(raw, "auto", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(raw, "windows", StringComparison.OrdinalIgnoreCase))
        {
            return DefaultKey;
        }

        if (Legacy.TryGetValue(raw, out var mapped))
        {
            return mapped;
        }

        return TryNormalizeHex(raw, out var hex) ? hex : DefaultKey;
    }

    /// <summary>
    /// 判断设置值是否表示“跟随 Windows”。
    /// Checks whether a setting value means "follow Windows".
    /// </summary>
    /// <param name="value">
    /// 设置值。
    /// The setting value.
    /// </param>
    /// <returns>
    /// 是否跟随 Windows。
    /// Whether the value follows Windows.
    /// </returns>
    public static bool IsFollowSystem(string? value) =>
        string.Equals(Normalize(value), FollowSystemKey, StringComparison.Ordinal);

    /// <summary>
    /// 把 <c>#RRGGBB</c> 文本规范化为大写十六进制；接受省略 <c>#</c> 的写法。
    /// Normalizes <c>#RRGGBB</c> text to uppercase hex; a missing <c>#</c> is accepted.
    /// </summary>
    /// <param name="value">
    /// 待解析文本。
    /// The text to parse.
    /// </param>
    /// <param name="hex">
    /// 规范化后的 <c>#RRGGBB</c>。
    /// The normalized <c>#RRGGBB</c>.
    /// </param>
    /// <returns>
    /// 文本是否为合法颜色。
    /// Whether the text is a valid color.
    /// </returns>
    public static bool TryNormalizeHex(string? value, out string hex)
    {
        var raw = value?.Trim();
        if (!string.IsNullOrEmpty(raw) && raw.StartsWith('#'))
        {
            raw = raw[1..];
        }

        if (raw is not { Length: 6 })
        {
            hex = string.Empty;
            return false;
        }

        foreach (var ch in raw)
        {
            if (!Uri.IsHexDigit(ch))
            {
                hex = string.Empty;
                return false;
            }
        }

        hex = "#" + raw.ToUpperInvariant();
        return true;
    }
}

/// <summary>
/// 唤起时自动粘贴剪贴板的策略。
/// The clipboard auto-paste policy used when the launcher is shown.
/// </summary>
public static class AutoPasteModes
{
    /// <summary>
    /// 关闭自动粘贴。
    /// Auto-paste is disabled.
    /// </summary>
    public const string Off = "off";

    /// <summary>
    /// 只粘贴图片、文件与文件夹。
    /// Paste only images, files, and folders.
    /// </summary>
    public const string Media = "media";

    /// <summary>
    /// 粘贴全部支持的剪贴板内容。
    /// Paste all supported clipboard content.
    /// </summary>
    public const string All = "all";

    /// <summary>
    /// 把设置值规范化为已知策略。
    /// Normalizes a setting value to a known policy.
    /// </summary>
    /// <param name="value">
    /// 设置值。
    /// The setting value.
    /// </param>
    /// <returns>
    /// 规范策略。
    /// The normalized policy.
    /// </returns>
    public static string Normalize(string? value) => value?.Trim().ToLowerInvariant() switch
    {
        Off => Off,
        Media => Media,
        _ => All,
    };
}
