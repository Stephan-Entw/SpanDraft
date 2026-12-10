using SpanDraft.Solver.Kernel;
using Xunit;
using static SpanDraft.Tests.ExactTensorOracle;

namespace SpanDraft.Tests;

// Cheap, exact tests of the new acceptance policy. No solver invocation or shared-state fixture.
public sealed class EngineeringAccuracyTests
{
    private static readonly Q Tau = new(1, 100_000_000);
    private static readonly Q One = new(1, 1);

    [Theory]
    [InlineData(0, 0, 0, true)]
    [InlineData(0, 0, double.Epsilon, false)]
    [InlineData(100_000_000, 100_000_000, 100_000_001, true)]
    [InlineData(100_000_000, 100_000_000, 100_000_002, false)]
    [InlineData(100_000_001, 100_000_000, 100_000_000, true)] // accurate nominal outside certificate
    [InlineData(0, 1, 1, false)]
    [InlineData(double.Epsilon, double.Epsilon, double.Epsilon, true)]
    public void ActualValueMustMeetRelativeAccuracy(double value, double lower, double upper, bool expected)
    {
        Q v = Exact(value), l = Exact(lower), u = Exact(upper);
        bool independent = u.IsZero ? v.IsZero : l.Sign > 0 &&
            (v - l).Abs().CompareTo(Tau * l) <= 0 && (u - v).Abs().CompareTo(Tau * l) <= 0;
        Assert.Equal(expected, independent);
        Assert.Equal(expected, EngineeringAccuracy.RelativeMaximum(value, lower, upper));
    }

    [Theory]
    [InlineData(1, 0, 2, 100000000, false)]
    [InlineData(1, 0, 1, 100000000, true)]
    [InlineData(2, 0, 1, 100000000, false)]
    [InlineData(2, 1, 1, 100000000, true)]
    [InlineData(0, 0, 1, 100000000, false)]
    [InlineData(0, 0, 0, 0, true)]
    [InlineData(double.Epsilon, 0, double.Epsilon, 1, true)]
    [InlineData(double.NaN, 0, 1, 1, false)]
    public void MixedMaximumRequiresBothWidthAndWitnessAccuracy(double value, double lower, double upper, double scale, bool expected)
    {
        Assert.Equal(expected, EngineeringAccuracy.MixedMaximum(value, lower, upper, CandidateFraction.From(scale)));
    }

    [Fact]
    public void MixedMaximumAgreesWithIndependentExactRationalOracle()
    {
        foreach (double scale in new[] { double.Epsilon, 1d, 1e100, double.MaxValue })
            foreach (double lower in new[] { 0d, double.Epsilon, 1d, 1e100 })
                foreach (double upper in new[] { lower, Math.BitIncrement(lower) })
                    foreach (double value in new[] { 0d, lower, upper, Math.BitIncrement(upper) })
                    {
                        Q v = Exact(value), l = Exact(lower), u = Exact(upper), a = Exact(scale);
                        Q reference = (l.CompareTo(a) >= 0 ? l : a) * Tau;
                        bool expected = u.IsZero ? v.IsZero : !v.IsZero &&
                            (u-l).CompareTo(reference) <= 0 &&
                            (v-l).Abs().CompareTo(reference) <= 0 &&
                            (u-v).Abs().CompareTo(reference) <= 0;
                        Assert.Equal(expected, EngineeringAccuracy.MixedMaximum(value, lower, upper, CandidateFraction.From(scale)));
                    }
        Assert.False(EngineeringAccuracy.MixedMaximum(double.PositiveInfinity, 0, 1, CandidateFraction.Units(1, 0)));
        Assert.False(EngineeringAccuracy.MixedMaximum(-1, 0, 1, CandidateFraction.Units(1, 0)));
        Assert.False(EngineeringAccuracy.MixedMaximum(1, 2, 1, CandidateFraction.Units(1, 0)));
        Assert.False(EngineeringAccuracy.MixedMaximum(1, 0, 1, CandidateFraction.Units(-1, 0)));
    }

