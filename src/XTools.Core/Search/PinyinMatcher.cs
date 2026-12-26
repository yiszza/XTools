namespace XTools.Core.Search;

/// <summary>
/// 拼音与模糊文本匹配。评分规则见 <c>docs</c> 与 README 中的搜索说明。
/// Pinyin and fuzzy text matching. See <c>docs</c> and the README search section for scoring rules.
/// </summary>
public static class PinyinMatcher
{
    /// <summary>
    /// 计算查询与可搜索文本的匹配得分，未匹配时返回 0。
    /// Computes the match score between the query and searchable text; returns 0 when there is no match.
    /// </summary>
    /// <param name="query">
    /// 查询文本，方法内部会去除首尾空白。
    /// Query text; leading and trailing whitespace is removed internally.
    /// </param>
    /// <param name="text">
    /// 索引文本。
    /// Indexed text.
    /// </param>
    /// <returns>
    /// 0 到 1 之间的得分。
    /// A score between 0 and 1.
    /// </returns>
    public static double Score(string? query, IndexedText? text)
    {
        if (text is null || text.IsEmpty || string.IsNullOrWhiteSpace(query))
        {
            return 0;
        }

        var q = query.Trim().ToLowerInvariant();
        if (q.Length == 0)
        {
            return 0;
        }

        return ScoreNormalized(q, text);
    }

    /// <summary>
    /// 用已经 <c>Trim</c> 并小写化的查询计算得分。搜索热路径对同一查询匹配多条命令，
    /// 由调用方规范化一次即可避免每条命令都复制一份查询字符串。
    /// Computes the score for an already trimmed, lowercase query. The search hot path matches one query against many
    /// commands, so normalizing once there avoids copying the query string for every command.
    /// </summary>
    /// <param name="q">
    /// 已规范化的查询（非空、小写）。
    /// The normalized (non-empty, lowercase) query.
    /// </param>
    /// <param name="text">
    /// 索引文本。
    /// Indexed text.
    /// </param>
    /// <returns>
    /// 0 到 1 之间的得分。
    /// A score between 0 and 1.
    /// </returns>
    public static double ScoreNormalized(string q, IndexedText? text)
    {
        if (text is null || text.IsEmpty || string.IsNullOrEmpty(q))
        {
            return 0;
        }

        if (string.Equals(text.Raw, q, StringComparison.Ordinal))
        {
            return 1.00;
        }

        if (text.Raw.StartsWith(q, StringComparison.Ordinal))
        {
            return 0.95;
        }

        if (IsFullPinyinPrefix(text, q))
        {
            return 0.90;
        }

        if (HasInitialsPrefix(text, q))
        {
            return 0.85;
        }

        if (q.Length >= 2 && IsMixedPrefix(text, q))
        {
            return 0.82;
        }

        if (text.Raw.Contains(q, StringComparison.Ordinal))
        {
            return 0.80;
        }

        if (HasPinyinContains(text, q))
        {
            return 0.70;
        }

        if (IsAsciiLetters(q))
        {
            var maxDistance = FuzzyMatcher.AllowedDistance(q.Length);
            if (maxDistance > 0)
            {
                var distance = FuzzyMatcher.Distance(q, text.Raw, maxDistance);
                for (var i = 0; i < text.Variants.Count; i++)
                {
                    var variant = text.Variants[i];
                    distance = Math.Min(distance, FuzzyMatcher.Distance(q, variant.Full, maxDistance));
                    distance = Math.Min(distance, FuzzyMatcher.Distance(q, variant.Initials, maxDistance));
                }

                if (distance <= maxDistance)
                {
                    return 0.50 - (0.10 * distance);
                }
            }
        }

        if (IsSubsequence(q, text.Raw) || HasPinyinSubsequence(text, q))
        {
            return 0.40;
        }

        return 0;
    }

