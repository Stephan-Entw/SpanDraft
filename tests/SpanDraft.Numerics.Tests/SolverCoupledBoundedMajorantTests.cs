using SpanDraft.Solver.Kernel;
using Xunit;
using static System.BitConverter;

namespace SpanDraft.Tests;

/// <summary>
/// Lemma L1 of the coupled continuous output gate (DEV-96 plan, section 5.8): Error and Magnitude of every Bounded result
/// depend only on the stored Magnitude and Error of its operands and on the divisor, are monotone in them, and an exact
/// zero arises only from exact-zero operands. The uniform piece majorant rests on these properties.
/// </summary>
public sealed class SolverCoupledBoundedMajorantTests
{
    private static readonly double Lambda = UInt64BitsToDouble(1UL << 52);

    private static IEnumerable<(double Magnitude, double Error)> Pairs()
    {
        var random = new Random(9611);
        double[] magnitudes = [0, Lambda, Math.BitIncrement(Lambda), 3 * Lambda, 1e-300, 1e-20, 0.75, 1, 2, 3, 1e20, 1e300];
        double[] errors = [0, Lambda, 1e-310 * 1e10, 1e-40, 1e-16, 0.5];
        foreach (double m in magnitudes)
            foreach (double e in errors)
                yield return (m, e);
        for (int i = 0; i < 60; i++)
            yield return (Math.Pow(2, random.Next(-1000, 900)) * (1 + random.NextDouble()),
                random.Next(3) == 0 ? 0 : Math.Pow(2, random.Next(-1022, 400)) * (1 + random.NextDouble()));
    }

    // Values that respect |Value| <= Magnitude, including cancellation to zero.
    private static IEnumerable<double> ValuesWithin(double magnitude) =>
        magnitude == 0 ? [0d] : [0d, magnitude, -magnitude, magnitude / 3, -magnitude * 0.5];

    private static readonly Func<Bounded, Bounded, Bounded>[] BinaryOperations =
    [
        (a, b) => a + b, (a, b) => a - b, (a, b) => a * b
    ];

    private static readonly Bounded[] Divisors = [new(2), new(6), new(24), new(120), new(0.375, 1e-17)];

    [Fact]
    public void ResultBoundsDependOnlyOnOperandBoundsNotOnValues()
    {
        var pairs = Pairs().ToArray();
        foreach (var (m1, e1) in pairs)
            foreach (var (m2, e2) in pairs.Where((_, i) => i % 7 == 0))
            {
                Bounded[] lefts = ValuesWithin(m1).Select(v => new Bounded(v, e1, m1)).ToArray();
                Bounded[] rights = ValuesWithin(m2).Select(v => new Bounded(v, e2, m2)).ToArray();
                foreach (var operation in BinaryOperations)
                {
                    AssertValueIndependent(lefts.SelectMany(l => rights.Select(r => Evaluate(() => operation(l, r)))));
                }
                foreach (Bounded divisor in Divisors)
                {
                    AssertValueIndependent(lefts.Select(l => Evaluate(() => l / divisor)));
                }
            }
    }

    [Fact]
    public void ResultBoundsAreMonotoneInOperandBounds()
    {
        var pairs = Pairs().ToArray();
        foreach (var (m1, e1) in pairs)
            foreach (var (m2, e2) in pairs.Where((_, i) => i % 5 == 0))
            {
                // Larger operand bounds: each larger by up to one binade or from zero to a normal value.
                (double M, double E) larger1 = (Grow(m1), Grow(e1)), larger2 = (Grow(m2), Grow(e2));
                foreach (var (a, b) in new[] { (larger1, (m2, e2)), ((m1, e1), larger2), (larger1, larger2) })
                {
                    Bounded small1 = new(0, e1, m1), small2 = new(0, e2, m2);
                    Bounded big1 = new(0, a.Item2, a.Item1), big2 = new(0, b.Item2, b.Item1);
                    foreach (var operation in BinaryOperations)
                        AssertNotLarger(Evaluate(() => operation(small1, small2)), Evaluate(() => operation(big1, big2)));
                    foreach (Bounded divisor in Divisors)
                        AssertNotLarger(Evaluate(() => small1 / divisor), Evaluate(() => big1 / divisor));
                }
            }

        static double Grow(double bound) => bound == 0 ? Lambda : Math.Min(double.MaxValue, bound * 1.75);
    }

    [Fact]
    public void ArithmeticOnNonzeroOperandsNeverProducesAnExactZero()
    {
        foreach (var (m1, e1) in Pairs())
            foreach (var (m2, e2) in Pairs().Take(20))
            {
                if (m1 == 0 && e1 == 0 || m2 == 0 && e2 == 0)
                    continue;
                Bounded left = new(0, e1, m1), right = new(0, e2, m2);
                foreach (var operation in BinaryOperations)
                {
                    var (_, magnitude, error) = Evaluate(() => operation(left, right));
                    Assert.True(magnitude >= Lambda && error >= Lambda);
                }
            }
    }

