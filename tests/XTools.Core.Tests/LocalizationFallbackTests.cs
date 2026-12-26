using System.Globalization;
using XTools.Core.Manifest;
using XTools.Core.Settings;
using Xunit;

namespace XTools.Core.Tests;

public sealed class LocalizationFallbackTests
{
    [Theory]
    [InlineData(" zh-SG ", "fr-FR", "zh-CN")]
    [InlineData("ZH-hans", "en-US", "zh-CN")]
    [InlineData("en-GB", "zh-CN", "en-US")]
    [InlineData("system", "zh-TW", "zh-CN")]
    [InlineData("system", "ja-JP", "en-US")]
    [InlineData(null, "zh-CN", "zh-CN")]
    [InlineData("unknown", "fr-FR", "en-US")]
    public void LanguagePreferenceOverridesSystemOrFallsBackToSupportedCulture(
        string? setting, string system, string expected)
    {
        var original = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(system);
            Assert.Equal(expected, AppLanguages.Resolve(setting).Name);
        }
        finally
        {
            CultureInfo.CurrentUICulture = original;
        }
    }

    [Theory]
    [InlineData(" EN-us ", "en-us")]
    [InlineData("zh-Hans-CN", "zh-hans-cn")]
    [InlineData("es-419", "es-419")]
    [InlineData("x", null)]
    [InlineData("zh_CN", null)]
    [InlineData("en--US", null)]
    [InlineData("en-", null)]
    [InlineData("中文", null)]
    [InlineData("en-123456789", null)]
    [InlineData("en-12345678-12345", null)]
    public void LocaleKeysRequireBoundedNonemptyAsciiSegments(string key, string? normalized) =>
        Assert.Equal(normalized, ManifestLocalization.NormalizeKey(key));

    [Fact]
    public void LocaleFallbackIsIndependentForEachFieldAndDeduplicatesBaseKeywords()
    {
        var locales = new Dictionary<string, LocalizedManifestText>
        {
            ["en-us"] = new() { Name = "  Color  ", Description = " ", Tags = [], Keywords = ["pick", "RGB"] },
            ["en"] = new() { Name = "Colour", Description = " Picker ", Tags = ["paint"], Keywords = ["shade"] },
        };
        var us = CultureInfo.GetCultureInfo("en-US");
        var uk = CultureInfo.GetCultureInfo("en-GB");
        var other = CultureInfo.GetCultureInfo("ja-JP");
        Assert.Equal("Color", ManifestLocalization.ResolveName("颜色", locales, us));
        Assert.Equal("Picker", ManifestLocalization.ResolveDescription("选取", locales, us));
        Assert.Equal(["paint"], ManifestLocalization.ResolveTags(["设计"], locales, us));
        Assert.Equal(["Pick", "RGB"], ManifestLocalization.ResolveKeywords(["Pick"], locales, us));
        Assert.Equal("Colour", ManifestLocalization.ResolveName("颜色", locales, uk));
        Assert.Equal(["Pick", "shade"], ManifestLocalization.ResolveKeywords(["Pick"], locales, uk));
        Assert.Equal("颜色", ManifestLocalization.ResolveName("颜色", locales, other));
        Assert.Equal(["设计"], ManifestLocalization.ResolveTags(["设计"], locales, other));
        Assert.Equal(["Pick"], ManifestLocalization.ResolveKeywords(["Pick"], locales, other));
    }

    [Fact]
    public void SearchVariantsPreserveFirstSpellingAndSkipEmptyTranslations()
    {
        var locales = new Dictionary<string, LocalizedManifestText>
        {
            ["en"] = new() { Name = " timer ", Tags = ["time", " clock ", ""] },
            ["zh"] = new() { Name = "计时器", Tags = ["时间", "Clock"] },
            ["fr"] = new() { Name = "  " },
        };
        Assert.Equal(["Timer", "计时器"], ManifestLocalization.AllNames("Timer", locales));
        Assert.Equal(["Time", "clock", "时间"], ManifestLocalization.AllTags(["Time"], locales));
    }
}
