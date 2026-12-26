using System.Globalization;

namespace XTools.Core.Settings;

/// <summary>
/// 界面语言设置值与 <see cref="CultureInfo"/> 之间的转换。
/// Converts between the persisted UI language value and a <see cref="CultureInfo"/>.
/// </summary>
public static class AppLanguages
{
    /// <summary>
    /// 跟随系统显示语言。
    /// Follow the system display language.
    /// </summary>
    public const string System = "system";

    /// <summary>
    /// 简体中文。
    /// Simplified Chinese.
    /// </summary>
    public const string Chinese = "zh";

    /// <summary>
    /// 英文。
    /// English.
    /// </summary>
    public const string English = "en";

    /// <summary>
    /// 可选语言键，顺序即设置界面的显示顺序。
    /// Selectable language keys in the order shown by the settings page.
    /// </summary>
    public static IReadOnlyList<string> All { get; } = [System, Chinese, English];

    /// <summary>
    /// 归一化语言设置值，非法值按“跟随系统”处理。
    /// Normalizes a persisted value; unknown values fall back to "system".
    /// </summary>
    /// <param name="value">
    /// 设置值。
    /// The persisted value.
    /// </param>
    /// <returns>
    /// 归一化后的语言键。
    /// The normalized language key.
    /// </returns>
    public static string Normalize(string? value) =>
        value?.Trim().ToLowerInvariant() switch
        {
            Chinese or "zh-cn" or "zh-hans" or "zh-sg" => Chinese,
            English or "en-us" or "en-gb" => English,
            _ => System,
        };

    /// <summary>
    /// 解析设置值为实际使用的区域。
    /// Resolves a persisted value into the culture actually used.
    /// </summary>
    /// <param name="value">
    /// 设置值。
    /// The persisted value.
    /// </param>
    /// <returns>
    /// 界面区域；“跟随系统”时返回系统的 UI 语言。
    /// The UI culture; "system" returns the OS UI language.
    /// </returns>
    public static CultureInfo Resolve(string? value)
    {
        var normalized = Normalize(value);
        if (string.Equals(normalized, Chinese, StringComparison.Ordinal))
        {
            return CultureInfo.GetCultureInfo("zh-CN");
        }

        if (string.Equals(normalized, English, StringComparison.Ordinal))
        {
            return CultureInfo.GetCultureInfo("en-US");
        }

        // 系统语言不是中英文时回退到英文，避免出现无翻译的界面。
        // Fall back to English when the OS language is neither Chinese nor English so the UI is still translated.
        var system = CultureInfo.CurrentUICulture;
        return string.Equals(system.TwoLetterISOLanguageName, "zh", StringComparison.OrdinalIgnoreCase)
            ? CultureInfo.GetCultureInfo("zh-CN")
            : CultureInfo.GetCultureInfo("en-US");
    }
}
