using System.Numerics;
using SpanDraft.Core.Beams;
using Xunit;
using static SpanDraft.Tests.ExactTensorOracle;

namespace SpanDraft.Tests;

/// <summary>
/// DEV-96: exact binary rationals decide tensor criteria without rounding. Conversions are checked against the
/// independent rationals of <see cref="ExactTensorOracle"/>.
/// </summary>
public sealed class DyadicTests
{
    private static long Bits(double value) => BitConverter.DoubleToInt64Bits(value);

    private static Q ToQ(Dyadic value) => value.Exponent >= 0
        ? new Q(value.Mantissa << value.Exponent, 1)
        : new Q(value.Mantissa, BigInteger.One << -value.Exponent);

    public static TheoryData<double> Finite => [0.0, -0.0, double.Epsilon, -double.Epsilon, Math.ScaleB(1, -1022),
        Math.BitDecrement(Math.ScaleB(1, -1022)), 1.0, -3.5, Math.PI, 1e300, double.MaxValue, -double.MaxValue];

    [Theory]
    [MemberData(nameof(Finite))]
    public void FiniteDoublesConvertExactlyAndRoundTrip(double value)
    {
        var exact = Dyadic.FromDouble(value);
        Assert.Equal(0, ToQ(exact).CompareTo(Exact(value)));
        Assert.Equal(Bits(value == 0 ? 0.0 : value), Bits(exact.ToDouble()));
    }

    [Fact]
    public void RoundingIsToNearestEvenOverTheWholeRange()
    {
        var cases = new List<Dyadic>
        {
            Dyadic.Create((BigInteger.One << 53) + 1, -53),       // tie above 1, rounds to even 1
            Dyadic.Create((BigInteger.One << 53) + 3, -53),       // tie, rounds up to even
            Dyadic.Create((BigInteger.One << 60) - 1, -60),       // just below 1
            Dyadic.Create(1, -1075),                              // half the smallest subnormal: tie to zero
            Dyadic.Create(3, -1076),                              // three quarters: rounds to Epsilon
            Dyadic.Create(3, -1075),                              // 1.5 Epsilon: tie to 2 Epsilon
            Dyadic.Create(1, -1100),                              // far below: zero
            Dyadic.Create((BigInteger.One << 53) - 1, -1075),     // subnormal top with a half: ties to the smallest normal
            Dyadic.Create((BigInteger.One << 54) - 1, 970),       // just above MaxValue: rounds to infinity
            Dyadic.Create((BigInteger.One << 54) - 3, 970),       // tie between MaxValue and its predecessor
            -Dyadic.Create(5, -3),
        };
        var random = new Random(4711);
        for (int i = 0; i < 200; i++)
        {
            var bytes = new byte[random.Next(1, 30)];
            random.NextBytes(bytes);
            cases.Add(Dyadic.Create(new BigInteger(bytes), random.Next(-1300, 900)));
        }
        foreach (var value in cases)
            Assert.Equal(Bits(Nearest(ToQ(value))), Bits(value.ToDouble()));
        Assert.Equal(double.PositiveInfinity, Dyadic.Create((BigInteger.One << 54) - 1, 970).ToDouble());
    }

    [Theory]
    [InlineData(2.0, 8.0, 4.0, 0)]
    [InlineData(5.0, 5.0, 5.0, 0)]
    [InlineData(3.0, 3.0, 2.9999999999999996, 1)]
    [InlineData(1.0, 1.0, 1.0000000000000002, -1)]
    [InlineData(double.MaxValue, double.MaxValue, double.MaxValue, 0)]
    [InlineData(double.Epsilon, double.Epsilon, double.Epsilon, 0)]
    [InlineData(double.MaxValue, double.Epsilon, 2.9e-8, 1)]
    [InlineData(double.MaxValue, double.Epsilon, 3.0e-8, -1)]
    public void ThePositiveDefinitenessSignOfBinary64ComponentsIsExact(double iy, double iz, double iyz, int expected)
    {
        // det = Iy Iz - Iyz^2 for the represented Binary64 values; a floating root comparison misjudges the first three.
        var y = Dyadic.FromDouble(iy);
        var z = Dyadic.FromDouble(iz);
        var p = Dyadic.FromDouble(iyz);
        Assert.Equal(expected, Math.Sign((y * z - p * p).Sign));
        Assert.Equal(expected, Math.Sign((Exact(iy) * Exact(iz) - Exact(iyz) * Exact(iyz)).Sign));
    }
}
