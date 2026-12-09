using SpanDraft.Analysis;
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
using System.Numerics;
using static SpanDraft.Tests.ExactTensorOracle;

namespace SpanDraft.Tests;

/// <summary>
/// The internal facade bridge to the resultant displacement of a solved beam; its numerical contract is verified in
/// SpanDraft.Numerics.Tests.
/// </summary>
public sealed class InstalledResultantBridgeTests
{
    private static Length M(double meters) => Length.FromMeters(meters);

    private static void CheckStressAndSafety(BeamEngineeringResult result, Q reference)
    {
        var stress = result.MaximumStressSegment.InstalledStress!;
        Q lower = Exact(stress.MagnitudeLowerBound.Pascals);
        Q upper = Exact(stress.MagnitudeUpperBound.Pascals);
        Assert.True(lower.CompareTo(reference) <= 0 && reference.CompareTo(upper) <= 0);
        var tension = stress.MaximumTensileStress;
        var compression = stress.MinimumCompressiveStress;
        Assert.True(Exact(tension.LowerBound.Pascals).CompareTo(reference) <= 0 &&
            reference.CompareTo(Exact(tension.UpperBound.Pascals)) <= 0);
        Assert.True(Exact(compression.LowerBound.Pascals).CompareTo(-reference) <= 0 &&
            (-reference).CompareTo(Exact(compression.UpperBound.Pascals)) <= 0);
        Q safety = Exact(result.SafetyFactor);
        Q strength = new(235_000_000, 1);
        Q tau = new(1, 100_000_000);
        Assert.True(safety.Sign > 0);
        Assert.True((safety * upper).CompareTo(strength) <= 0);
        Assert.True((safety * lower).CompareTo((new Q(1, 1) - tau) * strength) >= 0);
        // A factor doubled from the published value must fail the conservative bound.
        Assert.True((safety * new Q(2, 1) * upper).CompareTo(strength) > 0);
    }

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

