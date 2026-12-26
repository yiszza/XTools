using System.Globalization;
using XTools.Contracts;
using XTools.Localization;
using Xunit;

namespace XTools.Builtin.Tests;

public sealed class CommandHandlerTests
{
    [Theory]
    [InlineData("  C# & C++  ", "C%23%20%26%20C%2B%2B")]
    [InlineData("中文", "%E4%B8%AD%E6%96%87")]
    [InlineData("a=b?x=1&y=2#part", "a%3Db%3Fx%3D1%26y%3D2%23part")]
    [InlineData("a\nb%20c/d", "a%0Ab%2520c%2Fd")]
    public async Task WebSearchEncodesInputAsOneQueryParameter(string text, string encoded)
    {
        var handler = new WebSearchHandler();
        var input = LauncherInput.FromText(text);
        Assert.True(handler.IsFallback);
        Assert.True(handler.CanMatch(input));
        var action = await handler.ExecuteAsync(new HandlerContext().For("web"), input);
        Assert.Equal(new CommandAction.OpenUrl("https://www.bing.com/search?q=" + encoded), action);
    }

    [Fact]
    public async Task WebSearchIgnoresImageWithoutSearchText()
    {
        var handler = new WebSearchHandler();
        var input = LauncherInput.FromImage("  ", new byte[] { 1 });
        Assert.False(handler.CanMatch(input));
        Assert.Equal(new CommandAction.KeepOpen(null),
            await handler.ExecuteAsync(new HandlerContext().For("web"), input));
    }

    [Fact]
    public async Task MissingSettingsHostReturnsFeedbackWithoutDispatch()
    {
        var host = new HandlerContext();
        var handler = new SettingsHandler(null);
        var action = await handler.ExecuteAsync(host.For("settings"), LauncherInput.FromText(""));
        Assert.Equal(new CommandAction.KeepOpen(Strings.settings_unavailable.CurrentValue), action);
        Assert.Equal(0, host.InvocationCount);
    }

    [Theory]
    [InlineData("2^3^2", "512")]
    [InlineData("2^-3", "0.125")]
    [InlineData("(-2)^2", "4")]
    [InlineData("-7%3", "-1")]
    [InlineData("24/3/2", "4")]
    [InlineData("10-3-2", "5")]
    [InlineData(".5 + 2.", "2.5")]
    [InlineData("２．５＊（３－１）", "5")]
    [InlineData("1 - -2 * +3", "7")]
    [InlineData("-0/2", "0")]
    [InlineData("1/10000", "0.0001")]
    [InlineData("10^15", "1E+15")]
    public async Task CalculatorCopiesExactlyTheDisplayedValueInDecimalCommaCulture(string expression, string expected)
    {
        var original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
            var handler = new CalculatorHandler();
            var input = LauncherInput.FromText(expression);
            var context = new HandlerContext().For("calculator");
            Assert.True(handler.CanMatch(input));
            var result = Assert.Single(await handler.QueryAsync(context, input));
            Assert.Equal(expected, result.Title);
            Assert.Equal(1d, result.Score);
            Assert.Equal(new CommandAction.CopyText(expected),
                await handler.ActivateAsync(context, input, result.Id));
            Assert.Equal(new CommandAction.KeepOpen(null),
                await handler.ActivateAsync(context, input, "stale"));
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    [Theory]
    [InlineData("0^-1")]
    [InlineData("10^1000")]
    [InlineData("(-4)^.5")]
    [InlineData("5/(2-2)")]
    [InlineData("1.2.3+4")]
    [InlineData("1+(2")]
    [InlineData("1+2)")]
    [InlineData("2(3)")]
    [InlineData("1 2+3")]
    [InlineData("1,5+2")]
    [InlineData("2^^3")]
    public async Task InvalidOrNonFiniteExpressionNeverCopiesAStaleResult(string expression)
    {
        var handler = new CalculatorHandler();
        var input = LauncherInput.FromText(expression);
        var context = new HandlerContext().For("calculator");
        Assert.False(handler.CanMatch(input));
        Assert.Equal("hint", Assert.Single(await handler.QueryAsync(context, input)).Id);
        Assert.Equal(new CommandAction.KeepOpen(null), await handler.ActivateAsync(context, input, "result"));
    }

    [Fact]
    public void LengthLimitAppliesBeforeAndAfterCompatibilityNormalization()
    {
        var atLimit = new string('0', ExpressionEvaluator.MaxLength - 2) + "+1";
        Assert.True(ExpressionEvaluator.TryEvaluate(atLimit, out var result));
        Assert.Equal(1, result);
        Assert.False(ExpressionEvaluator.TryEvaluate("0" + atLimit, out _));
        // ⑩ normalizes to two digits, making the normalized expression one character too long.
        Assert.False(ExpressionEvaluator.TryEvaluate(atLimit[..^1] + "⑩", out _));
    }
}
