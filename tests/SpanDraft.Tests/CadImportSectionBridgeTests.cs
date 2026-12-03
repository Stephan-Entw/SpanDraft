using SpanDraft.Core.Sections.Geometry;
using SpanDraft.Import;
using Xunit;
using static SpanDraft.Tests.SectionGeometryTestSupport;

namespace SpanDraft.Tests;

// The path from a CAD file to analytic section properties. Selection, segment order and the unit factor are
// explicit test decisions; the import assembly itself does not know the section model.
public sealed class CadImportSectionBridgeTests
{
    private const double MetersPerDrawingUnit = 0.001;
    private const double Corner = 10;

    [Fact]
    public void APlacedOutlineWithAHoleHasTheAnalyticSectionProperties()
    {
        var (projection, curves) = Select("PLAIN");
        var frame = Assert.IsType<CadPlaneFrame>(projection.Frame);
        Assert.Equal(new CadPlaneFrame(new(0, 0, 0), new(1, 0, 0), new(0, 1, 0), new(0, 0, 1)), frame);

        // All joints of the unmoved profile are already identical.
        var properties = Properties(curves, joinArcToLines: false);

        var expected = Expected();
        AssertProperties(properties, expected, expected.CentroidX, expected.CentroidY, expected.Ixx, expected.Iyy);
    }

    [Fact]
    public void AMirroredTurnedAndRaisedInstanceHasTheCorrespondingProperties()
    {
        var (projection, curves) = Select("MIRRORED");
        var frame = Assert.IsType<CadPlaneFrame>(projection.Frame);
        Assert.Equal(new PlacedVector(0, 0, 1), frame.Normal);
        Assert.Equal(50, frame.Origin.Z);
        Assert.False(Assert.IsType<PlanarConic>(curves[2]).IsCounterClockwise);

        var properties = Properties(curves, joinArcToLines: true);

        // (x, y) maps to (101 - y, 202 - x), so both centroidal second moments change places.
        var expected = Expected();
        AssertProperties(properties, expected, 101 - expected.CentroidY - frame.Origin.X,
            202 - expected.CentroidX - frame.Origin.Y, expected.Iyy, expected.Ixx);
    }

    private static (CadPlaneProjectionResult, PlanarCurve[]) Select(string layer)
    {
        var read = CadReaders.CreateDefault().Read(File.OpenRead(Path.Combine(
            AppContext.BaseDirectory, "Fixtures", "CadImport", "section-profile.dxf")), CadFormat.Dxf,
            TestContext.Current.CancellationToken);
        var document = Assert.IsType<RawCadDocument>(read.Document);
        var placement = CadPlacement.Place(document, TestContext.Current.CancellationToken);
        Assert.Equal(CadPlacementStatus.Complete, placement.Status);
        var insert = Assert.Single(document.Entities, e => e.LayerName == layer && e.Geometry is RawInsert);

        // Explicit selection in block order: line, line, arc, line, line, circle.
        var selected = placement.Curves.Where(c => c.Id.Path.Length == 1 && c.Id.Path[0].Insert == insert.Id).ToArray();
        Assert.Equal(6, selected.Length);
        var projection = CadPlaneProjection.Project(selected);
        Assert.Equal(CadPlaneStatus.Projected, projection.Status);
        return (projection, [.. projection.Curves]);
    }

    private static SectionGeometryProperties Properties(PlanarCurve[] curves, bool joinArcToLines)
    {
        var arc = Assert.IsType<PlanarConic>(curves[2]);
        var before = Assert.IsType<PlanarLine>(curves[1]);
        var after = Assert.IsType<PlanarLine>(curves[3]);
        var arcStart = arc.Start!.Value;
        var arcEnd = arc.End!.Value;
        if (joinArcToLines)
        {
            // Test-local joint choice, only after the gap is explained by placement roundoff and by the stored
            // angle of 90 degrees, whose binary64 value misses the corner by radius * cos(angle).
            double storedAngle = Corner * 6.2e-17;
            AssertSameJoint(before.EndBounds, arc.StartBounds!.Value, storedAngle);
            AssertSameJoint(after.StartBounds, arc.EndBounds!.Value, storedAngle);
            arcStart = before.End;
            arcEnd = after.Start;
        }

        var outline = new SectionSegment[]
        {
            Line(curves[0]), Line(curves[1]),
            new SectionArc(Point(arc.Center), Point(arcStart), Point(arcEnd), Direction(arc)),
            Line(curves[3]), Line(curves[4]),
        };
        var circle = Assert.IsType<PlanarConic>(curves[5]);
        Assert.True(circle.IsClosed);
        Assert.NotNull(circle.CircleRadius);
        Assert.Null(circle.Start);
        // A full circle has no source seam; this consumer chooses one.
        var seam = new PlaneCoordinate(circle.Center.X + circle.U.X, circle.Center.Y + circle.U.Y);
        var hole = new SectionContour([new SectionArc(Point(circle.Center), Point(seam), Point(seam), Direction(circle))]);

        return new SectionGeometry(new SectionContour(outline), [hole]).CalculateProperties();
    }

