namespace XTools.Platform;

/// <summary>
/// 多行文本输入的判定与展示辅助。
/// Helpers for detecting and displaying multi-line text input.
/// </summary>
internal static class MultilineText
{
    /// <summary>
    /// 判断文本是否为多行文本；只含首尾换行的文本按单行处理。
    /// Determines whether text is multi-line; text with only leading or trailing line breaks counts as single-line.
    /// </summary>
    /// <param name="text">
    /// 文本。
    /// The text.
    /// </param>
    /// <returns>
    /// 去除首尾空白后仍包含换行时为 <see langword="true"/>。
    /// <see langword="true"/> when a line break remains after trimming leading and trailing whitespace.
    /// </returns>
    public static bool IsMultiline(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return false;
        }

        foreach (var ch in text.AsSpan().Trim())
        {
            if (ch is '\r' or '\n' or '\u2028' or '\u2029')
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// 生成输入块的首行预览：取第一条非空行，有多行时追加省略标记。
    /// Builds the chip preview: the first non-empty line, with an ellipsis marker when more than one line exists.
    /// </summary>
    /// <param name="text">
    /// 多行文本。
    /// The multi-line text.
    /// </param>
    /// <returns>
    /// 单行预览文本。
    /// A single-line preview.
    /// </returns>
    public static string BuildPreview(string text)
    {
        var normalized = text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
        var lines = normalized.Split('\n');
        var first = string.Empty;
        foreach (var line in lines)
        {
            if (!string.IsNullOrWhiteSpace(line))
            {
                first = line.Trim();
                break;
            }
        }

        return lines.Length > 1 ? first + " …" : first;
    }
}
