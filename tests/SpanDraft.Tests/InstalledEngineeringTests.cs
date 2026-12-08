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
using SpanDraft.Solver.Kernel;
using Xunit;
using static SpanDraft.Tests.SolverTestSupport;

namespace SpanDraft.Tests;

/// <summary>
/// The engineering assessment of solved installed beams. Bounds, safety factors and the governing segment are checked
/// exactly; relative accuracies apply only to double-evaluated analytical formulas and to the native planar path.
/// </summary>
public sealed class InstalledEngineeringTests
{
    private static Material Steel(double strengthMegapascals = 235) => new("Steel", Pressure.FromMegapascals(210000),
        Pressure.FromMegapascals(strengthMegapascals), MaterialStrengthType.Re);

    private static readonly RectangleSectionGeometry Bar = new(M(0.04), M(0.08));
    private static readonly TSectionGeometry Tee = new(M(0.08), M(0.06), M(0.01), M(0.012), M(0));

    private static BeamSegment Segment(double start, double end, IGeometricSectionDefinition section, double radians,
        Material? material = null) => new(M(start), M(end), material ?? Steel(), section,
        new SegmentBending.InstalledGeometry(SectionInstallation.FromRadians(radians)));

    private static BeamModel Cantilever(double length, IGeometricSectionDefinition section, double radians,
        params BeamLoad[] loads) => new(M(length), [Segment(0, length, section, radians)],
        [SupportAt(0, SupportType.Fixed)], loads);

    private static BeamSolution Solved(BeamModel beam) => new EulerBernoulliBeamSolver().Solve(beam);

    private static BeamEngineeringResult Assess(BeamModel beam) => BeamEngineeringAnalysis.Analyze(Solved(beam));

    // Exact statements that hold for every installed assessment.
    private static void CheckConservative(BeamSolution solution, BeamEngineeringResult result)
    {
        var ratios = new List<(double Strength, double Upper)>();
        foreach (BeamSegmentAssessment assessment in result.SegmentAssessments)
        {
            InstalledSegmentStress stress = Assert.IsType<InstalledSegmentStress>(assessment.InstalledStress);
            double strength = solution.Beam.Segments[assessment.SegmentIndex].Material.YieldStrength.Pascals;
            double upper = stress.MagnitudeUpperBound.Pascals;
            Assert.Equal(Math.Max(0, Math.Max(stress.MaximumTensileStress.UpperBound.Pascals,
                -stress.MinimumCompressiveStress.LowerBound.Pascals)), upper);
            Assert.Equal(Math.Max(0, Math.Max(stress.MaximumTensileStress.LowerBound.Pascals,
                -stress.MinimumCompressiveStress.UpperBound.Pascals)), stress.MagnitudeLowerBound.Pascals);
            Assert.Equal(upper, assessment.MaximumBendingStress.Pascals);
            if (upper == 0)
                Assert.Equal(double.PositiveInfinity, assessment.SafetyFactor);
            else
                Assert.Equal(InstalledAssessmentArithmeticTests.OracleFloor(strength, upper), assessment.SafetyFactor);
            ratios.Add((strength, upper));
        }
        int governing = Enumerable.Range(0, ratios.Count)
            .OrderBy(i => ratios[i].Upper == 0)
            .ThenBy(i => ratios[i].Upper == 0 ? Q.Zero
                : ExactTensorOracle.Exact(ratios[i].Strength) / ExactTensorOracle.Exact(ratios[i].Upper))
            .First();
        Assert.Equal(governing, result.GoverningSegmentIndex);
        Assert.Equal(result.SegmentAssessments.Min(a => a.SafetyFactor), result.SafetyFactor);
    }

    private static (BeamSolution Solution, BeamEngineeringResult Result) Checked(BeamModel beam)
    {
        BeamSolution solution = Solved(beam);
        BeamEngineeringResult result = BeamEngineeringAnalysis.Analyze(solution);
        CheckConservative(solution, result);
        return (solution, result);
    }

