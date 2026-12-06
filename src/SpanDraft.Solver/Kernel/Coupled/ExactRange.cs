using System.Numerics;
using static SpanDraft.Solver.Kernel.Binary64;

namespace SpanDraft.Solver.Kernel;

/// <summary>
/// The normal-coefficient range rule of the coupled solver (docs/COUPLED_SOLVER_DESIGN.md, section 6.2) for an exact value
/// numerator / denominator * 2^exponent: lambda &lt; |exact| &lt;= MaxDouble before rounding, and the once-rounded value
/// finite with |rounded| &gt; lambda. A rounded value of exactly lambda is rejected although its exact value is larger.
/// </summary>
internal static class ExactRange
{
    private static readonly BigInteger MaxSignificand = (BigInteger.One << 53) - 1;

    internal static double RoundInRange(BigInteger numerator, BigInteger denominator, long exponent, string what)
    {
        if (denominator.Sign <= 0)
            throw new KernelFailureException(KernelFailureCause.InternalInconsistency, "A positive denominator is required.");
        if (!ExactlyInRange(numerator, denominator, exponent))
            throw new NumericalRangeException($"The exact {what} is outside the normal range.");
        double rounded = RoundExact(numerator, denominator, exponent);
        if (!IsFinite(rounded) || MagnitudeBits(rounded) <= MagnitudeBits(Lambda))
            throw new NumericalRangeException($"The rounded {what} is outside the normal range.");
        return rounded;
    }

    /// <summary>lambda &lt; |numerator / denominator * 2^exponent| &lt;= MaxDouble, decided exactly.</summary>
    internal static bool ExactlyInRange(BigInteger numerator, BigInteger denominator, long exponent)
    {
        BigInteger magnitude = BigInteger.Abs(numerator);
        if (magnitude.IsZero)
            return false;
        // |v| > 2^-1022  <=>  magnitude * 2^(exponent + 1022) > denominator.
        bool aboveLambda = Compare(magnitude, exponent + 1022, denominator) > 0;
        // |v| <= (2^53 - 1) 2^971  <=>  magnitude * 2^(exponent - 971) <= (2^53 - 1) denominator.
        bool belowMax = Compare(magnitude, exponent - 971, MaxSignificand * denominator) <= 0;
        return aboveLambda && belowMax;
    }

    // Compares value * 2^shift with other, both nonnegative, without rounding.
    private static int Compare(BigInteger value, long shift, BigInteger other)
    {
        long bits = (long)value.GetBitLength() + shift, otherBits = (long)other.GetBitLength();
        if (bits > otherBits + 1)
            return 1;
        if (bits < otherBits - 1)
            return -1;
        return shift >= 0 ? (value << (int)shift).CompareTo(other) : value.CompareTo(other << (int)-shift);
    }
}
