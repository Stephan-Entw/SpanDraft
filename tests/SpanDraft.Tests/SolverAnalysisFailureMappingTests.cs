using SpanDraft.Analysis;
using SpanDraft.Core.Beams;
using SpanDraft.Core.Loads;
using SpanDraft.Core.Materials;
using SpanDraft.Core.Releases;
using SpanDraft.Core.Sections;
using SpanDraft.Core.Supports;
using SpanDraft.Core.Units;
using Xunit;
using static SpanDraft.Tests.SolverTestSupport;

namespace SpanDraft.Tests;

/// <summary>
/// Analysis translates every solver rejection into the failure code of its cause. The numerical rejections
/// themselves are verified in the Numerics module; the builders below reproduce its beam constellations.
/// </summary>
public sealed class SolverAnalysisFailureMappingTests
{
    // Builders copied from SolverFailureTests, SolverMomentReleaseTests and SolverSpringAnalyticalTests.
    private static BeamModel Extreme(double modulus, double area, double inertia, BeamLoad? load = null,
        IEnumerable<Support>? supports = null) =>
        Beam(supports ?? [SupportAt(0, SupportType.Fixed)], load is null ? [] : [load], material:
            new Material("Extreme", Pressure.FromPascals(modulus), Pressure.FromPascals(1), MaterialStrengthType.Re), section:
            new CustomSection(Area.FromSquareMeters(area), SecondMomentOfArea.FromMetersToTheFourth(inertia),
                SectionModulus.FromCubicMeters(1)));

    private static Material Steel() => new("Test steel", Pressure.FromPascals(E), Pressure.FromMegapascals(235), MaterialStrengthType.Re);
    private static Section Rectangle() => new RectangleSection(Length.FromMillimeters(40), Length.FromMillimeters(80));

    private static BeamModel Released(double length, IEnumerable<Support> supports, IEnumerable<BeamLoad> loads,
        params double[] releases) =>
        new(M(length), [new BeamSegment(default, M(length), Steel(), Rectangle(), SectionAxisDesignation.Y)], supports, loads,
            releases.Select(x => new MomentRelease(M(x))));

    private static Support Pin(double x) => SupportAt(x, SupportType.Pinned);
    private static Support Roller(double x) => SupportAt(x, SupportType.Roller);
    private static Support Clamp(double x) => SupportAt(x, SupportType.Fixed);

    private static Support Spring(double x, double k) =>
        Support.CreateSpring(M(x), TranslationalStiffness.FromNewtonsPerMeter(k), null);

    [Fact]
    public void AnalysisReturnsEveryExpectedSolverRejectionAsAFailure()
    {
        foreach (var (beam, code) in new[]
        {
            (Beam(supports: []), BeamAnalysisFailureCode.InvalidModel),
            (Beam([SupportAt(1, SupportType.Pinned)]), BeamAnalysisFailureCode.UnstableModel),
            (Beam([SupportAt(1, SupportType.Pinned), SupportAt(1 + Math.ScaleB(1, -28), SupportType.Roller)],
                [Uniform(0.25, 1.75, 3)]), BeamAnalysisFailureCode.IllConditionedSystem),
            (Extreme(1e300, 1, 1e100), BeamAnalysisFailureCode.NumericalFailure)
        })
        {
            BeamAnalysisOutcome outcome = BeamAnalysis.Analyze(beam);
            Assert.Null(outcome.Result);
            Assert.Equal(code, outcome.Failure!.Code);
        }
    }

    [Fact]
    public void AnalysisReturnsTheReleaseRejectionsAsFailures()
    {
        BeamAnalysisOutcome unstable = BeamAnalysis.Analyze(Released(2, [Clamp(0)], [Point(1.9, -1)], 1));
        BeamAnalysisOutcome invalid = BeamAnalysis.Analyze(Released(2, [Pin(0), Roller(2)], [], 0));
        Assert.Equal(BeamAnalysisFailureCode.UnstableModel, Assert.IsType<BeamAnalysisFailure>(unstable.Failure).Code);
        Assert.Equal(BeamAnalysisFailureCode.InvalidModel, Assert.IsType<BeamAnalysisFailure>(invalid.Failure).Code);
    }

    [Fact]
    public void AnalysisReturnsTheSpringRejectionsAsFailures()
    {
        foreach (var (beam, code) in new[]
        {
            (Beam([Spring(1, 1e5)]), BeamAnalysisFailureCode.UnstableModel),
            (Beam([SupportAt(1, SupportType.Fixed), Spring(1, 1e5)]), BeamAnalysisFailureCode.InvalidModel),
            (Beam([SupportAt(0, SupportType.Pinned), Spring(L, 1e-300)], [Point(1, -1000)]), BeamAnalysisFailureCode.NumericalFailure)
        })
        {
            BeamAnalysisOutcome outcome = BeamAnalysis.Analyze(beam);
            Assert.Null(outcome.Result);
            Assert.Equal(code, outcome.Failure!.Code);
        }
    }
}
