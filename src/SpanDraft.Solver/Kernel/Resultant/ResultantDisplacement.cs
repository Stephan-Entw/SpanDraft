using System.Collections.Immutable;
using static System.BitConverter;
using static SpanDraft.Solver.Kernel.Binary64;

namespace SpanDraft.Solver.Kernel;

/// <summary>
/// The certified maximum of a resultant quantity of an installed beam. <see cref="Value"/> is the nearest-even norm
/// of the corresponding stored components at the witness; [LowerBound, UpperBound] contains the exact global maximum, and
/// <see cref="AbsoluteErrorBound"/> bounds the distance of Value from it and from the exact norm at the witness. The
/// witness is a reproducible near-maximizing position, not a claim about the exact argmax.
/// </summary>
internal sealed record ResultantMaximum(double Position, FieldSide Side, double Value, double LowerBound,
    double UpperBound, double AbsoluteErrorBound);

internal sealed record ResultantMaxima(ResultantMaximum Displacement, ResultantMaximum ShearForce,
    ResultantMaximum BendingMoment);

/// <summary>
/// Postprocessing of an accepted installed result (docs/NUMERICS.md#continuous-resultant-certificates), evaluated on request only:
/// no further solve, no change of the solver outcome. A certificate that cannot be established within the search bounds
/// is a <see cref="KernelFailureCause.Gate"/> refusal.
/// </summary>
internal static class ResultantDisplacement
{
    private static readonly ResultantMaximum Zero = new(0, FieldSide.Right, 0, 0, 0, 0);

    // Keep the displacement-only entry points for the existing targeted tests and facade.
    internal static ResultantMaximum Find(InstalledResult result, int? maximumSplits = null) =>
        result.IsUnloaded ? Zero : Find(result, ResultantPieces.Of(result), ResultantQuantity.Displacement, maximumSplits);

    internal static ResultantMaxima FindAll(InstalledResult result, ImmutableArray<ResultantPiece> pieces,
        bool engineeringAccuracy = false) =>
        result.IsUnloaded ? new(Zero, Zero, Zero) : FindAllLoaded(result, pieces, engineeringAccuracy);

    private static ResultantMaxima FindAllLoaded(InstalledResult result, ImmutableArray<ResultantPiece> pieces, bool engineeringAccuracy)
    {
        var scales = engineeringAccuracy ? ResultantAccuracyScales.Create(result) : default;
        return new(
            Find(result, pieces, ResultantQuantity.Displacement, engineeringAccuracy: engineeringAccuracy, scale: scales.Displacement),
            Find(result, pieces, ResultantQuantity.ShearForce, engineeringAccuracy: engineeringAccuracy, scale: scales.Shear),
            Find(result, pieces, ResultantQuantity.BendingMoment, engineeringAccuracy: engineeringAccuracy, scale: scales.Moment));
    }

    internal static ResultantMaximum Find(InstalledResult result, ImmutableArray<ResultantPiece> pieces,
        ResultantQuantity quantity, int? maximumSplits = null, bool engineeringAccuracy = false, CandidateFraction scale = default)
    {
        if (result.IsUnloaded) return Zero;
        if (!engineeringAccuracy) return Publish(result, Certify(result, pieces, quantity, maximumSplits), quantity);
        ResultantMaximum? accepted = null, published = null;
        ResultantCertificate? last = null;
        ResultantMaximum PublishOnce(ResultantCertificate certificate)
        {
            if (last != certificate) { published = Publish(result, certificate, quantity); last = certificate; }
            return published!;
        }
        ResultantSearch.Find(pieces, Tolerance(result, quantity), maximumSplits ?? ResultantSearch.SplitBudget(pieces.Length),
            quantity: quantity, accept: certificate =>
            {
                if (!EngineeringAccuracy.RelativeWitness(certificate)) return false;
                ResultantMaximum candidate = PublishOnce(certificate);
                if (!EngineeringAccuracy.RelativeMaximum(candidate.Value, candidate.LowerBound, candidate.UpperBound)) return false;
                accepted = candidate;
                return true;
            }, alternativeAccept: certificate =>
            {
                if (scale.Sign <= 0 ||
                    !(EngineeringAccuracy.RelativeWitness(certificate) ||
                      ResultantSearch.GapClosed(certificate.UpperSquared, certificate.LowerSquared, EngineeringAccuracy.Tau * scale)))
                    return false;
                var max = CandidateFraction.From(double.MaxValue);
                if (CandidateFraction.Compare(certificate.UpperSquared, max * max) > 0) return false;
                ResultantMaximum candidate = PublishOnce(certificate);
                if (!EngineeringAccuracy.MixedMaximum(candidate.Value, candidate.LowerBound, candidate.UpperBound, scale))
                    return false;
                accepted = candidate;
                return true;
            });
        return accepted ?? throw new KernelFailureException(KernelFailureCause.InternalInconsistency, "Missing accepted resultant.");
    }

    /// <summary>The exact search certificate of a loaded beam, with the quantity-specific SI tolerance.</summary>
    internal static ResultantCertificate Certify(InstalledResult result, int? maximumSplits = null) =>
        Certify(result, ResultantPieces.Of(result), ResultantQuantity.Displacement, maximumSplits);

    internal static ResultantCertificate Certify(InstalledResult result, ImmutableArray<ResultantPiece> pieces,
        ResultantQuantity quantity, int? maximumSplits = null) =>
        ResultantSearch.Find(pieces, Tolerance(result, quantity), maximumSplits ?? ResultantSearch.SplitBudget(pieces.Length),
            quantity: quantity);

    private static (CoupledComponent Y, CoupledComponent Z, int Scalar) Components(ResultantQuantity quantity) =>
        quantity switch
        {
            ResultantQuantity.Displacement => (CoupledComponent.Wy, CoupledComponent.Wz, 0),
            ResultantQuantity.ShearForce => (CoupledComponent.Vy, CoupledComponent.Vz, 3),
            ResultantQuantity.BendingMoment => (CoupledComponent.Mz, CoupledComponent.My, 2),
            _ => throw new ArgumentOutOfRangeException(nameof(quantity))
        };

    /// <summary>The sum of the corresponding certified lower SI scales divided by 10^8.
    /// The scalar fast path has no lateral scale. The relative-to-maximum gate belongs to block 2C.</summary>
    internal static CandidateFraction Tolerance(InstalledResult result,
        ResultantQuantity quantity = ResultantQuantity.Displacement)
    {
        var (y, z, scalar) = Components(quantity);
        CandidateFraction scale = result.Coupled is { } coupled
            ? CandidateFraction.From(coupled.Quality.ScalesLowSI[(int)y]) +
              CandidateFraction.From(coupled.Quality.ScalesLowSI[(int)z])
            : CandidateFraction.From(result.Scalar!.Quality.ScalesLowSI[scalar]);
        KernelFailureException.Require(scale.Sign > 0);
        return scale / TauDenominator;
    }

    private static ResultantMaximum Publish(InstalledResult result, ResultantCertificate certificate,
        ResultantQuantity quantity)
    {
        CoupledOutputField field = result.EvaluateAt(certificate.Position,
            certificate.Side == FieldSide.Interior ? FieldSide.Left : certificate.Side);
        var (cy, cz, _) = Components(quantity);
        CandidateFraction y = CandidateFraction.From(field[cy].Value);
        CandidateFraction z = CandidateFraction.From(field[cz].Value);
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
