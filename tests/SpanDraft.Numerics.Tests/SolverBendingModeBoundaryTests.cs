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
/// DEV-96 Etappe 1: planar axis beams keep the scalar solver and its 2D stability semantics; installed geometry is a
/// typed invalid model until the coupled solver exists and is never projected onto a planar axis.
/// </summary>
public sealed class SolverBendingModeBoundaryTests
{
    private const double L = 2, K = 1e5, P = -1000;
    private static readonly Material Steel = new("Steel", Pressure.FromMegapascals(210000), Pressure.FromMegapascals(235),
        MaterialStrengthType.Re);
    private static readonly RectangleSectionGeometry Rectangle = new(Length.FromMeters(0.1), Length.FromMeters(0.2));

    // Pinned at 0 and a z-only translational spring at L: stable in the planar model, but the coupled model keeps the
    // rigid rotation wy = b x (docs/COUPLED_BENDING.md, Stability).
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
    public void TheSameModelWithInstalledGeometryIsNotSolvedAsPlanarBeforeTheCoupledSolver(double radians)
    {
        // This proves only that the installed mode is never solved by the planar kernel; the coupled y rigid-body
        // mode itself is proved by the Etappe-0 reference oracle.
        var beam = PinnedAndZSpring(new SegmentBending.InstalledGeometry(SectionInstallation.FromRadians(radians)));
        var exception = Assert.Throws<BeamSolverException>(() => new EulerBernoulliBeamSolver().Solve(beam));
        Assert.Equal(SolverErrorCode.InvalidModel, exception.Code);
        Assert.Empty(exception.ValidationErrors);
        Assert.Null(exception.InnerException);
    }
}
