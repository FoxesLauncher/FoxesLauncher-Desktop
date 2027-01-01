namespace FoxesLauncher.Core.Services;

/// <summary>
/// 对版本号字符串做自然排序：数字段按数值比较，其余字符按不区分大小写比较。
/// 例如 1.20.1 高于 1.9.0，1.20.10 高于 1.20.1。
/// 仅用于展示排序；不参与版本解析或启动决策。
/// </summary>
public sealed class VersionStringComparer : IComparer<string>
{
    public static VersionStringComparer Instance { get; } = new();

    private VersionStringComparer()
    {
    }

    public int Compare(string? x, string? y)
    {
        if (ReferenceEquals(x, y))
            return 0;
        if (x is null)
            return -1;
        if (y is null)
            return 1;

        var xIndex = 0;
        var yIndex = 0;

        while (xIndex < x.Length && yIndex < y.Length)
        {
            var xIsDigit = char.IsAsciiDigit(x[xIndex]);
            var yIsDigit = char.IsAsciiDigit(y[yIndex]);

            if (xIsDigit && yIsDigit)
            {
                var xStart = xIndex;
                while (xIndex < x.Length && char.IsAsciiDigit(x[xIndex]))
                    xIndex++;

                var yStart = yIndex;
                while (yIndex < y.Length && char.IsAsciiDigit(y[yIndex]))
                    yIndex++;

                // 跳过前导零后比较长度，再按字典序比较，避免大数字溢出。
                var xSignificant = xStart;
                while (xSignificant < xIndex - 1 && x[xSignificant] == '0')
                    xSignificant++;

                var ySignificant = yStart;
                while (ySignificant < yIndex - 1 && y[ySignificant] == '0')
                    ySignificant++;

                var xLength = xIndex - xSignificant;
                var yLength = yIndex - ySignificant;

                if (xLength != yLength)
                    return xLength.CompareTo(yLength);

                var numericComparison = string.CompareOrdinal(x, xSignificant, y, ySignificant, xLength);
                if (numericComparison != 0)
                    return numericComparison;

                continue;
            }

            var xChar = char.ToLowerInvariant(x[xIndex]);
            var yChar = char.ToLowerInvariant(y[yIndex]);

            if (xChar != yChar)
                return xChar.CompareTo(yChar);

            xIndex++;
            yIndex++;
        }

        return (x.Length - xIndex).CompareTo(y.Length - yIndex);
    }
}
