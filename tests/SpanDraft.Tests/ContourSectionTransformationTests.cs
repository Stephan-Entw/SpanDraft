using SpanDraft.Core.Sections;
using SpanDraft.Core.Sections.Geometry;
using SpanDraft.Core.Units;
using Xunit;
using static SpanDraft.Tests.ContourSectionDefinitionTests;
using static SpanDraft.Tests.SectionGeometryTestSupport;

namespace SpanDraft.Tests;

public sealed class ContourSectionTransformationTests
{
    [Theory]
    [InlineData(10, -100, 1, false)]
    [InlineData(26, 0, 2, true)]
    [InlineData(40, 100, 5, false)]
    [InlineData(50, -3, 5, true)]
    [InlineData(52, 0, 5, false)]
    public void CompleteCirclesKeepTheirThinRingPropertiesAfterRotationAndReconstruction(
        int thicknessExponent, int scaleExponent, int segments, bool translated)
    {
        var scale = Math.ScaleB(1, scaleExponent);
        var center = translated ? P(3 * scale, -2 * scale) : P(0, 0);
        var innerScale = scale * (1 - Math.ScaleB(1, -thicknessExponent));
        var outerRadius = 5 * scale;
        var innerRadius = 5 * innerScale;
        var c = new ContourSectionDefinition(new SectionGeometry(
            SplitDisk(scale, center, 1, ArcDirection.Counterclockwise),
            [SplitDisk(innerScale, center, segments, ArcDirection.Clockwise)]));

        // Factored independent annulus formulas, using the exact difference of the stored radii.
        var area = Math.PI * (outerRadius - innerRadius) * (outerRadius + innerRadius);
        var inertia = area * (outerRadius * outerRadius + innerRadius * innerRadius) / 4;

        Check(c, center);
        const double degrees = .37 * (180 / Math.PI);
        var rotated = c.Rotated(degrees);
        var rotatedCenter = Rotate(center, .37);
        Check(rotated, rotatedCenter);
        var mirrored = rotated.MirroredAboutY();
        Check(mirrored, P(rotatedCenter.Y.Meters, -rotatedCenter.Z.Meters));
        var mirroredZ = rotated.MirroredAboutZ();
        Check(mirroredZ, P(-rotatedCenter.Y.Meters, rotatedCenter.Z.Meters));
        var reconstructed = Reconstruct(mirrored);
        SameProperties(mirrored.GeometryProperties, reconstructed.GeometryProperties);
        Assert.Equal(mirrored.Axes.ToArray(), reconstructed.Axes.ToArray());
        Check(reconstructed, P(rotatedCenter.Y.Meters, -rotatedCenter.Z.Meters));

        void Check(ContourSectionDefinition definition, SectionPoint expectedCenter)
        {
            var properties = definition.GeometryProperties;
            AssertAxes(definition, SectionAxisDesignation.Y, SectionAxisDesignation.Z);
            Close(area, properties.Area.SquareMeters);
            Close(expectedCenter.Y.Meters, properties.Centroid.Y.Meters, outerRadius);
            Close(expectedCenter.Z.Meters, properties.Centroid.Z.Meters, outerRadius);
            Close(inertia, properties.Iy.MetersToTheFourth);
            Close(inertia, properties.Iz.MetersToTheFourth);
            Assert.InRange(Math.Abs(properties.Iyz.MetersToTheFourth) / inertia, 0, Epsilon);
            Close(inertia, properties.I1.MetersToTheFourth);
            Close(inertia, properties.I2.MetersToTheFourth);
            foreach (var axis in definition.Axes)
            {
                Close(inertia / outerRadius, axis.PositiveSectionModulus.CubicMeters);
                Close(inertia / outerRadius, axis.NegativeSectionModulus.CubicMeters);
            }
            Assert.All(definition.Geometry.OuterContour.Segments,
                segment => Assert.Equal(outerRadius, Assert.IsType<SectionArc>(segment).Radius.Meters));
            Assert.All(definition.Geometry.Holes[0].Segments,
                segment => Assert.Equal(innerRadius, Assert.IsType<SectionArc>(segment).Radius.Meters));
        }
    }

