using System.Numerics;
using SpanDraft.Import;
using SpanDraft.Import.Placement;
using Xunit;
using Reference = SpanDraft.Tests.CadPlacementReference;

namespace SpanDraft.Tests;

public class CadPlacementTransformTests
{
    [Fact]
    public void ExactOperationsAddNoPlacementError()
    {
        Bounded a = 1.5, b = 2.25, c = 0.5, d = 8;

        Assert.Equal(new Bounded(3.75, 0), a + b);
        Assert.Equal(new Bounded(-0.75, 0), a - b);
        Assert.Equal(new Bounded(4, 0), c * d);
        Assert.Equal(new Bounded(16, 0), d / c);
        Assert.Equal(new Bounded(1.5, 0), Bounded.Sqrt(b));
    }

    [Fact]
    public void RoundedOperationsStayInsideTheirBound()
    {
        var random = new Random(8101);
        for (int i = 0; i < 2_000; i++)
        {
            double x = Sample(random), y = Sample(random);

            AssertContains(Reference.Fixed(x) + Reference.Fixed(y), (Bounded)x + y);
            AssertContains(Reference.Multiply(Reference.Fixed(x), Reference.Fixed(y)), (Bounded)x * y);

            var quotient = (Bounded)x / y;
            // |x / y - q| <= e, multiplied by |y|.
            var residual = Reference.Fixed(x) - Reference.Multiply(Reference.Fixed(quotient.Value), Reference.Fixed(y));
            Assert.True(BigInteger.Abs(residual) <=
                Reference.Multiply(Reference.Fixed(quotient.Error), Reference.Fixed(Math.Abs(y))) + 2);

            var root = Bounded.Sqrt(Math.Abs(x));
            var low = Reference.Fixed(root.Value) - Reference.Fixed(root.Error);
            var high = Reference.Fixed(root.Value) + Reference.Fixed(root.Error);
            Assert.True(Reference.Multiply(low, low) <= Reference.Fixed(Math.Abs(x)) + 2);
            Assert.True(Reference.Multiply(high, high) + 2 >= Reference.Fixed(Math.Abs(x)));
        }
    }

    [Fact]
    public void BoundsPropagateThroughChainedOperations()
    {
        var random = new Random(8102);
        for (int i = 0; i < 500; i++)
        {
            double a = Sample(random), b = Sample(random), c = Sample(random), d = Sample(random);
            var result = ((Bounded)a * b + (Bounded)c * d) * a - (Bounded)b * c * d;
            var (fa, fb, fc, fd) = (Reference.Fixed(a), Reference.Fixed(b), Reference.Fixed(c), Reference.Fixed(d));
            var exact = Reference.Multiply(Reference.Multiply(fa, fb) + Reference.Multiply(fc, fd), fa) -
                Reference.Multiply(Reference.Multiply(fb, fc), fd);

            AssertContains(exact, result);
        }
    }

    [Fact]
    public void QuarterTurnSplitMatchesIndependentPi()
    {
        var split = Reference.Fixed(Trigonometry.QuarterTurnHigh) + Reference.Fixed(Trigonometry.QuarterTurnMiddle) +
            Reference.Fixed(Trigonometry.QuarterTurnLow);

        Assert.True(BigInteger.Abs(split - Reference.QuarterTurn) <= Reference.Fixed(Trigonometry.QuarterTurnError));
    }

    [Theory]
    [InlineData(1e-300)]
    [InlineData(1e-9)]
    [InlineData(0.5)]
    [InlineData(0.7853981633974483)]
    [InlineData(1.5707963267948966)]
    [InlineData(-3.141592653589793)]
    [InlineData(4.71238898038469)]
    [InlineData(6.283185307179586)]
    [InlineData(100.25)]
    [InlineData(-12345.678)]
    [InlineData(1048575.9999)]
    [InlineData(1048576)]
    public void SineAndCosineAreInsideASmallProvenBound(double angle)
    {
        var (sine, cosine) = Trigonometry.SinCos(angle);
        var (expectedSine, expectedCosine) = Reference.SinCos(Reference.Fixed(angle));

        AssertContains(expectedSine, sine);
        AssertContains(expectedCosine, cosine);
        Assert.InRange(sine.Error, 0, 8 * Bounded.UnitRoundoff);
        Assert.InRange(cosine.Error, 0, 8 * Bounded.UnitRoundoff);
    }

    [Fact]
    public void SweptAnglesStayInsideTheBound()
    {
        var random = new Random(8103);
        for (int i = 0; i < 500; i++)
        {
            double angle = (random.NextDouble() - 0.5) * (i % 2 == 0 ? 20 : 2_000_000);
            var (sine, cosine) = Trigonometry.SinCos(angle);
            var (expectedSine, expectedCosine) = Reference.SinCos(Reference.Fixed(angle));

            AssertContains(expectedSine, sine);
            AssertContains(expectedCosine, cosine);
        }
    }