    [Fact]
    public void RotatedRectangleMatchesTheAnalyticalSolution()
    {
        const double b = 0.04, h = 0.08, length = 1.5, p = 1000, e = 210e9, angle = 0.6;
        var (_, result) = Checked(Cantilever(length, Bar, angle, Point(length, -p)));

        double moment = p * length;
        double stress = moment * (Math.Cos(angle) * 6 / (b * h * h) + Math.Sin(angle) * 6 / (h * b * b));
        InstalledSegmentStress installed = result.GoverningSegment.InstalledStress!;
        Assert.Equal(stress, installed.MaximumTensileStress.Value.Pascals, stress * 1e-12);
        Assert.Equal(-stress, installed.MinimumCompressiveStress.Value.Pascals, stress * 1e-12);
        Assert.Equal(stress, result.MaximumBendingStress.Pascals, stress * 1e-7);
        Assert.Equal(235e6 / stress, result.SafetyFactor, 235e6 / stress * 1e-7);
        Assert.Equal(M(0), result.BendingStressPosition);
        Assert.Equal(EvaluationSide.Right, result.BendingStressSide);

        double strong = p * Math.Cos(angle) * length * length * length / (3 * e * (b * h * h * h / 12));
        double weak = p * Math.Sin(angle) * length * length * length / (3 * e * (h * b * b * b / 12));
        double norm = Math.Sqrt(strong * strong + weak * weak);
        CertifiedResultantDisplacement displacement = result.ResultantDisplacement!;
        Assert.Equal(norm, displacement.Value.Meters, norm * 1e-12);
        Assert.Equal((M(length), (EvaluationSide?)EvaluationSide.Left), (displacement.Position, displacement.Side));
        // The historical members stay the vertical component.
        Assert.True(result.TransverseDisplacementMagnitude.Meters < displacement.LowerBound.Meters);
    }

    [Fact]
    public void SharpAngleSwapsTensionAndCompressionWithTheHalfTurn()
    {
        BeamModel Angle(double radians) => Cantilever(1, new AngleSectionGeometry(M(2), M(2), M(1), M(0)), radians,
            Couple(1, -1));
        var upright = Checked(Angle(0)).Result;
        var turned = Checked(Angle(Math.PI)).Result;
        InstalledSegmentStress a = upright.GoverningSegment.InstalledStress!, b = turned.GoverningSegment.InstalledStress!;

        Assert.Equal(54d / 35, a.MaximumTensileStress.Value.Pascals, 1e-12);
        Assert.Equal(-10d / 7, a.MinimumCompressiveStress.Value.Pascals, 1e-12);
        Assert.Equal(10d / 7, b.MaximumTensileStress.Value.Pascals, 1e-12);
        Assert.Equal(-54d / 35, b.MinimumCompressiveStress.Value.Pascals, 1e-12);
        Assert.Equal(BendingStressSense.Tensile, a.GoverningSense);
        Assert.Equal(BendingStressSense.Compressive, b.GoverningSense);
        // The double half turn is not exact, so the two certificates only have to overlap.
        Assert.True(a.MagnitudeLowerBound.Pascals <= b.MagnitudeUpperBound.Pascals &&
            b.MagnitudeLowerBound.Pascals <= a.MagnitudeUpperBound.Pascals);
        Assert.Equal(upright.SafetyFactor, turned.SafetyFactor, upright.SafetyFactor * 1e-7);
    }

    [Theory]
    [InlineData(0d, SectionAxisDesignation.Y)]
    [InlineData(Math.PI / 2, SectionAxisDesignation.Z)]
    public void DecoupledInstallationAgreesWithThePlanarAssessment(double radians, SectionAxisDesignation axis)
    {
        BeamLoad[] loads = [Point(2, -1000), Uniform(0, 2, -400)];
        var installed = Checked(Cantilever(2, Bar, radians, loads)).Result;
        BeamEngineeringResult planar = Assess(new BeamModel(M(2), [new BeamSegment(M(0), M(2), Steel(), Bar, axis)],
            [SupportAt(0, SupportType.Fixed)], loads));

        // The only allowance for the natively rounded planar values.
        const double allowance = 1e-12;
        void Within(double value, double lower, double upper) =>
            Assert.InRange(value, lower * (1 - allowance), upper * (1 + allowance));
        InstalledSegmentStress stress = installed.GoverningSegment.InstalledStress!;
        Within(planar.MaximumBendingStress.Pascals, stress.MagnitudeLowerBound.Pascals, stress.MagnitudeUpperBound.Pascals);
        Within(planar.TransverseDisplacementMagnitude.Meters, installed.ResultantDisplacement!.LowerBound.Meters,
            installed.ResultantDisplacement.UpperBound.Meters);
        Within(planar.SafetyFactor, installed.SafetyFactor,
            235e6 / stress.MagnitudeLowerBound.Pascals);
        Assert.Equal(planar.BendingStressPosition, installed.BendingStressPosition);
        Assert.Equal(planar.BendingStressSide, installed.BendingStressSide);
    }

    [Fact]
    public void TheWeakerSegmentGovernsAlthoughItsMomentAndStressAreSmaller()
    {
        var (_, result) = Checked(new BeamModel(M(2),
            [Segment(0, 1, Bar, 0.6, Steel(1000)), Segment(1, 2, Bar, 0.6, Steel(100))],
            [SupportAt(0, SupportType.Fixed)], [Point(2, -1000)]));

        Assert.Equal(1, result.GoverningSegmentIndex);
        Assert.True(result.SegmentAssessments[0].MaximumBendingStress.Pascals >
            1.9 * result.MaximumBendingStress.Pascals);
        Assert.Equal(M(0), result.CriticalBendingMoment.Position);
        Assert.Equal((M(1), (EvaluationSide?)EvaluationSide.Right),
            (result.BendingStressPosition, result.BendingStressSide));
    }