    private static SegmentBendingStress Segment(int index, double value, double low, double high)
    {
        StressWitness fiber = new StressWitness.Manual(ManualStressSide.Positive);
        double error = Math.Max(Math.Abs(value - low), Math.Abs(high - value));
        var tension = new BendingStressExtremum(index, FieldSide.Right, fiber, value, low, high, error);
        var compression = new BendingStressExtremum(index, FieldSide.Right,
            new StressWitness.Manual(ManualStressSide.Negative), -value, -high, -low, error);
        return new(index, tension, compression, CandidateFraction.Zero, 0, 0);
    }

    [Fact]
    public void GlobalStressAndGoverningSafetyAreIndependent()
    {
        var a = EngineeringAccuracy.Assess([Segment(0, 100, 100, 100), Segment(1, 50, 50, 50)], [500, 100]);
        Assert.True(a.Accepted);
        Assert.Equal(0, a.MaximumStressIndex);
        Assert.Equal(1, a.GoverningIndex);
        Assert.Equal(100, a.Segments[0].Value);
        Assert.Equal(2, a.Segments[1].Safety);
    }

    [Fact]
    public void TightGlobalUtilizationDoesNotProveTheSelectedSegmentGoverns()
    {
        // Segment 1 could be completely unloaded; its tiny excess upper bound is not enough to name it governing.
        var a = EngineeringAccuracy.Assess([Segment(0, 1, 1, 1), Segment(1, 0, 0, 1.000000001)], [1, 1]);
        Assert.True((Exact(1.000000001) - One).CompareTo(Tau) < 0);
        Assert.Equal(1, a.GoverningIndex);
        Assert.False(a.Accepted);
    }

    [Fact]
    public void NegligibleLocalUncertaintyDoesNotRequireLocalRelativeAccuracy()
    {
        var a = EngineeringAccuracy.Assess([Segment(0, 100, 100, 100), Segment(1, 0, 0, 1e-10)], [500, 100]);
        Assert.True(a.Accepted);
        Assert.Equal(0, a.GoverningIndex);
        Assert.Equal(0, a.Segments[1].Value);
        Assert.True(a.Segments[1].Upper > 0); // not a zero proof
    }

    [Fact]
    public void AnAcceptedNonzeroAssessmentCannotContainAnUnderflowedLocalFactor()
    {
        double large = Math.ScaleB(1, 54);
        var stresses = new[] { Segment(0, large, large, large), Segment(1, large, large, large) };
        double normal = Math.ScaleB(1, -1022);
        var accepted = EngineeringAccuracy.Assess(stresses, [1, Math.ScaleB(normal, 4)]);
        Assert.True(accepted.Accepted);
        Assert.All(accepted.Segments, segment => Assert.True(segment.Safety > 0));
        var underflow = EngineeringAccuracy.Assess(stresses, [1, normal]);
        Assert.Equal(0, underflow.Segments[1].Safety);
        Assert.Equal(1, underflow.GoverningIndex);
        Assert.False(underflow.Accepted);
    }

    [Fact]
    public void SelectWitnessByProvedLowerNotLargerUpper()
    {
        Assert.True(EngineeringAccuracy.PreferTension(99, -1, 1, FieldSide.Right, 0, FieldSide.Left));
        Assert.False(EngineeringAccuracy.PreferTension(99, -99, 1, FieldSide.Right, 0, FieldSide.Left));
    }

    [Fact]
    public void SafetyRangeAndExactZeroContracts()
    {
        double normal = Math.ScaleB(1, -1022);
        var zero = EngineeringAccuracy.Assess([Segment(0, 0, 0, 0)], [1]);
        Assert.True(zero.Accepted);
        Assert.Equal(double.PositiveInfinity, zero.Segments[0].Safety);
        var subnormal = EngineeringAccuracy.Assess([Segment(0, 4, 4, 4)], [normal]);
        Assert.True(subnormal.Accepted);
        Assert.Equal(Math.ScaleB(1, -1024), subnormal.Segments[0].Safety);
        Assert.False(EngineeringAccuracy.Assess([Segment(0, Math.ScaleB(1, 54), Math.ScaleB(1, 54), Math.ScaleB(1, 54))], [normal]).Accepted);
        Assert.False(EngineeringAccuracy.Assess([Segment(0, 0, 0, double.Epsilon)], [235e6]).Accepted);
        Assert.False(EngineeringAccuracy.Assess([Segment(0, double.Epsilon, double.Epsilon, double.Epsilon)], [1]).Accepted);
    }
}
