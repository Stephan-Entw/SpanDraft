using System.Numerics;

namespace SpanDraft.Solver.Kernel;

/// <summary>
/// A directed enclosure of a + s sqrt(q) with exact rationals and an integer square root
/// (docs/COUPLED_SOLVER_DESIGN.md, section 13.3). Its width is at most 2^-96 of the magnitude of the value, also when
/// the two terms nearly cancel; an exact value gives a point.
/// </summary>
internal static class AlgebraicBracket
{
    private const int Precision = 96;

    internal static CandidateFraction UpperRejectionThreshold(CandidateFraction bound)
    {
        var one = CandidateFraction.Units(1, 0);
        var epsilon = CandidateFraction.Units(1, -Precision);
        return bound / (bound.Sign < 0 ? one - epsilon : one + epsilon);
    }

    // Decide a + sign * sqrt(squareNumerator / squareDenominator) <= threshold without a root.
    internal static bool AtMost(CandidateFraction a, CandidateFraction squareNumerator,
        CandidateFraction squareDenominator, int sign, CandidateFraction threshold)
    {
        CandidateFraction delta = threshold - a;
        if (sign > 0 && delta.Sign < 0) return false;
        if (sign < 0 && delta.Sign >= 0) return true;
        int order = CandidateFraction.Compare(squareNumerator, delta * delta * squareDenominator);
        return sign > 0 ? order <= 0 : order >= 0;
    }

    internal static ExactInterval Of(CandidateFraction a, CandidateFraction q, int sign)
    {
        KernelFailureException.Require(q.Sign >= 0 && sign is 1 or -1);
        if (q.IsZero)
            return ExactInterval.Point(a);
        long e = FloorLog2(q) >> 1; // 2^e <= sqrt(q) < 2^(e+1)
        CandidateFraction scale;
        if (a.Sign * sign >= 0)
        {
            CandidateFraction root = CandidateFraction.Units(1, e), magnitude = a.Abs();
            scale = CandidateFraction.Compare(magnitude, root) >= 0 ? magnitude : root;
        }
        else
        {
            // |a - sqrt(q)| = |a^2 - q| / (|a| + sqrt(q)).
            CandidateFraction difference = (a * a - q).Abs();
            if (difference.IsZero)
                return ExactInterval.Point(CandidateFraction.Zero);
            scale = difference / (a.Abs() + CandidateFraction.Units(1, e + 1));
        }
        long quantum = FloorLog2(scale) - Precision;
        long shift = checked(q.Exponent - 2 * quantum);
        BigInteger scaled = shift >= 0 ? (q.Numerator << checked((int)shift)) / q.Denominator
            : q.Numerator / (q.Denominator << checked((int)-shift));
        BigInteger k = IntegerSquareRoot(scaled);
        CandidateFraction low = CandidateFraction.Units(k, quantum);
        CandidateFraction high = CandidateFraction.Compare(low * low, q) == 0 ? low : CandidateFraction.Units(k + 1, quantum);
        return sign > 0 ? new(a + low, a + high) : new(a - high, a - low);
    }

    /// <summary>floor(log2(value)) of a positive rational, from bit lengths and one integer comparison.</summary>
    internal static long FloorLog2(CandidateFraction value)
    {
        KernelFailureException.Require(value.Sign > 0);
        int k = checked((int)(value.Numerator.GetBitLength() - value.Denominator.GetBitLength()));
        bool atLeast = k >= 0 ? value.Numerator >= value.Denominator << k : value.Numerator << -k >= value.Denominator;
        return value.Exponent + (atLeast ? k : k - 1);
    }

    /// <summary>floor(sqrt(value)) of a nonnegative integer: Newton iteration from above with checked postconditions.</summary>
    internal static BigInteger IntegerSquareRoot(BigInteger value)
    {
        KernelFailureException.Require(value.Sign >= 0);
        if (value.IsZero)
            return BigInteger.Zero;
        BigInteger root = BigInteger.One << checked((int)((value.GetBitLength() + 1) / 2));
        while (true)
        {
            BigInteger next = (root + value / root) >> 1;
            if (next >= root)
                break;
            root = next;
        }
        KernelFailureException.Require(root * root <= value && (root + 1) * (root + 1) > value);
        return root;
    }
}