    [Fact]
    public void EachSegmentKeepsItsInwardSideAtAPointMomentOnTheBoundary()
    {
        var (_, result) = Checked(new BeamModel(M(2), [Segment(0, 1, Bar, 0.6), Segment(1, 2, Bar, 0.6)],
            [SupportAt(0, SupportType.Fixed)], [Point(2, -1000), Couple(1, 3000)]));

        for (int i = 0; i < 2; i++)
        {
            InstalledSegmentStress stress = result.SegmentAssessments[i].InstalledStress!;
            EvaluationSide side = i == 0 ? EvaluationSide.Left : EvaluationSide.Right;
            foreach (CertifiedBendingStressExtremum extremum in
                     new[] { stress.MaximumTensileStress, stress.MinimumCompressiveStress })
                Assert.Equal((M(1), (EvaluationSide?)side), (extremum.Position, extremum.Side));
        }
        // |M| is 2000 N m left of the boundary and 1000 N m right of it.
        Assert.Equal(2, result.SegmentAssessments[0].MaximumBendingStress.Pascals /
            result.SegmentAssessments[1].MaximumBendingStress.Pascals, 1e-7);
    }

    [Fact]
    public void UnloadedBeamHasProvedZeroStressAndInfiniteSafety()
    {
        var (_, result) = Checked(new BeamModel(M(2), [Segment(0, 1, Bar, 0.6), Segment(1, 2, Tee, -0.9)],
            [SupportAt(0, SupportType.Fixed)], []));

        Assert.All(result.SegmentAssessments, a => Assert.True(a.InstalledStress!.IsZeroStressProven));
        Assert.Equal(double.PositiveInfinity, result.SafetyFactor);
        Assert.Equal(0, result.GoverningSegmentIndex);
        Assert.Equal(0, result.ResultantDisplacement!.UpperBound.Meters);
    }

    [Fact]
    public void ForceOnARigidSupportIsNeverInfiniteWithoutProof()
    {
        var (_, result) = Checked(new BeamModel(M(2), [Segment(0, 2, Bar, 0.6)],
            [SupportAt(0, SupportType.Pinned), SupportAt(2, SupportType.Roller)], [Point(0, -1000)]));

        InstalledSegmentStress stress = result.GoverningSegment.InstalledStress!;
        Assert.Equal(stress.IsZeroStressProven, double.IsPositiveInfinity(result.SafetyFactor));
    }

    [Fact]
    public void CancellingLoadsKeepAFiniteSafetyDespiteAZeroNominalValue()
    {
        double large = Math.ScaleB(1, 55);
        BeamSolution solution = Solved(Cantilever(2, Bar, 0.6, Uniform(0, 2, -large), Uniform(0, 2, large),
            Linear(0, 2, -1, 1)));
        BeamEngineeringResult result;
        try
        {
            result = BeamEngineeringAnalysis.Analyze(solution);
        }
        catch (BeamSolverException refusal)
        {
            Assert.Equal(SolverErrorCode.IllConditionedSystem, refusal.Code);
            return;
        }
        CheckConservative(solution, result);
        InstalledSegmentStress stress = result.GoverningSegment.InstalledStress!;
        Assert.False(stress.IsZeroStressProven);
        Assert.True(double.IsFinite(result.SafetyFactor));
        // The analytical maximum of the net load: q = -1 + x on [0, 2] gives |M(0)| = 2/3 N m.
        double analytical = 2d / 3 * (Math.Cos(0.6) * 6 / (0.04 * 0.08 * 0.08) + Math.Sin(0.6) * 6 / (0.08 * 0.04 * 0.04));
        Assert.True(analytical <= stress.MagnitudeUpperBound.Pascals);
        Assert.True(result.SafetyFactor < 235e6 / analytical);
    }

    // Two directions, interior extremes, a release and springs.
    private static BeamModel Mixed() => new(M(3),
        [Segment(0, 1.25, Tee, 0.4, Steel(160)), Segment(1.25, 3, Bar, Math.PI / 2)],
        [
            SupportAt(0, SupportType.Fixed), SupportAt(2, SupportType.Roller),
            Support.CreateSpring(M(3), TranslationalStiffness.FromNewtonsPerMeter(50000),
                RotationalStiffness.FromNewtonMetersPerRadian(2000))
        ],
        [Point(0.75, -1500), Couple(1.25, -200), Uniform(0, 3, -250)], [new MomentRelease(M(1.5))]);

