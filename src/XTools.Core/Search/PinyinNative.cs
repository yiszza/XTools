using System.Buffers;
using System.Reflection;
using System.Runtime.InteropServices;

namespace XTools.Core.Search;

/// <summary>
/// 拼音原生库的 P/Invoke 绑定。原生库只提供逐 UTF-16 code unit 的读音列表，
/// 匹配与评分仍由托管代码完成。
/// P/Invoke binding to the ib-pinyin native library used by XTools.PinyinNative. The native library only supplies readings per UTF-16 code unit;
/// matching and scoring remain in managed code.
/// 公开给插件使用：插件以 Private="false" 仅引用编译，运行时回落到宿主已加载的这份实现，
/// 因此不需要随插件再带一份 XTools.Core.dll 或原生库副本。
/// </summary>
public static class PinyinNative
{
    private const string DllName = "xtools_pinyin_native";
    private const char RecordSeparator = '\u001e';
    private const char UnitSeparator = '\u001f';

    static PinyinNative()
    {
        NativeLibrary.SetDllImportResolver(typeof(PinyinNative).Assembly, Resolve);
    }

    /// <summary>
    /// 读取每个 UTF-16 code unit 的全部拼音读音。
    /// Reads all pinyin readings for each UTF-16 code unit.
    /// </summary>
    /// <param name="text">
    /// 原始文本。
    /// The original text.
    /// </param>
    /// <returns>
    /// 与 <paramref name="text"/> 等长的读音记录；每个记录内部用 U+001F 分隔多个读音。
    /// Reading records with the same length as <paramref name="text"/>; multiple readings within one record are separated by U+001F.
    /// </returns>
    public static string[] ReadReadings(string text)
    {
        if (text.Length == 0)
        {
            return [];
        }

        var capacity = Math.Max(64, text.Length * 96 + 16);
        for (var attempt = 0; attempt < 4; attempt++)
        {
            // 租用缓冲而不是分配：容量按最坏情况估算，实际填充往往少得多，
            // 池化可以避免索引构建期间在 Gen0/LOH 上留下大量大部分为零的临时数组。
            // Rent the buffer instead of allocating: the capacity is a worst-case estimate and
            // the actual fill is usually much smaller, so pooling avoids large, mostly-zero
            // temporary arrays during index building.
            var buffer = ArrayPool<char>.Shared.Rent(capacity);
            try
            {
                var length = ib_pinyin_readings_utf16(text, text.Length, buffer, buffer.Length);
                if (length > 0)
                {
                    return new string(buffer, 0, length).Split(RecordSeparator);
                }
            }
            finally
            {
                ArrayPool<char>.Shared.Return(buffer);
            }

            capacity *= 2;
        }

        throw new InvalidOperationException(
            "拼音原生库返回的数据超出缓冲区，这通常意味着 ib-pinyin 的数据格式发生了变化。");
    }

    /// <summary>
    /// 把单个记录拆分为去重、小写后的读音列表；没有读音时返回原始字符。
    /// Splits one record into a deduplicated, lowercase reading list; returns the original character when there is no reading.
    /// </summary>
    /// <param name="record">
    /// 一个 code unit 的记录。
    /// The record for one code unit.
    /// </param>
    /// <param name="fallback">
    /// 没有读音时的原始字符。
    /// The original character used when no reading exists.
    /// </param>
    /// <returns>
    /// 读音列表。
    /// The reading list.
    /// </returns>
    public static string[] SplitReadings(string record, char fallback)
    {
        if (string.IsNullOrEmpty(record))
        {
            return [fallback.ToString()];
        }

        if (record.IndexOf(UnitSeparator) < 0)
        {
            return [record.ToLowerInvariant()];
        }

        var parts = record.Split(UnitSeparator, StringSplitOptions.RemoveEmptyEntries);
        var result = new List<string>(parts.Length);
        foreach (var part in parts)
        {
            var value = part.ToLowerInvariant();
            if (!result.Contains(value))
            {
                result.Add(value);
            }
        }

        return result.Count > 0 ? [.. result] : [fallback.ToString()];
    }

    private static nint Resolve(string libraryName, Assembly assembly, DllImportSearchPath? searchPath)
    {
        if (!string.Equals(libraryName, DllName, StringComparison.Ordinal))
        {
            return 0;
        }

        var candidates = new[]
        {
            Path.Combine(AppContext.BaseDirectory, DllName + ".dll"),
            Path.Combine(AppContext.BaseDirectory, "runtimes", "win-x64", "native", DllName + ".dll"),
        };

        foreach (var candidate in candidates)
        {
            if (File.Exists(candidate))
            {
                return NativeLibrary.Load(candidate);
            }
        }

        return 0;
    }

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Unicode)]
    private static extern int ib_pinyin_readings_utf16(
        string input,
        int length,
        [Out] char[] output,
        int capacity);
}
