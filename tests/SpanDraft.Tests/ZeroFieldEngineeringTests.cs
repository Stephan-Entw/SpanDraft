using SpanDraft.Core.Beams;
using SpanDraft.Core.Loads;
using SpanDraft.Core.Materials;
using SpanDraft.Core.Releases;
using SpanDraft.Core.Sections;
using SpanDraft.Core.Sections.Parametric;
using SpanDraft.Core.Supports;
using SpanDraft.Core.Units;
using SpanDraft.Engineering;
using SpanDraft.Solver;
using Xunit;
using static System.BitConverter;

namespace SpanDraft.Tests;

public sealed class ZeroFieldEngineeringTests
{
    private static Length M(double x) => Length.FromMeters(x);
    private static Support Spring(double x, double k = 1, double? phi = null) => Support.CreateSpring(M(x),
        TranslationalStiffness.FromNewtonsPerMeter(k), phi is double p ? RotationalStiffness.FromNewtonMetersPerRadian(p) : null);
    private static PointForce F(double x, double f) => new(M(x), Force.FromNewtons(f));
    private static void ExactZero(double x) => Assert.Equal(0UL, DoubleToUInt64Bits(x));

    // One meaningful model for each path, not a Cartesian product of fixtures.
    [Theory]
    [InlineData("manual translation", 1)]
    [InlineData("scalar rotation", 3)]
    [InlineData("coupled hinge", 4)]
    public void NoCurvatureDoesNotMeanNoDisplacement(string name, double maximum)
    {
        var mat = new Material("Test", Pressure.FromPascals(1), Pressure.FromPascals(100), MaterialStrengthType.Re);
        var manual = new ManualSectionDefinition(Area.FromSquareMeters(1), new ManualSectionAxis(SectionAxisDesignation.Y,
            SecondMomentOfArea.FromMetersToTheFourth(1), SectionModulus.FromCubicMeters(1)));
        var rectangle = new RectangleSectionGeometry(M(1), M(2));
        var segment = name == "manual translation" ? new BeamSegment(default, M(2), mat, manual, SectionAxisDesignation.Y)
            : new BeamSegment(default, M(2), mat, rectangle, new SegmentBending.InstalledGeometry(
                SectionInstallation.FromRadians(name == "scalar rotation" ? 0 : 0.6)));
        Support[] supports = name switch
        {
            "manual translation" => [Spring(0), Spring(2)],
            "scalar rotation" => [Spring(0, phi: 1)],
            _ => [Spring(0), Spring(1), Spring(2)]
        };
        BeamLoad[] loads = name switch
        {
            "manual translation" => [F(0, -1), F(2, -1)],
            "scalar rotation" => [F(0, -1), new PointMoment(default, Moment.FromNewtonMeters(2))],
            _ => [F(0, -1), F(1, -2), F(2, -4)]
        };
        var beam = new BeamModel(BeamMechanics.GlobalBending, M(2), [segment], supports, loads,
            name == "coupled hinge" ? [new MomentRelease(M(1))] : []);
        BeamSolution solution = new EulerBernoulliBeamSolver().Solve(beam);
        BeamEngineeringResult r = BeamEngineeringAnalysis.Analyze(solution);
        Assert.Equal(maximum, r.TransverseDisplacementMagnitude.Meters, maximum * 1e-10);
        var maxima = r.Resultants!;
        ExactZero(maxima.BendingMoment.Value.NewtonMeters); ExactZero(maxima.BendingMoment.UpperBound.NewtonMeters);
        ExactZero(maxima.ShearForce.Value.Newtons); ExactZero(maxima.ShearForce.UpperBound.Newtons);
        ExactZero(r.MaximumBendingStress.Pascals);
        Assert.True(r.MaximumStressSegment.InstalledStress!.IsZeroStressProven);
        Assert.Equal(double.PositiveInfinity, r.SafetyFactor);
        foreach (BeamNodeResult node in solution.Nodes.Where(n => n.ReactionForceZ.HasValue))
        {
            double expectedForce = name == "coupled hinge" ? node.Position.Meters switch { 0 => 1, 1 => 2, _ => 4 } : 1;
            Assert.Equal(expectedForce, node.ReactionForceZ!.Value.Newtons);
        }
        if (name == "scalar rotation")
            Assert.Equal(-2, solution.Nodes[0].ReactionMomentY!.Value.NewtonMeters);
        if (name == "coupled hinge")
        {
            BeamNodeResult hinge = solution.Nodes.Single(n => n.Position.Meters == 1);
            Assert.Equal(-1, hinge.SlopeLeftZ!.Value, 1e-10);
            Assert.Equal(-2, hinge.SlopeZ!.Value, 1e-10);
        }
        foreach ((double x, EvaluationSide side) in new[] { (0d, EvaluationSide.Right), (0.5, EvaluationSide.Right),
            (1d, EvaluationSide.Left), (1d, EvaluationSide.Right), (1.5, EvaluationSide.Left), (2d, EvaluationSide.Left) })
        {
            var field = solution.EvaluateAt(M(x), side);
            ExactZero(field.BendingMomentY!.Value.NewtonMeters); ExactZero(field.BendingMomentZ!.Value.NewtonMeters);
            ExactZero(field.ShearForceY!.Value.Newtons); ExactZero(field.ShearForceZ!.Value.Newtons);
            double expected = name switch { "manual translation" => -1, "scalar rotation" => -1 + 2*x,
                _ => x <= 1 ? -1-x : -2-2*(x-1) };
            Assert.Equal(expected, field.DisplacementZ!.Value.Meters, 1e-10);
        }
    }
}
