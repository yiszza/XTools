using System.Globalization;
using XTools.Contracts;
using XTools.Localization;

namespace XTools.Builtin;

/// <summary>
/// 四则运算求值器，支持 + - * / % ^、括号与一元正负号。
/// Arithmetic expression evaluator supporting + - * / % ^, parentheses, and unary signs.
/// </summary>
internal sealed class ExpressionEvaluator
{
    /// <summary>
    /// 表达式长度上限。超过后直接拒绝，避免解析器被超长输入拖垮。
    /// Maximum expression length. Longer input is rejected outright to keep the parser from being overwhelmed.
    /// </summary>
    public const int MaxLength = 256;

    /// <summary>
    /// 括号、一元运算和乘方允许的最大嵌套深度。
    /// Maximum nesting depth allowed for parentheses, unary operators and powers.
    /// </summary>
    public const int MaxDepth = 32;

    private readonly string _text;
    private int _index;
    private int _depth;

    private ExpressionEvaluator(string text)
    {
        _text = text;
    }

    public static bool TryEvaluate(string expression, out double value)
    {
        value = 0;
        if (string.IsNullOrWhiteSpace(expression))
        {
            return false;
        }

        // 中文输入法下常出现全角括号、数字与运算符，用 FormKC 归一到半角再解析；归一化可能改变长度，故前后各查一次上限。
        // Chinese IMEs often produce full-width parentheses, digits, and operators, so normalize with FormKC before parsing; the length limit is checked both before and after because normalization can change the length.
        if (expression.Length > MaxLength)
        {
            return false;
        }

        try
        {
            expression = expression.Normalize(System.Text.NormalizationForm.FormKC);
        }
        catch (ArgumentException)
        {
            // 非法 Unicode 序列保持原样。
            // Invalid Unicode sequences are left unchanged.
        }

        if (expression.Length > MaxLength)
        {
            return false;
        }

        var parser = new ExpressionEvaluator(expression);
        try
        {
            if (!parser.ParseExpression(out value))
            {
                return false;
            }

            parser.SkipWhiteSpace();
            return parser._index == parser._text.Length && double.IsFinite(value);
        }
        catch (Exception)
        {
            return false;
        }
    }

    private bool ParseExpression(out double value)
    {
        if (!ParseTerm(out value))
        {
            return false;
        }

        while (true)
        {
            SkipWhiteSpace();
            if (Eat('+'))
            {
                if (!ParseTerm(out var right))
                {
                    return false;
                }

                value += right;
            }
            else if (Eat('-'))
            {
                if (!ParseTerm(out var right))
                {
                    return false;
                }

                value -= right;
            }
            else
            {
                return true;
            }
        }
    }

    private bool ParseTerm(out double value)
    {
        if (!ParseUnary(out value))
        {
            return false;
        }

        while (true)
        {
            SkipWhiteSpace();
            if (Eat('*'))
            {
                if (!ParseUnary(out var right))
                {
                    return false;
                }

                value *= right;
            }
            else if (Eat('/'))
            {
                if (!ParseUnary(out var right) || right == 0)
                {
                    return false;
                }

                value /= right;
            }
            else if (Eat('%'))
            {
                if (!ParseUnary(out var right) || right == 0)
                {
                    return false;
                }

                value %= right;
            }
            else
            {
                return true;
            }
        }
    }

    private bool ParseUnary(out double value)
    {
        SkipWhiteSpace();
        var negative = Eat('-');
        if (negative || Eat('+'))
        {
            value = 0;
            if (_depth >= MaxDepth)
                return false;

            _depth++;
            try
            {
                if (!ParseUnary(out value))
                    return false;
                if (negative)
                    value = -value;
                return true;
            }
            finally
            {
                _depth--;
            }
        }

        return ParsePower(out value);
    }

