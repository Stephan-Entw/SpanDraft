namespace SpanDraft.Core.Sections.Geometry;

/// <summary>A drawing projection of the resolved boundary. Contours use a normalized local frame;
/// parametric shapes use metres from their defined origin so dimension anchors share the frame.</summary>
public sealed class SectionBoundaryDrawing
{
    private SectionBoundaryDrawing(double width, double height, BoundaryDrawingPoint centroid,
        IReadOnlyList<IReadOnlyList<BoundaryDrawingSegment>> loops)
    {
        Width = width;
        Height = height;
        Centroid = centroid;
        Loops = loops;
    }

    public double Width { get; }
    public double Height { get; }
    public BoundaryDrawingPoint Centroid { get; }
    public IReadOnlyList<IReadOnlyList<BoundaryDrawingSegment>> Loops { get; }

    public static SectionBoundaryDrawing Create(IGeometricSectionDefinition section)
    {
        ArgumentNullException.ThrowIfNull(section);
        var outer = section.Geometry.OuterContour;
        var loops = new[] { outer }.Concat(section.Geometry.Holes);
        var measure = (section as ContourSectionDefinition)?.Measure;
        int precision = measure?.Centroid.Y.Precision ?? 128;
        var origin = measure is { } local ? GeometryVector.Point(local.Frame.Origin, precision) : Vector(0, 0);
        var minimum = Vector(0, 0);
        var scale = Number(1);
        var centroid = GeometryVector.Point(section.GeometryProperties.Centroid, precision);
        double width = 0, height = 0;
        if (measure is { } m)
        {
            var horizontal = GeometryProjection.Extrema(outer, m.Frame, m.Centroid, Vector(1, 0));
            var vertical = GeometryProjection.Extrema(outer, m.Frame, m.Centroid, Vector(0, 1));
            var spanY = horizontal.Positive + horizontal.Negative;
            var spanZ = vertical.Positive + vertical.Negative;
            // Keep the frame translation and scale in bounded arithmetic until coordinates are ready to draw.
            minimum = new((m.Centroid.Y - horizontal.Negative).ScaleB(m.Exponent),
                          (m.Centroid.Z - vertical.Negative).ScaleB(m.Exponent));
            scale = GeometryBounds.Exact(GeometryBounds.Max(spanY, spanZ).Midpoint, precision).ScaleB(m.Exponent);
            width = Math.Max(double.Epsilon, (spanY.ScaleB(m.Exponent) / scale).Approximation);
            height = Math.Max(double.Epsilon, (spanZ.ScaleB(m.Exponent) / scale).Approximation);
            centroid = m.Centroid.ScaleB(m.Exponent);
        }
        return new(width, height, DrawingPoint(centroid),
            Array.AsReadOnly(loops.Select(DrawingLoop).ToArray()));

        GeometryBounds Number(double n) => GeometryBounds.Exact(n, precision);
        GeometryVector Vector(double y, double z) => new(Number(y), Number(z));
        BoundaryDrawingPoint DrawingPoint(GeometryVector point)
        {
            var localPoint = point - minimum;
            return new((localPoint.Y / scale).Approximation, (localPoint.Z / scale).Approximation);
        }

        IReadOnlyList<BoundaryDrawingSegment> DrawingLoop(SectionContour contour) =>
            Array.AsReadOnly(contour.Boundary.Select((edge, index) => Draw(edge, contour.Segments[index])).ToArray());

        BoundaryDrawingSegment Draw(BoundarySegment edge, SectionSegment source)
        {
            var start = edge.Start.Evaluate(precision) - origin;
            var end = edge.End.Evaluate(precision) - origin;
            var first = DrawingPoint(start);
            var last = DrawingPoint(end);
            if (edge.Arc is not { } arc)
                return new(source, first, last, null, 0, []);

            var startRadial = Unit(edge.Start.DirectionFrom(arc, precision));
            var endRadial = edge.FullCircle ? startRadial : Unit(edge.End.DirectionFrom(arc, precision));
            var cross = startRadial.Cross(endRadial);
            double direction = arc.Direction == ArcDirection.Counterclockwise ? 1 : -1;
            double sweep = edge.FullCircle ? Math.Tau * direction :
                Math.Atan2(cross.Abs().Approximation, startRadial.Dot(endRadial).Approximation);
            if (!edge.FullCircle)
                sweep = direction * (direction * cross.Midpoint.Sign < 0 ? Math.Tau - sweep : sweep);

            var center = DrawingPoint(GeometryVector.Point(arc.Center, precision) - origin);
            int count = Math.Max(1, (int)Math.Ceiling(Math.Abs(sweep) / (Math.PI / 8)));
            var radius = Number(arc.Radius.Meters);
            var gain = radius * Number(4d / 3 * Math.Tan(sweep / (4 * count)));
            var curves = new BoundaryDrawingCurve[count];
            var previous = start;
            var radial = startRadial;
            for (int i = 1; i <= count; i++)
            {
                double angle = sweep * i / count;
                var (sin, cos) = Math.SinCos(angle);
                var nextRadial = i == count ? endRadial : startRadial * Number(cos) + startRadial.Perpendicular * Number(sin);
                double halfSine = Math.Sin(angle / 2);
                // The offset keeps short arcs local even when their support circle is enormous.
                var next = i == count ? end : start + (startRadial * Number(-2 * halfSine * halfSine)
                    + startRadial.Perpendicular * Number(sin)) * radius;
                curves[i - 1] = new(DrawingPoint(previous + radial.Perpendicular * gain),
                    DrawingPoint(next - nextRadial.Perpendicular * gain), DrawingPoint(next));
                previous = next;
                radial = nextRadial;
            }
            return new(source, first, last, center, sweep, Array.AsReadOnly(curves));
        }

        GeometryVector Unit(GeometryVector vector) => vector * (Number(1) / vector.Squared.Sqrt());
    }
}

public readonly record struct BoundaryDrawingPoint(double Y, double Z);
public readonly record struct BoundaryDrawingCurve(BoundaryDrawingPoint Control1, BoundaryDrawingPoint Control2, BoundaryDrawingPoint End);
public sealed record BoundaryDrawingSegment(SectionSegment Source, BoundaryDrawingPoint Start, BoundaryDrawingPoint End,
    BoundaryDrawingPoint? Center, double Sweep, IReadOnlyList<BoundaryDrawingCurve> Curves);
