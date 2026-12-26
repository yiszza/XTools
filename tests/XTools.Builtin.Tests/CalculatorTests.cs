using Xunit;

namespace XTools.Builtin.Tests;

public sealed class CalculatorTests
{
    [Theory]
    [InlineData("1+2", true)]
    [InlineData("（１＋２）*3", true)]
    [InlineData("1700000000", false)]
    [InlineData("2026-12-21", true)]
    [InlineData("2026/1/3", true)]
    [InlineData("1+", false)]
    [InlineData("Hello", false)]
    public void 内容匹配仅接收有效算式(string text, bool expected)
    {
        var handler = new CalculatorHandler();
        Assert.Equal(expected, handler.CanMatch(Contracts.LauncherInput.FromText(text)));
    }

    [Theory]
    [InlineData("1+2*3", 7)]
    [InlineData("(1+2)*3", 9)]
    [InlineData("-2^2", -4)]
    [InlineData("10%3", 1)]
    [InlineData("2^10", 1024)]
    public void 正常表达式返回正确结果(string expression, double expected)
    {
        Assert.True(ExpressionEvaluator.TryEvaluate(expression, out var value));
        Assert.Equal(expected, value, 6);
    }

    [Theory]
    [InlineData("（1＋2）*3")]
    [InlineData("（1+2）*3")]
    public void 全角运算符与括号按半角处理(string expression)
    {
        Assert.True(ExpressionEvaluator.TryEvaluate(expression, out var value));
        Assert.Equal(9, value, 6);
    }

    [Fact]
    public void 超长表达式被拒绝而不是崩溃()
    {
        var expression = "1+" + new string('1', 300);
        Assert.False(ExpressionEvaluator.TryEvaluate(expression, out _));
    }

    [Fact]
    public void 超深括号被拒绝而不是StackOverflow()
    {
        var expression = "1+(" + new string('(', 20000) + "2" + new string(')', 20000) + ")";

        Assert.False(ExpressionEvaluator.TryEvaluate(expression, out _));
    }

    [Theory]
    [InlineData("1/0")]
    [InlineData("1%0")]
    [InlineData("1+")]
    [InlineData("abc")]
    [InlineData("")]
    public void 非法表达式返回失败(string expression)
    {
        Assert.False(ExpressionEvaluator.TryEvaluate(expression, out _));
    }

    [Fact]
    public void UnaryAndParenthesesShareTheDepthLimit()
    {
        var max = ExpressionEvaluator.MaxDepth;
        Assert.True(ExpressionEvaluator.TryEvaluate(string.Join("^", Enumerable.Repeat("1", max + 1)), out _));
        Assert.False(ExpressionEvaluator.TryEvaluate(string.Join("^", Enumerable.Repeat("1", max + 2)), out _));
        Assert.True(ExpressionEvaluator.TryEvaluate(new string('-', max) + "1", out _));
        Assert.False(ExpressionEvaluator.TryEvaluate(new string('+', max) + "(1)", out _));
        Assert.False(ExpressionEvaluator.TryEvaluate(new string('-', max + 1) + "1", out _));
    }

    [Theory]
    [InlineData("1/10^13", "1E-13")]
    [InlineData("-10^30", "-1E+30")]
    [InlineData("0.1+0.2", "0.3")]
    public void FormatPreservesSmallNonzeroResults(string expression, string expected)
    {
        Assert.True(ExpressionEvaluator.TryEvaluate(expression, out var value));
        Assert.Equal(expected, ExpressionEvaluator.Format(value));
    }
}
