using SpanDraft.Core.Sections.Geometry;
using SpanDraft.Core.Sections.Parametric;
using Xunit;
using static SpanDraft.Tests.ParametricSectionTestSupport;
using static SpanDraft.Tests.SectionGeometryTestSupport;

namespace SpanDraft.Tests;

/// <summary>
/// docs/DOMAIN.md#cross-section-geometry: contact and gaps of contours whose coordinates are rounded by a rotation and an
/// offset, arcs whose endpoints are, and long chains of elements.
/// </summary>
public sealed class SectionGeometryContactTests
{
    private const double Gap = 1e-12;

    private static SectionArc Arc(double y, double z, double startY, double startZ, double endY, double endZ,
        ArcDirection direction = ArcDirection.Counterclockwise) => new(P(y, z), P(startY, startZ), P(endY, endZ), direction);

    private static SectionLine Line(double y, double z, double endY, double endZ) => new(P(y, z), P(endY, endZ));

    private static SectionContour Plate() => Rectangle(.1, .06);

    // Two boundary parts at the distance g, touching for g = 0 and overlapping for a negative g.
    private static (SectionContour Outer, SectionContour[] Holes) Parts(string name, double g)
    {
        switch (name)
        {
            case "bore at a straight edge":
                return (Plate(), [Circle(.01, .05, .01 + g, fullTurn: true)]);
            case "bore of quarter arcs at a straight edge":
                return (Plate(), [Circle(.01, .05, .01 + g)]);
            case "bore in a round bar":
                return (Circle(.05, .05, .05, fullTurn: true), [Circle(.02, .08 - g, .05, fullTurn: true)]);
            case "two bores":
                return (Plate(), [Circle(.01, .03, .03), Circle(.015, .055 + g, .03, fullTurn: true)]);
            case "flat vertex on an edge":
                return (Plate(), [Polygon(P(.05, g), P(.09, .00004 + g), P(.05, .03), P(.01, .00004 + g))]);
            case "vertex on an edge of the same contour":
                return (Polygon(P(0, 0), P(.1, 0), P(.1, .06), P(.09, 4e-6 + g), P(.05, g), P(.01, 4e-6 + g), P(0, .06)), []);
            case "vertex on a round bar":
                double r = .05 - g;
                return (Circle(.05, .05, .05, fullTurn: true), [Polygon(P(.05, .05), P(.05 + r * Math.Cos(-.02), .05 + r * Math.Sin(-.02)),
                    P(.05 + r, .05), P(.05 + r * Math.Cos(.02), .05 + r * Math.Sin(.02)))]);
            case "round nose on an edge of the same contour":
                return (new([Line(0, 0, .1, 0), Line(.1, 0, .1, .06), Line(.1, .06, .06, .06), Line(.06, .06, .06, .01 + g),
                    Arc(.05, .01 + g, .06, .01 + g, .04, .01 + g, ArcDirection.Clockwise), Line(.04, .01 + g, .04, .06),
                    Line(.04, .06, 0, .06), Line(0, .06, 0, 0)]), []);
            default:
                throw new ArgumentOutOfRangeException(nameof(name));
        }
    }

    public static TheoryData<string> Contacts => new("bore at a straight edge", "bore of quarter arcs at a straight edge",
        "bore in a round bar", "two bores", "flat vertex on an edge", "vertex on an edge of the same contour",
        "vertex on a round bar", "round nose on an edge of the same contour");

    [Theory]
    [MemberData(nameof(Contacts))]
    public void RoundedCoordinatesNeitherHideAContactNorCloseAGap(string name)
    {
        var random = new Random(20261224);
        for (int i = 0; i < 200; i++)
        {
            // Every placement rounds the coordinates of the touching parts differently.
            double angle = i == 0 ? 0 : random.NextDouble() * Math.Tau;
            double y = i == 0 ? 0 : random.NextDouble() / 10, z = i == 0 ? 0 : random.NextDouble() / 10;
            SectionPoint Placed(SectionPoint point)
            {
                var turned = Rotate(point, angle);
                return P(turned.Y.Meters + y, turned.Z.Meters + z);
            }
            SectionGeometry Build(double gap)
            {
                var (outer, holes) = Parts(name, gap);
                return new(Transform(outer, Placed), holes.Select(hole => Transform(hole, Placed)));
            }
            Assert.Throws<ArgumentException>(() => Build(0));
            Assert.Throws<ArgumentException>(() => Build(-Gap));
            Assert.True(Build(Gap).CalculateProperties().Area.SquareMeters > 0);
        }
    }

