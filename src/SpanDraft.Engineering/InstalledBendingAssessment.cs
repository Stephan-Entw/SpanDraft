using SpanDraft.Solver;
using SpanDraft.Solver.Kernel;
using static System.BitConverter;

namespace SpanDraft.Engineering;

/// <summary>
/// The arithmetic of the installed assessment (docs/ENGINEERING.md, installed geometry). It works on the stored bits and
/// on exact rationals: no native comparison or division, no tolerance, independent of the floating-point mode.
/// </summary>
internal static class InstalledBendingAssessment
{
    /// <summary>The enclosure of max(max sigma, -min sigma) from the enclosures of the two signed extremes.</summary>
    internal static (double Lower, double Upper) Magnitude(double tensionLower, double tensionUpper,
        double compressionLower, double compressionUpper) =>
        (ExactOrder.Max(ExactOrder.Max(0, tensionLower), Binary64.Negate(compressionUpper)),
            ExactOrder.Max(ExactOrder.Max(0, tensionUpper), Binary64.Negate(compressionLower)));

    /// <summary>
    /// The largest finite double not above strength / upper, for a positive strength and a nonnegative stress bound; a
    /// quotient above the finite range gives the largest finite value. Infinity means a proved zero stress only.
    /// </summary>
    internal static double LowerSafety(double strength, double upper)
    {
        if (Binary64.IsZero(upper))
            return double.PositiveInfinity;
        CandidateFraction quotient = CandidateFraction.From(strength) / CandidateFraction.From(upper);
        if (CandidateFraction.Compare(quotient, CandidateFraction.From(double.MaxValue)) >= 0)
            return double.MaxValue;
        double rounded = quotient.Round();
        return CandidateFraction.Compare(CandidateFraction.From(rounded), quotient) > 0
            ? UInt64BitsToDouble(DoubleToUInt64Bits(rounded) - 1)
            : rounded;
    }

    /// <summary>
    /// The index of the smallest exact ratio strength / upper, where a zero bound counts as infinite; only exactly equal
    /// ratios tie, and the smaller index is kept. Decided before any rounding or saturation.
    /// </summary>
    internal static int Governing(IReadOnlyList<(double Strength, double Upper)> segments)
    {
        int governing = 0;
        for (int i = 1; i < segments.Count; i++)
        {
            var (strength, upper) = segments[i];
            var best = segments[governing];
            if (!Binary64.IsZero(upper) && (Binary64.IsZero(best.Upper) || CandidateFraction.Compare(
                    CandidateFraction.From(strength) * CandidateFraction.From(best.Upper),
                    CandidateFraction.From(best.Strength) * CandidateFraction.From(upper)) < 0))
                governing = i;
        }
        return governing;
    }

    /// <summary>
    /// The larger of the upper tensile bound and the negated lower compressive bound; an exact tie goes to the earlier
    /// position, then Left before Right, then tension.
    /// </summary>
    internal static BendingStressSense Sense(CertifiedBendingStressExtremum tension,
        CertifiedBendingStressExtremum compression)
    {
        double tensile = tension.UpperBound.Pascals, compressive = Binary64.Negate(compression.LowerBound.Pascals);
        if (ExactOrder.Less(tensile, 0) && ExactOrder.Less(compressive, 0))
            throw new InvalidOperationException("The signed stress certificates contradict each other.");
        int order = ExactOrder.Compare(compressive, tensile);
        if (order == 0)
            order = ExactOrder.Compare(tension.Position.Meters, compression.Position.Meters);
        if (order == 0)
            order = Rank(tension.Side).CompareTo(Rank(compression.Side));
        return order <= 0 ? BendingStressSense.Tensile : BendingStressSense.Compressive;

        static int Rank(EvaluationSide? side) => side switch { EvaluationSide.Left => 0, EvaluationSide.Right => 1, _ => 2 };
    }

    internal static EvaluationSide? Side(FieldSide side) => side switch
    {
        FieldSide.Left => EvaluationSide.Left,
        FieldSide.Right => EvaluationSide.Right,
        FieldSide.Interior => null,
        _ => throw new ArgumentOutOfRangeException(nameof(side), side, "Unknown field side.")
    };
}
