using SpanDraft.Core.Beams;
using SpanDraft.Core.Loads;
using SpanDraft.Core.Materials;
using SpanDraft.Core.Sections;
using SpanDraft.Core.Sections.Parametric;
using SpanDraft.Core.Supports;
using SpanDraft.Core.Units;
using SpanDraft.Solver;
using SpanDraft.Solver.Kernel;
using Xunit;

namespace SpanDraft.Tests;

/// <summary>
/// The internal facade bridge to the resultant displacement of a solved beam; its numerical contract is verified in
/// SpanDraft.Numerics.Tests.
/// </summary>
public sealed class InstalledResultantBridgeTests
{
    private static Length M(double meters) => Length.FromMeters(meters);

    private static BeamSolution Solve(SegmentBending bending)
    {
        var steel = new Material("Steel", Pressure.FromMegapascals(210000), Pressure.FromMegapascals(235),
            MaterialStrengthType.Re);
        var section = new RectangleSectionGeometry(M(0.04), M(0.08));
        var segment = bending is SegmentBending.InstalledGeometry
            ? new BeamSegment(M(0), M(1.5), steel, section, bending)
            : new BeamSegment(M(0), M(1.5), steel, section, SectionAxisDesignation.Y);
        return new EulerBernoulliBeamSolver().Solve(new BeamModel(M(1.5), [segment],
            [new Support(default, SupportType.Fixed)], [new PointForce(M(1.5), Force.FromNewtons(-1000))]));
    }

    [Fact]
    public void PlanarSolutionHasNoResultant()
    {
        BeamSolution planar = new EulerBernoulliBeamSolver().Solve(new BeamModel(M(1.5),
            new Material("Steel", Pressure.FromMegapascals(210000), Pressure.FromMegapascals(235), MaterialStrengthType.Re),
            new RectangleSectionGeometry(M(0.04), M(0.08)), SectionAxisDesignation.Y,
            [new Support(default, SupportType.Fixed)], [new PointForce(M(1.5), Force.FromNewtons(-1000))]));
        Assert.Equal(BendingMode.PlanarAxis, planar.BendingMode);
        Assert.Null(planar.FindInstalledResultantMaximum());
    }

    [Fact]
    public void InstalledSolutionReportsItsResultantOnRequest()
    {
        BeamSolution solution = Solve(new SegmentBending.InstalledGeometry(SectionInstallation.FromRadians(0.6)));
        ResultantMaximum maximum = Assert.IsType<ResultantMaximum>(solution.FindInstalledResultantMaximum());
        Assert.Equal((1.5, FieldSide.Left), (maximum.Position, maximum.Side));
        BeamSectionResult tip = solution.EvaluateAt(M(1.5), EvaluationSide.Left);
        double y = tip.DisplacementY!.Value.Meters, z = tip.DisplacementZ!.Value.Meters;
        Assert.Equal(Math.Sqrt(y * y + z * z), maximum.Value, 1e-15);
        Assert.InRange(maximum.Value, maximum.LowerBound - maximum.AbsoluteErrorBound,
            maximum.UpperBound + maximum.AbsoluteErrorBound);
        Assert.Equal(maximum, solution.FindInstalledResultantMaximum());
    }
}