    [Fact]
    public void EveryCertificateFieldIsPreservedInSegmentOrderWithoutASecondSolve()
    {
        BeamSolution solution = Solved(Mixed());
        ResultantMaximum resultant = solution.FindInstalledResultantMaximum()!;
        var certificates = solution.FindInstalledBendingStress()!.Value;
        var entries = InstalledSolverDiagnostics.PathEntries;
        BeamEngineeringResult result = BeamEngineeringAnalysis.Analyze(solution);
        Assert.Equal(entries, InstalledSolverDiagnostics.PathEntries);
        CheckConservative(solution, result);

        static EvaluationSide? Side(FieldSide side) => side == FieldSide.Interior ? null
            : side == FieldSide.Left ? EvaluationSide.Left : EvaluationSide.Right;
        CertifiedResultantDisplacement d = result.ResultantDisplacement!;
        Assert.Equal((resultant.Position, Side(resultant.Side), resultant.Value, resultant.LowerBound,
                resultant.UpperBound, resultant.AbsoluteErrorBound),
            (d.Position.Meters, d.Side, d.Value.Meters, d.LowerBound.Meters, d.UpperBound.Meters,
                d.AbsoluteErrorBound.Meters));

        Assert.Equal([0, 1], result.SegmentAssessments.Select(a => a.SegmentIndex));
        for (int i = 0; i < certificates.Length; i++)
        {
            InstalledSegmentStress stress = result.SegmentAssessments[i].InstalledStress!;
            foreach (var (expected, actual) in new[]
                     {
                         (certificates[i].MaximumTensileStress, stress.MaximumTensileStress),
                         (certificates[i].MinimumCompressiveStress, stress.MinimumCompressiveStress)
                     })
            {
                Assert.Equal((expected.Position, Side(expected.Side), expected.Value, expected.LowerBound,
                        expected.UpperBound, expected.AbsoluteErrorBound),
                    (actual.Position.Meters, actual.Side, actual.Value.Pascals, actual.LowerBound.Pascals,
                        actual.UpperBound.Pascals, actual.AbsoluteErrorBound.Pascals));
                Assert.Equal(expected.Fiber, actual.Fiber!.Descriptor);
                Assert.Equal((expected.Fiber.Element, expected.Fiber.IsRadial),
                    (actual.Fiber!.ElementIndex, actual.Fiber.IsRadial));
            }
        }
        Assert.Throws<NotSupportedException>(() =>
            ((IList<BeamSegmentAssessment>)result.SegmentAssessments).Clear());
        foreach (Type type in new[]
                 {
                     typeof(CertifiedResultantDisplacement), typeof(CertifiedBendingStressExtremum),
                     typeof(BendingStressFiber), typeof(InstalledSegmentStress), typeof(BeamSegmentAssessment)
                 })
        {
            Assert.True(type.IsSealed);
            Assert.Empty(type.GetConstructors());
            Assert.All(type.GetProperties(), property => Assert.Null(property.SetMethod));
        }
    }

    [Fact]
    public void HistoricalMembersStayVerticalAndDoNotLocateTheCombinedStress()
    {
        // A tee under uniform load between two clamps: |My| peaks at the ends, the largest tension lies at midspan.
        var (solution, result) = Checked(new BeamModel(M(2), [Segment(0, 2, Tee, 0)],
            [SupportAt(0, SupportType.Fixed), SupportAt(2, SupportType.Fixed)], [Uniform(0, 2, -1000)]));

        BeamSegmentAssessment only = Assert.Single(result.SegmentAssessments);
        Assert.Equal(M(0), only.CriticalBendingMoment.Position);
        Assert.Equal(1, only.InstalledStress!.MaximumTensileStress.Position.Meters, 1e-9);
        Assert.Equal(BeamEngineeringAnalysis.SelectMaximumAbsolute(solution.Extrema.MinimumTransverseDisplacement,
            solution.Extrema.MaximumTransverseDisplacement, v => v.Meters), result.CriticalTransverseDisplacement);
        Assert.Equal(BeamEngineeringAnalysis.SelectMaximumAbsolute(solution.Extrema.MinimumBendingMoment,
            solution.Extrema.MaximumBendingMoment, v => v.NewtonMeters), result.CriticalBendingMoment);
        Assert.Equal(only.InstalledStress.GoverningWitness.Position, result.BendingStressPosition);
        Assert.Equal(only.InstalledStress.GoverningWitness.Side, result.BendingStressSide);
    }

    [Fact]
    public void PlanarResultsCarryNoInstalledState()
    {
        BeamEngineeringResult result = Assess(SolverTestSupport.Cantilever(Point(L, -1000)));
        Assert.Null(result.ResultantDisplacement);
        Assert.All(result.SegmentAssessments, a => Assert.Null(a.InstalledStress));
    }
}
