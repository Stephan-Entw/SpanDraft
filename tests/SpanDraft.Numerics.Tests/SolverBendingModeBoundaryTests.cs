using SpanDraft.Core.Beams;
using SpanDraft.Core.Loads;
using SpanDraft.Core.Materials;
using SpanDraft.Core.Sections;
using SpanDraft.Core.Sections.Parametric;
using SpanDraft.Core.Supports;
using SpanDraft.Core.Units;
using SpanDraft.Solver;
using Xunit;

namespace SpanDraft.Tests;

/// <summary>
/// DEV-96: planar axis beams keep the scalar solver and its 2D stability semantics; installed geometry takes the installed
/// dispatch with the coupled stability and is never projected onto a planar axis.
/// </summary>
public sealed class SolverBendingModeBoundaryTests
{
    private const double L = 2, K = 1e5, P = -1000;
    private static readonly Material Steel = new("Steel", Pressure.FromMegapascals(210000), Pressure.FromMegapascals(235),
        MaterialStrengthType.Re);
    private static readonly RectangleSectionGeometry Rectangle = new(Length.FromMeters(0.1), Length.FromMeters(0.2));

    // The pin and guided spring provide vertical and lateral stability.
    private static BeamModel PinnedAndZSpring(SegmentBending bending) => new(Length.FromMeters(L),
        [new BeamSegment(default, Length.FromMeters(L), Steel, Rectangle, bending)],
        [new Support(default, SupportType.Pinned),
            Support.CreateSpring(Length.FromMeters(L), TranslationalStiffness.FromNewtonsPerMeter(K), null)],
        [new PointForce(Length.FromMeters(L / 2), Force.FromNewtons(P))]);

    [Fact]
    public void HistoricalPlanarPinnedAndZSpringOnAGeometricSectionStaysSolvable()
    {
        var solution = new EulerBernoulliBeamSolver().Solve(PinnedAndZSpring(new SegmentBending.PlanarAxis(SectionAxisDesignation.Y)));
        // Statics: the spring carries P/2, so its deflection is P / (2 K); the midspan moment magnitude is |P| L / 4.
        var end = solution.EvaluateAt(Length.FromMeters(L), EvaluationSide.Left);
        Assert.Equal(P / (2 * K), end.TransverseDisplacement.Meters, 1e-15);
        var middle = solution.EvaluateAt(Length.FromMeters(L / 2), EvaluationSide.Left);
        Assert.Equal(Math.Abs(P) * L / 4, Math.Abs(middle.BendingMoment.NewtonMeters), 1e-9);
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(Math.PI / 2)]
    [InlineData(0.3)]
    public void TheSameModelWithInstalledGeometryHasAGuidedSpring(double radians)
    {
        var beam = PinnedAndZSpring(new SegmentBending.InstalledGeometry(SectionInstallation.FromRadians(radians)));
        var solution = new EulerBernoulliBeamSolver().Solve(beam);
        var spring = solution.Nodes[^1];
        Assert.NotNull(spring.ReactionForceY);
        Assert.Null(spring.ReactionMomentZ);
        Assert.Equal(P / (2 * K), spring.DisplacementZ!.Value.Meters, 1e-15);
        Assert.Equal(0L, BitConverter.DoubleToInt64Bits(spring.DisplacementY!.Value.Meters));
        var stability = SpanDraft.Solver.Kernel.InstalledStability.Check(InstalledBeamModelAdapter.Adapt(beam).Stations());
        Assert.Equal((true, 2, true), (stability.AxiallyRestrained, stability.LateralRank, stability.Vertical.IsStable));
    }
}
