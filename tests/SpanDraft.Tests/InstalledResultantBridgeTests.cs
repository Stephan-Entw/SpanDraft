using SpanDraft.Core.Beams;
using SpanDraft.Core.Loads;
using SpanDraft.Core.Materials;
using SpanDraft.Core.Sections;
using SpanDraft.Core.Sections.Parametric;
using SpanDraft.Core.Supports;
using SpanDraft.Core.Units;
using SpanDraft.Engineering;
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
        Assert.Null(BeamEngineeringAnalysis.Analyze(planar).Resultants);
    }

    private static void NearestNorm(double value, double y, double z)
    {
        CandidateFraction norm2 = CandidateFraction.From(y) * CandidateFraction.From(y) + CandidateFraction.From(z) * CandidateFraction.From(z);
        if (value == 0) { Assert.True(norm2.IsZero); return; }
        CandidateFraction lower = (CandidateFraction.From(Math.BitDecrement(value)) + CandidateFraction.From(value)) / 2;
        CandidateFraction upper = (CandidateFraction.From(Math.BitIncrement(value)) + CandidateFraction.From(value)) / 2;
        int low = CandidateFraction.Compare(norm2, lower * lower), high = CandidateFraction.Compare(norm2, upper * upper);
        Assert.True(low >= 0 && high <= 0);
        if (low == 0 || high == 0) Assert.Equal(0UL, BitConverter.DoubleToUInt64Bits(value) & 1UL);
    }

    [Fact]
    public void EngineeringAggregatePublishesEachWitnessAndPreservesStress()
    {
        BeamSolution solution = Solve(new SegmentBending.InstalledGeometry(SectionInstallation.FromRadians(0.6)));
        BeamEngineeringResult result = BeamEngineeringAnalysis.Analyze(solution);
        CertifiedResultantMaxima maxima = Assert.IsType<CertifiedResultantMaxima>(result.Resultants);
        Assert.Same(maxima.Displacement, result.ResultantDisplacement);
        BeamSectionResult w = solution.EvaluateAt(maxima.Displacement.Position, maxima.Displacement.Side ?? EvaluationSide.Left);
        BeamSectionResult v = solution.EvaluateAt(maxima.ShearForce.Position, maxima.ShearForce.Side ?? EvaluationSide.Left);
        BeamSectionResult m = solution.EvaluateAt(maxima.BendingMoment.Position, maxima.BendingMoment.Side ?? EvaluationSide.Left);
        NearestNorm(maxima.Displacement.Value.Meters, w.DisplacementY!.Value.Meters, w.DisplacementZ!.Value.Meters);
        NearestNorm(maxima.ShearForce.Value.Newtons, v.ShearForceY!.Value.Newtons, v.ShearForceZ!.Value.Newtons);
        NearestNorm(maxima.BendingMoment.Value.NewtonMeters, m.BendingMomentZ!.Value.NewtonMeters, m.BendingMomentY!.Value.NewtonMeters);
        var stress = result.MaximumStressSegment.InstalledStress!;
        Assert.Equal(Math.Abs(stress.GoverningWitness.Value.Pascals), result.MaximumBendingStress.Pascals);
        Assert.Equal(InstalledAssessmentArithmeticTests.OracleFloor(235e6, stress.MagnitudeUpperBound.Pascals), result.SafetyFactor);
    }

    [Fact]
    public void ManualCompatibleBeamPublishesTheAggregate()
    {
        var material = new Material("Test", Pressure.FromPascals(1), Pressure.FromPascals(100), MaterialStrengthType.Re);
        var section = new ManualSectionDefinition(Area.FromSquareMeters(1), new ManualSectionAxis(SectionAxisDesignation.Y,
            SecondMomentOfArea.FromMetersToTheFourth(1), SectionModulus.FromCubicMeters(1)));
        var beam = new BeamModel(BeamMechanics.GlobalBending, M(1),
            [new BeamSegment(default, M(1), material, section, SectionAxisDesignation.Y)],
            [new Support(default, SupportType.Fixed)], [new PointForce(M(1), Force.FromNewtons(-3))]);
        BeamSolution solution = new EulerBernoulliBeamSolver().Solve(beam);
        var result = BeamEngineeringAnalysis.Analyze(solution);
        var maxima = Assert.IsType<CertifiedResultantMaxima>(result.Resultants);
        Assert.Same(maxima.Displacement, result.ResultantDisplacement);
        Assert.Equal(3, maxima.ShearForce.Value.Newtons);
        Assert.Equal(3, maxima.BendingMoment.Value.NewtonMeters);
        Assert.Equal(1, maxima.Displacement.Value.Meters);
    }

    [Theory]
    [InlineData(1, 2, 0, 1, 0.5)]
    [InlineData(2, 2, 3d / 11, 12d / 11, 0)]
    [InlineData(2, 3, 0, 1, 0.5)]
    public void EndRotationalSpringsProduceAccurateEngineeringResult(double rightSpring, double rightMoment, double shear, double moment,
        double displacement)
    {
        var material = new Material("Test", Pressure.FromPascals(1), Pressure.FromPascals(100), MaterialStrengthType.Re);
        var section = new ManualSectionDefinition(Area.FromSquareMeters(1), new ManualSectionAxis(SectionAxisDesignation.Y,
            SecondMomentOfArea.FromMetersToTheFourth(1), SectionModulus.FromCubicMeters(1)));
        Support End(double x, double k) => Support.CreateSpring(M(x), null,
            RotationalStiffness.FromNewtonMetersPerRadian(k), rigidTranslation: true);
        var beam = new BeamModel(BeamMechanics.GlobalBending, M(2),
            [new BeamSegment(default, M(2), material, section, SectionAxisDesignation.Y)],
            [End(0, 1), End(2, rightSpring)],
            [new PointMoment(M(0), Moment.FromNewtonMeters(-2)), new PointMoment(M(2), Moment.FromNewtonMeters(rightMoment))]);
        BeamEngineeringResult result = BeamEngineeringAnalysis.Analyze(new EulerBernoulliBeamSolver().Solve(beam));
        Assert.Equal(shear, result.Resultants!.ShearForce.Value.Newtons, 1e-12);
        Assert.Equal(moment, result.Resultants.BendingMoment.Value.NewtonMeters, 1e-12);
        if (shear == 0)
        {
            Assert.Equal(0, result.Resultants.ShearForce.UpperBound.Newtons);
            Assert.Equal(displacement, result.TransverseDisplacementMagnitude.Meters, 1e-12);
            Assert.True(result.SafetyFactor > 0);
        }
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
