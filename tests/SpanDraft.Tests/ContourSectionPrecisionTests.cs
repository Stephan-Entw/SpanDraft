using SpanDraft.Core.Sections;
using SpanDraft.Core.Sections.Geometry;
using SpanDraft.Core.Units;
using Xunit;
using static SpanDraft.Tests.ContourSectionDefinitionTests;
using static SpanDraft.Tests.SectionGeometryTestSupport;

namespace SpanDraft.Tests;

public sealed class ContourSectionPrecisionTests
{
    [Fact]
    public void FullCircleWitnessesCannotHideNestedHoles()
    {
        var outer = Disk(0, 0, 3);
        var inner = Disk(0, 0, 1, 1 + 16 * Epsilon);
        var enclosing = Disk(0, 0, 1 + 8 * Epsilon, 1 + 24 * Epsilon, split: true);
        Assert.Throws<ArgumentException>(() => new SectionGeometry(outer, [inner, enclosing]));
        Assert.Throws<ArgumentException>(() => new SectionGeometry(outer, [enclosing, inner]));
    }

    [Theory]
    [InlineData(-120)]
    [InlineData(0)]
    [InlineData(120)]
    public void CanonicalCirclePredicatesDistinguishContactFromRepresentableGaps(int exponent)
    {
        var s = Math.ScaleB(1, exponent);
        var smaller = Math.BitDecrement(s);
        var outer = Disk(0, 0, 2 * s);
        // R - r rounds to s in binary64, but its exact value exceeds s.
        var contained = new SectionGeometry(outer, [Disk(s, 0, smaller, split: true)]);
        Assert.Single(contained.Holes);
        Assert.Throws<ArgumentException>(() => new SectionGeometry(outer, [Disk(s, 0, s)]));
        Assert.Throws<ArgumentException>(() => new SectionGeometry(outer, [Disk(s, 0, Math.BitIncrement(s))]));
        Assert.Single(new SectionGeometry(outer, [Disk(0, 0, Math.BitDecrement(2 * s))]).Holes);
        Assert.Throws<ArgumentException>(() => new SectionGeometry(outer, [Disk(0, 0, 2 * s)]));

        var envelope = Disk(0, 0, 5 * s);
        var left = Disk(0, 0, s);
        // The exact radius sum is smaller than the center separation, even when both round to 2s.
        Assert.Equal(2, new SectionGeometry(envelope, [left, Disk(2 * s, 0, smaller)]).Holes.Count);
        Assert.Throws<ArgumentException>(() => new SectionGeometry(envelope, [left, Disk(2 * s, 0, s)]));
        Assert.Throws<ArgumentException>(() => new SectionGeometry(envelope, [left, Disk(2 * s, 0, Math.BitIncrement(s))]));
        Assert.Equal(2, new SectionGeometry(envelope,
            [left, Disk(Math.BitIncrement(2 * s), 0, Math.BitIncrement(s), split: true)]).Holes.Count);
        // The dyadic squared separation exceeds (2s)^2 by exactly (s*2^-60)^2.
        Assert.Equal(2, new SectionGeometry(envelope, [left, Disk(2 * s, Math.ScaleB(s, -60), s)]).Holes.Count);
    }

    [Fact]
    public void CircleAgainstLinesUsesTheAnalyticRadiusAndPreservesOneUlpOfClearance()
    {
        SectionContour Box(double right) => Polygon(P(-2, -2), P(right, -2), P(right, 2), P(-2, 2));
        var hole = Disk(0, 0, 1, 1 + 8 * Epsilon, split: true);
        Assert.Single(new SectionGeometry(Box(Math.BitIncrement(1)), [hole]).Holes);
        Assert.Throws<ArgumentException>(() => new SectionGeometry(Box(1), [hole]));
        Assert.Throws<ArgumentException>(() => new SectionGeometry(Box(Math.BitDecrement(1)), [hole]));

        var outer = Disk(0, 0, 4);
        var small = Rectangle(.25, .25, -.125, -.125);
        Assert.Throws<ArgumentException>(() => new SectionGeometry(outer, [hole, small]));
        Assert.Throws<ArgumentException>(() => new SectionGeometry(hole, [Rectangle(.5, .5, .75, 0)]));
    }

