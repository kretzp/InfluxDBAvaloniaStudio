using System.Collections;
using System.Globalization;
using System.Numerics;
using CymaticLabs.InfluxDB.Data;

namespace InfluxDBAvaloniaStudio.Desktop.Services;

public sealed class QueryValueComparer : IComparer<QueryValue>
{
    public static QueryValueComparer Instance { get; } = new();
    public int Compare(QueryValue? x, QueryValue? y)
    {
        if (x?.Value is null) return y?.Value is null ? 0 : -1;
        if (y?.Value is null) return 1;
        if (Numeric(x.Kind) && Numeric(y.Kind))
        {
            var left = Rational(x.Format()); var right = Rational(y.Format());
            if (left is { } a && right is { } b) return (a.Numerator * b.Denominator).CompareTo(b.Numerator * a.Denominator);
            return SpecialRank(x.Format()).CompareTo(SpecialRank(y.Format()));
        }
        if (x.Kind != y.Kind) return x.Kind.CompareTo(y.Kind);
        if (x.Kind == QueryValueKind.Timestamp) return StringComparer.Ordinal.Compare(TimestampKey(x.Format()), TimestampKey(y.Format()));
        if (x.Value is bool aBool && y.Value is bool bBool) return aBool.CompareTo(bBool);
        return StringComparer.CurrentCulture.Compare(x.Format(), y.Format());
    }
    private static int SpecialRank(string value) => value switch { "NaN" => -2, "-Infinity" => -1, "Infinity" => 1, _ => 0 };
    private static bool Numeric(QueryValueKind kind) => kind is QueryValueKind.Int64 or QueryValueKind.UInt64 or QueryValueKind.BigInteger or QueryValueKind.Decimal or QueryValueKind.Float64;
    private static string TimestampKey(string value) => value[..19] + "." + (value.Length > 20 ? value[20..^1] : "").PadRight(9, '0');
    private static (BigInteger Numerator, BigInteger Denominator)? Rational(string text)
    {
        if (text is "NaN" or "Infinity" or "-Infinity") return null;
        var exponent = 0;
        var separator = text.IndexOfAny(['e', 'E']);
        if (separator >= 0) { exponent = int.Parse(text[(separator + 1)..], CultureInfo.InvariantCulture); text = text[..separator]; }
        var point = text.IndexOf('.');
        if (point >= 0) { exponent -= text.Length - point - 1; text = text.Remove(point, 1); }
        var numerator = BigInteger.Parse(text, CultureInfo.InvariantCulture);
        return exponent >= 0 ? (numerator * BigInteger.Pow(10, exponent), BigInteger.One) : (numerator, BigInteger.Pow(10, -exponent));
    }
}