    [Fact]
    public void ZeroAngleIsExactAndUnsupportedAnglesAreRejected()
    {
        Assert.Equal((new Bounded(0, 0), new Bounded(1, 0)), Trigonometry.SinCos(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => Trigonometry.SinCos(Math.BitIncrement(Trigonometry.MaximumAngle)));
        Assert.Throws<ArgumentOutOfRangeException>(() => Trigonometry.SinCos(double.NaN));
    }

    [Theory]
    [InlineData(1e-12)]
    [InlineData(0.25)]
    [InlineData(-0.4142135623730950)]
    [InlineData(1)]
    [InlineData(-1.0000000000000002)]
    [InlineData(7.5)]
    [InlineData(-1e8)]
    public void ArcTangentIsInsideASmallProvenBound(double value)
    {
        var result = Trigonometry.ArcTangent(value);
        var center = Reference.Fixed(result.Value);
        var radius = Reference.Fixed(result.Error);

        // The tangent is increasing here, so the true angle lies between the two ends of the bound.
        Assert.True(Offset(center - radius) <= 0);
        Assert.True(Offset(center + radius) >= 0);
        Assert.True(result.Error <= 24 * Bounded.UnitRoundoff * Math.Max(Math.Abs(result.Value), 1e-3));

        BigInteger Offset(BigInteger angle)
        {
            var (sine, cosine) = Reference.SinCos(angle);
            return sine - Reference.Multiply(Reference.Fixed(value), cosine);
        }
    }

    [Theory]
    [InlineData(0, 0, 1, 1, 0, 0, 0, 1, 0)]
    [InlineData(0, 0, 5, 1, 0, 0, 0, 1, 0)]
    [InlineData(0, 0, -1, -1, 0, 0, 0, 1, 0)]
    [InlineData(1, 0, 0, 0, 1, 0, 0, 0, 1)]
    [InlineData(0, 1, 0, -1, 0, 0, 0, 0, 1)]
    [InlineData(0, 0.6, 0.8, -1, 0, 0, 0, -0.8, 0.6)]
    public void ObjectCoordinatesFollowTheArbitraryAxisAlgorithm(double nx, double ny, double nz,
        double xx, double xy, double xz, double yx, double yy, double yz)
    {
        var basis = Assert.NotNull(ObjectBasis.FromNormal(new(nx, ny, nz)));

        AssertNear(new(xx, xy, xz), basis.X);
        AssertNear(new(yx, yy, yz), basis.Y);
    }

    [Fact]
    public void WorldAxisChoiceSwitchesAtOneSixtyFourth()
    {
        // Below the threshold X is world Y x N; above it X is world Z x N.
        var near = Assert.NotNull(ObjectBasis.FromNormal(new(1.0 / 65, 0, 1)));
        var far = Assert.NotNull(ObjectBasis.FromNormal(new(1.0 / 63, 0, 1)));
        double length = Math.Sqrt(1 + 1.0 / (65 * 65));

        AssertNear(new(1 / length, 0, -1.0 / 65 / length), near.X);
        AssertNear(new(0, 1, 0), far.X);
    }

    [Theory]
    [InlineData(false, 1)]
    [InlineData(false, -1)]
    [InlineData(true, 1)]
    [InlineData(true, -1)]
    public void WorldAxisChoiceUsesTheExactStoredNormal(bool alongY, int sign)
    {
        const double component = 1.0 / 64;
        const double justBelowZ = 0.9998779222360098;
        double justAboveZ = Math.BitDecrement(justBelowZ);
        double length = Math.Sqrt(justBelowZ * justBelowZ + component * component);
        int zSign = alongY ? sign : 1;

        BoundedVector Normal(double z) => alongY ? new(0, sign * component, zSign * z) : new(sign * component, 0, z);

        var near = Assert.NotNull(ObjectBasis.FromNormal(Normal(justBelowZ)));
        var far = Assert.NotNull(ObjectBasis.FromNormal(Normal(justAboveZ)));

        AssertNear(alongY ? new(zSign, 0, 0) : new(justBelowZ / length, 0, -sign * component / length), near.X);
        AssertNear(alongY ? new(-sign, 0, 0) : new(0, sign, 0), far.X);
    }

    [Fact]
    public void WorldAxisChoiceUsesTheFullNormalBounds()
    {
        const double component = 1.0 / 64;
        const double nearZ = 0.9998779222360098;
        double farZ = Math.BitDecrement(nearZ);
        double error = nearZ - farZ;

        Assert.Null(ObjectBasis.FromNormal(new(component, 0, new(nearZ, error))));
        Assert.Null(ObjectBasis.FromNormal(new(0, -component, new(farZ, error))));
        var near = Assert.NotNull(ObjectBasis.FromNormal(new(component, 0, new(Math.BitIncrement(nearZ), error))));
        var far = Assert.NotNull(ObjectBasis.FromNormal(new(0, component, new(Math.BitDecrement(farZ), error))));
        Assert.True(near.X.X.Value > 0.99);
        AssertNear(new(-1, 0, 0), far.X);
    }

    [Fact]
    public void WorldZIsCertainWhenTheTwoNearConditionsCannotHoldTogether()
    {
        // Each component can meet its own condition at the other component's upper bound.
        // Neither can meet it as the larger component, so the pair cannot be near world Z.
        const double lower = 1.0 / 64;
        double error = Math.ScaleB(1, -30);
        Bounded horizontal = new(lower + error, error);
        double z = Math.BitDecrement(Math.Sqrt(1 - 2 * lower * lower));
        var basis = Assert.NotNull(ObjectBasis.FromNormal(new(horizontal, horizontal, z)));

        double diagonal = Math.Sqrt(0.5);
        AssertNear(new(-diagonal, diagonal, 0), basis.X);
    }

    [Fact]
    public void TheDyadicAxisThresholdIsStrictAtEquality()
    {
        // A nontrivial dyadic vector cannot satisfy 4095*x² = y² + z².
        // Test the strict comparison directly on its squared terms.
        Assert.False(ObjectBasis.IsBelowAxisThreshold(1, Math.BitDecrement(4095)));
        Assert.False(ObjectBasis.IsBelowAxisThreshold(1, 4095));
        Assert.True(ObjectBasis.IsBelowAxisThreshold(1, Math.BitIncrement(4095)));
    }

    [Fact]
    public void ConvertingADyadicNormalComponentBoundsBothSourcesOfError()
    {
        var component = (Dyadic)0.9998779222360098 * 1.5;
        double inherited = Math.ScaleB(1, -56);
        var converted = component.ToBounded(-1, inherited);
        var residual = (component * 0.5 - converted.Value).Abs();

        Assert.True(residual.Sign > 0);
        Assert.False((residual + (Dyadic)(inherited * 0.5)).Exceeds(converted.Error));
        Assert.Equal(new Bounded(1, 0), ((Dyadic)2.0).ToBounded(-1, default));
        Assert.Equal(new Bounded(0, double.Epsilon), ((Dyadic)double.Epsilon).ToBounded(-1, default));
    }

    [Fact]
    public void ObjectCoordinatesAreRightHandedAndOrthonormal()
    {
        var random = new Random(8104);
        for (int i = 0; i < 500; i++)
        {
            double scale = i % 3 == 0 ? 1.0 / 128 : 1;
            var basis = Assert.NotNull(ObjectBasis.FromNormal(new(
                (random.NextDouble() - 0.5) * scale, (random.NextDouble() - 0.5) * scale, random.NextDouble() - 0.5)));

            foreach (var axis in new[] { basis.X, basis.Y, basis.Z })
                Assert.Equal(1, axis.Dot(axis).Value, 14);
            Assert.Equal(0, basis.X.Dot(basis.Y).Value, 14);
            Assert.Equal(0, basis.Y.Dot(basis.Z).Value, 14);
            AssertNear(basis.Z.Point, basis.X.Cross(basis.Y));
        }
    }

    [Fact]
    public void DegenerateNormalsHaveNoObjectCoordinates()
    {
        Assert.Null(ObjectBasis.FromNormal(new(0, 0, 0)));
        Assert.Null(ObjectBasis.FromNormal(new(double.NaN, 0, 1)));
        Assert.Null(ObjectBasis.FromNormal(new(0, double.PositiveInfinity, 1)));
        Assert.NotNull(ObjectBasis.FromNormal(new(1e300, 1e300, 0)));
        Assert.NotNull(ObjectBasis.FromNormal(new(double.Epsilon, 0, 0)));
    }

    [Fact]
    public void IdentityKeepsDrawingSpaceValuesBitIdentical()
    {
        var point = new RawPoint(-0.0, 0.1, 1e-310);

        var placed = AffinePlacement.Identity.TransformPoint(point);

        Assert.Equal(BitConverter.DoubleToInt64Bits(-0.0), BitConverter.DoubleToInt64Bits(placed.X));
        Assert.Equal(new PlacedPoint(-0.0, 0.1, 1e-310), placed);
        Assert.Equal(new Bounded(0.1, 0), AffinePlacement.Identity.Point(BoundedVector.Exact(point)).Y);
    }

    [Fact]
    public void PlacementsCannotBeConstructedSingular()
    {
        Assert.Empty(typeof(AffinePlacement).GetConstructors());
        var origin = new BoundedVector(0, 0, 0);

        Assert.Null(AffinePlacement.TryCreate(new(0, 0, 0), new(0, 1, 0), new(0, 0, 1), origin));
        // Every column is non-zero, but the columns span only a plane.
        Assert.Null(AffinePlacement.TryCreate(new(1, 0, 0), new(0, 1, 0), new(1, 1, 0), origin));
        Assert.Null(AffinePlacement.TryCreate(new(1, 2, 3), new(2, 4, 6), new(0, 0, 1), origin));
        // A determinant inside its own roundoff bound is not a proof of non-singularity.
        Assert.Null(AffinePlacement.TryCreate(new(0.1, 0.2, 0.3), new(0.4, 0.5, 0.6), new(0.7, 0.8, 0.9), origin));
        Assert.Null(AffinePlacement.TryCreate(new(double.PositiveInfinity, 0, 0), new(0, 1, 0), new(0, 0, 1), origin));
        Assert.Null(AffinePlacement.TryCreate(new(1, 0, 0), new(0, 1, 0), new(0, 0, 1), new(double.NaN, 0, 0)));
        Require(AffinePlacement.TryCreate(new(1e200, 0, 0), new(0, 1e-200, 0), new(0, 0, -1), origin));
        Require(AffinePlacement.TryCreate(new(1, 0, 0), new(1, 1e-12, 0), new(0, 0, 1), origin));
    }

    [Fact]
    public void CompositionAppliesTheLocalPlacementFirst()
    {
        var parent = Require(AffinePlacement.TryCreate(new(2, 0, 0), new(0, 1, 0), new(0, 0, 1), new(10, 0, 0)));
        var local = Require(AffinePlacement.TryCreate(new(0, 1, 0), new(-1, 0, 0), new(0, 0, 1), new(1, 2, 0)));

        var composed = Require(parent.TryCompose(local));

        Assert.Equal(new PlacedPoint(-4, 5, 7), local.TransformPoint(new(3, 5, 7)));
        Assert.Equal(new PlacedPoint(2, 5, 7), parent.TransformPoint(new(-4, 5, 7)));
        Assert.Equal(new PlacedPoint(2, 5, 7), composed.TransformPoint(new(3, 5, 7)));
    }

    [Fact]
    public void NestedAnisotropyKeepsShear()
    {
        var (sine, cosine) = Trigonometry.SinCos(Math.PI / 6);
        var stretch = Require(AffinePlacement.TryCreate(new(3, 0, 0), new(0, 1, 0), new(0, 0, 1), new(0, 0, 0)));
        var turn = Require(AffinePlacement.TryCreate(
            new(cosine, sine, 0), new(-sine, cosine, 0), new(0, 0, 1), new(0, 0, 0)));

        var composed = Require(stretch.TryCompose(turn));

        double dot = composed.XAxis.X * composed.YAxis.X + composed.XAxis.Y * composed.YAxis.Y;
        Assert.Equal(-8 * 0.5 * Math.Sqrt(3) / 2, dot, 14);
    }

    [Fact]
    public void InsertCellRotatesButDoesNotScaleTheGridOffset()
    {
        var basis = Assert.NotNull(ObjectBasis.FromNormal(new(0, 0, 1)));
        var (sine, cosine) = Trigonometry.SinCos(Math.PI / 2);

        var cell = Require(AffinePlacement.TryCreateInsertCell(
            basis, new(10, 20, 0), sine, cosine, new(2, 3, 1), new(1, 1, 0), 5, 7));

        // Base point: insertion plus the grid offset (5, 7) turned by 90 degrees.
        var origin = cell.TransformPoint(new(1, 1, 0));
        Assert.Equal(3, origin.X, 12);
        Assert.Equal(25, origin.Y, 12);
        var tip = cell.TransformPoint(new(2, 1, 0));
        Assert.Equal(3, tip.X, 12);
        Assert.Equal(27, tip.Y, 12);
    }

    private static T Require<T>(T? value) where T : class
    {
        Assert.NotNull(value);
        return value!;
    }

    private static double Sample(Random random) =>
        (random.NextDouble() - 0.5) * Math.ScaleB(1, random.Next(-30, 31));

    private static void AssertContains(BigInteger exact, Bounded value) =>
        Assert.True(BigInteger.Abs(exact - Reference.Fixed(value.Value)) <= Reference.Fixed(value.Error) + 2,
            $"{value.Value:R} does not contain the reference within {value.Error:R}.");

    private static void AssertNear(PlacedPoint expected, BoundedVector actual)
    {
        Assert.Equal(expected.X, actual.X.Value, tolerance: 1e-14);
        Assert.Equal(expected.Y, actual.Y.Value, tolerance: 1e-14);
        Assert.Equal(expected.Z, actual.Z.Value, tolerance: 1e-14);
    }
}
