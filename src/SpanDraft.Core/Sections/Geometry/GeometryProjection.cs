namespace SpanDraft.Core.Sections.Geometry;

/// <summary>Exact contour support distances in the integration frame, including interior arc extrema.</summary>
internal static class GeometryProjection
{
    internal static (double Positive, double Negative) Extrema(SectionContour[] contours,
        GeometryFrame frame, Extended cy, Extended cz, double dy, double dz)
    {
        var min = double.PositiveInfinity;
        var max = double.NegativeInfinity;
        foreach (var contour in contours)
        {
            if (contour.CompleteCircle is { } circle)
            {
                var center = Project(frame.Point(circle.Center));
                var radius = frame.Radius(circle) * GeometryMath.Hypot(dy, dz);
                Include((center - radius).Value);
                Include((center + radius).Value);
                continue;
            }

            foreach (var segment in contour.IntegrationSegments)
            {
                Include(Project(frame.Point(segment.Start)).Value);
                Include(Project(frame.Point(segment.End)).Value);
                if (segment is SectionArc arc)
                {
                    var parameter = GeometryMath.ArcParameter(arc, dy, dz);
                    if (GeometryMath.OnArc(arc, parameter))
                        Include(Project(frame.ArcPoint(arc, parameter)).Value);
                    parameter = GeometryMath.ArcParameter(arc, -dy, -dz);
                    if (GeometryMath.OnArc(arc, parameter))
                        Include(Project(frame.ArcPoint(arc, parameter)).Value);
                }
            }
        }
        return (DomainGuard.Positive(max, nameof(contours)), DomainGuard.Positive(-min, nameof(contours)));

        Extended Project(Point2 p) => ((Extended)p.Y - cy) * dy + ((Extended)p.Z - cz) * dz;

        void Include(double distance)
        {
            min = Math.Min(min, distance);
            max = Math.Max(max, distance);
        }
    }

}
