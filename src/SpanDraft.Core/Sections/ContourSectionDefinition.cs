using SpanDraft.Core.Sections.Geometry;
using SpanDraft.Core.Units;

namespace SpanDraft.Core.Sections;

/// <summary>A section defined by immutable line and circular-arc boundaries.</summary>
public sealed class ContourSectionDefinition : IGeometricSectionDefinition
{
    private readonly SectionAxes axes;
    private readonly GeometryMeasure measure;

    public ContourSectionDefinition(SectionGeometry geometry, Length? importTolerance = null, Length? importDeviation = null)
    {
        ArgumentNullException.ThrowIfNull(geometry);
        if (importTolerance is { } tolerance)
            DomainGuard.NonNegative(tolerance.Meters, nameof(importTolerance));
        if (importDeviation is { } deviation)
            DomainGuard.NonNegative(deviation.Meters, nameof(importDeviation));
        ImportTolerance = importTolerance;
        ImportDeviation = importDeviation;
        Geometry = geometry;
        GeometryProperties = GeometryIntegration.CalculateForContour(geometry, out var moduli, out var usesCoordinateAxes, out measure);
        axes = usesCoordinateAxes || CouplingWithinDeviation()
            ? SectionAxes.Coordinate(GeometryProperties, moduli)
            : SectionAxes.Principal(GeometryProperties);
    }

    /// <summary>The tolerance used to produce the input contour, when known.</summary>
    public Length? ImportTolerance { get; }

    /// <summary>
    /// A certified bound on the distance between each stored boundary point and the source boundary, along a common
    /// parameterization, including the resolution of the source coordinates. A product moment that this deviation
    /// can explain does not select principal axes.
    /// </summary>
    public Length? ImportDeviation { get; }

    // The stored product moment is indistinguishable from zero when its certified value, enlarged by the kernel's
    // rounding budget, lies within the change the recorded source deviation can cause.
    private bool CouplingWithinDeviation()
    {
        if (ImportDeviation is not { Meters: > 0 } deviation)
            return false;
        var properties = GeometryProperties;
        double iy = properties.Iy.MetersToTheFourth, iz = properties.Iz.MetersToTheFourth;
        var bound = GeometryCouplingBound.ProductMoment(Geometry, properties.Centroid, properties.Area.SquareMeters, deviation.Meters);
        var coupling = Math.Abs(properties.Iyz.MetersToTheFourth) + GeometryMath.Roundoff * 4 * Math.Sqrt(iy * iz);
        return bound is { } allowance && coupling <= allowance;
    }

    internal GeometryMeasure Measure => measure;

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
        foreach (var contour in new[] { Geometry.OuterContour }.Concat(Geometry.Holes))
        {
            for (var index = 0; index < contour.Segments.Count; index++)
            {
                if (contour.Segments[index] != edge)
                    continue;
                var segment = contour.Boundary[index];
                var vector = GeometryBoundary.Decide(p =>
                {
                    var direction = segment.End.Evaluate(p) - segment.Start.Evaluate(p);
                    GeometryBoundary.Sign(direction.Z);
                    return direction;
                });
                if (vector.Y.Sign == 0)
                    return this;
                if (vector.Z.Sign == 0)
                    return Rotated(90);
                var rotation = GeometryRotation.ToVertical(vector);
                return Transform(rotation.Map, rotation: rotation, alignedContour: contour, alignedIndex: index);
            }
        }
        throw new ArgumentException("The edge must belong to this section geometry.", nameof(edge));
    }

    private ContourSectionDefinition RotateRadians(double angle)
    {
        var (sine, cosine) = Math.SinCos(angle);
        var rotation = new GeometryRotation(GeometryBounds.Exact(cosine, 256), GeometryBounds.Exact(sine, 256));
        return Transform(rotation.Map, rotation: rotation);
    }

    private ContourSectionDefinition Transform(Func<double, double, (double Y, double Z)> map,
        bool reflected = false, GeometryRotation? rotation = null, SectionContour? alignedContour = null,
        int alignedIndex = -1)
    {
        GeometryBounds outerDisplacement = default;
        var result = new ContourSectionDefinition(
            new SectionGeometry(TransformContour(Geometry.OuterContour), Geometry.Holes.Select(TransformContour)), ImportTolerance,
            ImportDeviation);
        if (rotation is { } transform)
            GeometryTransformCheck.Properties(result.Geometry.OuterContour, measure, result.measure, transform, outerDisplacement);
        return result;

        SectionContour TransformContour(SectionContour contour)
        {
            var transformed = new SectionContour(contour.Segments.Select(TransformSegment));
            if (rotation is { } transform)
            {
                var displacement = GeometryTransformCheck.Boundary(contour, transformed, transform, contour == alignedContour ? alignedIndex : -1);
                if (contour == Geometry.OuterContour)
                    outerDisplacement = displacement;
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
