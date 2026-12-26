using Xunit;

namespace XTools.Core.Tests;

public sealed class SemVerTests
{
    [Theory]
    [InlineData("0.0.0", 0, 0, 0, "")]
    [InlineData("  12.34.56-rc.0.beta-1+build.007  ", 12, 34, 56, "rc.0.beta-1")]
    [InlineData("2147483647.0.1+abc", int.MaxValue, 0, 1, "")]
    [InlineData("1.2.3-01alpha", 1, 2, 3, "01alpha")]
    public void ParsingPreservesPrecedenceFields(string text, int major, int minor, int patch, string suffix)
    {
        var version = Parse(text);
        Assert.Equal((major, minor, patch, suffix),
            (version.Major, version.Minor, version.Patch, version.PreRelease));
        Assert.Equal(text.Trim().Split('+')[0], version.ToString());
        Assert.Equal(version, Parse(version.ToString()));
    }

    [Theory]
    [InlineData(null)]
    [InlineData(" ")]
    [InlineData("v1.0.0")]
    [InlineData("1.0")]
    [InlineData("1.0.0.0")]
    [InlineData("-1.2.3")]
    [InlineData("01.2.3")]
    [InlineData("1.02.3")]
    [InlineData("1.2.03")]
    [InlineData("1.2.3-")]
    [InlineData("1.2.3-alpha.01")]
    [InlineData("1.2.3-alpha..beta")]
    [InlineData("1.2.3-alpha_1")]
    [InlineData("1.2.3+")]
    [InlineData("1.2.3+build.")]
    [InlineData("1.2.3+one+two")]
    [InlineData("1.2.3 rc")]
    [InlineData("2147483648.0.0")]
    [InlineData("0.2147483648.0")]
    [InlineData("0.0.2147483648")]
    public void RejectsMalformedOrOutOfRangeVersions(string? text) =>
        Assert.False(SemVer.TryParse(text, out _));

    [Fact]
    public void EveryEarlierReleaseSortsBeforeEveryLaterRelease()
    {
        string[] ordered =
        [
            "1.0.0-0", "1.0.0-Alpha", "1.0.0-alpha", "1.0.0-alpha.1", "1.0.0-alpha.beta",
            "1.0.0-beta", "1.0.0-beta.2", "1.0.0-beta.11", "1.0.0-rc.1", "1.0.0",
            "1.0.1-alpha", "1.0.10", "1.1.0", "2.0.0-0",
        ];
        var versions = ordered.Select(Parse).ToArray();
        for (var i = 0; i < versions.Length; i++)
        {
            foreach (var later in versions.Skip(i + 1))
            {
                var earlier = versions[i];
                Assert.True(earlier < later && later > earlier && earlier != later, $"{earlier} < {later}");
            }
        }
    }

    [Theory]
    [InlineData("2.3.4")]
    [InlineData("2.3.4-rc.1")]
    public void BuildMetadataDoesNotChangeVersionIdentity(string text)
    {
        var first = Parse(text + "+windows.01");
        var second = Parse(text + "+windows.02");
        Assert.True(first == second);
        Assert.Equal(0, first.CompareTo(second));
        Assert.Single(new HashSet<SemVer> { first, second, Parse(text) });
    }

    private static SemVer Parse(string text)
    {
        Assert.True(SemVer.TryParse(text, out var version), text);
        return version;
    }
}
