using System.Collections.Immutable;
using static SpanDraft.Solver.Kernel.Binary64;

namespace SpanDraft.Solver.Kernel;

/// <summary>
/// One signed extreme of the bending stress of a segment, positive in tension. <see cref="Value"/> is the stress of the
/// stored moments at the witness position and fibre; [LowerBound, UpperBound] contains the exact extreme and
/// <see cref="AbsoluteErrorBound"/> bounds the distance of Value from it and from the exact stress at the witness.
/// Value need not lie in the interval. The witness is not a claim about the exact location of the extreme.
/// </summary>
internal sealed record BendingStressExtremum(double Position, FieldSide Side, StressFiber Fiber, double Value,
    double LowerBound, double UpperBound, double AbsoluteErrorBound);

/// <summary>Both extremes of one segment; the tolerance and split counts are diagnostics.</summary>
internal sealed record SegmentBendingStress(int Segment, BendingStressExtremum MaximumTensileStress,
    BendingStressExtremum MinimumCompressiveStress, CandidateFraction Tolerance, int MaximumSplits, int MinimumSplits);

/// <summary>
/// Postprocessing of an accepted installed result (docs/COUPLED_SOLVER_DESIGN.md, section 13), evaluated on request only:
/// no further solve and no change of the solver outcome. The stress of one segment is sigma = p . g(x) with the local,
/// centroid-relative fibre p and g = -R^T J^-1 (Mz, My). A certificate that cannot be established within the search
/// bounds is a <see cref="KernelFailureCause.Gate"/> refusal without partial results.
/// </summary>
internal static class InstalledBendingStress
{
    /// <summary>The exact local quantities of one section.</summary>
    internal sealed record SectionFrame(CandidateFraction Jyy, CandidateFraction Jyz, CandidateFraction Jzz,
        ExactInterval Cos, ExactInterval Sin)
    {
        /// <summary>The enclosure of g = -R^T J^-1 m for a box of m = (Mz, My).</summary>
        internal ExactVector Gradient(ExactVector moment)
        {
            ExactInterval y = moment.Y.Scale(-Jyy) + moment.Z.Scale(-Jyz);
            ExactInterval z = moment.Y.Scale(-Jyz) + moment.Z.Scale(-Jzz);
            return new(Cos * y + Sin * z, (Sin * y).Scale(CandidateFraction.Units(-1, 0)) + Cos * z);
        }
    }

    internal static ImmutableArray<SegmentBendingStress> Find(InstalledResult result,
        ImmutableArray<StressSectionGeometry> geometry, int? maximumSplits = null)
    {
        ImmutableArray<InstalledSection> sections = result.Input.Sections;
        KernelFailureException.Require(geometry.Length == sections.Length);
        // The exact zero of an unloaded beam needs neither a tolerance, a rotation nor a stress range.
        if (result.IsUnloaded)
            return [.. sections.Select((section, i) => Unloaded(i, section, geometry[i]))];

        var pieces = ResultantPieces.Of(result);
        var found = ImmutableArray.CreateBuilder<SegmentBendingStress>(sections.Length);
        for (int i = 0; i < sections.Length; i++)
        {
            SectionFrame frame = Frame(sections[i], geometry[i].InstallationRadians);
            var contour = new ContourSupport(geometry[i]);
            ImmutableArray<StressPiece> own = [.. pieces.Where(p => p.Section == i).Select(p =>
                new StressPiece(p.Start, p.End, [.. p.Moment.Select(frame.Gradient)], contour))];
            CandidateFraction tolerance = Tolerance(result, frame, contour);
            int budget = maximumSplits ?? ResultantSearch.SplitBudget(own.Length);
            StressCertificate tension = Search(own, 1), compression = Search(own, -1);
            found.Add(new(i, Publish(result, frame, tension, 1), Publish(result, frame, compression, -1), tolerance,
                tension.Splits, compression.Splits));

            StressCertificate Search(ImmutableArray<StressPiece> segment, int sign)
            {
                try
                {
                    return StressSearch.Find(segment, sign, tolerance, budget);
                }
                catch (KernelFailureException failure) when (failure.Cause == KernelFailureCause.Gate)
                {
                    throw new KernelFailureException(KernelFailureCause.Gate, $"Segment {i}: {failure.Message}");
                }
            }
        }
        return found.MoveToImmutable();
    }

    /// <summary>J^-1 = E H from the exact compliance of the stored principal values, and the installation rotation.</summary>
    internal static SectionFrame Frame(InstalledSection section, double installationRadians)
    {
        SectionCompliance compliance = CoupledCompliance.Exact(section);
        CandidateFraction modulus = CandidateFraction.From(section.E);
        CandidateFraction J(int j, int k) =>
            CandidateFraction.Quotient(compliance.N(j, k), compliance.D, -2L * UnitExponent) * modulus;
        var (cos, sin) = InstallationRotationEnclosure.Enclose(installationRadians);
        return new(J(0, 0), J(0, 1), J(1, 1), cos, sin);
    }

