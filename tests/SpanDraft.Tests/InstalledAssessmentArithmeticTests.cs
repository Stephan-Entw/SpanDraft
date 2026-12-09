using SpanDraft.Core.Units;
using SpanDraft.Engineering;
using SpanDraft.Solver;
using SpanDraft.Solver.Kernel;
using Xunit;
using static System.BitConverter;
using static SpanDraft.Tests.ExactTensorOracle;

namespace SpanDraft.Tests;

/// <summary>
/// The arithmetic of the installed assessment without any tolerance, against an oracle that only compares exact rationals
/// of stored bits and never uses the product's rounding.
/// </summary>
public sealed class InstalledAssessmentArithmeticTests
{
    private const double Max = double.MaxValue, Tiny = double.Epsilon;
    private static readonly double Normal = Math.ScaleB(1, -1022);

    /// <summary>The largest finite nonnegative double v with v * upper not above strength, by bisection of the bits.</summary>
    internal static double OracleFloor(double strength, double upper)
    {
        Q r = Exact(strength), u = Exact(upper);
        ulong low = 0, high = DoubleToUInt64Bits(Max);
        while (low < high)
        {
            ulong middle = low + (high - low + 1) / 2;
            if ((Exact(UInt64BitsToDouble(middle)) * u).CompareTo(r) <= 0) low = middle;
            else high = middle - 1;
        }
        return UInt64BitsToDouble(low);
    }

    private static void Same(double expected, double actual) =>
        Assert.Equal(DoubleToUInt64Bits(expected), DoubleToUInt64Bits(actual));

    public static TheoryData<string, double, double, double> Quotients => new()
    {
        { "one tenth", 1, 10, UInt64BitsToDouble(0x3FB9999999999999) },
        { "exact", 235e6, 117.5e6, 2 },
        { "just below one", 1, Math.BitIncrement(1d), UInt64BitsToDouble(0x3FEFFFFFFFFFFFFE) },
        { "smallest normal", Normal, 1, Normal },
        { "largest subnormal", Normal, Math.BitIncrement(1d), Math.BitDecrement(Normal) },
        { "half of the smallest subnormal", Tiny, 2, 0 },
        { "midpoint of one and two subnormals", 3 * Tiny, 2, Tiny },
        { "underflow", Tiny, Max, 0 },
        { "overflow", Max, Tiny, Max },
        { "exactly the largest value", Max, 1, Max },
        { "just above the largest value", Max, Math.BitDecrement(1d), Max },
        { "just below the largest value", Max, Math.BitIncrement(1d), Math.BitDecrement(Math.BitDecrement(Max)) }
    };

    [Theory]
    [MemberData(nameof(Quotients))]
    public void LowerSafetyIsTheExactFloor(string name, double strength, double upper, double expected)
    {
        double safety = InstalledBendingAssessment.LowerSafety(strength, upper);
        Assert.True(double.IsFinite(safety), name);
        Same(OracleFloor(strength, upper), safety);
        Same(expected, safety);
    }

    [Fact]
    public void OnlyAZeroStressBoundGivesInfinity()
    {
        Assert.Equal(double.PositiveInfinity, InstalledBendingAssessment.LowerSafety(235e6, 0));
        Assert.Equal(double.PositiveInfinity, InstalledBendingAssessment.LowerSafety(235e6, -0.0));
        Same(Max, InstalledBendingAssessment.LowerSafety(235e6, Tiny));
    }

    public static TheoryData<double, double, double, double, double, double> Magnitudes => new()
    {
        { 0, 0, 0, 0, 0, 0 },
        { -0.0, -0.0, -0.0, -0.0, 0, 0 },
        { -21, 32, -32, 21, 0, 32 },       // uncertain zero
        { 20, 30, -80, -70, 70, 80 },      // compression governs
        { 80, 90, -40, -30, 80, 90 },      // tension governs
        { 4, 5, 1, 2, 4, 5 },              // all tensile
        { -2, -1, -5, -4, 4, 5 },          // all compressive
        { -Tiny, Tiny, -2 * Tiny, 0, 0, 2 * Tiny }
    };

    [Theory]
    [MemberData(nameof(Magnitudes))]
    public void MagnitudeEnclosesTheSignedCertificates(double tensionLower, double tensionUpper, double compressionLower,
        double compressionUpper, double lower, double upper)
    {
        var magnitude = InstalledBendingAssessment.Magnitude(tensionLower, tensionUpper, compressionLower, compressionUpper);
        Same(lower, magnitude.Lower);
        Same(upper, magnitude.Upper);
    }

    private static CertifiedBendingStressExtremum Extremum(double value, double lower, double upper, double position = 0,
        FieldSide side = FieldSide.Right) => new(new BendingStressExtremum(position, side,
        StressFiber.Fixed(0, new ExactPoint(CandidateFraction.Zero, CandidateFraction.Zero)), value, lower, upper,
        Math.Max(Math.Abs(value - lower), Math.Abs(upper - value))));