    [Theory]
    [InlineData(false, 90)]
    [InlineData(false, 135)]
    [InlineData(true, 90)]
    [InlineData(true, 135)]
    public void DirectedSectorsRetainSweepAndConnectivityUnderInverseTransforms(bool major, double degrees)
    {
        var start = P(3, -1);
        var end = P(1, 1);
        var center = P(1, -1);
        var direction = major ? ArcDirection.Clockwise : ArcDirection.Counterclockwise;
        var originalArc = new SectionArc(center, start, end, direction);
        var section = new ContourSectionDefinition(new SectionGeometry(new SectionContour(
            [originalArc, new SectionLine(end, start)])));
        var rotated = section.Rotated(degrees);
        var reflected = rotated.MirroredAboutZ();
        var arc = Assert.IsType<SectionArc>(reflected.Geometry.OuterContour.Segments[0]);
        var line = Assert.IsType<SectionLine>(reflected.Geometry.OuterContour.Segments[1]);
        Assert.Equal(arc.Start, line.End);
        Assert.Equal(arc.End, line.Start);
        Assert.Equal(major ? ArcDirection.Counterclockwise : ArcDirection.Clockwise, arc.Direction);
        Assert.Equal(originalArc.Radius, arc.Radius);
        Close(-originalArc.SweepRadians, arc.SweepRadians);

        var rotatedProperties = rotated.GeometryProperties;
        var reflectedProperties = reflected.GeometryProperties;
        SameIntrinsic(section.GeometryProperties, reflectedProperties);
        Close(rotatedProperties.Iy.MetersToTheFourth, reflectedProperties.Iy.MetersToTheFourth);
        Close(rotatedProperties.Iz.MetersToTheFourth, reflectedProperties.Iz.MetersToTheFourth);
        Close(-rotatedProperties.Iyz.MetersToTheFourth, reflectedProperties.Iyz.MetersToTheFourth,
            rotatedProperties.I1.MetersToTheFourth);

        var restored = reflected.MirroredAboutZ().Rotated(-degrees);
        SameProperties(section.GeometryProperties, restored.GeometryProperties);
        AssertAxes(restored, SectionAxisDesignation.U, SectionAxisDesignation.V);
        var restoredArc = Assert.IsType<SectionArc>(restored.Geometry.OuterContour.Segments[0]);
        Assert.Equal(originalArc.Direction, restoredArc.Direction);
        if (degrees == 90)
        {
            Assert.Equal(P(1, 3), rotated.Geometry.OuterContour.Segments[0].Start);
            Assert.Equal(originalArc.Start, restoredArc.Start);
            Assert.Equal(originalArc.End, restoredArc.End);
            Assert.Equal(originalArc.Center, restoredArc.Center);
        }
        else
        {
            Close(originalArc.Start.Y.Meters, restoredArc.Start.Y.Meters);
            Close(originalArc.Start.Z.Meters, restoredArc.Start.Z.Meters);
        }

        var reconstructed = Reconstruct(reflected);
        Assert.Equal(reflected.Axes.ToArray(), reconstructed.Axes.ToArray());
        SameProperties(reflectedProperties, reconstructed.GeometryProperties);
        Assert.Equal(start, section.Geometry.OuterContour.Segments[0].Start);
    }

    [Fact]
    public void ReflectionsAndQuarterTurnsChangeDirectedModuliAsExpected()
    {
        var section = new ContourSectionDefinition(new SectionGeometry(new SectionContour(
            [new SectionArc(P(0, 0), P(1, 0), P(-1, 0), ArcDirection.Counterclockwise), new SectionLine(P(-1, 0), P(1, 0))])));
        var y = section.GetAxis(SectionAxisDesignation.Y);
        var centroidZ = 4 / (3 * Math.PI);
        var iy = Math.PI / 8 - Math.PI / 2 * centroidZ * centroidZ;
        Close(iy / (1 - centroidZ), y.PositiveSectionModulus.CubicMeters);
        Close(iy / centroidZ, y.NegativeSectionModulus.CubicMeters);

        var reflected = section.MirroredAboutY().GetAxis(SectionAxisDesignation.Y);
        Close(y.PositiveSectionModulus.CubicMeters, reflected.NegativeSectionModulus.CubicMeters);
        Close(y.NegativeSectionModulus.CubicMeters, reflected.PositiveSectionModulus.CubicMeters);

        var edge = Assert.IsType<SectionLine>(section.Geometry.OuterContour.Segments[1]);
        var aligned = section.WithVerticalEdge(edge);
        var vertical = Assert.IsType<SectionLine>(aligned.Geometry.OuterContour.Segments[1]);
        Assert.Equal(P(0, -1), vertical.Start);
        Assert.Equal(P(0, 1), vertical.End);
        Assert.Same(aligned, aligned.WithVerticalEdge(vertical));
        Close(y.PositiveSectionModulus.CubicMeters, aligned.GetAxis(SectionAxisDesignation.Z).NegativeSectionModulus.CubicMeters);
        Close(y.NegativeSectionModulus.CubicMeters, aligned.GetAxis(SectionAxisDesignation.Z).PositiveSectionModulus.CubicMeters);

        var skewed = section.Rotated(31);
        var realigned = skewed.WithVerticalEdge(Assert.IsType<SectionLine>(skewed.Geometry.OuterContour.Segments[1]));
        AssertAxes(realigned, SectionAxisDesignation.Y, SectionAxisDesignation.Z);
        SameProperties(section.Rotated(90).GeometryProperties, realigned.GeometryProperties);
    }

