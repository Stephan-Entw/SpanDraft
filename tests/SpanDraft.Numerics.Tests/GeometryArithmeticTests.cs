using System.Numerics;
using SpanDraft.Core.Sections.Geometry;
using Xunit;
using Rational = SpanDraft.Tests.SolverExactNumber;

namespace SpanDraft.Tests;

public sealed class GeometryArithmeticTests
{
    [Fact]
    public void DyadicOperationsMatchExactRationalArithmetic()
    {
        GeometryDyadic[] values =
        [
            default, new(1, -1300), new(-3, -1074), new(1, 1500),
            new(-129, 997), new((BigInteger.One << 260) + 1, -200),
            new(13, -9), new(-13, -9), new(26, -10)
        ];
        foreach (var a in values)
        foreach (var b in values)
        {
            Equal(Exact(a) + Exact(b), a + b);
            Equal(Exact(a) - Exact(b), a - b);
            Equal(Exact(a) * Exact(b), a * b);
            Assert.Equal(Exact(a).CompareTo(Exact(b)), a.CompareTo(b));
        }

        foreach (var value in new[] { -double.MaxValue, -double.Epsilon, -0d, 0d, 0.1, double.Epsilon, double.MaxValue })
            Equal(Rational.From(value), GeometryDyadic.FromDouble(value));
    }

    [Theory]
    [InlineData(128)]
    [InlineData(256)]
    public void DirectedDivisionAndRootBracketTheExactResult(int p)
    {
        foreach (var (a, b) in new (GeometryDyadic, GeometryDyadic)[]
        {
            (new(1, 0), new(3, 0)), (new(-1, -1300), new(7, 1200)), (new(13, 1400), new(-31, -1200)),
            (new(-3, 0), new(-2, 0)), (default, new(11, 0))
        })
        {
            var lower = GeometryDyadic.Divide(a, b, p, false);
            var upper = GeometryDyadic.Divide(a, b, p, true);
            var expected = Exact(a) / Exact(b);
            Contains(new(lower, upper, p), expected);
            AssertTight(lower, upper, p);
            if (a.Sign == 0 || BigInteger.Abs(b.Mantissa) == 2)
                Equal(expected, lower);
        }
        Assert.Throws<DivideByZeroException>(() => _ = GeometryDyadic.Divide(new(1, 0), default, p, false));
        foreach (var input in new GeometryDyadic[]
        {
            default, new(1, -2601), new(9, -1400), new(2, 0), new(17, 2301),
            new((BigInteger.One << (2 * p)) - 1, -2 * p)
        })
        {
            var lower = input.Sqrt(p, false);
            var upper = input.Sqrt(p, true);
            var expectedSquare = Exact(input);
            Assert.True(lower.Sign >= 0);
            Assert.True((Exact(lower) * Exact(lower)).CompareTo(expectedSquare) <= 0);
            Assert.True((Exact(upper) * Exact(upper)).CompareTo(expectedSquare) >= 0);
            AssertTight(lower, upper, p);
            if (input.Sign == 0 || input.Mantissa == 9)
                Assert.Equal(0, lower.CompareTo(upper));
        }
    }

