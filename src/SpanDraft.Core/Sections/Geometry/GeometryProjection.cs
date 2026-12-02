namespace SpanDraft.Core.Sections.Geometry;

/// <summary>Support of the resolved outer boundary, including analytic arc extrema.</summary>
internal static class GeometryProjection
{
    internal static (GeometryBounds Positive, GeometryBounds Negative) Extrema(SectionContour contour,
        GeometryFrame frame, GeometryVector centroid, GeometryVector direction)
    {
        var p = direction.Y.Precision;
        if (contour.CompleteCircle is { } circle)
        {
            var center = Project(Point(circle.Center));
            var radius = Radius(circle) * direction.Squared.Sqrt();
            return (center + radius, radius - center);
        }

        var first = Project(Vertex(contour.IntegrationSegments[0].Start));
        var min = first;
        var max = first;
        foreach (var segment in contour.IntegrationSegments)
        {
            Include(Project(Vertex(segment.Start)));
            if (segment.Arc is not { } arc)
                continue;
            var center = Project(Point(arc.Center));
            var support = Radius(arc) * direction.Squared.Sqrt();
            IncludeArcExtreme(direction, center + support, true);
            IncludeArcExtreme(new(-direction.Y, -direction.Z), center - support, false);

            void IncludeArcExtreme(GeometryVector radial, GeometryBounds value, bool upper)
            {
                try
                {
                    if (GeometryBoundary.OnArc(segment, radial, p))
                        Include(value);
                }
                catch (GeometryIndeterminateException)
                {
                    // When a direction may be on either side of an endpoint,
                    // that endpoint remains a lower bound for the support.
                    if (upper)
                        max = GeometryBounds.Hull(max, GeometryBounds.Max(max, value));
                    else
                        min = GeometryBounds.Hull(min, GeometryBounds.Min(min, value));
                }
            }
        }
        return (max, -min);

        GeometryVector Point(SectionPoint point) =>
            (GeometryVector.Point(point, p) - GeometryVector.Point(frame.Origin, p)).ScaleB(-frame.Exponent);
        GeometryVector Vertex(BoundaryVertex at) =>
            (at.Evaluate(p) - GeometryVector.Point(frame.Origin, p)).ScaleB(-frame.Exponent);
        GeometryBounds Radius(SectionArc arc) => GeometryBounds.Exact(arc.Radius.Meters, p).ScaleB(-frame.Exponent);
        GeometryBounds Project(GeometryVector point) => (point - centroid).Dot(direction);

        void Include(GeometryBounds value)
        {
            min = GeometryBounds.Min(min, value);
            max = GeometryBounds.Max(max, value);
        }
    }
}
