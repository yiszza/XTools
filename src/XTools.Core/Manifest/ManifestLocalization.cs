using System.Globalization;

namespace XTools.Core.Manifest;

/// <summary>
/// 清单文案的本地化解析：按当前界面语言从 <c>locales</c> 覆盖层取值，缺项回退到清单原文。
/// Manifest copy localization: resolves values from the <c>locales</c> overlays for the current UI language and
/// falls back to the manifest's original text when an entry is missing.
/// </summary>
public static class ManifestLocalization
{
    /// <summary>
    /// 归一化语言键：去空白、转小写；非法格式返回 <see langword="null"/>。
    /// Normalizes a language tag by trimming and lowercasing; returns <see langword="null"/> for invalid formats.
    /// </summary>
    /// <param name="value">
    /// 语言键。
    /// The language tag.
    /// </param>
    /// <returns>
    /// 归一化后的键，或 <see langword="null"/>。
    /// The normalized key, or <see langword="null"/>.
    /// </returns>
    public static string? NormalizeKey(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var key = value.Trim().ToLowerInvariant();
        if (key.Length is < 2 or > 16)
        {
            return null;
        }

        // 允许 en、zh-CN、zh-Hans-CN 这类 BCP 47 子标签，每段 1–8 位字母或数字。
        // Accepts BCP 47 style subtags such as en, zh-CN, or zh-Hans-CN; each part is 1–8 letters or digits.
        foreach (var part in key.Split('-'))
        {
            if (part.Length is 0 or > 8 || !part.All(static c => char.IsAsciiLetterOrDigit(c)))
            {
                return null;
            }
        }

        return key;
    }

    /// <summary>
    /// 解析名称。
    /// Resolves a name.
    /// </summary>
    /// <param name="original">
    /// 清单原文名称。
    /// Original manifest name.
    /// </param>
    /// <param name="locales">
    /// 语言覆盖层。
    /// Language overlays.
    /// </param>
    /// <param name="culture">
    /// 界面区域；为 <see langword="null"/> 时使用当前 UI 区域。
    /// UI culture; the current UI culture when <see langword="null"/>.
    /// </param>
    /// <returns>
    /// 当前语言下的名称；清单未提供名称时为空字符串，调用方无需再做空判断。
    /// The name for the current language; an empty string when the manifest has no name, so callers never need a null check.
    /// </returns>
    public static string ResolveName(
        string? original,
        IReadOnlyDictionary<string, LocalizedManifestText>? locales,
        CultureInfo? culture = null) =>
        Resolve(original, locales, culture, static text => text.Name) ?? string.Empty;

    /// <summary>
    /// 解析描述。
    /// Resolves a description.
    /// </summary>
    /// <param name="original">
    /// 清单原文描述。
    /// Original manifest description.
    /// </param>
    /// <param name="locales">
    /// 语言覆盖层。
    /// Language overlays.
    /// </param>
    /// <param name="culture">
    /// 界面区域；为 <see langword="null"/> 时使用当前 UI 区域。
    /// UI culture; the current UI culture when <see langword="null"/>.
    /// </param>
    /// <returns>
    /// 当前语言下的描述。
    /// The description for the current language.
    /// </returns>
    public static string? ResolveDescription(
        string? original,
        IReadOnlyDictionary<string, LocalizedManifestText>? locales,
        CultureInfo? culture = null) =>
        Resolve(original, locales, culture, static text => text.Description);

    /// <summary>
    /// 解析展示标签。
    /// Resolves display tags.
    /// </summary>
    /// <param name="original">
    /// 清单原文标签。
    /// Original manifest tags.
    /// </param>
    /// <param name="locales">
    /// 语言覆盖层。
    /// Language overlays.
    /// </param>
    /// <param name="culture">
    /// 界面区域；为 <see langword="null"/> 时使用当前 UI 区域。
    /// UI culture; the current UI culture when <see langword="null"/>.
    /// </param>
    /// <returns>
    /// 当前语言下的标签；该语言未提供时返回原文标签。
    /// The tags for the current language, or the original tags when that language provides none.
    /// </returns>
    public static IReadOnlyList<string> ResolveTags(
        IReadOnlyList<string>? original,
        IReadOnlyDictionary<string, LocalizedManifestText>? locales,
        CultureInfo? culture = null)
    {
        var localized = Resolve(original as IEnumerable<string>, locales, culture, static text => text.Tags);
        return localized ?? original ?? [];
    }