    [Theory]
    [InlineData(128)]
    [InlineData(256)]
    public void IntervalOperationsContainExactExtremaAcrossSignsAndExponents(int p)
    {
        var ranges = new[]
        {
            Interval(new(0, 0), new(0, 0)),
            Interval(new(-7, 5), new(-2, 2)),
            Interval(new(-3, 1200), new(11, -1400)),
            Interval(new(1, -2200), new(5, -2100)),
            Interval(new(1, 1900), new(4, 1950))
        };
        foreach (var a in ranges)
        {
            Contains(a.Abs(), a.Lower.Sign <= 0 && a.Upper.Sign >= 0
                ? Rational.Integer(0) : (a.Lower.Sign >= 0 ? Exact(a.Lower) : Exact(a.Upper).Abs()));
            foreach (var x in Endpoints(a))
            {
                Contains(a.Abs(), x.Abs());
                Contains(a.Square(), x * x);
            }

            foreach (var b in ranges)
            foreach (var x in Endpoints(a))
            foreach (var y in Endpoints(b))
            {
                Contains(a + b, x + y);
                Contains(a - b, x - y);
                Contains(a * b, x * y);
                Contains(GeometryBounds.Min(a, b), x.CompareTo(y) < 0 ? x : y);
                Contains(GeometryBounds.Max(a, b), x.CompareTo(y) > 0 ? x : y);
                Contains(GeometryBounds.Hull(a, b), x);
                Contains(GeometryBounds.Hull(a, b), y);
                if (b.Sign is not (null or 0))
                    Contains(a / b, x / y);
            }
        }
        Assert.Equal(0, ranges[0].Square().Sign);
        Equal(Rational.Integer(0), ranges[2].Square().Lower);
        Assert.Throws<GeometryIndeterminateException>(() => _ = ranges[3] / ranges[2]);
        Assert.Throws<GeometryIndeterminateException>(() => _ = ranges[3] / ranges[0]);
        Assert.Throws<GeometryIndeterminateException>(() => _ = ranges[2].Sqrt());
        var root = ranges[3].Sqrt();
        Assert.True((Exact(root.Lower) * Exact(root.Lower)).CompareTo(Exact(ranges[3].Lower)) <= 0);
        Assert.True((Exact(root.Upper) * Exact(root.Upper)).CompareTo(Exact(ranges[3].Upper)) >= 0);

        var major = GeometryBounds.Exact(new GeometryDyadic(1, 1200), p);
        var minor = GeometryBounds.Exact(new GeometryDyadic(1, -1200), p);
        var residual = (major + minor) - major;
        Contains(residual, Rational.PowerOfTwo(-1200));
        Assert.Equal(0, residual.Lower.Sign);
        Contains(ranges[2].ScaleB(1800), Exact(ranges[2].Lower) * Rational.PowerOfTwo(1800));

        GeometryBounds Interval(GeometryDyadic lower, GeometryDyadic upper) => new(lower, upper, p);
        static Rational[] Endpoints(GeometryBounds bounds) => [Exact(bounds.Lower), Exact(bounds.Upper)];
    }

    [Fact]
    public void Binary64RoundingUsesTiesToEvenIncludingTheRangeBoundaries()
    {
        var unit = BigInteger.One << 53;
        Check(unit + 1, -53, 1);
        Check(unit + 3, -53, Math.BitIncrement(Math.BitIncrement(1)));
        Check((unit << 2) + 3, -55, 1);
        Check((unit << 2) + 5, -55, Math.BitIncrement(1));
        Check(1, -1075, 0);
        Check(3, -1075, 2 * double.Epsilon);
        Check(5, -1075, 2 * double.Epsilon);
        Check(5, -1077, double.Epsilon);
        Check(3, -1077, 0);
        Check(unit - 1, -1075, Math.ScaleB(1, -1022));
        Check((unit << 1) - 3, -1076, Math.BitDecrement(Math.ScaleB(1, -1022)));
        Check((unit << 2) - 3, 969, double.MaxValue);
        Check(unit - 1, 971, double.MaxValue);
        Check((unit << 1) - 1, 970, double.PositiveInfinity);
        Check(1, 1300, double.PositiveInfinity);

        static void Check(BigInteger mantissa, int exponent, double expected)
        {
            foreach (var sign in new[] { -1d, 1d })
            {
                var value = new GeometryDyadic(sign < 0 ? -mantissa : mantissa, exponent).RoundedDouble();
                Assert.Equal(BitConverter.DoubleToUInt64Bits(Math.CopySign(expected, sign)),
                    BitConverter.DoubleToUInt64Bits(value));
            }
        }
    }

    internal static Rational Exact(GeometryDyadic n) =>
        new Rational(n.Mantissa, 1) * Rational.PowerOfTwo(n.Exponent);

    internal static void Contains(GeometryBounds bounds, Rational exact)
    {
        Assert.True(Exact(bounds.Lower).CompareTo(exact) <= 0, "Lower bound exceeds reference.");
        Assert.True(Exact(bounds.Upper).CompareTo(exact) >= 0, "Upper bound falls below reference.");
    }

    private static void Equal(Rational expected, GeometryDyadic actual) => Assert.Equal(0, expected.CompareTo(Exact(actual)));

    private static void AssertTight(GeometryDyadic lower, GeometryDyadic upper, int p)
    {
        var magnitude = lower.Sign != 0 ? Exact(lower).Abs() : Exact(upper).Abs();
        Assert.True((Exact(upper) - Exact(lower)).CompareTo(magnitude * Rational.PowerOfTwo(2 - p)) <= 0);
    }
}
