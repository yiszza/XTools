using XTools.Core.Apps;
using Xunit;

namespace XTools.Core.Tests;

public sealed class AppsFolderTests
{
    [Theory]
    [InlineData(@"shell:AppsFolder\Microsoft.WindowsCalculator_8wekyb3d8bbwe!App", true)]
    [InlineData(@"SHELL:APPSFOLDER\SomeApp", true)]
    [InlineData(@"shell:AppsFolder\", false)]
    [InlineData(@"C:\Windows\System32\calc.exe", false)]
    [InlineData("", false)]
    public void IsLaunchPathValidatesPrefixAndPayload(string path, bool expected) =>
        Assert.Equal(expected, AppsFolder.IsLaunchPath(path));

    [Fact]
    public void EnumerateReturnsValidEntriesWithoutThrowing()
    {
        var entries = AppsFolder.Enumerate();
        foreach (var entry in entries)
        {
            Assert.False(string.IsNullOrWhiteSpace(entry.Name));
            Assert.False(string.IsNullOrWhiteSpace(entry.ParsingName));
            Assert.True(AppsFolder.IsLaunchPath(entry.LaunchPath));
        }

        if (OperatingSystem.IsWindows())
        {
            Assert.NotEmpty(entries);
        }
    }
}
