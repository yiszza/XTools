using System.Text;

namespace XTools.Core.Search;

/// <summary>
/// 预先计算好的可搜索文本：原文、全拼变体、首字母变体和逐字读音。
/// Precomputed searchable text: the original text, full pinyin variants, initials variants, and per-character readings.
/// </summary>
public sealed class IndexedText
{
    private const int MaxVariants = 32;

    private IndexedText(
        string display,
        string raw,
        IReadOnlyList<IndexedVariant> variants,
        IReadOnlyList<TextUnit> units)
    {
        Display = display;
        Raw = raw;
        Variants = variants;
        Units = units;

        var first = variants[0];
        Full = first.Full;
        Initials = first.Initials;
        SyllableStarts = first.SyllableStarts;
    }

    /// <summary>
    /// 原始文本。
    /// The original text.
    /// </summary>
    public string Display { get; }

    /// <summary>
    /// 小写后的原文。
    /// The original text in lowercase.
    /// </summary>
    public string Raw { get; }

    /// <summary>
    /// 规范全拼（第一个读音）；用于兼容旧调用方。
    /// Canonical full pinyin (the first reading); kept for compatibility with older callers.
    /// </summary>
    public string Full { get; }

    /// <summary>
    /// 规范首字母（第一个读音）。
    /// Canonical initials (the first reading).
    /// </summary>
    public string Initials { get; }

    /// <summary>
    /// 逐字单元。
    /// Per-character units.
    /// </summary>
    public IReadOnlyList<TextUnit> Units { get; }

    /// <summary>
    /// 规范全拼的音节起点。
    /// Syllable start offsets in the canonical full pinyin.
    /// </summary>
    public IReadOnlyList<int> SyllableStarts { get; }

    /// <summary>
    /// 多音字展开后的全拼/首字母变体；第一个变体是规范读音。
    /// Full pinyin / initials variants expanded from polyphonic characters; the first variant is the canonical reading.
    /// </summary>
    public IReadOnlyList<IndexedVariant> Variants { get; }

    /// <summary>
    /// 文本是否为空。
    /// Whether the text is empty.
    /// </summary>
    public bool IsEmpty => Raw.Length == 0;

    /// <summary>
    /// 构建索引文本。
    /// Builds searchable index text.
    /// </summary>
    /// <param name="text">
    /// 原始文本，可为 <see langword="null"/>。
    /// Original text, which may be <see langword="null"/>.
    /// </param>
    /// <returns>
    /// 索引文本。
    /// The indexed text.
    /// </returns>
    public static IndexedText Build(string? text)
    {
        var display = text ?? string.Empty;
        if (display.Length == 0)
        {
            return new IndexedText(
                string.Empty,
                string.Empty,
                [new IndexedVariant(string.Empty, string.Empty, [])],
                []);
        }

        var records = PinyinNative.ReadReadings(display);
        if (records.Length != display.Length)
        {
            // 原生数据与 UTF-16 长度不一致时退化为逐字符原始记录，保证索引仍可用。
            // When native readings do not align with the UTF-16 code units, fall back to one raw record per code unit so indexing still works.
            records = new string[display.Length];
            for (var i = 0; i < display.Length; i++)
            {
                records[i] = display[i].ToString();
            }
        }

        var units = new List<TextUnit>(display.Length);
        for (var i = 0; i < display.Length; i++)
        {
            var ch = display[i];
            var readings = PinyinNative.SplitReadings(records[i], ch);
            units.Add(new TextUnit(char.ToLowerInvariant(ch).ToString(), readings[0], readings));
        }

        var variants = BuildVariants(display, units);
        return new IndexedText(display, display.ToLowerInvariant(), variants, units);
    }

    private static IReadOnlyList<IndexedVariant> BuildVariants(string display, IReadOnlyList<TextUnit> units)
    {
        var builders = new List<VariantBuilder> { new() };
        for (var i = 0; i < display.Length; i++)
        {
            var ch = display[i];
            if (char.IsWhiteSpace(ch))
            {
                continue;
            }

            var previous = i > 0 ? display[i - 1] : '\0';
            var wordChar = IsWordChar(ch);
            var addInitial = wordChar
                ? !IsWordChar(previous)
                : !char.IsPunctuation(ch) && !char.IsSymbol(ch);
            var readings = units[i].Readings;

            // 单读音追加相同的后缀，不会让原本不同的变体合并。只在多音字处分支和去重。
            // Appending the same suffix preserves distinct variants. Only branch and deduplicate at polyphonic units.
            if (readings.Count == 1)
            {
                foreach (var builder in builders)
                {
                    builder.Append(readings[0], addInitial, wordChar);
                }

                continue;
            }

            var next = new List<VariantBuilder>(Math.Min(builders.Count * readings.Count, MaxVariants));
            var seen = new HashSet<(string Full, string Initials)>();
            foreach (var builder in builders)
            {
                foreach (var reading in readings)
                {
                    var branch = builder.Copy();
                    branch.Append(reading, addInitial, wordChar);
                    if (seen.Add((branch.Full.ToString(), branch.Initials.ToString())))
                    {
                        next.Add(branch);
                    }

                    if (next.Count >= MaxVariants)
                    {
                        break;
                    }
                }

                if (next.Count >= MaxVariants)
                {
                    break;
                }
            }

            builders = next;
        }

        var variants = new IndexedVariant[builders.Count];
        for (var i = 0; i < builders.Count; i++)
        {
            var builder = builders[i];
            variants[i] = new IndexedVariant(builder.Full.ToString(), builder.Initials.ToString(), builder.Starts);
        }

        return variants;
    }

    private static bool IsWordChar(char ch) => char.IsAsciiLetter(ch) || char.IsDigit(ch);

    private sealed class VariantBuilder
    {
        public StringBuilder Full { get; } = new();
        public StringBuilder Initials { get; } = new();
        public List<int> Starts { get; } = [];

        public VariantBuilder Copy()
        {
            var copy = new VariantBuilder();
            copy.Full.Append(Full);
            copy.Initials.Append(Initials);
            copy.Starts.AddRange(Starts);
            return copy;
        }

        public void Append(string reading, bool addInitial, bool wordChar)
        {
            Starts.Add(Full.Length);
            Full.Append(reading);
            if (addInitial && reading.Length > 0)
            {
                Initials.Append(reading, 0, wordChar ? reading.Length : 1);
            }
        }
    }
}

/// <summary>
/// 一种可能的多音字读音组合。
/// One possible combination of readings for polyphonic characters.
/// </summary>
/// <param name="Full">
/// 全拼串。
/// The full pinyin string.
/// </param>
/// <param name="Initials">
/// 首字母串。
/// The initials string.
/// </param>
/// <param name="SyllableStarts">
/// 每个非空格字符在全拼串中的起点。
/// Start offsets of each non-space character in the full pinyin string.
/// </param>
public sealed record IndexedVariant(
    string Full,
    string Initials,
    IReadOnlyList<int> SyllableStarts);

/// <summary>
/// 逐字单元：原文小写字符与全部读音。
/// A per-character unit: the lowercase source character and all of its readings.
/// </summary>
/// <param name="Raw">
/// 小写后的原始字符。
/// The lowercase source character.
/// </param>
/// <param name="Pinyin">
/// 第一个读音；非汉字为原字符。
/// The first reading; the original character for non-Han characters.
/// </param>
/// <param name="Readings">
/// 全部读音（小写 ASCII）；非汉字只有一个原字符。
/// All readings (lowercase ASCII); non-Han characters have a single original character.
/// </param>
public readonly record struct TextUnit(
    string Raw,
    string Pinyin,
    IReadOnlyList<string> Readings);
