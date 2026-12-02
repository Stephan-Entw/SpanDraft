using SpanDraft.Core.Sections.Geometry;
using SpanDraft.Core.Units;
using Xunit;

namespace SpanDraft.Tests;

public sealed class SectionGeometryCancellationTests
{
    private static SectionPoint P(double y, double z) => SectionPoint.FromMeters(y, z);

    private static SectionArc Arc(SectionPoint center, SectionPoint start, SectionPoint end, double radius) =>
        new(center, start, end, ArcDirection.Counterclockwise, Length.FromMeters(radius));

    private static SectionContour Disk(double center, double radius, int side)
    {
        var anchor = P(center + side * radius, 0);
        return new([Arc(P(center, 0), anchor, anchor, radius)]);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(1)]
    public void EccentricThinRingRetainsCentroidTensorAndBothFiberSides(int side)
    {
        var radius = Math.BitDecrement(1d);
        var offset = Math.ScaleB(1d, -55);
        var result = new SectionGeometry(Disk(0, 1, side), [Disk(offset, radius, side)]).CalculateProperties();

        // Independent annulus formulas, factored before the binary64 arithmetic.
        var difference = (1 - radius) * (1 + radius);
        var area = Math.PI * difference;
        var center = -radius * radius * (offset / difference);
        var iy = area * (1 + radius * radius) / 4;
        var iz = iy - Math.PI * offset * offset * radius * radius - area * center * center;
        Close(area, result.Area.SquareMeters);
        Close(center, result.Centroid.Y.Meters);
        Assert.Equal(0, result.Centroid.Z.Meters);
        Close(iy, result.Iy.MetersToTheFourth);
        Close(iz, result.Iz.MetersToTheFourth);
        Close(iy, result.I1.MetersToTheFourth);
        Close(iz, result.I2.MetersToTheFourth);
        Close(iz / (1 - center), result.W2Positive.CubicMeters);
        Close(iz / (1 + center), result.W2Negative.CubicMeters);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void AlmostCompleteHoleRetainsThinRingMoments(bool subdivide, bool reverse)
    {
        var radius = Math.BitDecrement(1d);
        var start = P(radius, 0);
        var end = P(radius, -radius * Math.ScaleB(1d, -53));
        var origin = P(0, 0);
        var mid = P(-radius, 0);
        var hole = new SectionContour(subdivide
            ? [Arc(origin, mid, end, radius), new SectionLine(end, start), Arc(origin, start, mid, radius)]
            : [Arc(origin, start, end, radius), new SectionLine(end, start)]);
        var result = new SectionGeometry(Disk(0, 1, 1), [reverse ? hole.Reversed() : hole]).CalculateProperties();

        // The omitted cap changes relative area and moments by less than 10^-32.
        // The unrounded reference centroid is reproduced by validation/investigations/section_geometry_oracle.py.
        Close(6.9757369960172634e-16, result.Area.SquareMeters);
        Close(1.6347801103889471e-34, result.Centroid.Y.Meters, 1);
        Close(-9.074852593765321e-51, result.Centroid.Z.Meters, 1);
        Close(3.4878684980086313e-16, result.Iy.MetersToTheFourth);
        Close(3.4878684980086313e-16, result.Iz.MetersToTheFourth);
        Close(3.4878684980086313e-16, result.W1Positive.CubicMeters);
        Close(3.4878684980086313e-16, result.W2Negative.CubicMeters);
    }

    [Fact]
    public void DistinctSecondIntersectionAtSharedEndpointIsRejected()
    {
        var start = P(1, 0);
        var end = P(0, 1);
        var outside = P(2, 2);
        var near = P(1 - Math.ScaleB(1d, -52), 0.125);
        SectionSegment[] segments =
        [
            Arc(P(0, 0), start, end, 1),
            new SectionLine(end, outside),
            new SectionLine(outside, near),
            new SectionLine(near, start)
        ];
        // For S + tV on the last line the roots are 0 and -2*S·V/(V·V).
        Assert.Throws<ArgumentException>(() => new SectionContour(segments));
        Assert.Throws<ArgumentException>(() => new SectionContour(segments.Reverse().Select(s => s.Reversed())));
    }

    [Fact]
    public void LensUsesTheUniqueIrrationalCircleIntersections()
    {
        var up = P(0, Math.Sqrt(3) / 2);
        var down = P(0, -Math.Sqrt(3) / 2);
        var lens = new SectionContour([Arc(P(-0.5, 0), down, up, 1), Arc(P(0.5, 0), up, down, 1)]);
        var actual = new SectionGeometry(lens).CalculateProperties();
        var expected = new SectionGeometry(lens.Reversed()).CalculateProperties();
        Close(2 * Math.PI / 3 - Math.Sqrt(3) / 2, actual.Area.SquareMeters);
        Close(0, actual.Centroid.Y.Meters, 1);
        Close(0, actual.Centroid.Z.Meters, 1);
        Close(Math.Sqrt(3) / 2, actual.Axis1PositiveDistance.Meters);
        Close(0.5, actual.Axis2PositiveDistance.Meters);
        Close(expected.Iy.MetersToTheFourth, actual.Iy.MetersToTheFourth);
        Close(expected.Iz.MetersToTheFourth, actual.Iz.MetersToTheFourth);
        Close(expected.W1Negative.CubicMeters, actual.W1Negative.CubicMeters);
        Close(expected.W2Positive.CubicMeters, actual.W2Positive.CubicMeters);
    }

    [Fact]
    public void RoundedTangentVertexResolvesWithoutChangingItsTracesOrCircleRadii()
    {
        var joint = P(0.6, 0.8);
        var negative = P(-0.6, -0.8);
        var far = P(5.4, 7.2);
        var lowerFar = P(8.6, 4.8);
        var lowerNear = P(2.6, -3.2);
        var left = new SectionArc(P(0, 0), negative, joint, ArcDirection.Clockwise, Length.FromMeters(1));
        var right = new SectionArc(P(3, 4), joint, far, ArcDirection.Clockwise, Length.FromMeters(4));
        var contour = new SectionContour([left, right,
            new SectionLine(far, lowerFar), new SectionLine(lowerFar, lowerNear), new SectionLine(lowerNear, negative)]);
        var actual = new SectionGeometry(contour).CalculateProperties();
        Close(40 + 17 * Math.PI / 2, actual.Area.SquareMeters);
        Assert.Equal(joint, contour.Segments[0].End);
        Assert.Equal(joint, contour.Segments[1].Start);
        Close(actual.Area.SquareMeters, new SectionGeometry(contour.Reversed()).CalculateProperties().Area.SquareMeters);
    }

    [Fact]
    public void PositiveSubnormalMomentsRoundOnceAtTheSiBoundary()
    {
        var size = Math.ScaleB(1d, -267);
        var a = P(0, 0);
        var b = P(2 * size, 0);
        var c = P(2 * size, size);
        var d = P(0, size);
        var actual = new SectionGeometry(new SectionContour(
            [new SectionLine(a, b), new SectionLine(b, c), new SectionLine(c, d), new SectionLine(d, a)]))
            .CalculateProperties();

        // I_y = (2/12) 2^-1068 and I_z = (8/12) 2^-1068.
        // In units of the least subnormal the exact values are 32/3 and 128/3.
        Assert.Equal(11 * double.Epsilon, actual.Iy.MetersToTheFourth);
        Assert.Equal(43 * double.Epsilon, actual.Iz.MetersToTheFourth);
    }

    private static void Close(double expected, double actual, double? scale = null)
    {
        var budget = Math.ScaleB(scale ?? Math.Abs(expected), -44);
        Assert.True(Math.Abs(expected - actual) <= budget,
            $"Expected {expected:R}, got {actual:R}, with error limit {budget:R}.");
    }
}