    private static void AssertSameJoint(
        Import.Placement.BoundedPlanePoint line, Import.Placement.BoundedPlanePoint arc, double source)
    {
        Assert.InRange(Math.Abs(line.X.Value - arc.X.Value), 0, line.X.Error + arc.X.Error + source);
        Assert.InRange(Math.Abs(line.Y.Value - arc.Y.Value), 0, line.Y.Error + arc.Y.Error + source);
    }

    private static SectionLine Line(PlanarCurve curve)
    {
        var line = Assert.IsType<PlanarLine>(curve);
        return new(Point(line.Start), Point(line.End));
    }

    private static SectionPoint Point(PlaneCoordinate point) =>
        SectionPoint.FromMeters(point.X * MetersPerDrawingUnit, point.Y * MetersPerDrawingUnit);

    private static ArcDirection Direction(PlanarConic conic) =>
        conic.IsCounterClockwise ? ArcDirection.Counterclockwise : ArcDirection.Clockwise;

    private static void AssertProperties(SectionGeometryProperties actual, Moments expected,
        double centroidX, double centroidY, double secondX, double secondY)
    {
        const double length = MetersPerDrawingUnit;
        double fourth = Math.Pow(length, 4);
        double reference = Math.Max(expected.Ixx, expected.Iyy) * fourth;

        Close(expected.Area * length * length, actual.Area.SquareMeters, ulps: 1024);
        Close(centroidX * length, actual.Centroid.Y.Meters, 40 * length, 1024);
        Close(centroidY * length, actual.Centroid.Z.Meters, 40 * length, 1024);
        // The section y axis is the plane x axis: Iy integrates z squared, Iz integrates y squared.
        Close(secondY * fourth, actual.Iy.MetersToTheFourth, reference, 4096);
        Close(secondX * fourth, actual.Iz.MetersToTheFourth, reference, 4096);
        Close(expected.Ixy * fourth, actual.Iyz.MetersToTheFourth, reference, 4096);
    }

    // Centroidal moments in drawing units: Ixx integrates x squared, Iyy integrates y squared.
    private readonly record struct Moments(double Area, double CentroidX, double CentroidY,
        double Ixx, double Iyy, double Ixy);

    // The 40 x 30 rectangle, less the corner square, plus the quarter disk, less the circular hole.
    private static Moments Expected()
    {
        var parts = new[]
        {
            Rectangle(0, 40, 0, 30, 1), Rectangle(30, 40, 20, 30, -1), QuarterDisk(30, 20, Corner), Disk(12, 10, 4, -1),
        };
        double area = parts.Sum(p => p[0]);
        double x = parts.Sum(p => p[1]) / area, y = parts.Sum(p => p[2]) / area;
        return new(area, x, y, parts.Sum(p => p[3]) - area * x * x, parts.Sum(p => p[4]) - area * y * y,
            parts.Sum(p => p[5]) - area * x * y);
    }

    // Each part is [area, int x, int y, int x^2, int y^2, int xy] about the drawing origin.
    private static double[] Rectangle(double x0, double x1, double y0, double y1, int sign)
    {
        double w = x1 - x0, h = y1 - y0;
        double sx = (x1 * x1 - x0 * x0) / 2, sy = (y1 * y1 - y0 * y0) / 2;
        return
        [
            sign * w * h, sign * h * sx, sign * w * sy,
            sign * h * (x1 * x1 * x1 - x0 * x0 * x0) / 3, sign * w * (y1 * y1 * y1 - y0 * y0 * y0) / 3, sign * sx * sy,
        ];
    }

    private static double[] QuarterDisk(double cx, double cy, double r)
    {
        double area = Math.PI * r * r / 4, first = r * r * r / 3, second = Math.PI * r * r * r * r / 16;
        return
        [
            area, area * cx + first, area * cy + first,
            area * cx * cx + 2 * cx * first + second, area * cy * cy + 2 * cy * first + second,
            area * cx * cy + (cx + cy) * first + r * r * r * r / 8,
        ];
    }

    private static double[] Disk(double cx, double cy, double r, int sign)
    {
        double area = Math.PI * r * r, second = Math.PI * r * r * r * r / 4;
        return
        [
            sign * area, sign * area * cx, sign * area * cy,
            sign * (area * cx * cx + second), sign * (area * cy * cy + second), sign * area * cx * cy,
        ];
    }
}