    /// <summary>
    /// 保留默认关键字，并加入当前区域或语言的第一组有效关键字。
    /// Keep base keywords and add the first nonempty list for the active culture or language.
    /// </summary>
    public static IReadOnlyList<string> ResolveKeywords(
        IReadOnlyList<string> original,
        IReadOnlyDictionary<string, LocalizedManifestText>? locales,
        CultureInfo? culture = null)
    {
        var localized = Resolve(null, locales, culture, static text => text.Keywords);
        return localized is { Count: > 0 }
            ? original.Union(localized, StringComparer.OrdinalIgnoreCase).ToArray()
            : original;
    }

    /// <summary>
    /// 收集所有语言的名称，用于跨语言搜索。
    /// Collects names in every language for cross-language search.
    /// </summary>
    /// <param name="original">
    /// 清单原文名称。
    /// Original manifest name.
    /// </param>
    /// <param name="locales">
    /// 语言覆盖层。
    /// Language overlays.
    /// </param>
    /// <returns>
    /// 去重后的名称列表，原文优先。
    /// Distinct names with the original first.
    /// </returns>
    public static IReadOnlyList<string> AllNames(
        string? original,
        IReadOnlyDictionary<string, LocalizedManifestText>? locales)
    {
        var names = new List<string>();
        AddDistinct(names, original);
        if (locales is not null)
        {
            foreach (var text in locales.Values)
            {
                AddDistinct(names, text.Name);
            }
        }

        return names;
    }

    /// <summary>
    /// 收集所有语言的标签，用于跨语言搜索与展示回退。
    /// Collects tags in every language for cross-language search and display fallback.
    /// </summary>
    /// <param name="original">
    /// 清单原文标签。
    /// Original manifest tags.
    /// </param>
    /// <param name="locales">
    /// 语言覆盖层。
    /// Language overlays.
    /// </param>
    /// <returns>
    /// 去重后的标签列表，原文优先。
    /// Distinct tags with the originals first.
    /// </returns>
    public static IReadOnlyList<string> AllTags(
        IReadOnlyList<string>? original,
        IReadOnlyDictionary<string, LocalizedManifestText>? locales)
    {
        var tags = new List<string>();
        if (original is not null)
        {
            foreach (var tag in original)
            {
                AddDistinct(tags, tag);
            }
        }

        if (locales is not null)
        {
            foreach (var text in locales.Values)
            {
                if (text.Tags is null)
                {
                    continue;
                }

                foreach (var tag in text.Tags)
                {
                    AddDistinct(tags, tag);
                }
            }
        }

        return tags;
    }

    private static string? Resolve(
        string? original,
        IReadOnlyDictionary<string, LocalizedManifestText>? locales,
        CultureInfo? culture,
        Func<LocalizedManifestText, string?> selector)
    {
        if (locales is not { Count: > 0 })
        {
            return original;
        }

        culture ??= CultureInfo.CurrentUICulture;
        foreach (var key in CandidateKeys(culture))
        {
            if (locales.TryGetValue(key, out var text) &&
                !string.IsNullOrWhiteSpace(selector(text)))
            {
                return selector(text)!.Trim();
            }
        }

        return original;
    }

    private static IReadOnlyList<string>? Resolve(
        IEnumerable<string>? original,
        IReadOnlyDictionary<string, LocalizedManifestText>? locales,
        CultureInfo? culture,
        Func<LocalizedManifestText, List<string>?> selector)
    {
        if (locales is not { Count: > 0 })
        {
            return original as IReadOnlyList<string> ?? original?.ToList();
        }

        culture ??= CultureInfo.CurrentUICulture;
        foreach (var key in CandidateKeys(culture))
        {
            if (!locales.TryGetValue(key, out var text))
            {
                continue;
            }

            var values = selector(text);
            if (values is { Count: > 0 })
            {
                return values;
            }
        }

        return original as IReadOnlyList<string> ?? original?.ToList();
    }

    private static IEnumerable<string> CandidateKeys(CultureInfo culture)
    {
        yield return culture.Name.ToLowerInvariant();
        yield return culture.TwoLetterISOLanguageName.ToLowerInvariant();
    }

    private static void AddDistinct(List<string> target, string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return;
        }

        var trimmed = value.Trim();
        if (!target.Contains(trimmed, StringComparer.OrdinalIgnoreCase))
        {
            target.Add(trimmed);
        }
    }
}
