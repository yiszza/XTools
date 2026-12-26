using System.Buffers;

namespace XTools.Core.Search;

/// <summary>
/// 容错匹配工具：限制上限的编辑距离计算。
/// Fault-tolerant matcher: bounded edit-distance calculation.
/// </summary>
public static class FuzzyMatcher
{
    /// <summary>
    /// 计算两个字符串的编辑距离；距离超过上限时返回上限加一。
    /// Computes the edit distance between two strings; returns maxDistance + 1 when the distance exceeds the limit.
    /// </summary>
    /// <param name="left">
    /// 左侧字符串。
    /// Left string.
    /// </param>
    /// <param name="right">
    /// 右侧字符串。
    /// Right string.
    /// </param>
    /// <param name="maxDistance">
    /// 允许的最大距离。
    /// Maximum allowed distance.
    /// </param>
    /// <returns>
    /// 编辑距离。
    /// The edit distance.
    /// </returns>
    public static int Distance(string left, string right, int maxDistance = int.MaxValue)
    {
        if (Math.Abs(left.Length - right.Length) > maxDistance)
        {
            return maxDistance + 1;
        }

        if (left.Length == 0)
        {
            return right.Length;
        }

        if (right.Length == 0)
        {
            return left.Length;
        }

        // 每次按键 × 每个候选都会调用，DP 行改从共享池租用。
        // 注意：租来的数组可能比请求的长，所有循环都以 right.Length 为界，
        // 且每个被读取的下标都先在本调用内写入过，因此无需清零即可归还。
        // Called per keystroke per candidate, so the DP rows are rented from the shared pool.
        // Note: rented arrays may be longer than requested; every loop is bounded by right.Length,
        // and every index read here has been written earlier in this call, so buffers can be
        // returned without clearing.
        var pool = ArrayPool<int>.Shared;
        var previous = pool.Rent(right.Length + 1);
        var current = pool.Rent(right.Length + 1);
        try
        {
            for (var j = 0; j <= right.Length; j++)
            {
                previous[j] = j;
            }

            for (var i = 1; i <= left.Length; i++)
            {
                current[0] = i;
                var rowMinimum = current[0];
                for (var j = 1; j <= right.Length; j++)
                {
                    var cost = left[i - 1] == right[j - 1] ? 0 : 1;
                    current[j] = Math.Min(
                        Math.Min(current[j - 1] + 1, previous[j] + 1),
                        previous[j - 1] + cost);
                    rowMinimum = Math.Min(rowMinimum, current[j]);
                }

                if (rowMinimum > maxDistance)
                {
                    return maxDistance + 1;
                }

                (previous, current) = (current, previous);
            }

            return previous[right.Length];
        }
        finally
        {
            pool.Return(previous);
            pool.Return(current);
        }
    }

    /// <summary>
    /// 根据查询长度返回允许的编辑距离：长度 4～5 允许 1，长度不小于 6 允许 2，其余为 0。
    /// Returns the allowed edit distance by query length: 1 for lengths 4-5, 2 for lengths of at least 6, and 0 otherwise.
    /// </summary>
    /// <param name="queryLength">
    /// 查询长度。
    /// Query length.
    /// </param>
    /// <returns>
    /// 允许的编辑距离。
    /// The allowed edit distance.
    /// </returns>
    public static int AllowedDistance(int queryLength) => queryLength switch
    {
        >= 4 and <= 5 => 1,
        >= 6 => 2,
        _ => 0,
    };
}