    [Fact]
    public void MixedContainmentDoesNotRoundAwayTheSideOfTheCircleCenter()
    {
        var hole = Disk(Math.BitDecrement(1), 0, Math.ScaleB(1, -56));
        var polygon = Polygon(P(-2, -2), P(1, -2), P(1, 2), P(-2, 2));
        Assert.Single(new SectionGeometry(polygon, [hole]).Holes);

        var south = P(0, -1);
        var north = P(0, 1);
        var cap = new SectionContour([new SectionLine(P(-2, -1), south),
            new SectionArc(P(0, 0), south, north, ArcDirection.Counterclockwise),
            new SectionLine(north, P(-2, 1)), new SectionLine(P(-2, 1), P(-2, -1))]);
        Assert.Single(new SectionGeometry(cap, [hole]).Holes);
        Assert.Throws<ArgumentException>(() =>
            new SectionGeometry(cap, [Disk(Math.BitIncrement(1), 0, Math.ScaleB(1, -56))]));
    }

    [Fact]
    public void AFullCircleAndAPartialArcConflictOnlyOnTheCoveredPortion()
    {
        var outer = Rectangle(8, 6, -4, -3);
        var disk = Disk(0, 0, 1, split: true);
        var start = P(2, -1);
        var end = P(2, 1);
        SectionContour Half(ArcDirection direction) => new([
            new SectionArc(P(2, 0), start, end, direction), new SectionLine(end, start)]);

        // The two supporting circles touch at (1, 0). That point is only on the left semicircle.
        Assert.Equal(2, new SectionGeometry(outer, [disk, Half(ArcDirection.Counterclockwise)]).Holes.Count);
        Assert.Throws<ArgumentException>(() => new SectionGeometry(outer, [disk, Half(ArcDirection.Clockwise)]));
    }

    [Theory]
    [InlineData(ArcDirection.Counterclockwise)]
    [InlineData(ArcDirection.Clockwise)]
    public void FreeRotationRejectsLossOfTinySweepOrComplement(ArcDirection direction)
    {
        var angle = Math.ScaleB(1, -53);
        var start = P(1, 0);
        var end = P(1, angle);
        var section = Cap(start, end, direction);
        var arc = Assert.IsType<SectionArc>(section.Geometry.OuterContour.Segments[0]);
        Assert.Equal(direction == ArcDirection.Clockwise ? -Math.Tau : angle, arc.SweepRadians);
        Assert.Throws<ArgumentException>(() => section.Rotated(37));

        var exact = section.Rotated(90);
        var moved = Assert.IsType<SectionArc>(exact.Geometry.OuterContour.Segments[0]);
        Assert.Equal(P(0, 1), moved.Start);
        Assert.Equal(P(-angle, 1), moved.End);
        Assert.Equal(direction, moved.Direction);
        Assert.Equal(Length.FromMeters(1), moved.Radius);
        if (direction == ArcDirection.Clockwise)
        {
            Close(Math.PI, exact.Area.SquareMeters);
            Close(Math.PI / 4, exact.GeometryProperties.I2.MetersToTheFourth);
        }
        else
        {
            // Leading term of (theta - sin(theta))/2. The relative correction is O(theta^2).
            Close(angle * angle * angle / 12, exact.Area.SquareMeters);
        }
    }

    [Theory]
    [InlineData(ArcDirection.Counterclockwise)]
    [InlineData(ArcDirection.Clockwise)]
    public void ARepresentableFreeRotationRetainsTheAnalyticalDiskOrCapArea(ArcDirection direction)
    {
        const double theta = .1;
        var section = Cap(P(1, 0), P(Math.Cos(theta), Math.Sin(theta)), direction);
        var rotated = section.Rotated(37);
        // Independent Taylor evaluation of (theta - sin(theta))/2.
        var theta2 = theta * theta;
        var cap = theta * theta2 / 12 * (1 - theta2 / 20 + theta2 * theta2 / 840 -
            Math.Pow(theta2, 3) / 60480 + Math.Pow(theta2, 4) / 6652800);
        Close(direction == ArcDirection.Counterclockwise ? cap : Math.PI - cap, rotated.Area.SquareMeters);
        SameIntrinsic(section.GeometryProperties, rotated.GeometryProperties);
    }

    [Fact]
    public void LossOfThicknessIsRejectedEvenForContoursWithoutArcs()
    {
        var section = new ContourSectionDefinition(new SectionGeometry(Rectangle(1, Math.ScaleB(1, -24), 1, 1)));
        Assert.Throws<ArgumentException>(() => section.Rotated(31));
        SameIntrinsic(section.GeometryProperties, section.Rotated(90).GeometryProperties);
    }

    [Fact]
    public void TheSectionInvariantCheckCannotHideDistortionOfASmallHole()
    {
        var height = Math.ScaleB(1, -40);
        var hole = Polygon(P(1, 1), P(2, 1 + height), P(3, 1));
        var section = new ContourSectionDefinition(new SectionGeometry(Rectangle(10, 10, -5, -5), [hole]));
        Assert.Throws<ArgumentException>(() => section.Rotated(31));
        var exact = section.Rotated(90);
        Close(height, new SectionGeometry(exact.Geometry.Holes[0]).CalculateProperties().Area.SquareMeters);
    }

