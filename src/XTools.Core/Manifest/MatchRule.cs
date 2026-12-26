using System.Text.RegularExpressions;
using XTools.Contracts;

namespace XTools.Core.Manifest;

/// <summary>
/// 运行时匹配规则，由清单校验后生成。
/// Runtime match rule, produced after the manifest is validated.
/// </summary>
public sealed class MatchRule
{
    /// <summary>
    /// 接受的输入类型，非空。
    /// Accepted input types; never empty.
    /// </summary>
    public required IReadOnlyList<InputType> InputTypes { get; init; }

    /// <summary>
    /// 额外关键字。
    /// Additional keywords.
    /// </summary>
    public IReadOnlyList<string> Keywords { get; init; } = [];

    /// <summary>
    /// 文本正则；匹配超时为 100 毫秒。
    /// Text regex with a 100 ms match timeout.
    /// </summary>
    public Regex? Regex { get; init; }

    /// <summary>
    /// 允许的文件扩展名，小写、不带点。
    /// Allowed file extensions, lowercase and without a leading dot.
    /// </summary>
    public IReadOnlyList<string> FileExtensions { get; init; } = [];
}
