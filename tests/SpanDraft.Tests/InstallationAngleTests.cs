using System.Numerics;
using SpanDraft.Core.Beams;
using Xunit;
using static SpanDraft.Tests.ExactTensorOracle;

namespace SpanDraft.Tests;

/// <summary>
/// DEV-96: angles are k pi/2 + an exact dyadic offset. 0, +-Math.PI/2 and Math.PI are exact cardinal angles, every
/// other Binary64 value is itself. Residuals are checked against the oracle's own pi and cardinal reading.
/// </summary>
public sealed class InstallationAngleTests
{
    private static long Bits(double value) => BitConverter.DoubleToInt64Bits(value);

    private static Q ToQ(Dyadic value) => value.Exponent >= 0
        ? new Q(value.Mantissa << value.Exponent, 1)
        : new Q(value.Mantissa, BigInteger.One << -value.Exponent);

    private static InstallationAngle Sum(double installation, double phi) =>
        InstallationAngle.FromRadians(installation) + InstallationAngle.FromRadians(phi);

    [Fact]
    public void TheProductionHalfPiAgreesWithAnIndependentPiTo257Bits() =>
        Assert.True((ToQ(InstallationAngle.HalfPi) - OraclePiOver2).Abs().CompareTo(Pow2(-257)) <= 0);

    [Fact]
    public void OnlyTheFourCardinalConstantsAreSymbolic()
    {
        Assert.Equal((0, true), Read(0.0));
        Assert.Equal((0, true), Read(-0.0));
        Assert.Equal((1, true), Read(Math.PI / 2));
        Assert.Equal((-1, true), Read(-Math.PI / 2));
        Assert.Equal((2, true), Read(Math.PI));
        foreach (double value in new[] { Math.BitIncrement(Math.PI / 2), Math.BitDecrement(Math.PI), -Math.PI, Math.PI / 4, 1e-300 })
            Assert.Equal((0, false), Read(value));

        static (int, bool) Read(double value)
        {
            var angle = InstallationAngle.FromRadians(value);
            return (angle.QuarterTurns, angle.Offset.IsZero);
        }
    }

    public static TheoryData<double, double> ResidualCases => new()
    {
        { 0.3, -0.1 },                                          // no pi needed: exact
        { Math.PI / 2, Math.BitIncrement(-Math.PI / 2) },       // symbolic: 2.8328e-16
        { Math.PI / 2, double.Epsilon },                        // pi/2 + 2^-1074
        { Math.BitIncrement(Math.PI / 2 - 0.9), 0.9 },          // the formerly snapped case
        { Math.BitIncrement(Math.PI / 2), -2.2204460492503131e-16 }, // near cancellation around pi/2
        { Math.BitDecrement(Math.PI), -1.2246467991473532e-16 },     // near cancellation around pi
        { Math.BitIncrement(-Math.PI), Math.BitIncrement(-Math.PI / 2) },
        { 3.0, 1.5 },                                           // three quarter turns
        { -2.0, -1.2 },
        { Math.PI / 4, 0.0 },
    };

    [Theory]
    [MemberData(nameof(ResidualCases))]
    public void TheResidualIsTheCorrectlyRoundedDistanceToTheNearestQuarterTurn(double installation, double phi)
    {
        var (quadrant, residual) = Sum(installation, phi).Reduce();
        var (oracleCos, oracleSin, oracleResidual) = Installed(phi, installation);
        Assert.Equal(Bits(Nearest(oracleResidual)), Bits(residual.ToDouble()));
        Assert.True((2 * residual.Abs()).CompareTo(InstallationAngle.HalfPi) <= 0);
        // The quadrant is the one of the oracle: rotating back by q leaves a direction near +y.
        var (cos, sin) = (oracleCos, oracleSin);
        for (int i = 0; i < (4 - quadrant) % 4; i++)
            (cos, sin) = (-sin, cos);
        Assert.True(cos.Sign > 0 && cos.CompareTo(sin.Abs()) > 0);
    }

    [Fact]
    public void AResidualThatNeedsNoPiIsExact()
    {
        var (_, residual) = Sum(0.3, -0.1).Reduce();
        Assert.Equal(0, ToQ(residual).CompareTo(Exact(0.3) + Exact(-0.1)));
        var (_, tiny) = Sum(Math.PI / 2, double.Epsilon).Reduce();
        Assert.Equal(0, ToQ(tiny).CompareTo(Exact(double.Epsilon)));
    }

    [Fact]
    public void ExactlyCardinalSumsGiveExactUnitDirections()
    {
        Assert.Equal((1.0, 0.0), Sum(0.3, -0.3).Direction());
        Assert.Equal((0.0, 1.0), Sum(Math.PI, -Math.PI / 2).Direction());
        Assert.Equal((-1.0, 0.0), Sum(Math.PI / 2, Math.PI / 2).Direction());
        Assert.Equal((0.0, -1.0), Sum(-Math.PI / 2, 0).Direction());
    }

    [Fact]
    public void AnExactVConversionTieResolvesToTheCardinalValue()
    {
        // phi = BitIncrement(-Math.PI/2): pi and BitDecrement(Math.PI) are exactly equally far from pi/2 - phi.
        double phi = Math.BitIncrement(-Math.PI / 2);
        var (kp, dp) = Symbolic(phi);
        Q Distance(double candidate)
        {
            var (kc, dc) = Symbolic(candidate);
            return (new Q(kc + kp - 1, 1) * OraclePiOver2 + dc + dp).Abs();
        }
        Assert.Equal(0, Distance(Math.PI).CompareTo(Distance(Math.BitDecrement(Math.PI))));
        var target = InstallationAngle.Cardinal(1) + -InstallationAngle.FromRadians(phi);
        Assert.Equal(Bits(Math.PI), Bits(target.NearestCanonicalRadians()));
    }

    public static TheoryData<double> VConversionAngles => [-1.3, 0.9, 1e-17, -1e-17, 0.123, 1.5707963267948963,
        -1.5707963267948963, 0.0, -Math.PI / 2, 2.2e-16, -0.7853981633974483];

    [Theory]
    [MemberData(nameof(VConversionAngles))]
    public void TheVConversionPicksTheCanonicalInstallationNearestToPiOver2MinusPhi(double phi)
    {
        var target = InstallationAngle.Cardinal(1) + -InstallationAngle.FromRadians(phi);
        double chosen = target.NearestCanonicalRadians();
        Assert.True(chosen > -Math.PI && chosen <= Math.PI);
        // The oracle measures the exact distance of the chosen value and of its six neighbours to pi/2 - phi.
        Q Distance(double candidate)
        {
            var (kc, dc) = Symbolic(candidate);
            var (kp, dp) = Symbolic(phi);
            return (new Q(kc + kp - 1, 1) * OraclePiOver2 + dc + dp).Abs();
        }
        Q best = Distance(chosen);
        double probe = chosen;
        for (int i = 0; i < 3; i++) probe = Math.BitDecrement(probe);
        for (int i = 0; i < 7; i++, probe = Math.BitIncrement(probe))
        {
            if (probe > -Math.PI && probe <= Math.PI)
                Assert.True(best.CompareTo(Distance(probe)) <= 0, $"{probe:R} is nearer than {chosen:R}");
        }
        if (phi == 0 || phi == -Math.PI / 2)
            Assert.True(best.IsZero);
        else
            Assert.False(best.IsZero);
    }
}