    [Fact]
    public void AnExactQuarterTurnPreservesTheAnalyticalMomentsOfAShallowCap()
    {
        const double half = 1e-5;
        var section = Cap(P(Math.Cos(half), -Math.Sin(half)), P(Math.Cos(half), Math.Sin(half)),
            ArcDirection.Counterclockwise);
        var rotated = section.Rotated(90);
        var h2 = half * half;
        // Independent expansions for the centered cap. The omitted relative terms are O(h^4).
        Close(Math.Pow(half, 3) * (2d / 3 - 2d / 15 * h2), rotated.Area.SquareMeters);
        Close(Math.Pow(half, 5) * (2d / 15 - 4d / 63 * h2), rotated.GeometryProperties.I1.MetersToTheFourth);
        Close(Math.Pow(half, 7) * (2d / 175 - 32d / 7875 * h2), rotated.GeometryProperties.I2.MetersToTheFourth);
    }

    [Theory]
    [InlineData(3, 4, -120, false)]
    [InlineData(3, -4, 0, true)]
    [InlineData(-3, 4, 120, true)]
    [InlineData(-3, -4, 0, false)]
    public void AlignmentOfAnExactAnisotropicRectangleUsesItsUnnormalizedEdge(
        int a, int b, int scaleExponent, bool reversed)
    {
        var s = Math.ScaleB(1, scaleExponent);
        var t = Math.ScaleB(1, -16);
        var start = P(5 * s, -10 * s);
        var end = P((5 + a) * s, (-10 + b) * s);
        var contour = Polygon(start, end, P((5 + a - b * t) * s, (-10 + b + a * t) * s),
            P((5 - b * t) * s, (-10 + a * t) * s));
        if (reversed)
            contour = contour.Reversed();
        var index = Array.FindIndex(contour.Segments.ToArray(),
            segment => segment.Start == (reversed ? end : start) && segment.End == (reversed ? start : end));
        var section = new ContourSectionDefinition(new SectionGeometry(contour));
        var aligned = section.WithVerticalEdge(Assert.IsType<SectionLine>(contour.Segments[index]));
        var edge = Assert.IsType<SectionLine>(aligned.Geometry.OuterContour.Segments[index]);
        Assert.Equal(edge.Start.Y, edge.End.Y);
        Assert.Same(aligned, aligned.WithVerticalEdge(edge));
        AssertAxes(aligned, SectionAxisDesignation.Y, SectionAxisDesignation.Z);
        Close(25 * t * s * s, aligned.Area.SquareMeters);
        Close(Math.ScaleB(625 * t / 12, 4 * scaleExponent),
            aligned.GetAxis(SectionAxisDesignation.Y).SecondMomentOfArea.MetersToTheFourth);
        Close(Math.ScaleB(625 * t * t * t / 12, 4 * scaleExponent),
            aligned.GetAxis(SectionAxisDesignation.Z).SecondMomentOfArea.MetersToTheFourth);
    }

    [Fact]
    public void ExactOriginEdgeAlignmentDoesNotIntroduceCoupling()
    {
        var t = Math.ScaleB(1, -16);
        var contour = Polygon(P(0, 0), P(3, 4), P(3 - 4 * t, 4 + 3 * t), P(-4 * t, 3 * t));
        var section = new ContourSectionDefinition(new SectionGeometry(contour));
        var aligned = section.WithVerticalEdge(Assert.IsType<SectionLine>(contour.Segments[0]));
        Assert.Equal(P(0, 5), aligned.Geometry.OuterContour.Segments[0].End);
        AssertAxes(aligned, SectionAxisDesignation.Y, SectionAxisDesignation.Z);
    }

    private static ContourSectionDefinition Cap(SectionPoint start, SectionPoint end, ArcDirection direction) =>
        new(new SectionGeometry(new SectionContour(
            [new SectionArc(P(0, 0), start, end, direction, Length.FromMeters(1)), new SectionLine(end, start)])));

    private static SectionContour Disk(double y, double z, double radius, double? anchor = null, bool split = false)
    {
        var center = P(y, z);
        var start = P(y, z + (anchor ?? radius));
        var opposite = P(y, z - (anchor ?? radius));
        var r = Length.FromMeters(radius);
        return new SectionContour(split
            ? [new SectionArc(center, start, opposite, ArcDirection.Counterclockwise, r),
               new SectionArc(center, opposite, start, ArcDirection.Counterclockwise, r)]
            : [new SectionArc(center, start, start, ArcDirection.Counterclockwise, r)]);
    }
}
