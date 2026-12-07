using static System.BitConverter;
using static SpanDraft.Solver.Kernel.Binary64;

namespace SpanDraft.Solver.Kernel;

/// <summary>
/// The certified maximum of the resultant displacement of an installed beam. <see cref="Value"/> is the nearest-even norm
/// of the stored displacement components at the witness; [LowerBound, UpperBound] contains the exact global maximum, and
/// <see cref="AbsoluteErrorBound"/> bounds the distance of Value from it and from the exact norm at the witness. The
/// witness is a reproducible near-maximizing position, not a claim about the exact argmax.
/// </summary>
internal sealed record ResultantMaximum(double Position, FieldSide Side, double Value, double LowerBound,
    double UpperBound, double AbsoluteErrorBound);

/// <summary>
/// Postprocessing of an accepted installed result (docs/COUPLED_SOLVER_DESIGN.md, section 12), evaluated on request only:
/// no further solve, no change of the solver outcome. A certificate that cannot be established within the search bounds
/// is a <see cref="KernelFailureCause.Gate"/> refusal.
/// </summary>
internal static class ResultantDisplacement
{
    internal static ResultantMaximum Find(InstalledResult result, int? maximumSplits = null) =>
        // The exact zero of an unloaded beam needs no tolerance; it is never inferred from rounded zero fields.
        result.IsUnloaded ? new(0, FieldSide.Right, 0, 0, 0, 0) : Publish(result, Certify(result, maximumSplits));

    /// <summary>The exact search certificate of a loaded beam, with the tolerance <see cref="Tolerance"/>.</summary>
    internal static ResultantCertificate Certify(InstalledResult result, int? maximumSplits = null)
    {
        var pieces = ResultantPieces.Of(result);
        return ResultantSearch.Find(pieces, Tolerance(result), maximumSplits ?? ResultantSearch.SplitBudget(pieces.Length));
    }

    /// <summary>
    /// T = (S_wy + S_wz) / 10^8 from the certified lower SI displacement scales of the solve, summed exactly; the lateral
    /// scale of the scalar fast path is zero. The output gate keeps the scale of a loaded solve positive.
    /// </summary>
    internal static CandidateFraction Tolerance(InstalledResult result)
    {
        CandidateFraction scale = result.Coupled is { } coupled
            ? CandidateFraction.From(coupled.Quality.ScalesLowSI[(int)CoupledComponent.Wy]) +
              CandidateFraction.From(coupled.Quality.ScalesLowSI[(int)CoupledComponent.Wz])
            : CandidateFraction.From(result.Scalar!.Quality.ScalesLowSI[0]);
        KernelFailureException.Require(scale.Sign > 0);
        return scale / TauDenominator;
    }

    private static ResultantMaximum Publish(InstalledResult result, ResultantCertificate certificate)
    {
        CoupledOutputField field = result.EvaluateAt(certificate.Position,
            certificate.Side == FieldSide.Interior ? FieldSide.Left : certificate.Side);
        CandidateFraction y = CandidateFraction.From(field[CoupledComponent.Wy].Value);
        CandidateFraction z = CandidateFraction.From(field[CoupledComponent.Wz].Value);
        double value = NearestRoot(y * y + z * z);
        double lower = Roots(certificate.LowerSquared).Floor;
        double upper = Roots(certificate.UpperSquared).Ceiling;
        CandidateFraction stored = CandidateFraction.From(value);
        CandidateFraction below = (stored - CandidateFraction.From(lower)).Abs();
        CandidateFraction above = (CandidateFraction.From(upper) - stored).Abs();
        double error = RoundUp(CandidateFraction.Compare(below, above) >= 0 ? below : above);
        return new(certificate.Position, certificate.Side, value, lower, upper, error);
    }

    /// <summary>
    /// The largest double not above and the smallest double not below sqrt(square), from at most 63 exact comparisons on
    /// the nonnegative bit lattice; a root above the largest finite value is refused.
    /// </summary>
    internal static (double Floor, double Ceiling) Roots(CandidateFraction square)
    {
        KernelFailureException.Require(square.Sign >= 0);
        ulong low = 0, high = DoubleToUInt64Bits(double.MaxValue);
        if (CandidateFraction.Compare(Square(high), square) < 0)
            throw new KernelFailureException(KernelFailureCause.NonFinite, "A resultant norm exceeds the finite range.");
        while (low < high)
        {
            ulong middle = low + (high - low + 1) / 2;
            if (CandidateFraction.Compare(Square(middle), square) <= 0) low = middle;
            else high = middle - 1;
        }
        double floor = UInt64BitsToDouble(low);
        return (floor, CandidateFraction.Compare(Square(low), square) == 0 ? floor : UInt64BitsToDouble(low + 1));

        static CandidateFraction Square(ulong bits)
        {
            CandidateFraction value = CandidateFraction.From(UInt64BitsToDouble(bits));
            return value * value;
        }
    }

    /// <summary>sqrt(square) rounded to nearest, ties to even, decided against the exact midpoint square.</summary>
    internal static double NearestRoot(CandidateFraction square)
    {
        var (floor, ceiling) = Roots(square);
        if (DoubleToUInt64Bits(floor) == DoubleToUInt64Bits(ceiling))
            return floor;
        CandidateFraction middle = (CandidateFraction.From(floor) + CandidateFraction.From(ceiling)) *
            CandidateFraction.Units(1, -1);
        int order = CandidateFraction.Compare(square, middle * middle);
        return order < 0 || order == 0 && (DoubleToUInt64Bits(floor) & 1) == 0 ? floor : ceiling;
    }

    /// <summary>The smallest double not below a nonnegative value; infinity is refused.</summary>
    private static double RoundUp(CandidateFraction value)
    {
        double rounded = value.Round();
        if (IsFinite(rounded) && CandidateFraction.Compare(CandidateFraction.From(rounded), value) < 0)
            rounded = UInt64BitsToDouble(DoubleToUInt64Bits(rounded) + 1);
        KernelFailureException.RequireFinite(rounded);
        return rounded;
    }
}
