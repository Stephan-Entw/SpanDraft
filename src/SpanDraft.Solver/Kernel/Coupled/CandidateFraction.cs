using System.Numerics;
using static SpanDraft.Solver.Kernel.Binary64;

namespace SpanDraft.Solver.Kernel;

/// <summary>
/// An exact rational Numerator / Denominator * 2^Exponent with a positive denominator, for the extremum candidate
/// polynomials of the coupled solver (B4-F1): their coefficients are accumulated exactly from stored Binary64 values and
/// rounded once, so no sum of large terms of opposite sign can cancel a small exact coefficient. BigInteger arithmetic
/// only; the result does not depend on the floating-point mode of the thread.
/// </summary>
internal readonly record struct CandidateFraction(BigInteger Numerator, BigInteger Denominator, long Exponent)
{
    internal static readonly CandidateFraction Zero = new(BigInteger.Zero, BigInteger.One, 0);

    internal bool IsZero => Numerator.IsZero;

    /// <summary>The exact value of a stored finite Binary64 value.</summary>
    internal static CandidateFraction From(double value) => Units(ExactUnits(value), UnitExponent);

    /// <summary>The exact value units * 2^exponent, with the trailing zero bits moved into the exponent.</summary>
    internal static CandidateFraction Units(BigInteger units, long exponent)
    {
        if (units.IsZero)
            return Zero;
        long zeros = (long)BigInteger.TrailingZeroCount(BigInteger.Abs(units));
        return new(units >> (int)zeros, BigInteger.One, exponent + zeros);
    }

    /// <summary>The exact quotient numerator / denominator * 2^exponent of integers, denominator nonzero.</summary>
    internal static CandidateFraction Quotient(BigInteger numerator, BigInteger denominator, long exponent)
    {
        if (denominator.IsZero)
            throw new KernelFailureException(KernelFailureCause.InternalInconsistency, "Zero denominator of a candidate value.");
        if (denominator.Sign < 0)
            (numerator, denominator) = (-numerator, -denominator);
        return Reduced(numerator, denominator, exponent);
    }

    public static CandidateFraction operator +(CandidateFraction left, CandidateFraction right)
    {
        if (left.IsZero) return right;
        if (right.IsZero) return left;
        long exponent = Math.Min(left.Exponent, right.Exponent);
        BigInteger a = left.Numerator << (int)(left.Exponent - exponent);
        BigInteger b = right.Numerator << (int)(right.Exponent - exponent);
        if (left.Denominator.IsOne && right.Denominator.IsOne)
            return Units(a + b, exponent);
        return Reduced(a * right.Denominator + b * left.Denominator, left.Denominator * right.Denominator, exponent);
    }

    public static CandidateFraction operator -(CandidateFraction value) => value with { Numerator = -value.Numerator };

    public static CandidateFraction operator -(CandidateFraction left, CandidateFraction right) => left + -right;

    public static CandidateFraction operator *(CandidateFraction left, CandidateFraction right) =>
        left.IsZero || right.IsZero ? Zero
            // Odd numerators have an odd product, so dyadic factors need no reduction.
            : left.Denominator.IsOne && right.Denominator.IsOne
                ? new(left.Numerator * right.Numerator, BigInteger.One, left.Exponent + right.Exponent)
            : Reduced(left.Numerator * right.Numerator, left.Denominator * right.Denominator, left.Exponent + right.Exponent);

    /// <summary>The exact quotient by a positive integer.</summary>
    public static CandidateFraction operator /(CandidateFraction value, int divisor) =>
        divisor > 0 ? value.IsZero ? Zero : Reduced(value.Numerator, value.Denominator * divisor, value.Exponent)
            : throw new ArgumentOutOfRangeException(nameof(divisor));

    internal int Sign => Numerator.Sign;

    internal CandidateFraction Abs() => Sign < 0 ? -this : this;

    /// <summary>The exact order of two values; no rounding. A shift beyond the integer range is refused.</summary>
    internal static int Compare(CandidateFraction left, CandidateFraction right)
    {
        if (left.Sign != right.Sign || left.IsZero)
            return left.Sign.CompareTo(right.Sign);
        long exponent = Math.Min(left.Exponent, right.Exponent);
        BigInteger a = (left.Numerator * right.Denominator) << checked((int)(left.Exponent - exponent));
        BigInteger b = (right.Numerator * left.Denominator) << checked((int)(right.Exponent - exponent));
        return a.CompareTo(b);
    }

    /// <summary>The exact quotient of two values, divisor nonzero.</summary>
    public static CandidateFraction operator /(CandidateFraction left, CandidateFraction right) =>
        Quotient(left.Numerator * right.Denominator, left.Denominator * right.Numerator,
            checked(left.Exponent - right.Exponent));

    /// <summary>The value rounded once to nearest, ties to even; infinite on overflow.</summary>
    internal double Round() => RoundExact(Numerator, Denominator, Exponent);

    private static CandidateFraction Reduced(BigInteger numerator, BigInteger denominator, long exponent)
    {
        if (numerator.IsZero)
            return Zero;
        if (denominator.IsOne)
            return Units(numerator, exponent);
        BigInteger divisor = BigInteger.GreatestCommonDivisor(numerator, denominator);
        numerator /= divisor;
        denominator /= divisor;
        long zeros = (long)BigInteger.TrailingZeroCount(BigInteger.Abs(numerator));
        long denominatorZeros = (long)BigInteger.TrailingZeroCount(denominator);
        return new(numerator >> (int)zeros, denominator >> (int)denominatorZeros, exponent + zeros - denominatorZeros);
    }
}