    [Fact]
    public void NominalZeroDoesNotProveZeroStress()
    {
        var stress = new InstalledSegmentStress(Extremum(0, -21, 32), Extremum(0, -32, 21));
        Assert.Equal((0d, 32d), (stress.MagnitudeLowerBound.Pascals, stress.MagnitudeUpperBound.Pascals));
        Assert.False(stress.IsZeroStressProven);
        Assert.False(stress.IsNonzeroStressProven);
        Same(OracleFloor(235, 32), InstalledBendingAssessment.LowerSafety(235, stress.MagnitudeUpperBound.Pascals));

        var zero = new InstalledSegmentStress(Extremum(0, 0, 0), Extremum(0, 0, 0));
        Assert.True(zero.IsZeroStressProven);
        Assert.False(zero.IsNonzeroStressProven);
    }

    [Fact]
    public void NominalValuesOutsideTheirCertificatesDoNotEnterTheBounds()
    {
        var stress = new InstalledSegmentStress(Extremum(100, 1, 2), Extremum(-100, -3, -2));
        Assert.Equal((2d, 3d), (stress.MagnitudeLowerBound.Pascals, stress.MagnitudeUpperBound.Pascals));
        Assert.True(stress.IsNonzeroStressProven);
        Assert.Equal(100, stress.MaximumTensileStress.Value.Pascals);
        Assert.Equal(-100, stress.MinimumCompressiveStress.Value.Pascals);
    }

    [Fact]
    public void GoverningWitnessFollowsLowerBoundsThenPositionSideAndTension()
    {
        static BendingStressSense Sense(CertifiedBendingStressExtremum tension, CertifiedBendingStressExtremum compression) =>
            new InstalledSegmentStress(tension, compression).GoverningSense;

        Assert.Equal(BendingStressSense.Compressive, Sense(Extremum(5, 4, 6), Extremum(-6, -7, Math.BitDecrement(-4d))));
        Assert.Equal(BendingStressSense.Tensile, Sense(Extremum(5, Math.BitIncrement(4d), 5, 2), Extremum(-5, -6, -4, 1)));
        // Exact ties of the bounds.
        Assert.Equal(BendingStressSense.Compressive, Sense(Extremum(5, 4, 5, 2), Extremum(-5, -5, -4, 1)));
        Assert.Equal(BendingStressSense.Tensile, Sense(Extremum(5, 4, 5, 1), Extremum(-5, -5, -4, 2)));
        Assert.Equal(BendingStressSense.Compressive,
            Sense(Extremum(5, 4, 5, 1, FieldSide.Right), Extremum(-5, -5, -4, 1, FieldSide.Left)));
        Assert.Equal(BendingStressSense.Tensile,
            Sense(Extremum(5, 4, 5, 1, FieldSide.Left), Extremum(-5, -5, -4, 1, FieldSide.Right)));
        Assert.Equal(BendingStressSense.Tensile, Sense(Extremum(5, 4, 5), Extremum(-5, -5, -4)));
        Assert.Equal(BendingStressSense.Tensile, Sense(Extremum(0, -0.0, -0.0), Extremum(0, 0, 0)));
        // Tension below compression above zero is no valid pair of certificates.
        Assert.Throws<InvalidOperationException>(() => Sense(Extremum(-2, -3, -1), Extremum(2, 1, 3)));
    }

    [Fact]
    public void InteriorWitnessesHaveNoSide()
    {
        Assert.Null(Extremum(1, 1, 1, 1, FieldSide.Interior).Side);
        Assert.Equal(EvaluationSide.Left, Extremum(1, 1, 1, 1, FieldSide.Left).Side);
        Assert.Equal(EvaluationSide.Right, Extremum(1, 1, 1, 1, FieldSide.Right).Side);
    }

    public static TheoryData<string, double[], double[], int> Segments => new()
    {
        // The relative tie rule of the planar assessment would keep segment 0 here.
        { "one ulp apart", [1, 1], [1, Math.BitIncrement(1d)], 1 },
        { "different strengths", [235, 355], [50, 100], 1 },
        { "zero stress is infinite", [235, 355], [32, 0], 0 },
        { "zero stress first", [355, 235], [0, 32], 1 },
        { "all zero", [1, 1], [0, 0], 0 },
        { "both saturate", [Max, Max], [Tiny, 2 * Tiny], 1 },
        { "both underflow", [Tiny, Tiny], [Max, Max / 2], 0 },
        { "both underflow, later smaller", [Tiny, Tiny], [Max / 2, Max], 1 },
        { "exact tie keeps the first", [1, 2], [2, 4], 0 }
    };

    [Theory]
    [MemberData(nameof(Segments))]
    public void GoverningSegmentHasTheSmallestExactRatio(string name, double[] strength, double[] upper, int expected)
    {
        var segments = strength.Zip(upper).ToArray();
        int oracle = Enumerable.Range(0, segments.Length)
            .OrderBy(i => upper[i] == 0)
            .ThenBy(i => upper[i] == 0 ? Q.Zero : Exact(strength[i]) / Exact(upper[i]))
            .First();
        Assert.True(expected == oracle, name);
        Assert.Equal(expected, InstalledBendingAssessment.Governing(segments));
    }
}