    private bool ParsePower(out double value)
    {
        if (!ParsePrimary(out value))
        {
            return false;
        }

        SkipWhiteSpace();
        if (Eat('^'))
        {
            if (_depth >= MaxDepth)
                return false;

            _depth++;
            try
            {
                if (!ParseUnary(out var exponent))
                    return false;
                value = Math.Pow(value, exponent);
            }
            finally
            {
                _depth--;
            }
        }

        return double.IsFinite(value);
    }

    private bool ParsePrimary(out double value)
    {
        SkipWhiteSpace();
        value = 0;

        if (Eat('('))
        {
            if (++_depth > MaxDepth)
            {
                _depth--;
                return false;
            }

            try
            {
                if (!ParseExpression(out value))
                {
                    return false;
                }
            }
            finally
            {
                _depth--;
            }

            SkipWhiteSpace();
            return Eat(')');
        }

        var start = _index;
        var hasDigit = false;
        var hasDot = false;
        while (_index < _text.Length)
        {
            var ch = _text[_index];
            if (char.IsAsciiDigit(ch))
            {
                hasDigit = true;
                _index++;
            }
            else if (ch == '.' && !hasDot)
            {
                hasDot = true;
                _index++;
            }
            else
            {
                break;
            }
        }

        if (!hasDigit)
        {
            return false;
        }

        return double.TryParse(
            _text.AsSpan(start, _index - start),
            NumberStyles.AllowDecimalPoint,
            CultureInfo.InvariantCulture,
            out value
        );
    }

    private void SkipWhiteSpace()
    {
        while (_index < _text.Length && char.IsWhiteSpace(_text[_index]))
        {
            _index++;
        }
    }

    private bool Eat(char ch)
    {
        if (_index < _text.Length && _text[_index] == ch)
        {
            _index++;
            return true;
        }

        return false;
    }

    public static string Format(double value)
    {
        if (value == 0)
        {
            return "0";
        }

        var format = Math.Abs(value) is < 1e-4 or >= 1e15 ? "G15" : "0.############";
        return value.ToString(format, CultureInfo.InvariantCulture);
    }
}

/// <summary>
/// 计算器命令。
/// Calculator command.
/// </summary>
internal sealed class CalculatorHandler : IResultsCommandHandler, IInputMatcher
{
    public bool CanMatch(LauncherInput input)
    {
        var text = input.Text;
        if (
            text.Length is 0 or > ExpressionEvaluator.MaxLength
            || !text.AsSpan().ContainsAny("+-*/%^()＋－＊／％＾（）")
        )
            return false;

        return ExpressionEvaluator.TryEvaluate(text, out _);
    }

    private static readonly IconSpec CalculatorIcon = IconSpec.FromEmoji("🧮");

    public Task<IReadOnlyList<CommandResultItem>> QueryAsync(
        CommandContext context,
        LauncherInput input
    )
    {
        var text = input.Text;
        if (ExpressionEvaluator.TryEvaluate(text, out var value))
        {
            var display = ExpressionEvaluator.Format(value);
            return Task.FromResult<IReadOnlyList<CommandResultItem>>(
                [
                    new CommandResultItem
                    {
                        Id = "result",
                        Title = display,
                        Subtitle = string.Format(Strings.calc_result.CurrentValue, text, display),
                        Icon = CalculatorIcon,
                        Score = 1,
                    },
                ]
            );
        }

        return Task.FromResult<IReadOnlyList<CommandResultItem>>(
            [
                new CommandResultItem
                {
                    Id = "hint",
                    Title = Strings.calc_hint.CurrentValue,
                    Subtitle = Strings.calc_example.CurrentValue,
                    Icon = CalculatorIcon,
                },
            ]
        );
    }

    public Task<CommandAction> ActivateAsync(
        CommandContext context,
        LauncherInput input,
        string itemId
    )
    {
        if (itemId == "result" && ExpressionEvaluator.TryEvaluate(input.Text, out var value))
        {
            return Task.FromResult<CommandAction>(
                new CommandAction.CopyText(ExpressionEvaluator.Format(value))
            );
        }

        return Task.FromResult<CommandAction>(new CommandAction.KeepOpen(null));
    }
}