    [Fact]
    public void AxisParallelContoursAreDecidedExactly()
    {
        double thin = Math.ScaleB(1, -100);
        Assert.Equal(thin, new SectionGeometry(Rectangle(1, thin)).CalculateProperties().Area.SquareMeters);
        var outer = Rectangle(1, 1);
        double next = Math.BitIncrement(.5);
        _ = new SectionGeometry(outer, [Rectangle(.25, .25, .25, .25), Polygon(P(next, .25), P(.75, .25), P(.75, .5), P(next, .5))]);
        Assert.Throws<ArgumentException>(() => new SectionGeometry(outer, [Rectangle(.25, .25, .25, .25), Rectangle(.25, .125, .5, .3)]));
        Assert.Throws<ArgumentException>(() => Polygon(P(0, 0), P(1, 0), P(.5, 0), P(.5, 1)));
        // A vertex of the contour inside one of its own edges.
        Assert.Throws<ArgumentException>(() => Polygon(P(0, 0), P(3, 0), P(3, 1), P(2, 1), P(2, 0), P(1, 0), P(1, 1), P(0, 1)));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(7)]
    [InlineData(64)]
    [InlineData(4096)]
    public void AResidualEdgeBetweenTangentArcsIsNoContact(int units)
    {
        // A capsule whose width exceeds its two radii by a few units in the last place.
        const double r = .0125;
        double width = 2 * r + units * Math.ScaleB(1, -58);
        double right = width - r;
        SectionSegment[] upper = right == r ? [] : [Line(right, .1, r, .1)], lower = right == r ? [] : [Line(r, 0, right, 0)];
        var capsule = new SectionContour([.. lower, Arc(right, r, right, 0, width, r), Line(width, r, width, .1 - r),
            Arc(right, .1 - r, width, .1 - r, right, .1), .. upper, Arc(r, .1 - r, r, .1, 0, .1 - r), Line(0, .1 - r, 0, r),
            Arc(r, r, 0, r, r, 0)]);
        Close(2 * r * (.1 - 2 * r) + Math.PI * r * r + (width - 2 * r) * .1, new SectionGeometry(capsule).CalculateProperties().Area.SquareMeters);
    }

    [Fact]
    public void ArcEndpointsMayDifferByTheRoundingOfTheirCoordinates()
    {
        // Ordinary decimal dimensions: the fillet is small compared with the coordinates that carry its rounding.
        var tube = new RectangularHollowSectionGeometry(M(.2805), M(.0617), M(.0013), M(.0012));
        AssertTensor(Reference(1, .2805, .0617, .0013, r: .0012), tube.GeometryProperties);
        _ = new ISectionGeometry(M(.162), M(.036), M(.0076), M(.0086), M(.0006));
        // The budget follows the coordinates, not the radius, and still refuses a real mismatch.
        Assert.Throws<ArgumentException>(() => Arc(.2, .2, .201, .2, .2, .201 + 1e-13));
        Assert.Throws<ArgumentException>(() => Arc(0, 0, .001, 0, 0, .001 + 1e-16));
        // Far away the budget ends at 2^-30 of the radius, although the coordinates there are coarser still.
        double far = Math.ScaleB(1, 30);
        _ = Arc(far, 0, far + 1, 0, far, 1 + 5e-10);
        Assert.Throws<ArgumentException>(() => Arc(far, 0, far + 1, 0, far, 1 + 5e-9));
    }

    [Theory]
    [InlineData(3, 2)]
    [InlineData(1000, 777)]
    [InlineData(4096, 1024)]
    public void ShallowCircularSegmentKeepsItsRelativeAccuracy(double y, double z)
    {
        // The rational rotation (m^2 - 1, 2 m) / (m^2 + 1) by 2 atan(1 / m) gives both endpoints exactly on the circle.
        const double m = 4096, n = m * m + 1, unit = 1.0 / (1 << 30);
        double endY = y * (n - 2) - z * 2 * m, endZ = z * (n - 2) + y * 2 * m;
        var geometry = new SectionGeometry(new SectionContour([Arc(0, 0, y * n * unit, z * n * unit, endY * unit, endZ * unit),
            Line(endY * unit, endZ * unit, y * n * unit, z * n * unit)]));
        // Area r^2 (h - sin h cos h) of the half angle h by its power series; the next term is below 1e-15.
        double h = Math.Atan(1 / m), square = (y * y + z * z) * (n * unit) * (n * unit);
        Close(2 * square * h * h * h / 3 * (1 - h * h / 5), geometry.CalculateProperties().Area.SquareMeters, ulps: 32);
    }

    [Theory]
    [InlineData(288, .5, 0)]
    [InlineData(288, 1, .5)]
    [InlineData(1000, .9999999, 0)]
    public void LongChainsOfNearlyEqualArcsAreSimple(int count, double ratio, double offset)
    {
        SectionPoint Point(double turn, double size)
        {
            var (s, c) = Math.SinCos(turn * Math.Tau / count);
            return P(size * c + offset, size * ratio * s - offset);
        }
        SectionContour Ellipse(double size) => new(Enumerable.Range(0, count).Select(i =>
        {
            SectionPoint a = Point(i, size), b = Point((i + 1) % count, size), m = Point(i + .5, size);
            double dy = b.Y.Meters - a.Y.Meters, dz = b.Z.Meters - a.Z.Meters, chord = Math.Sqrt(dy * dy + dz * dz);
            double sagitta = ((m.Y.Meters - a.Y.Meters) * dz - (m.Z.Meters - a.Z.Meters) * dy) / chord;
            double depth = (chord * chord / 4 - sagitta * sagitta) / (2 * sagitta) / chord;
            return (SectionSegment)new SectionArc(P((a.Y.Meters + b.Y.Meters) / 2 - depth * dz,
                (a.Z.Meters + b.Z.Meters) / 2 + depth * dy), a, b, ArcDirection.Counterclockwise);
        }));
        double area = Math.PI * ratio * (.01 - .0081);
        // The arcs meet the ellipse in three points each, so the area error falls with the fourth power of the count.
        Assert.Equal(area, new SectionGeometry(Ellipse(.1), [Ellipse(.09)]).CalculateProperties().Area.SquareMeters, area * 1e-6);
    }
}