    [Theory]
    [InlineData(10)]
    [InlineData(20)]
    [InlineData(30)]
    [InlineData(40)]
    [InlineData(52)]
    public void NearZeroFamiliesPreserveAnalyticalCertificatesAndStressGate(int exponent)
    {
        double d = Math.ScaleB(1, -exponent);
        var material = new Material("Test", Pressure.FromPascals(Math.ScaleB(1, 37)),
            Pressure.FromPascals(235e6), MaterialStrengthType.Re);
        var section = new ManualSectionDefinition(Area.FromSquareMeters(.002),
            new ManualSectionAxis(SectionAxisDesignation.Y, SecondMomentOfArea.FromMetersToTheFourth(Math.ScaleB(1, -24)),
                SectionModulus.FromCubicMeters(Math.ScaleB(1, -20))));
        Support Rotation(double x, double k) => Support.CreateSpring(M(x), null,
            RotationalStiffness.FromNewtonMetersPerRadian(k), rigidTranslation: true);
        Support Translation(double x) => Support.CreateSpring(M(x),
            TranslationalStiffness.FromNewtonsPerMeter(Math.ScaleB(1, 20)), null);
        var segment = new BeamSegment(default, M(2), material, section, SectionAxisDesignation.Y);
        var shearBeam = new BeamModel(BeamMechanics.GlobalBending, M(2), [segment],
            [Rotation(0, 8192), Rotation(2, 8192 * (1 + d))],
            [new PointMoment(M(0), Moment.FromNewtonMeters(-16)), new PointMoment(M(2), Moment.FromNewtonMeters(16))]);
        var outcome = BeamAnalysis.Analyze(shearBeam, allowInstalledGeometry: true);
        Assert.True(outcome.IsSuccess, outcome.Failure?.TechnicalMessage);
        var result = outcome.Result!;
        var v = result.Engineering.Resultants!.ShearForce;
        var exact = CandidateFraction.Units(24, 0) * CandidateFraction.From(d) /
            (CandidateFraction.Units(8, 0) + CandidateFraction.Units(3, 0) * CandidateFraction.From(d));
        Assert.True(CandidateFraction.Compare(CandidateFraction.From(v.LowerBound.Newtons), exact) <= 0);
        Assert.True(CandidateFraction.Compare(exact, CandidateFraction.From(v.UpperBound.Newtons)) <= 0);
        var field = result.Solution.EvaluateAt(v.Position, v.Side ?? EvaluationSide.Left);
        Assert.Equal(Math.Abs(field.ShearForceZ!.Value.Newtons), v.Value.Newtons);
        Assert.True(v.Value.Newtons > 0);
        var scale = CandidateFraction.Units(16, 0);
        Assert.True(EngineeringAccuracy.RelativeMaximum(v.Value.Newtons, v.LowerBound.Newtons, v.UpperBound.Newtons) ||
            EngineeringAccuracy.MixedMaximum(v.Value.Newtons, v.LowerBound.Newtons, v.UpperBound.Newtons, scale));
        var maxima = result.Engineering.Resultants!;
        var m = maxima.BendingMoment;
        var exactMoment = CandidateFraction.Units(8, 0) +
            CandidateFraction.Units(8, 0) * CandidateFraction.From(d) /
            (CandidateFraction.Units(8, 0) + CandidateFraction.Units(3, 0) * CandidateFraction.From(d));
        Assert.True(CandidateFraction.Compare(CandidateFraction.From(m.LowerBound.NewtonMeters), exactMoment) <= 0);
        Assert.True(CandidateFraction.Compare(exactMoment, CandidateFraction.From(m.UpperBound.NewtonMeters)) <= 0);
        Assert.Equal(Math.Abs(result.Solution.EvaluateAt(m.Position, m.Side ?? EvaluationSide.Left).BendingMomentY!.Value.NewtonMeters),
            m.Value.NewtonMeters);
        var w = maxima.Displacement;
        Assert.Equal(Math.Abs(result.Solution.EvaluateAt(w.Position, w.Side ?? EvaluationSide.Left).DisplacementZ!.Value.Meters),
            w.Value.Meters);
        Assert.True(EngineeringAccuracy.RelativeMaximum(m.Value.NewtonMeters, m.LowerBound.NewtonMeters, m.UpperBound.NewtonMeters) ||
            EngineeringAccuracy.MixedMaximum(m.Value.NewtonMeters, m.LowerBound.NewtonMeters, m.UpperBound.NewtonMeters,
                CandidateFraction.Units(32, 0)));
        Assert.True(EngineeringAccuracy.RelativeMaximum(w.Value.Meters, w.LowerBound.Meters, w.UpperBound.Meters) ||
            EngineeringAccuracy.MixedMaximum(w.Value.Meters, w.LowerBound.Meters, w.UpperBound.Meters,
                CandidateFraction.Units(1, -6)));
        Q exactDelta = new(BigInteger.One, BigInteger.One << exponent);
        Q exactStress = (new Q(8, 1) + new Q(8, 1) * exactDelta /
            (new Q(8, 1) + new Q(3, 1) * exactDelta)) * new Q(1 << 20, 1);
        CheckStressAndSafety(result.Engineering, exactStress);

        var momentBeam = new BeamModel(BeamMechanics.GlobalBending, M(2), [segment],
            [Translation(0), Translation(1), Translation(2)],
            [new PointForce(M(0), Force.FromNewtons(-1024)), new PointForce(M(1), Force.FromNewtons(-2048)),
                new PointForce(M(2), Force.FromNewtons(-3072 + 2048 * d))]);
        var moment = BeamAnalysis.Analyze(momentBeam, allowInstalledGeometry: true);
        Assert.Equal(exponent <= 20, moment.IsSuccess);
        if (!moment.IsSuccess) Assert.Equal(BeamAnalysisFailureCode.IllConditionedSystem, moment.Failure!.Code);
        else
        {
            CheckStressAndSafety(moment.Result!.Engineering,
                new Q(3 * (BigInteger.One << 30), 137 * (BigInteger.One << exponent)));
            var solution = moment.Result!.Solution;
            var resultants = moment.Result.Engineering.Resultants!;
            var reference = CandidateFraction.Quotient(3, 137, 10 - exponent);
            var shear = resultants.ShearForce;
            var bending = resultants.BendingMoment;
            Assert.True(CandidateFraction.Compare(CandidateFraction.From(shear.LowerBound.Newtons), reference) <= 0);
            Assert.True(CandidateFraction.Compare(reference, CandidateFraction.From(shear.UpperBound.Newtons)) <= 0);
            Assert.True(CandidateFraction.Compare(CandidateFraction.From(bending.LowerBound.NewtonMeters), reference) <= 0);
            Assert.True(CandidateFraction.Compare(reference, CandidateFraction.From(bending.UpperBound.NewtonMeters)) <= 0);
            Assert.Equal(Math.Abs(solution.EvaluateAt(shear.Position, shear.Side ?? EvaluationSide.Left).ShearForceZ!.Value.Newtons),
                shear.Value.Newtons);
            Assert.Equal(Math.Abs(solution.EvaluateAt(bending.Position, bending.Side ?? EvaluationSide.Left).BendingMomentY!.Value.NewtonMeters),
                bending.Value.NewtonMeters);
            var displacement = resultants.Displacement;
            Assert.Equal(Math.Abs(solution.EvaluateAt(displacement.Position, displacement.Side ?? EvaluationSide.Left).DisplacementZ!.Value.Meters),
                displacement.Value.Meters);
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
