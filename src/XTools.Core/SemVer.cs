using System.Globalization;
using System.Text.RegularExpressions;

namespace XTools.Core;

/// <summary>
/// 语义化版本 2.0 的解析与比较。仅用于清单与商店的版本判断。
/// Parsing and comparison of Semantic Versioning 2.0. Used only for manifest and store version checks.
/// </summary>
public readonly partial struct SemVer : IComparable<SemVer>, IEquatable<SemVer>
{
    private SemVer(int major, int minor, int patch, string preRelease)
    {
        Major = major;
        Minor = minor;
        Patch = patch;
        PreRelease = preRelease;
    }

    /// <summary>
    /// 主版本号。
    /// The major version number.
    /// </summary>
    public int Major { get; }

    /// <summary>
    /// 次版本号。
    /// The minor version number.
    /// </summary>
    public int Minor { get; }

    /// <summary>
    /// 修订号。
    /// The patch version number.
    /// </summary>
    public int Patch { get; }

    /// <summary>
    /// 预发布标识；正式版为空字符串。
    /// The pre-release identifier; an empty string for a stable release.
    /// </summary>
    public string PreRelease { get; }

    /// <summary>
    /// 尝试解析语义化版本字符串。
    /// Tries to parse a semantic version string.
    /// </summary>
    /// <param name="text">
    /// 版本字符串。
    /// The version string.
    /// </param>
    /// <param name="version">
    /// 解析结果。
    /// The parsed result.
    /// </param>
    /// <returns>
    /// 格式合法时为 <see langword="true"/>。
    /// <see langword="true"/> when the format is valid.
    /// </returns>
    public static bool TryParse(string? text, out SemVer version)
    {
        version = default;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var match = SemVerRegex().Match(text.Trim());
        if (!match.Success)
        {
            return false;
        }

        if (!int.TryParse(match.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var major) ||
            !int.TryParse(match.Groups[2].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var minor) ||
            !int.TryParse(match.Groups[3].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var patch))
        {
            return false;
        }

        version = new SemVer(major, minor, patch, match.Groups[4].Value);
        return true;
    }

    /// <summary>
    /// 比较两个版本。
    /// Compares this version with another.
    /// </summary>
    /// <param name="other">
    /// 另一个版本。
    /// The other version.
    /// </param>
    /// <returns>
    /// 小于 0 表示当前版本更低。
    /// A negative value means this version is lower.
    /// </returns>
    public int CompareTo(SemVer other)
    {
        var result = Major.CompareTo(other.Major);
        if (result != 0)
        {
            return result;
        }

        result = Minor.CompareTo(other.Minor);
        if (result != 0)
        {
            return result;
        }

        result = Patch.CompareTo(other.Patch);
        if (result != 0)
        {
            return result;
        }

        if (PreRelease.Length == 0 && other.PreRelease.Length == 0)
        {
            return 0;
        }

        // 正式版高于任何预发布版。
        // A stable release ranks above any pre-release.
        if (PreRelease.Length == 0)
        {
            return 1;
        }

        if (other.PreRelease.Length == 0)
        {
            return -1;
        }

        return ComparePreRelease(PreRelease, other.PreRelease);
    }

    private static int ComparePreRelease(string left, string right)
    {
        var leftParts = left.Split('.');
        var rightParts = right.Split('.');
        var length = Math.Min(leftParts.Length, rightParts.Length);
        for (var i = 0; i < length; i++)
        {
            var leftIsNumber = IsNumericIdentifier(leftParts[i]);
            var rightIsNumber = IsNumericIdentifier(rightParts[i]);

            if (leftIsNumber && rightIsNumber)
            {
                var result = CompareNumericIdentifier(leftParts[i], rightParts[i]);
                if (result != 0)
                {
                    return result;
                }

                continue;
            }

            if (leftIsNumber)
            {
                return -1;
            }

            if (rightIsNumber)
            {
                return 1;
            }

            var textResult = string.CompareOrdinal(leftParts[i], rightParts[i]);
            if (textResult != 0)
            {
                return textResult;
            }
        }

        return leftParts.Length.CompareTo(rightParts.Length);
    }

    private static bool IsNumericIdentifier(string value)
    {
        foreach (var ch in value)
        {
            if (!char.IsAsciiDigit(ch))
            {
                return false;
            }
        }

        return value.Length > 0;
    }

    /// <summary>
    /// 按 SemVer 规则比较纯数字标识。数字可能超过 <see cref="ulong"/> 范围，
    /// 因此先比长度、再按字典序比较，避免溢出后退化为字符串比较导致方向反转。
    /// Compares purely numeric identifiers by the SemVer rules. The numbers may exceed the <see cref="ulong"/> range,
    /// so this compares trimmed length first and then lexicographically, avoiding the reversal that comes from falling back to string comparison on overflow.
    /// </summary>
    private static int CompareNumericIdentifier(string left, string right)
    {
        var leftTrimmed = left.TrimStart('0');
        var rightTrimmed = right.TrimStart('0');
        if (leftTrimmed.Length == 0)
        {
            leftTrimmed = "0";
        }

        if (rightTrimmed.Length == 0)
        {
            rightTrimmed = "0";
        }

        var byLength = leftTrimmed.Length.CompareTo(rightTrimmed.Length);
        return byLength != 0 ? byLength : string.CompareOrdinal(leftTrimmed, rightTrimmed);
    }

    /// <inheritdoc />
    public bool Equals(SemVer other) => CompareTo(other) == 0;

    /// <inheritdoc />
    public override bool Equals(object? obj) => obj is SemVer other && Equals(other);

    /// <inheritdoc />
    public override int GetHashCode() => HashCode.Combine(Major, Minor, Patch, PreRelease);

    /// <inheritdoc />
    public override string ToString() =>
        PreRelease.Length == 0
            ? $"{Major}.{Minor}.{Patch}"
            : $"{Major}.{Minor}.{Patch}-{PreRelease}";

    /// <summary>
    /// 判断左侧版本是否低于右侧版本。
    /// Checks whether the left version is lower than the right one.
    /// </summary>
    public static bool operator <(SemVer left, SemVer right) => left.CompareTo(right) < 0;

    /// <summary>
    /// 判断左侧版本是否高于右侧版本。
    /// Checks whether the left version is higher than the right one.
    /// </summary>
    public static bool operator >(SemVer left, SemVer right) => left.CompareTo(right) > 0;

    /// <summary>
    /// 判断两个版本是否相等。
    /// Checks whether two versions are equal.
    /// </summary>
    public static bool operator ==(SemVer left, SemVer right) => left.CompareTo(right) == 0;

    /// <summary>
    /// 判断两个版本是否不相等。
    /// Checks whether two versions are different.
    /// </summary>
    public static bool operator !=(SemVer left, SemVer right) => left.CompareTo(right) != 0;

    [GeneratedRegex(
        @"^(0|[1-9]\d*)\.(0|[1-9]\d*)\.(0|[1-9]\d*)(?:-((?:0|[1-9]\d*|\d*[a-zA-Z-][0-9a-zA-Z-]*)(?:\.(?:0|[1-9]\d*|\d*[a-zA-Z-][0-9a-zA-Z-]*))*))?(?:\+[0-9a-zA-Z-]+(?:\.[0-9a-zA-Z-]+)*)?$",
        RegexOptions.CultureInvariant)]
    private static partial Regex SemVerRegex();
}