    /// <summary>
    /// 判断查询是否为全拼前缀，或从某个音节开始的全拼前缀。
    /// Checks whether the query is a full pinyin prefix, or a full pinyin prefix starting at one of the syllables.
    /// </summary>
    private static bool IsFullPinyinPrefix(IndexedText text, string query)
    {
        for (var i = 0; i < text.Variants.Count; i++)
        {
            var variant = text.Variants[i];
            var lastStart = variant.Full.Length - query.Length;
            for (var j = 0; j < variant.SyllableStarts.Count; j++)
            {
                var start = variant.SyllableStarts[j];
                if (start > lastStart)
                {
                    break;
                }

                if (variant.Full.AsSpan(start).StartsWith(query, StringComparison.Ordinal))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static bool HasInitialsPrefix(IndexedText text, string query)
    {
        for (var i = 0; i < text.Variants.Count; i++)
        {
            if (text.Variants[i].Initials.StartsWith(query, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private static bool HasPinyinContains(IndexedText text, string query)
    {
        for (var i = 0; i < text.Variants.Count; i++)
        {
            var variant = text.Variants[i];
            if (variant.Full.Contains(query, StringComparison.Ordinal) ||
                variant.Initials.Contains(query, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private static bool HasPinyinSubsequence(IndexedText text, string query)
    {
        for (var i = 0; i < text.Variants.Count; i++)
        {
            if (IsSubsequence(query, text.Variants[i].Full))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// 中文原文与拼音混合前缀匹配，例如“计算q”“jsq器”。
    /// Mixed-prefix matching of Chinese text and pinyin, such as appending pinyin letters to Chinese characters or the reverse.
    /// </summary>
    private static bool IsMixedPrefix(IndexedText text, string query)
    {
        // 首字必须命中。此后可以跳字，也可在读音的任意位置截断，所以可达前缀长度恰为 1..matched。
        // The first unit must match. Later units can be skipped and readings can end at any offset,
        // so every prefix length from 1 through matched is reachable. No recursive search is needed.
        var matched = 0;
        for (var i = 0; i < text.Units.Count; i++)
        {
            var unit = text.Units[i];
            var longest = unit.Pinyin.Length;
            for (var j = 1; j < unit.Readings.Count; j++)
            {
                longest = Math.Max(longest, unit.Readings[j].Length);
            }

            // 一次最多追加一个读音和原字（如“q器”），更短的前缀无法推进。
            // A unit adds at most a reading plus the raw character (e.g. "q器").
            var first = i == 0 ? 0 : 1;
            for (var start = matched; start >= first && start + longest >= matched; start--)
            {
                var end = start;
                while (end < query.Length && MatchesReading(unit.Readings, end - start, query[end]))
                {
                    end++;
                }

                if (end < query.Length && unit.Raw[0] == query[end])
                {
                    end++;
                }

                if (end == query.Length)
                {
                    return true;
                }

                matched = Math.Max(matched, end);
            }

            if (matched == 0)
            {
                return false;
            }
        }

        return false;
    }

    private static bool MatchesReading(IReadOnlyList<string> readings, int offset, char ch)
    {
        for (var i = 0; i < readings.Count; i++)
        {
            var reading = readings[i];
            if (offset < reading.Length && reading[offset] == ch)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// 判断查询字符是否按顺序出现在文本中。
    /// Checks whether the query characters appear in order in the text.
    /// </summary>
    /// <param name="query">
    /// 查询。
    /// The query.
    /// </param>
    /// <param name="target">
    /// 目标文本。
    /// The target text.
    /// </param>
    /// <returns>
    /// 是子序列时为 <see langword="true"/>。
    /// <see langword="true"/> when it is a subsequence.
    /// </returns>
    public static bool IsSubsequence(string query, string target)
    {
        var index = 0;
        foreach (var ch in target)
        {
            if (index < query.Length && query[index] == ch)
            {
                index++;
                if (index == query.Length)
                {
                    return true;
                }
            }
        }

        return query.Length == 0;
    }

    private static bool IsAsciiLetters(string value)
    {
        foreach (var ch in value)
        {
            if (ch is not (>= 'a' and <= 'z'))
            {
                return false;
            }
        }

        return value.Length > 0;
    }
}
