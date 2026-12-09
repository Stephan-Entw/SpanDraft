using SpanDraft.Core.Beams;
using System.Collections.Immutable;
using static SpanDraft.Solver.Kernel.Binary64;

namespace SpanDraft.Solver.Kernel;

/// <summary>
/// One signed extreme of the bending stress of a segment, positive in tension. <see cref="Value"/> is the stress of the
/// stored moments at the witness position and fibre; [LowerBound, UpperBound] contains the exact extreme and
/// <see cref="AbsoluteErrorBound"/> bounds the distance of Value from it and from the exact stress at the witness.
/// Value need not lie in the interval. The witness is not a claim about the exact location of the extreme.
/// </summary>
internal sealed record BendingStressExtremum(double Position, FieldSide Side, StressWitness Witness, double Value,
    double LowerBound, double UpperBound, double AbsoluteErrorBound)
{
    internal StressFiber Fiber => Witness.ContourFiber;
}

/// <summary>Both extremes of one segment; the tolerance and split counts are diagnostics.</summary>
internal sealed record SegmentBendingStress(int Segment, BendingStressExtremum MaximumTensileStress,
    BendingStressExtremum MinimumCompressiveStress, CandidateFraction Tolerance, int MaximumSplits, int MinimumSplits);

/// <summary>
/// Postprocessing of an accepted installed result (docs/COUPLED_SOLVER_DESIGN.md, section 13), evaluated on request only:
/// no further solve and no change of the solver outcome. The stress of a geometric segment is sigma = p . g(x) with the
/// local, centroid-relative fibre p and g = -R^T J^-1 (Mz, My); that of a manual segment is -My / W+ on the positive and
/// My / W- on the negative side (docs/AUTOMATIC_BENDING_COMPATIBILITY.md, section 5.1). A certificate that cannot be established within the search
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

    /// <summary>What the search and the publication of one segment need from its section.</summary>
    private abstract record Segment;

    private sealed record GeometricSegment(SectionFrame Frame, ContourSupport Contour) : Segment;

    private sealed record ManualSegment(double PositiveSectionModulus, double NegativeSectionModulus) : Segment;

    /// <param name="geometry">One entry per section; null exactly for a manual section.</param>
    internal static ImmutableArray<SegmentBendingStress> Find(InstalledResult result,
        ImmutableArray<StressSectionGeometry?> geometry, int? maximumSplits = null) =>
        Find(result, geometry, result.IsUnloaded ? [] : ResultantPieces.Of(result), maximumSplits);

    internal static ImmutableArray<SegmentBendingStress> Find(InstalledResult result,
        ImmutableArray<StressSectionGeometry?> geometry, ImmutableArray<ResultantPiece> pieces, int? maximumSplits = null)
    {
        RegularInput input = result.Snapshot;
        ImmutableArray<SectionSpan> spans = input.Spans;
        KernelFailureException.Require(geometry.Length == spans.Length);
        // The exact zero of an unloaded beam needs neither a tolerance, a rotation nor a stress range.
        if (result.IsUnloaded)
            return [.. spans.Select((section, i) => Unloaded(i, section, geometry[i]))];

        KernelFailureException.Require(!pieces.IsDefaultOrEmpty);
        var found = ImmutableArray.CreateBuilder<SegmentBendingStress>(spans.Length);
        for (int i = 0; i < spans.Length; i++)
        {
            Segment segment = SegmentOf(input, i, geometry[i]);
            ImmutableArray<StressPiece> own = [.. pieces.Where(p => p.Section == i).Select(p => Piece(p, segment))];
            CandidateFraction tolerance = segment is GeometricSegment geometric
                ? Tolerance(result, geometric.Frame, geometric.Contour)
                : Tolerance(result, (ManualSegment)segment);
            int budget = maximumSplits ?? ResultantSearch.SplitBudget(own.Length);
            StressCertificate tension = Search(own, 1), compression = Search(own, -1);
            found.Add(new(i, Publish(result, segment, tension, 1), Publish(result, segment, compression, -1), tolerance,
                tension.Splits, compression.Splits));

            StressCertificate Search(ImmutableArray<StressPiece> search, int sign)
            {
                try
                {
                    return StressSearch.Find(search, sign, tolerance, budget);
                }
                catch (KernelFailureException failure) when (failure.Cause == KernelFailureCause.Gate)
                {
                    throw new KernelFailureException(KernelFailureCause.Gate, $"Segment {i}: {failure.Message}");
                }
            }
        }
        return found.MoveToImmutable();
    }

    private static Segment SegmentOf(RegularInput input, int index, StressSectionGeometry? geometry)
    {
        CompatibleSection? compatible = (input as ManualCompatibleInput)?.Sections[index];
        if (compatible is ManualSection manual)
        {
            KernelFailureException.Require(geometry is null);
            return new ManualSegment(manual.PositiveSectionModulus, manual.NegativeSectionModulus);
        }
        KernelFailureException.Require(geometry is not null);
        InstalledSection section = compatible is DecoupledGeometrySection decoupled
            ? decoupled.Geometry : ((InstalledMechanicalInput)input).Sections[index];
        return new GeometricSegment(Frame(section, geometry!.InstallationQuarterTurns, geometry.InstallationOffsetRadians), new ContourSupport(geometry));
    }

    private static StressPiece Piece(ResultantPiece piece, Segment segment)
    {
        if (segment is GeometricSegment geometric)
            return new(piece.Start, piece.End, [.. piece.Moment.Select(geometric.Frame.Gradient)], geometric.Contour);
        var manual = (ManualSegment)segment;
        CandidateFraction positive = -Reciprocal(manual.PositiveSectionModulus);
        CandidateFraction negative = Reciprocal(manual.NegativeSectionModulus);
        return new(piece.Start, piece.End, [.. piece.Moment.Select(moment =>
        {
            KernelFailureException.Require(moment.Y.Low.IsZero && moment.Y.High.IsZero);
            return new ExactVector(moment.Z.Scale(positive), moment.Z.Scale(negative));
        })], ManualSupport.Instance);
    }

    private static CandidateFraction Reciprocal(double modulus) => CandidateFraction.Units(1, 0) /
        CandidateFraction.From(modulus);

    /// <summary>T = S_My max(1 / W+, 1 / W-) / 10^8 with the certified lower SI moment scale of the scalar solve.</summary>
    private static CandidateFraction Tolerance(InstalledResult result, ManualSegment segment)
    {
        CandidateFraction positive = Reciprocal(segment.PositiveSectionModulus);
        CandidateFraction negative = Reciprocal(segment.NegativeSectionModulus);
        CandidateFraction scale = CandidateFraction.From(result.Scalar!.Quality.ScalesLowSI[2]) *
            (CandidateFraction.Compare(positive, negative) >= 0 ? positive : negative);
        return Required(scale) / TauDenominator;
    }

    private static CandidateFraction Required(CandidateFraction scale) => scale.Sign > 0 ? scale
        : throw new KernelFailureException(KernelFailureCause.Gate,
            "The bending stress of a loaded beam has no positive reference scale.");

    /// <summary>J^-1 = E H from the exact compliance of the stored principal values, and the installation rotation.</summary>
    internal static SectionFrame Frame(InstalledSection section, double installationRadians)
    {
        var installation = SectionInstallation.FromRadians(installationRadians);
        return Frame(section, installation.QuarterTurns, installation.OffsetRadians);
    }

    internal static SectionFrame Frame(InstalledSection section, int quarterTurns, double offsetRadians)
    {
        SectionCompliance compliance = CoupledCompliance.Exact(section);
        CandidateFraction modulus = CandidateFraction.From(section.E);
        CandidateFraction J(int j, int k) =>
            CandidateFraction.Quotient(compliance.N(j, k), compliance.D, -2L * UnitExponent) * modulus;
        var (cos, sin) = InstallationRotationEnclosure.Enclose(quarterTurns, offsetRadians);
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
        return Required(scale) / TauDenominator;
    }

    private static SegmentBendingStress Unloaded(int index, SectionSpan section, StressSectionGeometry? geometry)
    {
        StressWitness fibre = geometry is null
            ? new StressWitness.Manual(ManualStressSide.Positive)
            : StressFiber.Fixed(0,
                ContourSupport.Exact(geometry.Outer[0].Start) - ContourSupport.Centroid(geometry.Centroid));
        BendingStressExtremum zero = new(IsZero(section.Start) ? 0 : section.Start, FieldSide.Right, fibre, 0, 0, 0, 0);
        return new(index, zero, zero, CandidateFraction.Zero, 0, 0);
    }

    private static BendingStressExtremum Publish(InstalledResult result, Segment segment, StressCertificate certificate,
        int sign)
    {
        CoupledOutputField field = result.EvaluateAt(certificate.Position,
            certificate.Side == FieldSide.Interior ? FieldSide.Left : certificate.Side);
        double value = Finite(Nominal(segment, certificate.Witness, field).Round());
        // max(-sigma) in [L, U] is min sigma in [-U, -L].
        double lower = RoundDown(sign > 0 ? certificate.Lower : -certificate.Upper);
        double upper = RoundUp(sign > 0 ? certificate.Upper : -certificate.Lower);
        CandidateFraction stored = CandidateFraction.From(value);
        CandidateFraction below = (stored - CandidateFraction.From(lower)).Abs();
        CandidateFraction above = (CandidateFraction.From(upper) - stored).Abs();
        double error = RoundUp(CandidateFraction.Compare(below, above) >= 0 ? below : above);
        return new(certificate.Position, certificate.Side, certificate.Witness, value, lower, upper, error);
    }

    /// <summary>The exact signed stress of the stored moments at the witness.</summary>
    private static CandidateFraction Nominal(Segment segment, StressWitness witness, CoupledOutputField field)
    {
        CandidateFraction my = CandidateFraction.From(field[CoupledComponent.My].Value);
        if (segment is ManualSegment manual)
            return ((StressWitness.Manual)witness).Side == ManualStressSide.Positive
                ? -my / CandidateFraction.From(manual.PositiveSectionModulus)
                : my / CandidateFraction.From(manual.NegativeSectionModulus);
        SectionFrame frame = ((GeometricSegment)segment).Frame;
        // The nominal stress uses the stored moments and the midpoint of the rotation enclosure.
        SectionFrame nominal = frame with
        {
            Cos = ExactInterval.Point(frame.Cos.Midpoint),
            Sin = ExactInterval.Point(frame.Sin.Midpoint)
        };
        ExactVector gradient = nominal.Gradient(new(
            ExactInterval.Point(CandidateFraction.From(field[CoupledComponent.Mz].Value)), ExactInterval.Point(my)));
        return witness.ContourFiber.At(new(gradient.Y.Low, gradient.Z.Low)).Midpoint;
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
