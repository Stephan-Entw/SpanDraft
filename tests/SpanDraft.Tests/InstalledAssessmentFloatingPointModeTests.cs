using SpanDraft.Analysis;
using SpanDraft.Core.Beams;
using SpanDraft.Core.Loads;
using SpanDraft.Core.Materials;
using SpanDraft.Core.Sections;
using SpanDraft.Core.Supports;
using SpanDraft.Core.Units;
using SpanDraft.Engineering;
using Xunit;
using static System.BitConverter;

namespace SpanDraft.Tests;

[CollectionDefinition(nameof(FloatingPointModeCollection), DisableParallelization = true)]
public sealed class FloatingPointModeCollection;

/// <summary>
/// The conservative safety factor through the complete analysis under altered floating-point modes (docs/TESTING.md,
/// "Managed floating-point modes"): a cantilever of one manual section with L = E = I = 1, fixed at x = 0, with a tip
/// force. Inputs are formed and the path is warmed up in gradual mode; the assertions run after the scope.
/// </summary>
[Collection(nameof(FloatingPointModeCollection))]
public sealed class InstalledAssessmentFloatingPointModeTests
{
    public static TheoryData<FloatingPointMode, string> Cases
    {
        get
        {
            var data = new TheoryData<FloatingPointMode, string>();
            foreach (FloatingPointMode mode in FloatingPointControl.Modes)
                foreach (string name in new[] { "underflowing stress", "subnormal factor", "zero factor" })
                    data.Add(mode, name);
            return data;
        }
    }

    private static BeamModel Cantilever(double w, double force, double strength) => new(BeamMechanics.GlobalBending,
        Length.FromMeters(1),
        [
            new BeamSegment(default, Length.FromMeters(1),
                new Material("Test", Pressure.FromPascals(1), Pressure.FromPascals(strength), MaterialStrengthType.Re),
                new ManualSectionDefinition(Area.FromSquareMeters(1), new ManualSectionAxis(SectionAxisDesignation.Y,
                    SecondMomentOfArea.FromMetersToTheFourth(1), SectionModulus.FromCubicMeters(w))),
                SectionAxisDesignation.Y)
        ],
        [new Support(default, SupportType.Fixed)],
        [new PointForce(Length.FromMeters(1), Force.FromNewtons(force))]);

    [Theory]
    [MemberData(nameof(Cases))]
    public void SafetyFactorIsTheExactFloorInEveryMode(FloatingPointMode mode, string name)
    {
        if (!FloatingPointControl.IsAvailable)
        {
            if (!FloatingPointControl.IsRequiredPlatform)
                Assert.Skip($"Not a required E8 platform: {FloatingPointControl.Environment}.");
            Assert.Fail($"The native helper {FloatingPointControl.HelperName} is missing on {FloatingPointControl.Environment}.");
        }
        double normal = Math.ScaleB(1, -1022);
        BeamModel beam = name switch
        {
            "underflowing stress" => Cantilever(double.MaxValue, -1e-30, 235e6),
            "subnormal factor" => Cantilever(1, -4, normal),
            _ => Cantilever(1, -Math.ScaleB(1, 54), normal)
        };
        Assert.True(BeamAnalysis.Analyze(beam, allowInstalledGeometry: true).IsSuccess);

        BeamAnalysisOutcome outcome;
        using (var scope = new FloatingPointModeScope(mode))
        {
            outcome = BeamAnalysis.Analyze(beam, allowInstalledGeometry: true);
            scope.VerifyActive("after the analysis");
        }

        Assert.True(outcome.IsSuccess, outcome.Failure?.TechnicalMessage);
        BeamEngineeringResult engineering = outcome.Result!.Engineering;
        BeamSegmentAssessment segment = Assert.Single(engineering.SegmentAssessments);
        double strength = beam.Segments[0].Material.YieldStrength.Pascals;
        double upper = segment.InstalledStress!.MagnitudeUpperBound.Pascals;
        ulong safety = DoubleToUInt64Bits(segment.SafetyFactor);
        Assert.NotEqual(0UL, DoubleToUInt64Bits(upper));
        Assert.Equal(DoubleToUInt64Bits(InstalledAssessmentArithmeticTests.OracleFloor(strength, upper)), safety);
        Assert.Equal(safety, DoubleToUInt64Bits(engineering.SafetyFactor));
        switch (name)
        {
            case "underflowing stress":
                Assert.True(double.IsFinite(segment.SafetyFactor) && segment.SafetyFactor > 0);
                break;
            case "subnormal factor":
                Assert.True(safety > 0 && double.IsSubnormal(segment.SafetyFactor));
                break;
            default:
                Assert.Equal(0UL, safety);
                break;
        }
    }
}
