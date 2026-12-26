using XTools.Core.Search;
using Xunit;

namespace XTools.Core.Tests;

public sealed class PinyinMatcherTests
{
    private static IndexedText Text(string value) => IndexedText.Build(value);

    [Theory]
    [InlineData("jsq", 0.85)]
    [InlineData("jisuanqi", 0.90)]
    [InlineData("计算q", 0.82)]
    [InlineData("jisuanqii", 0.40)]
    [InlineData("计算器", 1.00)]
    [InlineData("jsq器", 0.82)]
    public void 计算器_按规则命中(string query, double expected)
    {
        Assert.Equal(expected, PinyinMatcher.Score(query, Text("计算器")), 3);
    }

    [Theory]
    [InlineData("wx", 0.85)]
    [InlineData("weixin", 0.90)]
    [InlineData("微信", 1.00)]
    [InlineData("weixn", 0.40)]
    public void 微信_按规则命中(string query, double expected)
    {
        Assert.Equal(expected, PinyinMatcher.Score(query, Text("微信")), 3);
    }

    [Fact]
    public void 英文按单词首字母匹配()
    {
        Assert.Equal(0.85, PinyinMatcher.Score("vs", Text("Visual Studio Code")), 3);
        Assert.Equal(0.90, PinyinMatcher.Score("studiocode", Text("Visual Studio Code")), 3);
        Assert.Equal(1.00, PinyinMatcher.Score("visual studio code", Text("Visual Studio Code")), 3);
    }

    [Fact]
    public void 完全相等高于前缀高于包含()
    {
        Assert.Equal(1.00, PinyinMatcher.Score("设置", Text("设置")), 3);
        Assert.Equal(0.95, PinyinMatcher.Score("设", Text("设置")), 3);
        Assert.Equal(0.80, PinyinMatcher.Score("置", Text("设置")), 3);
    }

    [Theory]
    [InlineData("aa", "a")]
    [InlineData("ccbb", "cb")]
    [InlineData("11", "1")]
    public void 普通字符不能同时作为读音和原字重复匹配(string query, string name) =>
        Assert.Equal(0, PinyinMatcher.Score(query, Text(name)), 3);

    [Fact]
    public void 未命中返回零()
    {
        Assert.Equal(0, PinyinMatcher.Score("zzz", Text("计算器")), 3);
        Assert.Equal(0, PinyinMatcher.Score("", Text("计算器")), 3);
        Assert.Equal(0, PinyinMatcher.Score("abc", Text("")), 3);
    }

    [Fact]
    public void 混合缩写可以跨音节命中()
    {
        Assert.True(PinyinMatcher.Score("jq", Text("计算器")) >= 0.82);
        Assert.Equal(0, PinyinMatcher.Score("qj", Text("计算器")), 3);
    }

    [Fact]
    public void 混合缩写允许从较短的已匹配前缀继续()
    {
        // “上”可以消耗 sha，但只有 s + hai 能匹配完整查询。
        Assert.Equal(0.82, PinyinMatcher.Score("shai", Text("上海")), 3);
        Assert.Equal(0.82, PinyinMatcher.Score("s海", Text("上海")), 3);
        Assert.Equal(0, PinyinMatcher.Score("h上", Text("上海")), 3);
    }

    [Fact]
    public void 多音字分支分别记录后续音节起点()
    {
        var text = Text("音乐播放");
        var first = Assert.Single(text.Variants, variant => variant.Full == "yinlebofang");
        var second = Assert.Single(text.Variants, variant => variant.Full == "yinyuebofang");
        Assert.Equal("ylbf", first.Initials);
        Assert.Equal("yybf", second.Initials);
        Assert.Equal([0, 3, 5, 7], first.SyllableStarts);
        Assert.Equal([0, 3, 6, 8], second.SyllableStarts);
        Assert.Equal(0.90, PinyinMatcher.Score("bofang", text), 3);
    }

    [Fact]
    public void 多音字组合仍然去重且限制为三十二种()
    {
        var variants = Text("行行行行行").Variants;
        Assert.Equal(32, variants.Count);
        Assert.Equal(32, variants.Select(v => (v.Full, v.Initials)).Distinct().Count());
    }

    [Fact]
    public void 英文数字与标点保留词首和音节边界()
    {
        var text = Text("  VS Code-2 ");
        Assert.Equal("vscode-2", text.Full);
        Assert.Equal("vc2", text.Initials);
        Assert.Equal(Enumerable.Range(0, 8), text.SyllableStarts);
    }

    [Fact]
    public void 边界匹配从第二个汉字开始()
    {
        Assert.Equal(0.90, PinyinMatcher.Score("suanqi", Text("计算器")), 3);
    }

    [Theory]
    [InlineData("yinyue", "音乐")]
    [InlineData("yinle", "音乐")]
    [InlineData("chongqing", "重庆")]
    [InlineData("zhongqing", "重庆")]
    [InlineData("yinhang", "银行")]
    [InlineData("xingzou", "行走")]
    [InlineData("zhuanhuan", "转换")]
    [InlineData("zhuaihuan", "转换")]
    public void 多音字按全部读音生成匹配变体(string query, string name)
    {
        Assert.Equal(0.90, PinyinMatcher.Score(query, Text(name)), 3);
    }

    [Fact]
    public void 代理对仍然保持一个codeunit一个记录()
    {
        var text = Text("😀表情");

        Assert.Equal(4, text.Units.Count);
        Assert.True(PinyinMatcher.Score("biaoqing", text) >= 0.85);
    }

    [Theory]
    [InlineData(" JSQ ")]
    [InlineData("计算Q")]
    [InlineData("  Weixin ")]
    [InlineData("Visual Studio Code")]
    public void 预规范化查询与原始查询得分一致(string rawQuery)
    {
        var calculator = Text("计算器");
        var wechat = Text("微信");
        var visualStudio = Text("Visual Studio Code");

        // 搜索热路径对整轮查询只规范化一次；这条测试锁住“规范化一次”与“每条命令各自规范化”的等价性。
        // The search hot path normalizes the query once per round; this locks the equivalence between normalizing
        // once and normalizing inside every call.
        Assert.Equal(
            PinyinMatcher.Score(rawQuery, calculator),
            PinyinMatcher.ScoreNormalized(rawQuery.Trim().ToLowerInvariant(), calculator),
            3);
        Assert.Equal(
            PinyinMatcher.Score(rawQuery, wechat),
            PinyinMatcher.ScoreNormalized(rawQuery.Trim().ToLowerInvariant(), wechat),
            3);
        Assert.Equal(
            PinyinMatcher.Score(rawQuery, visualStudio),
            PinyinMatcher.ScoreNormalized(rawQuery.Trim().ToLowerInvariant(), visualStudio),
            3);
    }

    [Fact]
    public void 预规范化查询处理空值与空文本()
    {
        Assert.Equal(0, PinyinMatcher.ScoreNormalized(string.Empty, Text("计算器")), 3);
        Assert.Equal(0, PinyinMatcher.ScoreNormalized("jsq", null), 3);
        Assert.Equal(0, PinyinMatcher.ScoreNormalized("jsq", Text(string.Empty)), 3);
    }
}
