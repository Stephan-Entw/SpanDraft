using System.Numerics;

namespace SpanDraft.Core.Sections.Geometry;

// Finite dyadics for the small number of geometry expressions that need
// exact signs or outward rounding. This type has no SI exponent limit.
internal readonly record struct GeometryDyadic(BigInteger Mantissa, int Exponent) : IComparable<GeometryDyadic>
{
    internal int Sign => Mantissa.Sign;
    private static int Bits(BigInteger value) => (int)BigInteger.Abs(value).GetBitLength();

    internal static GeometryDyadic FromDouble(double value)
    {
        if (!double.IsFinite(value))
            throw new ArgumentOutOfRangeException(nameof(value));
        var bits = (ulong)BitConverter.DoubleToInt64Bits(value);
        var exponent = (int)((bits >> 52) & 2047);
        var significand = bits & ((1UL << 52) - 1);
        if (exponent != 0)
            significand |= 1UL << 52;
        if (significand == 0)
            return default;
        var trailing = BitOperations.TrailingZeroCount(significand);
        var signed = (long)(significand >> trailing);
        return new((bits >> 63) == 0 ? signed : -signed, Math.Max(exponent, 1) - 1075 + trailing);
    }

    public int CompareTo(GeometryDyadic other) => (this - other).Sign;

    public static GeometryDyadic operator +(GeometryDyadic a, GeometryDyadic b)
    {
        if (a.Sign == 0)
            return b;
        if (b.Sign == 0)
            return a;
        var exponent = Math.Min(a.Exponent, b.Exponent);
        return new((a.Mantissa << (a.Exponent - exponent)) + (b.Mantissa << (b.Exponent - exponent)), exponent);
    }

    public static GeometryDyadic operator -(GeometryDyadic a) => new(-a.Mantissa, a.Exponent);
    public static GeometryDyadic operator -(GeometryDyadic a, GeometryDyadic b) => a + -b;
    public static GeometryDyadic operator *(GeometryDyadic a, GeometryDyadic b) =>
        new(a.Mantissa * b.Mantissa, a.Exponent + b.Exponent);

    internal GeometryDyadic Round(int precision, bool up)
    {
        var shift = Bits(Mantissa) - precision;
        if (shift <= 0)
            return this;
        return new(up ? -(-Mantissa >> shift) : Mantissa >> shift, Exponent + shift);
    }

    internal static GeometryDyadic Divide(GeometryDyadic a, GeometryDyadic b, int precision, bool up)
    {
        if (b.Sign == 0)
            throw new DivideByZeroException();
        if (a.Sign == 0)
            return default;
        if (b.Sign < 0)
            (a, b) = (-a, -b);
        var shift = precision + 2 + Bits(b.Mantissa) - Bits(a.Mantissa);
        var numerator = a.Mantissa << Math.Max(0, shift);
        var denominator = b.Mantissa << Math.Max(0, -shift);
        var quotient = BigInteger.DivRem(numerator, denominator, out var remainder);
        if (up ? remainder.Sign > 0 : remainder.Sign < 0)
            quotient += remainder.Sign;
        return new GeometryDyadic(quotient, a.Exponent - b.Exponent - shift).Round(precision, up);
    }

    internal GeometryDyadic Sqrt(int precision, bool up)
    {
        if (Sign == 0)
            return default;
        var shift = Math.Max(0, 2 * precision - Bits(Mantissa));
        shift += (Exponent - shift) & 1;
        var radicand = Mantissa << shift;
        var root = BigInteger.One << ((Bits(radicand) + 1) / 2);
        while (true)
        {
            var next = (root + radicand / root) >> 1;
            if (next >= root)
                break;
            root = next;
        }
        if (up && root * root != radicand)
            root++;
        return new GeometryDyadic(root, (Exponent - shift) / 2).Round(precision, up);
    }

    internal double RoundedDouble()
    {
        if (Sign == 0)
            return 0;
        var magnitude = BigInteger.Abs(Mantissa);
        var shift = Math.Max(Bits(Mantissa) - 53, -1074 - Exponent);
        if (shift <= 0)
            return Math.ScaleB((double)Mantissa, Exponent);
        var rounded = magnitude >> shift;
        var remainder = magnitude - (rounded << shift);
        var halfway = BigInteger.One << (shift - 1);
        if (remainder > halfway || remainder == halfway && !rounded.IsEven)
            rounded++;
        return Math.CopySign(Math.ScaleB((double)rounded, Exponent + shift), Sign);
    }
}

