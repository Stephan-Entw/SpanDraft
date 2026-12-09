using SpanDraft.Solver;
using SpanDraft.Solver.Kernel;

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
    internal static double LowerSafety(double strength, double upper) => EngineeringAccuracy.LowerSafety(strength, upper);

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

    /// <summary>The signed witness with the greater proved lower magnitude; ties retain the existing order.</summary>
    internal static BendingStressSense Sense(CertifiedBendingStressExtremum tension,
        CertifiedBendingStressExtremum compression)
    {
        if (ExactOrder.Less(tension.UpperBound.Pascals, 0) && ExactOrder.Greater(compression.LowerBound.Pascals, 0))
            throw new InvalidOperationException("The signed stress certificates contradict each other.");
        return EngineeringAccuracy.PreferTension(tension.LowerBound.Pascals, compression.UpperBound.Pascals,
            tension.Position.Meters, Field(tension.Side), compression.Position.Meters, Field(compression.Side))
            ? BendingStressSense.Tensile : BendingStressSense.Compressive;
        static FieldSide Field(EvaluationSide? side) => side == EvaluationSide.Left ? FieldSide.Left
            : side == EvaluationSide.Right ? FieldSide.Right : FieldSide.Interior;
    }

    internal static EvaluationSide? Side(FieldSide side) => side switch
    {
        FieldSide.Left => EvaluationSide.Left,
        FieldSide.Right => EvaluationSide.Right,
        FieldSide.Interior => null,
        _ => throw new ArgumentOutOfRangeException(nameof(side), side, "Unknown field side.")
    };
}