    [Fact]
    public void CancelledValueKeepsItsMagnitudeInAProduct()
    {
        // Value 0 with Magnitude 2 times Magnitude 3: the pre-rounding magnitude is 6, not |Value| * 3 = 0, and the
        // product takes no exact-zero shortcut.
        Bounded cancelled = new Bounded(1, 0, 1) + new Bounded(-1, 0, 1);
        Assert.Equal(0, cancelled.Value);
        Assert.True(cancelled.Magnitude >= 2);
        Bounded product = cancelled * new Bounded(3);
        Assert.True(product.Magnitude >= 6, $"magnitude {product.Magnitude}");
        Assert.True(product.Error >= Lambda);
        Bounded fromValueOnly = new Bounded(cancelled.Value, cancelled.Error) * new Bounded(3);
        Assert.True(fromValueOnly.Magnitude < 6, "a |Value|-only recurrence loses the cancelled magnitude");
    }

    [Fact]
    public void CancellationEnclosureHoldsWhenDazReadsASubnormalOperandAsZero()
    {
        // Regression for B1-F1: lambda + (-(lambda - Epsilon)) is Epsilon in gradual mode but lambda under DAZ, so a DAZ
        // result can exceed the gradual one. The bounds come from the operand magnitudes: the subnormal operand stores
        // Magnitude lambda, so both the gradual and the DAZ value lie within Magnitude and within Error of the exact sum.
        double subnormal = Math.BitDecrement(Lambda);
        Bounded sum = new Bounded(Lambda) + new Bounded(-subnormal);
        Assert.Equal(double.Epsilon, sum.Value);
        Assert.Equal(Lambda, new Bounded(-subnormal).Magnitude);
        foreach (double value in new[] { double.Epsilon, Lambda })
        {
            Assert.True(value <= sum.Magnitude, $"{value:R} exceeds the magnitude {sum.Magnitude:R}");
            Assert.True(value - double.Epsilon <= sum.Error, $"{value:R} is not enclosed by the error {sum.Error:R}");
        }
    }

    [Fact]
    public void UniformCoefficientBoundCoversInteriorRoundingWithExactEndpoints()
    {
        // M24 witness: c(t) = (t^2 / 2) * Hzz with Hzz = 1/2 on [0, 1]. Both ends are exact, but at t = BitDecrement(1)
        // the computed coefficient differs from t^2/4 by exactly 2^-108. The uniform bound is the same Bounded
        // expression at the right end of the piece; the maximum of the endpoint discrepancies would be zero.
        static Bounded Coefficient(double t)
        {
            Bounded s = RoundCounted.BoundedDistance(t, 0, 0);
            return ((s * s) / new Bounded(2)) * new Bounded(0.5);
        }

        double interior = Math.BitDecrement(1);
        Bounded atInterior = Coefficient(interior), uniform = Coefficient(1);
        SolverExactNumber exact = SolverExactNumber.From(interior) * SolverExactNumber.From(interior) / SolverExactNumber.Integer(4);
        SolverExactNumber discrepancy = (exact - SolverExactNumber.From(atInterior.Value)).Abs();
        Assert.Equal(0, discrepancy.CompareTo(SolverExactNumber.PowerOfTwo(-108)));
        Assert.True(SolverExactNumber.From(uniform.Error).CompareTo(discrepancy) >= 0);
        Assert.True(uniform.Error >= atInterior.Error && uniform.Magnitude >= atInterior.Magnitude);
        SolverExactNumber atOne = (SolverExactNumber.Integer(1) / SolverExactNumber.Integer(4) - SolverExactNumber.From(uniform.Value)).Abs();
        Assert.Equal(0, atOne.CompareTo(SolverExactNumber.Integer(0)));
    }

    // With a finite result magnitude no value can overflow (|Value| <= Magnitude), so no operand value may throw and
    // all bounds agree bitwise. An infinite magnitude is rejected later and need not be value-independent.
    private static void AssertValueIndependent(IEnumerable<(bool Threw, double Magnitude, double Error)> evaluated)
    {
        var results = evaluated.ToArray();
        if (!results.Any(r => !r.Threw && double.IsFinite(r.Magnitude)))
            return;
        Assert.All(results, r => Assert.False(r.Threw, "a finite magnitude bound with a value-dependent range error"));
        Assert.All(results, r => Assert.Equal((DoubleToUInt64Bits(results[0].Magnitude), DoubleToUInt64Bits(results[0].Error)),
            (DoubleToUInt64Bits(r.Magnitude), DoubleToUInt64Bits(r.Error))));
    }

    // Magnitude and Error bits of a result; a range exception is a result of its own.
    private static (bool Threw, double Magnitude, double Error) Evaluate(Func<Bounded> operation)
    {
        try
        {
            Bounded result = operation();
            return (false, result.Magnitude, result.Error);
        }
        catch (NumericalRangeException)
        {
            return (true, double.PositiveInfinity, double.PositiveInfinity);
        }
    }

    private static void AssertNotLarger((bool Threw, double Magnitude, double Error) small,
        (bool Threw, double Magnitude, double Error) big)
    {
        if (big.Threw)
            return;
        Assert.False(small.Threw, "a smaller operand bound raised a range error the larger one did not");
        Assert.True(small.Magnitude <= big.Magnitude, $"magnitude {small.Magnitude} > {big.Magnitude}");
        Assert.True(small.Error <= big.Error, $"error {small.Error} > {big.Error}");
    }
}
