using SpanDraft.Solver.Kernel;
using Xunit;
using static System.BitConverter;

namespace SpanDraft.Tests;

/// <summary>
/// Bit-exact order and gradual-underflow arithmetic (DEV-96 plan R1/R3): in gradual mode both must reproduce the native
/// Binary64 results bitwise, so legacy behaviour is unchanged; their purpose is the DAZ/FTZ case (E8).
/// </summary>
public sealed class SolverExactOrderTests
{
    private static readonly double Epsilon = double.Epsilon;
    private static readonly double Lambda = UInt64BitsToDouble(1UL << 52);

    internal static double[] Edges()
    {
        double[] anchors = [0, Epsilon, 2 * Epsilon, Lambda, 1, 2, 1.5, 0.6, 0.8, double.MaxValue,
            UInt64BitsToDouble(0x000FFFFFFFFFFFFF), Math.BitDecrement(1), 3e-308, 1e300, 1e-300];
        var values = new List<double> { double.PositiveInfinity, double.NegativeInfinity, double.NaN, -double.NaN, -0d };
        foreach (double anchor in anchors)
            foreach (double v in new[] { anchor, Math.BitIncrement(anchor), Math.BitDecrement(anchor) })
                if (!double.IsNaN(v))
                {
                    values.Add(v);
                    values.Add(-v);
                }
        var random = new Random(9601);
        for (int i = 0; i < 400; i++)
        {
            ulong bits = (ulong)random.NextInt64() ^ ((ulong)random.Next(2) << 63);
            double v = UInt64BitsToDouble(bits);
            if (!double.IsNaN(v))
                values.Add(v);
            // Small magnitudes to exercise subnormal results.
            values.Add(UInt64BitsToDouble((ulong)random.NextInt64(0, 1L << 54)) * (random.Next(2) == 0 ? 1 : -1));
        }
        return [.. values];
    }

    [Fact]
    public void CompareAgreesWithNativeComparisonInGradualMode()
    {
        double[] values = Edges();
        foreach (double a in values)
            foreach (double b in values)
            {
                Assert.Equal(Math.Sign(a.CompareTo(b)), Math.Sign(ExactOrder.Compare(a, b)));
                Assert.Equal(a == b, ExactOrder.Equal(a, b));
                Assert.Equal(a < b, ExactOrder.Less(a, b));
                Assert.Equal(a <= b, ExactOrder.LessOrEqual(a, b));
                Assert.Equal(a > b, ExactOrder.Greater(a, b));
                Assert.Equal(a >= b, ExactOrder.GreaterOrEqual(a, b));
                Assert.Equal(DoubleToUInt64Bits(Math.Max(a, b)), DoubleToUInt64Bits(ExactOrder.Max(a, b)));
                Assert.Equal(DoubleToUInt64Bits(Math.Min(a, b)), DoubleToUInt64Bits(ExactOrder.Min(a, b)));
            }
    }

    [Fact]
    public void ComparerAgreesWithTheDefaultComparerInGradualMode()
    {
        // Sorted and hashed collections of positions keep their order and identity when they switch to the comparer.
        double[] values = Edges();
        foreach (double a in values)
            foreach (double b in values)
            {
                Assert.Equal(Math.Sign(Comparer<double>.Default.Compare(a, b)),
                    Math.Sign(ExactPositionComparer.Instance.Compare(a, b)));
                Assert.Equal(EqualityComparer<double>.Default.Equals(a, b), ExactPositionComparer.Instance.Equals(a, b));
            }
    }

    [Fact]
    public void ComparerIdentifiesBothZerosAndSeparatesNeighbouringSubnormals()
    {
        ExactPositionComparer comparer = ExactPositionComparer.Instance;
        Assert.True(comparer.Equals(0d, -0d));
        Assert.Equal(comparer.GetHashCode(0d), comparer.GetHashCode(-0d));
        Assert.False(comparer.Equals(0d, Epsilon));
        Assert.True(comparer.Compare(0d, Epsilon) < 0);
        Assert.True(comparer.Compare(Epsilon, 2 * Epsilon) < 0);
        var set = new SortedSet<double>(comparer) { Epsilon, 0d, -0d, 2 * Epsilon };
        Assert.Equal(new[] { 0d, Epsilon, 2 * Epsilon }, set);
    }

    [Fact]
    public void GradualArithmeticIsBitwiseTheNativeResultInGradualMode()
    {
        double[] values = Edges();
        foreach (double a in values)
            foreach (double b in values)
            {
                Assert.Equal(DoubleToUInt64Bits(a + b), DoubleToUInt64Bits(GradualArithmetic.Add(a, b)));
                Assert.Equal(DoubleToUInt64Bits(a - b), DoubleToUInt64Bits(GradualArithmetic.Subtract(a, b)));
                Assert.Equal(DoubleToUInt64Bits(a * b), DoubleToUInt64Bits(GradualArithmetic.Multiply(a, b)));
            }
    }

    [Fact]
    public void GradualArithmeticKeepsSubnormalDifferencesAndSignedZeros()
    {
        Assert.Equal(Epsilon, GradualArithmetic.Subtract(Math.BitIncrement(Lambda), Lambda));
        Assert.Equal(DoubleToUInt64Bits(-0d), DoubleToUInt64Bits(GradualArithmetic.Add(-0d, -0d)));
        Assert.Equal(DoubleToUInt64Bits(0d), DoubleToUInt64Bits(GradualArithmetic.Add(-0d, 0d)));
        Assert.Equal(DoubleToUInt64Bits(0d), DoubleToUInt64Bits(GradualArithmetic.Subtract(Epsilon, Epsilon)));
        Assert.Equal(DoubleToUInt64Bits(-0d), DoubleToUInt64Bits(GradualArithmetic.Multiply(-Epsilon, 0.25)));
        Assert.Equal(Epsilon, GradualArithmetic.Multiply(Epsilon, 0.75));
    }
}
