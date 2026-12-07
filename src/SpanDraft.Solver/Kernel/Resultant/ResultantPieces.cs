using System.Collections.Immutable;
using static SpanDraft.Solver.Kernel.Binary64;

namespace SpanDraft.Solver.Kernel;

/// <summary>
/// The enclosure of one open event piece [Start, End] of one section in t = (x - Start) / (End - Start): ascending power
/// coefficient boxes of the displacement (wy, wz), degree at most 5, and of the moment (Mz, My), degree at most 3.
/// </summary>
internal sealed record ResultantPiece(double Start, double End, int Section, ImmutableArray<ExactVector> Displacement,
    ImmutableArray<ExactVector> Moment);

/// <summary>
/// The analytic pieces of an installed result (docs/COUPLED_SOLVER_DESIGN.md, section 12.2), from the certified right-side
/// fields at the piece start, the exact compliance of the stored principal values and the exact intensity of the original
/// SI line loads. Rounded candidate data, projections and clipped intensities do not enter.
/// </summary>
internal static class ResultantPieces
{
    internal static ImmutableArray<ResultantPiece> Of(InstalledResult result)
    {
        InstalledMechanicalInput input = result.Input;
        var pieces = ImmutableArray.CreateBuilder<ResultantPiece>(result.Stations.Length - 1);
        for (int i = 0; i + 1 < result.Stations.Length; i++)
        {
            double a = result.Stations[i].Position, b = result.Stations[i + 1].Position;
            KernelFailureException.Require(ExactOrder.Less(a, b));
            pieces.Add(Create(input, result.EvaluateAt(a, FieldSide.Right), a, b, SectionOf(input, a, b)));
        }
        return pieces.MoveToImmutable();
    }

    /// <summary>The section of the piece; section boundaries are event stations, so exactly one contains it.</summary>
    private static int SectionOf(InstalledMechanicalInput input, double a, double b)
    {
        int found = -1;
        for (int i = 0; i < input.Sections.Length; i++)
            if (ExactOrder.LessOrEqual(input.Sections[i].Start, a) && ExactOrder.GreaterOrEqual(input.Sections[i].End, b))
            {
                KernelFailureException.Require(found < 0);
                found = i;
            }
        KernelFailureException.Require(found >= 0);
        return found;
    }

    private static ResultantPiece Create(InstalledMechanicalInput input, CoupledOutputField start, double a, double b,
        int section)
    {
        SectionCompliance compliance = CoupledCompliance.Exact(input.Sections[section]);
        // H_jk = N_jk / D * 2^2148 (SectionCompliance), exact on both paths.
        CandidateFraction H(int j, int k) =>
            CandidateFraction.Quotient(compliance.N(j, k), compliance.D, -2L * UnitExponent);
        CandidateFraction h = CandidateFraction.Units(ExactUnits(b) - ExactUnits(a), UnitExponent);
        var (q, change) = CoupledPiece.ExactIntensity(input.Primitives.LineLoads, a, b, 0);
        ExactVector Box(CoupledComponent y, CoupledComponent z) =>
            new(ExactInterval.Around(start[y]), ExactInterval.Around(start[z]));
        ExactVector Apply(ExactVector value) => new(
            value.Y.Scale(H(0, 0)) + value.Z.Scale(H(0, 1)),
            value.Y.Scale(H(1, 0)) + value.Z.Scale(H(1, 1)));
        // The line load acts in z only, so it enters the column H_z of the compliance.
        ExactVector Load(CandidateFraction factor) =>
            new(ExactInterval.Point(H(0, 1) * factor), ExactInterval.Point(H(1, 1) * factor));
        ExactVector LoadMoment(CandidateFraction value) => new(ExactInterval.Zero, ExactInterval.Point(value));

        ExactVector moment = Box(CoupledComponent.Mz, CoupledComponent.My);
        ExactVector shear = Box(CoupledComponent.Vy, CoupledComponent.Vz);
        CandidateFraction hh = h * h, hhh = hh * h, hhhh = hhh * h;
        ImmutableArray<ExactVector> displacement =
        [
            Box(CoupledComponent.Wy, CoupledComponent.Wz),
            Box(CoupledComponent.PsiY, CoupledComponent.PsiZ).Scale(h),
            Apply(moment).Scale(hh / 2),
            Apply(shear).Scale(hhh / 6),
            Load(hhhh * q / 24),
            Load(hhhh * change / 120)
        ];
        ImmutableArray<ExactVector> moments =
            [moment, shear.Scale(h), LoadMoment(hh * q / 2), LoadMoment(hh * change / 6)];
        return new(a, b, section, displacement, moments);
    }
}
