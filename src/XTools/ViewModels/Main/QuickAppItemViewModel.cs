using XTools.Contracts;
using XTools.Core.Search;
using XTools.Platform;

namespace XTools.ViewModels;

/// <summary>
/// 搜索结果中横向展示的应用项。
/// An app item displayed horizontally in the search results.
/// </summary>
public sealed class QuickAppItemViewModel : TopItemViewModel
{
    /// <summary>
    /// 创建应用项。
    /// Creates an app item.
    /// </summary>
    /// <param name="group">
    /// 应用结果命令。
    /// The app result command.
    /// </param>
    /// <param name="item">
    /// 结果项。
    /// Result item.
    /// </param>
    /// <param name="icons">
    /// 图标服务。
    /// Icon service.
    /// </param>
    public QuickAppItemViewModel(CommandEntry group, CommandResultItem item, IconService icons)
        : base(group, item.Title)
    {
        ItemId = item.Id;
        SourceIcon = item.Icon;
        Glyph = "\uE7C3";
        _ = LoadIconAsync(icons, item.Icon, group.IconPath, 40);
    }

    /// <summary>
    /// 结果项标识（应用路径）。
    /// Result item identifier, which is the app path.
    /// </summary>
    public string ItemId { get; }

    internal IconSpec? SourceIcon { get; }

    private (string Heading, string Detail)? _label;
    internal string TileHeading => _label?.Heading ?? Title;
    internal string? TileDetail => _label?.Detail;
    internal string AccessibleTitle => TileHeading == Title && TileDetail is { } folder ? $"{Title} · {folder}" : Title;

    // 只在当前可见的应用之间比较，复用项在结果缩小时也要清除提示。
    // Compare only visible apps and reset labels on reused tiles when the query narrows.
    internal void UpdateTileDetail(QuickAppItemViewModel[] apps) =>
        SetProperty(ref _label, BuildLabel(apps), nameof(TileDetail));

    private (string, string)? BuildLabel(QuickAppItemViewModel[] apps)
    {
        var shared = 0;
        foreach (var other in apps)
        {
            if (other == this) continue;
            if (Title.Equals(other.Title, StringComparison.OrdinalIgnoreCase))
                return (Title, DistinctFolder(apps));

            shared = Math.Max(shared, Title.AsSpan().CommonPrefixLength(other.Title));
        }

        // 中文等宽字符更早截断。保留完整的区分词，如版本号或 VS Insiders。
        // Wide characters clip sooner. Keep the distinguishing word intact, e.g. 2022 or VS Insiders.
        var common = Title.AsSpan(0, shared);
        if (shared < 6 || (shared < 10 && !common.ContainsAnyInRange('\u2E80', '\uFFFF'))) return null;

        var prefix = common.TrimEnd();
        var word = prefix.LastIndexOfAny(' ', '-', '_') + 1;
        var split = shared;
        if (word > 0 && (prefix.Length - word <= 3 || shared == Title.Length ||
            (prefix.Length == shared && !char.IsWhiteSpace(Title[shared]))))
            split = word;

        // 不在代理对、组合字符或表情符号内部换行。
        // Keep grapheme clusters intact even when two names diverge inside one.
        if (word == 0)
        {
            var starts = System.Globalization.StringInfo.ParseCombiningCharacters(Title);
            split = starts.LastOrDefault(index => index <= shared);
            if (shared == Title.Length) split = starts[Math.Max(0, starts.Length - 4)];
        }

        var heading = Title[..split].TrimEnd(' ', '-', '_');
        var detail = Title[split..].TrimStart(' ', '-', '_');
        return heading.Length > 0 && detail.Length > 0 ? (heading, detail) : null;
    }

    private string DistinctFolder(QuickAppItemViewModel[] apps)
    {
        var peers = apps.Where(app => app != this && Title.Equals(app.Title, StringComparison.OrdinalIgnoreCase))
            .Select(app => Path.GetDirectoryName(app.ItemId)).ToArray();
        for (var path = Path.GetDirectoryName(ItemId); !string.IsNullOrEmpty(path); path = Path.GetDirectoryName(path))
        {
            var folder = Path.GetFileName(path);
            if (folder.Length > 0 && !peers.Any(peer => folder.Equals(Path.GetFileName(peer), StringComparison.OrdinalIgnoreCase)))
                return folder;
            for (var i = 0; i < peers.Length; i++) peers[i] = Path.GetDirectoryName(peers[i]);
        }
        return Path.GetFileName(ItemId);
    }

    private IndexedText? _nameIndex;
    internal double MatchName(string query) => PinyinMatcher.Score(query, _nameIndex ??= IndexedText.Build(Title));
}
