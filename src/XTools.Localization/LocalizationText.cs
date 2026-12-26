using System.Globalization;

namespace XTools.Localization;

/// <summary>
/// 语言相关的标点：列表分隔符与句子分隔符。中文使用顿号与全角分号，其他语言使用半角标点加空格。
/// Language-specific punctuation: list and sentence separators. Chinese uses an ideographic comma and a
/// full-width semicolon; other languages use a comma or semicolon followed by a space.
/// </summary>
public static class LocalizationText
{
    private static bool IsChinese =>
        string.Equals(CultureInfo.CurrentUICulture.TwoLetterISOLanguageName, "zh", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// 列表分隔符。
    /// The list separator.
    /// </summary>
    public static string ListSeparator => IsChinese ? "、" : ", ";

    /// <summary>
    /// 句子/条目分隔符。
    /// The sentence or item separator.
    /// </summary>
    public static string SentenceSeparator => IsChinese ? "；" : "; ";
}
