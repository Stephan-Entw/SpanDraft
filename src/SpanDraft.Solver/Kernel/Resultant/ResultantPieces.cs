using System.Collections.Immutable;
using static SpanDraft.Solver.Kernel.Binary64;

namespace SpanDraft.Solver.Kernel;

internal enum ResultantQuantity { Displacement, ShearForce, BendingMoment }

/// <summary>
/// The enclosure of one open event piece [Start, End] of one section in t = (x - Start) / (End - Start): ascending power
/// coefficient boxes of displacement (wy, wz), shear (Vy, Vz), and moment (Mz, My), of degree at most 5, 2 and 3.
/// </summary>
internal sealed record ResultantPiece(double Start, double End, int Section, ImmutableArray<ExactVector> Displacement,
    ImmutableArray<ExactVector> Moment, ImmutableArray<ExactVector> Shear = default)
{
    internal ImmutableArray<ExactVector> Coefficients(ResultantQuantity quantity) => quantity switch
    {
        ResultantQuantity.Displacement => Displacement,
        ResultantQuantity.ShearForce => Shear,
        ResultantQuantity.BendingMoment => Moment,
        _ => throw new ArgumentOutOfRangeException(nameof(quantity))
    };
}

/// <summary>
/// The analytic pieces of an installed result (docs/NUMERICS.md#continuous-resultant-certificates), from the certified right-side
/// fields at the piece start, the exact compliance of the stored principal values and the exact net intensity of the
/// solve. Rounded candidate data, projections and clipped intensities do not enter.
/// </summary>
internal static class ResultantPieces
{
    /// <summary>The application of the exact compliance H of one section: to a moment or shear box, and to a line load in z.</summary>
    private sealed record Compliance(Func<ExactVector, ExactVector> Apply, Func<CandidateFraction, ExactVector> Load);

    internal static ImmutableArray<ResultantPiece> Of(InstalledResult result)
    {
        RegularInput input = result.Snapshot;
        ImmutableArray<SectionSpan> spans = input.Spans;
        var pieces = ImmutableArray.CreateBuilder<ResultantPiece>(result.Stations.Length - 1);
        for (int i = 0; i + 1 < result.Stations.Length; i++)
        {
            double a = result.Stations[i].Position, b = result.Stations[i + 1].Position;
            KernelFailureException.Require(ExactOrder.Less(a, b));
            int section = SectionOf(spans, a, b);
            pieces.Add(Create(result.Loads.Line(a), ComplianceOf(input, section), result.EvaluateAt(a, FieldSide.Right), a, b,
                section));
        }
        return pieces.MoveToImmutable();
    }

    /// <summary>The section of the piece; section boundaries are event stations, so exactly one contains it.</summary>
    private static int SectionOf(ImmutableArray<SectionSpan> spans, double a, double b)
    {
        int found = -1;
        for (int i = 0; i < spans.Length; i++)
            if (ExactOrder.LessOrEqual(spans[i].Start, a) && ExactOrder.GreaterOrEqual(spans[i].End, b))
            {
                KernelFailureException.Require(found < 0);
                found = i;
            }
        KernelFailureException.Require(found >= 0);
        return found;
    }

    private static Compliance ComplianceOf(RegularInput input, int section) => input switch
    {
        InstalledMechanicalInput installed => Full(installed.Sections[section]),
        ManualCompatibleInput manual => Vertical(manual.Sections[section]),
        _ => throw new KernelFailureException(KernelFailureCause.InternalInconsistency, "Unknown mechanical input.")
    };

    private static Compliance Full(InstalledSection section)
    {
        SectionCompliance compliance = CoupledCompliance.Exact(section);
        // H_jk = N_jk / D * 2^2148 (SectionCompliance), exact on both paths.
        CandidateFraction H(int j, int k) =>
            CandidateFraction.Quotient(compliance.N(j, k), compliance.D, -2L * UnitExponent);
        return new(
            value => new(value.Y.Scale(H(0, 0)) + value.Z.Scale(H(0, 1)), value.Y.Scale(H(1, 0)) + value.Z.Scale(H(1, 1))),
            // The line load acts in z only, so it enters the column H_z of the compliance.
            factor => new(ExactInterval.Point(H(0, 1) * factor), ExactInterval.Point(H(1, 1) * factor)));
    }

    /// <summary>
    /// The vertical compliance 1 / (E I) of a section of a beam with manual sections, from the exact product of the stored
    /// values. There is no lateral compliance; its operand must be the structural zero of the scalar solve.
    /// </summary>
    private static Compliance Vertical(CompatibleSection section)
    {
        CandidateFraction h = CandidateFraction.Quotient(1,
            ExactUnits(section.E) * ExactUnits(section.VerticalSecondMoment), -2L * UnitExponent);
        return new(
            value =>
            {
                KernelFailureException.Require(value.Y.Low.IsZero && value.Y.High.IsZero);
                return new(ExactInterval.Zero, value.Z.Scale(h));
            },
            factor => new(ExactInterval.Zero, ExactInterval.Point(h * factor)));
    }

    private static ResultantPiece Create(NetLinePiece line, Compliance compliance, CoupledOutputField start, double a,
        double b, int section)
    {
        CandidateFraction h = CandidateFraction.Units(ExactUnits(b) - ExactUnits(a), UnitExponent);
        CandidateFraction q = line.Start, change = line.Change;
        ExactVector Box(CoupledComponent y, CoupledComponent z) =>
            new(ExactInterval.Around(start[y]), ExactInterval.Around(start[z]));
        ExactVector LoadMoment(CandidateFraction value) => new(ExactInterval.Zero, ExactInterval.Point(value));

        ExactVector moment = Box(CoupledComponent.Mz, CoupledComponent.My);
        ExactVector shear = Box(CoupledComponent.Vy, CoupledComponent.Vz);
        CandidateFraction hh = h * h, hhh = hh * h, hhhh = hhh * h;
        ImmutableArray<ExactVector> displacement =
        [
            Box(CoupledComponent.Wy, CoupledComponent.Wz),
            Box(CoupledComponent.PsiY, CoupledComponent.PsiZ).Scale(h),
            compliance.Apply(moment).Scale(hh / 2),
            compliance.Apply(shear).Scale(hhh / 6),
            compliance.Load(hhhh * q / 24),
            compliance.Load(hhhh * change / 120)
        ];
        ImmutableArray<ExactVector> moments =
            [moment, shear.Scale(h), LoadMoment(hh * q / 2), LoadMoment(hh * change / 6)];
        ImmutableArray<ExactVector> shears =
            [shear, LoadMoment(h * q), LoadMoment(h * change / 2)];
        // The compliance has long denominators; moments and shears are products of stored values and stay exact.
        return new(a, b, section, [.. displacement.Select(box => box.Outward())], moments, shears);
    }
}
