namespace XTools.ViewModels;

/// <summary>
/// 设置搜索索引中的一条结果。
/// One result in the settings search index.
/// </summary>
public sealed class SettingsSearchEntry
{
    /// <summary>
    /// 设置项标题。
    /// The setting title.
    /// </summary>
    public required string Title { get; init; }

    /// <summary>
    /// 补充说明。
    /// Additional detail.
    /// </summary>
    public required string Detail { get; init; }

    /// <summary>
    /// 所属页面标题。
    /// The owning page title.
    /// </summary>
    public required string PageTitle { get; init; }

    /// <summary>
    /// 页面标记。
    /// Page tag.
    /// </summary>
    public required string Tag { get; init; }

    /// <summary>
    /// Segoe MDL2 Assets 图标字符。
    /// Segoe MDL2 Assets glyph.
    /// </summary>
    public required string Glyph { get; init; }

    /// <summary>
    /// 额外搜索关键词，以空格分隔。
    /// Additional search keywords separated by spaces.
    /// </summary>
    public string Keywords { get; init; } = string.Empty;

    /// <summary>
    /// 判断文本是否与标题、说明或关键词匹配。
    /// Checks whether a query matches the title, detail, or keywords.
    /// </summary>
    /// <param name="query">
    /// 搜索文本。
    /// The query.
    /// </param>
    /// <returns>
    /// 是否匹配。
    /// Whether the entry matches.
    /// </returns>
    public bool Matches(string query) =>
        Title.Contains(query, StringComparison.CurrentCultureIgnoreCase) ||
        Detail.Contains(query, StringComparison.CurrentCultureIgnoreCase) ||
        Keywords.Contains(query, StringComparison.CurrentCultureIgnoreCase);
}
