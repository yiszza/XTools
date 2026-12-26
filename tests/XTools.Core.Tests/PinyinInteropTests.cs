using System.Runtime.InteropServices;
using XTools.Core.Search;
using Xunit;

namespace XTools.Core.Tests;

public sealed class PinyinInteropTests
{
    [Fact]
    public void NativeBufferBoundaryReportsOverflowAndSupportsExactSizeRetry()
    {
        ushort[] input = ['A', 'B'];
        ushort[] output = [0, 0, 0xFFFF, 0xFFFF];
        Assert.Equal(0u, Read(input, 2, output, 2));
        Assert.Equal(0xFFFF, output[2]);
        Assert.Equal(3u, Read(input, 2, output, 3));
        Assert.Equal(new ushort[] { 'A', 0x1E, 'B', 0xFFFF }, output);
    }

    [Fact]
    public void MixedNativeReadingsKeepOneRecordPerUtf16UnitAndAllPronunciations()
    {
        Assert.Empty(PinyinNative.ReadReadings(""));
        const string text = "A重😀行9";
        var records = PinyinNative.ReadReadings(text);
        Assert.Equal(text.Length, records.Length);
        Assert.Equal("A", records[0]);
        Assert.Equal(text[2].ToString(), records[2]);
        Assert.Equal(text[3].ToString(), records[3]);
        Assert.Equal("9", records[5]);
        var first = PinyinNative.SplitReadings(records[1], '重');
        Assert.Contains("zhong", first);
        Assert.Contains("chong", first);
        var second = PinyinNative.SplitReadings(records[4], '行');
        Assert.Contains("xing", second);
        Assert.Contains("hang", second);
    }

    [Fact]
    public void SplitReadingsDropsEmptyAndDuplicateVariantsInOriginalOrder()
    {
        Assert.Equal(["zhong", "chong"],
            PinyinNative.SplitReadings("\u001fZHONG\u001fchong\u001fZhong\u001f", '重'));
        Assert.Equal(["行"], PinyinNative.SplitReadings("\u001f\u001f", '行'));
        Assert.Equal(["A"], PinyinNative.SplitReadings("", 'A'));
        Assert.Equal(["abc"], PinyinNative.SplitReadings("ABC", 'A'));
    }

    // Exercise the shipped DLL's capacity contract with a sentinel beyond the writable range.
    [DllImport("xtools_pinyin_native", EntryPoint = "ib_pinyin_readings_utf16", CallingConvention = CallingConvention.Cdecl)]
    private static extern nuint Read(ushort[] input, nuint length, [In, Out] ushort[] output, nuint capacity);
}
