using XTools.Core.Search;
using Xunit;

namespace XTools.Core.Tests;

public sealed class FuzzyMatcherTests
{
    [Theory]
    [InlineData("", "", 0)]
    [InlineData("", "abc", 3)]
    [InlineData("kitten", "sitting", 3)]
    [InlineData("search", "serach", 2)]
    [InlineData("calc", "calc", 0)]
    [InlineData("tool", "tools", 1)]
    [InlineData("计算器", "计时器", 1)]
    [InlineData("abcdef", "uvwxyz", 6)]
    public void DistanceIsSymmetricAndCutoffsPreserveMatchDecision(string left, string right, int expected)
    {
        Assert.Equal(expected, FuzzyMatcher.Distance(left, right));
        Assert.Equal(expected, FuzzyMatcher.Distance(right, left));
        for (var limit = 0; limit <= expected + 1; limit++)
        {
            var bounded = FuzzyMatcher.Distance(left, right, limit);
            if (expected <= limit)
                Assert.Equal(expected, bounded);
            else
                Assert.True(bounded > limit);
        }
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(3, 0)]
    [InlineData(4, 1)]
    [InlineData(5, 1)]
    [InlineData(6, 2)]
    [InlineData(256, 2)]
    public void TypoAllowanceChangesAtFourAndSixCharacters(int length, int expected) =>
        Assert.Equal(expected, FuzzyMatcher.AllowedDistance(length));
}
