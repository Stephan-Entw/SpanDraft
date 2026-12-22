using System.Numerics;

namespace SpanDraft.Solver.Kernel;

/// <summary>
/// A closed interval of exact rationals with the few operations of the resultant displacement certificate: sums and
/// signed scalar multiples. Both are exact, so an interval encloses every value of its operands. The bending stress adds
/// the exact interval product and the midpoint.
/// </summary>
internal readonly record struct ExactInterval(CandidateFraction Low, CandidateFraction High)
{
    /// <summary>The relative grid of <see cref="Outward"/> in bits.</summary>
    internal const int GridBits = 128;

    internal static readonly ExactInterval Zero = new(CandidateFraction.Zero, CandidateFraction.Zero);

    internal static ExactInterval Point(CandidateFraction value) => new(value, value);

    /// <summary>The enclosure [value - bound, value + bound] of a certified output, formed without rounding.</summary>
    internal static ExactInterval Around(VerifiedOutput output)
    {
        KernelFailureException.RequireFinite(output.Value);
        KernelFailureException.RequireFinite(output.VerifiedOutputBound);
        KernelFailureException.Require(!Binary64.IsNegative(output.VerifiedOutputBound) ||
            Binary64.IsZero(output.VerifiedOutputBound));
        CandidateFraction value = CandidateFraction.From(output.Value);
        CandidateFraction bound = CandidateFraction.From(output.VerifiedOutputBound);
        return new(value - bound, value + bound);
    }

    public static ExactInterval operator +(ExactInterval left, ExactInterval right) =>
        new(left.Low + right.Low, left.High + right.High);

    public static ExactInterval operator *(ExactInterval left, ExactInterval right)
    {
        CandidateFraction low = left.Low * right.Low, high = low;
        foreach (CandidateFraction product in new[] { left.Low * right.High, left.High * right.Low, left.High * right.High })
        {
            if (CandidateFraction.Compare(product, low) < 0) low = product;
            if (CandidateFraction.Compare(product, high) > 0) high = product;
        }
        return new(low, high);
    }

    internal CandidateFraction Midpoint => (Low + High) / 2;

    internal ExactInterval Scale(CandidateFraction factor) => factor.Sign < 0
        ? new(High * factor, Low * factor)
        : new(Low * factor, High * factor);

    /// <summary>
    /// The interval rounded outwards on the grid 2^(floor(log2(largest magnitude)) - 128). The result contains every
    /// member and has dyadic endpoints of bounded length, so later exact operations carry no long denominators. An
    /// exact zero stays exact, and an interval on the grid is unchanged (docs/NUMERICS.md#bounded-coefficient-length).
    /// </summary>
    internal ExactInterval Outward()
    {
        CandidateFraction largest = Largest();
        if (largest.IsZero)
            return this;
        long step = AlgebraicBracket.FloorLog2(largest) - GridBits;
        return new(CandidateFraction.Units(Floor(Low, step), step), CandidateFraction.Units(-Floor(-High, step), step));
    }

    /// <summary>floor(value / 2^exponent), also for negative values.</summary>
    private static BigInteger Floor(CandidateFraction value, long exponent)
    {
        long shift = checked(value.Exponent - exponent);
        BigInteger numerator = shift >= 0 ? value.Numerator << checked((int)shift) : value.Numerator;
        BigInteger denominator = shift >= 0 ? value.Denominator : value.Denominator << checked((int)-shift);
        BigInteger quotient = BigInteger.DivRem(numerator, denominator, out BigInteger rest);
        return rest.Sign < 0 ? quotient - 1 : quotient;
    }

    /// <summary>The largest magnitude of a member.</summary>
    internal CandidateFraction Largest() => CandidateFraction.Compare(Low.Abs(), High.Abs()) >= 0 ? Low.Abs() : High.Abs();

    /// <summary>The smallest magnitude of a member; zero when the interval contains zero.</summary>
    internal CandidateFraction Smallest() => Low.Sign > 0 ? Low : High.Sign < 0 ? -High : CandidateFraction.Zero;
}

/// <summary>A box of two intervals: the global y and z component of a vector quantity.</summary>
internal readonly record struct ExactVector(ExactInterval Y, ExactInterval Z)
{
    internal static readonly ExactVector Zero = new(ExactInterval.Zero, ExactInterval.Zero);

    internal static bool IsConstant(IReadOnlyList<ExactVector> coefficients) => coefficients.Skip(1).All(c =>
        c.Y.Low.IsZero && c.Y.High.IsZero && c.Z.Low.IsZero && c.Z.High.IsZero);

    public static ExactVector operator +(ExactVector left, ExactVector right) => new(left.Y + right.Y, left.Z + right.Z);

    internal ExactVector Scale(CandidateFraction factor) => new(Y.Scale(factor), Z.Scale(factor));

    /// <summary>Both components rounded outwards (<see cref="ExactInterval.Outward"/>).</summary>
    internal ExactVector Outward() => new(Y.Outward(), Z.Outward());

    /// <summary>An upper bound of the squared Euclidean norm of every member.</summary>
    internal CandidateFraction UpperNormSquared()
    {
        CandidateFraction y = Y.Largest(), z = Z.Largest();
        return y * y + z * z;
    }

    /// <summary>A lower bound of the squared Euclidean norm of every member.</summary>
    internal CandidateFraction LowerNormSquared()
    {
        CandidateFraction y = Y.Smallest(), z = Z.Smallest();
        return y * y + z * z;
    }

    /// <summary>The enclosure of the polynomial with the ascending coefficient boxes at an exact parameter.</summary>
    internal static ExactVector Polynomial(IReadOnlyList<ExactVector> coefficients, CandidateFraction t)
    {
        ExactVector value = Zero;
        for (int i = coefficients.Count - 1; i >= 0; i--)
            value = value.Scale(t) + coefficients[i];
        return value;
    }
}
