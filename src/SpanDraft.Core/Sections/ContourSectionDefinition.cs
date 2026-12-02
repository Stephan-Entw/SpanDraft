using SpanDraft.Core.Sections.Geometry;
using SpanDraft.Core.Units;

namespace SpanDraft.Core.Sections;

/// <summary>A section defined by immutable line and circular-arc boundaries.</summary>
public sealed class ContourSectionDefinition : ISectionDefinition
{
    private readonly SectionAxes axes;

    public ContourSectionDefinition(SectionGeometry geometry)
    {
        ArgumentNullException.ThrowIfNull(geometry);
        Geometry = geometry;
        GeometryProperties = GeometryIntegration.CalculateForContour(geometry, out var moduli, out var usesCoordinateAxes);
        axes = usesCoordinateAxes
            ? SectionAxes.Coordinate(GeometryProperties, moduli)
            : SectionAxes.Principal(GeometryProperties);
    }

    public SectionGeometry Geometry { get; }
    public SectionGeometryProperties GeometryProperties { get; }
    public Area Area => GeometryProperties.Area;
    public IReadOnlyList<SectionAxisProperties> Axes => axes.Values;
    public SectionAxisProperties GetAxis(SectionAxisDesignation axisDesignation) => axes.GetAxis(axisDesignation);

    /// <summary>Rotates about the coordinate origin, from +y towards +z for positive angles.</summary>
    public ContourSectionDefinition Rotated(double degrees)
    {
        var angle = DomainGuard.Finite(degrees, nameof(degrees)) % 360;
        return angle switch
        {
            0 => this,
            90 or -270 => Transform((y, z) => (-z, y)),
            180 or -180 => Transform((y, z) => (-y, -z)),
            270 or -90 => Transform((y, z) => (z, -y)),
            _ => RotateRadians(angle * (Math.PI / 180))
        };
    }

    /// <summary>Reflects across the Y axis through the coordinate origin.</summary>
    public ContourSectionDefinition MirroredAboutY() => Transform((y, z) => (y, -z), reflected: true);

    /// <summary>Reflects across the Z axis through the coordinate origin.</summary>
    public ContourSectionDefinition MirroredAboutZ() => Transform((y, z) => (-y, z), reflected: true);

    /// <summary>Rotates about the origin by the smallest angle that makes the supplied edge vertical.</summary>
    public ContourSectionDefinition WithVerticalEdge(SectionLine edge)
    {
        ArgumentNullException.ThrowIfNull(edge);
        if (!Geometry.OuterContour.Segments.Contains(edge) && !Geometry.Holes.Any(hole => hole.Segments.Contains(edge)))
            throw new ArgumentException("The edge must belong to this section geometry.", nameof(edge));

        var y = edge.End.Y.Meters - edge.Start.Y.Meters;
        var z = edge.End.Z.Meters - edge.Start.Z.Meters;
        if (y == 0)
            return this;
        if (z == 0)
            return Rotated(90);
        var exponent = GeometryMath.ScaleExponent(y, z);
        var a = ((Extended)edge.End.Y.Meters - edge.Start.Y.Meters).ScaleB(-exponent);
        var b = ((Extended)edge.End.Z.Meters - edge.Start.Z.Meters).ScaleB(-exponent);
        if (b.Value < 0)
        {
            a = -a;
            b = -b;
        }
        var length = Extended.Sqrt(a * a + b * b);
        return Transform((py, pz) => ApplyMatrix(py, pz, a, b, length), checkAccuracy: true);
    }

    private ContourSectionDefinition RotateRadians(double angle)
    {
        var (sine, cosine) = Math.SinCos(angle);
        return Transform((y, z) => ApplyMatrix(y, z, sine, cosine, 1), checkAccuracy: true);
    }

    private static (double Y, double Z) ApplyMatrix(double y, double z, Extended a, Extended b, Extended length)
    {
        var exponent = GeometryMath.ScaleExponent(y, z);
        var sy = Math.ScaleB(y, -exponent);
        var sz = Math.ScaleB(z, -exponent);
        return (((b * sy - a * sz) / length).ScaleB(exponent).Value,
            ((a * sy + b * sz) / length).ScaleB(exponent).Value);
    }

    private ContourSectionDefinition Transform(Func<double, double, (double Y, double Z)> map,
        bool reflected = false, bool checkAccuracy = false)
    {
        var result = new ContourSectionDefinition(
            new SectionGeometry(TransformContour(Geometry.OuterContour), Geometry.Holes.Select(TransformContour)));
        if (checkAccuracy && (!Preserves(Area.SquareMeters, result.Area.SquareMeters) ||
            !Preserves(GeometryProperties.I1.MetersToTheFourth, result.GeometryProperties.I1.MetersToTheFourth) ||
            !Preserves(GeometryProperties.I2.MetersToTheFourth, result.GeometryProperties.I2.MetersToTheFourth)))
            throw new ArgumentException("The transformed section must retain its area and principal moments.");
        return result;

        // Budget for the chained coordinate and contour calculations, in addition to the local sweep check.
        static bool Preserves(double before, double after) =>
            Math.Abs(before - after) / before <= 4 * GeometryMath.Roundoff;

        SectionContour TransformContour(SectionContour contour)
        {
            var transformed = new SectionContour(contour.Segments.Select(TransformSegment));
            if (checkAccuracy)
            {
                var before = contour.ScaledArea;
                var after = transformed.ScaledArea;
                var comparable = Math.ScaleB(after.Value, 2 * (after.FrameExponent - before.FrameExponent));
                if (!Preserves(before.Value, comparable))
                    throw new ArgumentException("The transformed boundary must retain its enclosed area.");
            }
            return transformed;
        }

        SectionPoint TransformPoint(SectionPoint point)
        {
            var (y, z) = map(point.Y.Meters, point.Z.Meters);
            return SectionPoint.FromMeters(y, z);
        }

        SectionSegment TransformSegment(SectionSegment segment)
        {
            var start = TransformPoint(segment.Start);
            var end = TransformPoint(segment.End);
            if (segment is SectionLine)
                return new SectionLine(start, end);

            var arc = (SectionArc)segment;
            var transformed = new SectionArc(TransformPoint(arc.Center), start, end,
                reflected ? arc.OppositeDirection : arc.Direction, arc.Radius);
            if ((arc.Start == arc.End) != (start == end) || !PreservesArcAngle(arc, transformed))
                throw new ArgumentException("The transformed arc must retain its sweep.");
            return transformed;
        }
    }

    private static bool PreservesArcAngle(SectionArc original, SectionArc transformed)
    {
        if (original.Start == original.End)
            return true;

        var before = original.DirectedEndpointAngle;
        var after = transformed.DirectedEndpointAngle;
        var change = Math.Abs(before - after);
        if (Math.Sign(before) != Math.Sign(after))
        {
            // The principal-angle branch cut is at the semicircle, not at a vanishing gap.
            if (Math.Abs(before) < Math.PI / 2 || Math.Abs(after) < Math.PI / 2)
                return false;
            change = (Math.PI - Math.Abs(before)) + (Math.PI - Math.Abs(after));
        }

        // Near a shallow cap, logarithmic sensitivities reach seven (moments proportional to angle^7).
        // For a major arc use the directly computed complementary angle, not Tau minus the rounded sweep.
        return change / Math.Abs(before) <= GeometryMath.Roundoff / 7;
    }

}