internal readonly record struct GeometryBounds(GeometryDyadic Lower, GeometryDyadic Upper, int Precision)
{
    internal static GeometryBounds Exact(double value, int precision)
    {
        var number = GeometryDyadic.FromDouble(value);
        return new(number, number, precision);
    }

    internal static GeometryBounds Exact(GeometryDyadic number, int precision) => new(number, number, precision);
    internal int? Sign => Lower.Sign > 0 ? 1 : Upper.Sign < 0 ? -1 : Lower.Sign == 0 && Upper.Sign == 0 ? 0 : null;
    internal bool IsExact => Lower.CompareTo(Upper) == 0;
    internal GeometryDyadic Midpoint
    {
        get
        {
            var sum = Lower + Upper;
            return new(sum.Mantissa, sum.Exponent - 1);
        }
    }

    internal double Approximation => Midpoint.RoundedDouble();

    internal GeometryBounds WithError(GeometryDyadic radius) =>
        Outward(Lower - radius, Upper + radius, Precision);
    internal static GeometryBounds Hull(GeometryBounds a, GeometryBounds b) =>
        new(Min(a.Lower, b.Lower), Max(a.Upper, b.Upper), a.Precision);
    internal GeometryBounds ScaleB(int exponent) =>
        new(new(Lower.Mantissa, Lower.Exponent + exponent), new(Upper.Mantissa, Upper.Exponent + exponent), Precision);

    internal GeometryBounds Abs() => Lower.Sign >= 0 ? this :
        Upper.Sign <= 0 ? -this : new(default, Max(-Lower, Upper), Precision);
    internal GeometryBounds Square()
    {
        var absolute = Abs();
        return Outward(absolute.Lower * absolute.Lower, absolute.Upper * absolute.Upper, Precision);
    }

    internal GeometryBounds Sqrt()
    {
        if (Lower.Sign < 0)
            throw new GeometryIndeterminateException();
        return new(Lower.Sqrt(Precision, false), Upper.Sqrt(Precision, true), Precision);
    }

    internal static bool DefinitelyLess(GeometryBounds a, GeometryBounds b) => a.Upper.CompareTo(b.Lower) < 0;

    internal static GeometryBounds Min(GeometryBounds a, GeometryBounds b) =>
        new(Min(a.Lower, b.Lower), Min(a.Upper, b.Upper), a.Precision);

    internal static GeometryBounds Max(GeometryBounds a, GeometryBounds b) =>
        new(Max(a.Lower, b.Lower), Max(a.Upper, b.Upper), a.Precision);

    public static GeometryBounds operator +(GeometryBounds a, GeometryBounds b) =>
        Outward(a.Lower + b.Lower, a.Upper + b.Upper, a.Precision);

    public static GeometryBounds operator -(GeometryBounds a) => new(-a.Upper, -a.Lower, a.Precision);
    public static GeometryBounds operator -(GeometryBounds a, GeometryBounds b) => a + -b;

    public static GeometryBounds operator *(GeometryBounds a, GeometryBounds b)
    {
        if (a.Sign == 0 || b.Sign == 0)
            return Exact(default(GeometryDyadic), a.Precision);
        if (a.Lower.Sign >= 0 && b.Lower.Sign >= 0)
            return Outward(a.Lower * b.Lower, a.Upper * b.Upper, a.Precision);
        if (a.Upper.Sign <= 0)
            return -(-a * b);
        if (b.Upper.Sign <= 0)
            return -(a * -b);
        var ll = a.Lower * b.Lower;
        var lu = a.Lower * b.Upper;
        var ul = a.Upper * b.Lower;
        var uu = a.Upper * b.Upper;
        return Outward(Min(Min(ll, lu), Min(ul, uu)), Max(Max(ll, lu), Max(ul, uu)), a.Precision);
    }

    public static GeometryBounds operator /(GeometryBounds a, GeometryBounds b)
    {
        if (b.Sign is null or 0)
            throw new GeometryIndeterminateException();
        var one = GeometryDyadic.FromDouble(1);
        var inverse = new GeometryBounds(
            GeometryDyadic.Divide(one, b.Upper, a.Precision, false),
            GeometryDyadic.Divide(one, b.Lower, a.Precision, true), a.Precision);
        return a * inverse;
    }

    private static GeometryBounds Outward(GeometryDyadic lower, GeometryDyadic upper, int precision) =>
        new(lower.Round(precision, false), upper.Round(precision, true), precision);
    private static GeometryDyadic Min(GeometryDyadic a, GeometryDyadic b) => a.CompareTo(b) < 0 ? a : b;
    private static GeometryDyadic Max(GeometryDyadic a, GeometryDyadic b) => a.CompareTo(b) > 0 ? a : b;
}

internal sealed class GeometryIndeterminateException : Exception;