    /// <summary>
    /// T = (S_Mz D_Mz + S_My D_My) / 10^8 with the certified lower SI moment scales of the solve and D_j, a lower bound
    /// of the largest stress magnitude of a unit moment component of this section.
    /// </summary>
    internal static CandidateFraction Tolerance(InstalledResult result, SectionFrame frame, ContourSupport contour)
    {
        CandidateFraction Scale(CoupledComponent component) => result.Coupled is { } coupled
            ? CandidateFraction.From(coupled.Quality.ScalesLowSI[(int)component])
            : component == CoupledComponent.My ? CandidateFraction.From(result.Scalar!.Quality.ScalesLowSI[2])
            : CandidateFraction.Zero;
        CandidateFraction Unit(ExactVector moment)
        {
            ExactVector gradient = frame.Gradient(moment);
            CandidateFraction plus = contour.Witness(gradient).Lower;
            CandidateFraction minus = contour.Witness(gradient.Scale(CandidateFraction.Units(-1, 0))).Lower;
            CandidateFraction larger = CandidateFraction.Compare(plus, minus) >= 0 ? plus : minus;
            return larger.Sign > 0 ? larger : CandidateFraction.Zero;
        }
        ExactInterval one = ExactInterval.Point(CandidateFraction.Units(1, 0));
        CandidateFraction mz = Scale(CoupledComponent.Mz), my = Scale(CoupledComponent.My), scale = CandidateFraction.Zero;
        if (mz.Sign > 0)
            scale += mz * Unit(new(one, ExactInterval.Zero));
        if (my.Sign > 0)
            scale += my * Unit(new(ExactInterval.Zero, one));
        if (scale.Sign <= 0)
            throw new KernelFailureException(KernelFailureCause.Gate,
                "The bending stress of a loaded beam has no positive reference scale.");
        return scale / TauDenominator;
    }

    private static SegmentBendingStress Unloaded(int index, InstalledSection section, StressSectionGeometry geometry)
    {
        StressFiber fibre = StressFiber.Fixed(0,
            ContourSupport.Exact(geometry.Outer[0].Start) - ContourSupport.Centroid(geometry.Centroid));
        BendingStressExtremum zero = new(IsZero(section.Start) ? 0 : section.Start, FieldSide.Right, fibre, 0, 0, 0, 0);
        return new(index, zero, zero, CandidateFraction.Zero, 0, 0);
    }

    private static BendingStressExtremum Publish(InstalledResult result, SectionFrame frame,
        StressCertificate certificate, int sign)
    {
        CoupledOutputField field = result.EvaluateAt(certificate.Position,
            certificate.Side == FieldSide.Interior ? FieldSide.Left : certificate.Side);
        // The nominal stress uses the stored moments and the midpoint of the rotation enclosure.
        SectionFrame nominal = frame with
        {
            Cos = ExactInterval.Point(frame.Cos.Midpoint),
            Sin = ExactInterval.Point(frame.Sin.Midpoint)
        };
        ExactVector gradient = nominal.Gradient(new(
            ExactInterval.Point(CandidateFraction.From(field[CoupledComponent.Mz].Value)),
            ExactInterval.Point(CandidateFraction.From(field[CoupledComponent.My].Value))));
        double value = Finite(certificate.Fiber.At(new(gradient.Y.Low, gradient.Z.Low)).Midpoint.Round());
        // max(-sigma) in [L, U] is min sigma in [-U, -L].
        double lower = RoundDown(sign > 0 ? certificate.Lower : -certificate.Upper);
        double upper = RoundUp(sign > 0 ? certificate.Upper : -certificate.Lower);
        CandidateFraction stored = CandidateFraction.From(value);
        CandidateFraction below = (stored - CandidateFraction.From(lower)).Abs();
        CandidateFraction above = (CandidateFraction.From(upper) - stored).Abs();
        double error = RoundUp(CandidateFraction.Compare(below, above) >= 0 ? below : above);
        return new(certificate.Position, certificate.Side, certificate.Fiber, value, lower, upper, error);
    }

    private static double Finite(double value)
    {
        KernelFailureException.RequireFinite(value);
        return value;
    }

    /// <summary>The largest double not above the value; a non-finite result is refused.</summary>
    internal static double RoundDown(CandidateFraction value)
    {
        double rounded = Finite(value.Round());
        if (CandidateFraction.Compare(CandidateFraction.From(rounded), value) > 0)
            rounded = Math.BitDecrement(rounded);
        return Finite(rounded);
    }

    /// <summary>The smallest double not below the value; a non-finite result is refused.</summary>
    internal static double RoundUp(CandidateFraction value)
    {
        double rounded = Finite(value.Round());
        if (CandidateFraction.Compare(CandidateFraction.From(rounded), value) < 0)
            rounded = Math.BitIncrement(rounded);
        return Finite(rounded);
    }
}
