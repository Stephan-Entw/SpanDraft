using System.Numerics;

namespace SpanDraft.Core.Beams;

/// <summary>
/// An exact binary rational mantissa * 2^exponent. Every finite Binary64 value converts exactly, and sums, differences
/// and products are exact, so comparisons of polynomial expressions in Binary64 inputs are decided without rounding,
/// overflow or underflow. Only <see cref="ToDouble"/> rounds, once and correctly.
/// </summary>
internal readonly struct Dyadic : IComparable<Dyadic>
{
    private const int MinimumExponent = -1074;

    private Dyadic(BigInteger mantissa, int exponent)
    {
        if (mantissa.IsZero)
        {
            Mantissa = BigInteger.Zero;
            Exponent = 0;
            return;
        }
        // Remove trailing zero bits so equal values have one representation and mantissas stay small.
        int trailing = (int)BigInteger.TrailingZeroCount(BigInteger.Abs(mantissa));
        Mantissa = mantissa >> trailing;
        Exponent = exponent + trailing;
    }

    public BigInteger Mantissa { get; }
    public int Exponent { get; }
    public int Sign => Mantissa.Sign;
    public bool IsZero => Mantissa.IsZero;

    public static Dyadic Zero => default;

    public static Dyadic Create(BigInteger mantissa, int exponent) => new(mantissa, exponent);

    /// <summary>The exact value of a finite Binary64 number, including subnormal numbers and negative zero as zero.</summary>
    public static Dyadic FromDouble(double value)
    {
        DomainGuard.Finite(value, nameof(value));
        long bits = BitConverter.DoubleToInt64Bits(value);
        int biased = (int)((bits >> 52) & 0x7FF);
        long fraction = bits & 0xF_FFFF_FFFF_FFFFL;
        BigInteger mantissa = biased == 0 ? fraction : fraction | (1L << 52);
        int exponent = biased == 0 ? MinimumExponent : biased - 1075;
        return new(bits < 0 ? -mantissa : mantissa, exponent);
    }

    public static Dyadic operator -(Dyadic value) => new(-value.Mantissa, value.Exponent);

    public static Dyadic operator +(Dyadic left, Dyadic right)
    {
        if (left.IsZero) return right;
        if (right.IsZero) return left;
        int exponent = Math.Min(left.Exponent, right.Exponent);
        return new((left.Mantissa << (left.Exponent - exponent)) + (right.Mantissa << (right.Exponent - exponent)), exponent);
    }

    public static Dyadic operator -(Dyadic left, Dyadic right) => left + -right;

    public static Dyadic operator *(Dyadic left, Dyadic right) =>
        new(left.Mantissa * right.Mantissa, left.Exponent + right.Exponent);

    public static Dyadic operator *(int factor, Dyadic value) => new(factor * value.Mantissa, value.Exponent);

    public Dyadic Abs() => Sign < 0 ? -this : this;

    public int CompareTo(Dyadic other) => (this - other).Sign;

    /// <summary>
    /// The Binary64 value nearest to this exact value, ties to even, over the whole range including subnormal results.
    /// A magnitude beyond the largest finite value rounds to infinity as in IEEE 754.
    /// </summary>
    public double ToDouble()
    {
        if (IsZero) return 0.0;
        BigInteger magnitude = BigInteger.Abs(Mantissa);
        long length = (long)magnitude.GetBitLength();
        long top = Exponent + length - 1;
        // The weight of the last kept bit: 52 bits below the leading bit, but never below the subnormal grid.
        long last = Math.Max(top - 52, MinimumExponent);
        BigInteger kept;
        long shift = last - Exponent;
        if (shift <= 0)
            kept = magnitude << (int)-shift;
        else if (shift > length + 1)
            kept = BigInteger.Zero; // Below half of the smallest subnormal step.
        else
        {
            kept = magnitude >> (int)shift;
            BigInteger remainder = magnitude - (kept << (int)shift);
            BigInteger half = BigInteger.One << (int)(shift - 1);
            int comparison = remainder.CompareTo(half);
            if (comparison > 0 || (comparison == 0 && !kept.IsEven))
                kept += 1;
        }

        if (kept.GetBitLength() > 53)
        {
            // Rounding carried into a new binade: 2^53 * 2^last == 2^52 * 2^(last + 1).
            kept >>= 1;
            last += 1;
        }

        double result;
        if (kept < (BigInteger.One << 52))
            result = BitConverter.Int64BitsToDouble((long)kept); // Subnormal (last == -1074) or zero.
        else
        {
            // kept in [2^52, 2^53): the value is (kept / 2^52) * 2^(last + 52), with exponent bias 1023.
            long biased = last + 52 + 1023;
            result = biased >= 0x7FF
                ? double.PositiveInfinity
                : BitConverter.Int64BitsToDouble((biased << 52) | ((long)kept & 0xF_FFFF_FFFF_FFFFL));
        }
        return Sign < 0 ? -result : result;
    }
}