    [Fact]
    public void AlignmentCanSelectAnEdgeOfAHoleAndRejectsAnUnrelatedEdge()
    {
        var section = new ContourSectionDefinition(new SectionGeometry(
            Rectangle(6, 4, -3, -2), [Rectangle(2, 1, -1, -.5)])).Rotated(20);
        var edge = Assert.IsType<SectionLine>(section.Geometry.Holes[0].Segments[0]);
        var aligned = section.WithVerticalEdge(edge);
        var vertical = Assert.IsType<SectionLine>(aligned.Geometry.Holes[0].Segments[0]);
        Close(vertical.Start.Y.Meters, vertical.End.Y.Meters);
        AssertAxes(aligned, SectionAxisDesignation.Y, SectionAxisDesignation.Z);
        Assert.Throws<ArgumentException>("edge", () => section.WithVerticalEdge(new SectionLine(edge.Start, edge.End)));
        Assert.Throws<ArgumentOutOfRangeException>("degrees", () => section.Rotated(double.PositiveInfinity));
    }

    [Fact]
    public void ExplicitRadiusValidatesBothEndpointsAndMultipleTurnsRemainInvalid()
    {
        Assert.Throws<ArgumentException>("radius", () =>
            new SectionArc(P(0, 0), P(1, 0), P(0, 1), ArcDirection.Counterclockwise, Length.FromMeters(2)));
        Assert.Throws<ArgumentException>("end", () =>
            new SectionArc(P(0, 0), P(1, 0), P(0, 2), ArcDirection.Counterclockwise, Length.FromMeters(1)));
        var circle = SplitDisk(1, P(0, 0), 2, ArcDirection.Counterclockwise);
        Assert.Throws<ArgumentException>(() => new SectionContour(circle.Segments.Concat(circle.Segments)));
    }

    [Fact]
    public void DifferentStoredRadiiDoNotTurnAClosedArcChainIntoACompleteCircle()
    {
        // The endpoints still pass the roundoff check, but the support circles are distinct.
        var p = P(5, 0);
        var q = P(-5, 0);
        var center = P(0, 0);
        var contour = new SectionContour([
            new SectionArc(center, p, q, ArcDirection.Counterclockwise, Length.FromMeters(5)),
            new SectionArc(center, q, p, ArcDirection.Counterclockwise, Length.FromMeters(5 * (1 + 32 * Epsilon)))]);
        var section = new ContourSectionDefinition(new SectionGeometry(contour));
        Assert.True(section.Area.SquareMeters > 25 * Math.PI);
        Assert.True(section.GeometryProperties.Centroid.Z.Meters < 0);
    }

    private static SectionContour SplitDisk(double scale, SectionPoint center, int segments, ArcDirection direction)
    {
        (int Y, int Z)[] offsets = segments switch
        {
            1 => [(3, 4)],
            2 => [(3, 4), (-3, -4)],
            _ => [(5, 0), (3, 4), (-4, 3), (-3, -4), (4, -3)]
        };
        if (direction == ArcDirection.Clockwise)
            Array.Reverse(offsets);
        var points = offsets.Select(offset => P(center.Y.Meters + offset.Y * scale, center.Z.Meters + offset.Z * scale)).ToArray();
        return new SectionContour(points.Select((point, i) => new SectionArc(center, point,
            points[(i + 1) % points.Length], direction, Length.FromMeters(5 * scale))));
    }

    private static ContourSectionDefinition Reconstruct(ContourSectionDefinition section) =>
        new(new SectionGeometry(Copy(section.Geometry.OuterContour), section.Geometry.Holes.Select(Copy)));

    private static SectionContour Copy(SectionContour contour) => new(contour.Segments.Select(segment => segment switch
    {
        SectionArc arc => (SectionSegment)new SectionArc(arc.Center, arc.Start, arc.End, arc.Direction, arc.Radius),
        _ => new SectionLine(segment.Start, segment.End)
    }));
}
