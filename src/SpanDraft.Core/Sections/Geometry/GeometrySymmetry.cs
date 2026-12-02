namespace SpanDraft.Core.Sections.Geometry;

internal static class GeometrySymmetry
{
    // Certify an exact zero at the directed vertical-axis branch cut. Matching
    // canonical data and supports means the unique join construction is reflected
    // as well. Match the computational arc runs so partitions may differ.
    internal static bool IsAxisSymmetric(SectionContour[] contours) =>
        HasReflection(contours, true) || HasReflection(contours, false);

    private static bool HasReflection(SectionContour[] contours, bool reflectY)
    {
        var outer = contours[0];
        if (outer.CompleteCircle is { } circle)
            return AllMirrored(Coordinate(circle.Center, reflectY) * new GeometryDyadic(2, 0));

        var first = outer.IntegrationSegments[0];
        return outer.IntegrationSegments.Any(candidate =>
            AllMirrored(AxisCoordinate(first.Start) + AxisCoordinate(candidate.End)));

        GeometryDyadic AxisCoordinate(BoundaryVertex at)
        {
            var value = reflectY ? at.Evaluate(128).Y : at.Evaluate(128).Z;
            return value.IsExact ? value.Lower : Coordinate(at.Stored, reflectY);
        }

        bool AllMirrored(GeometryDyadic twiceAxis)
        {
            if (!Matches(outer, outer, twiceAxis, reflectY))
                return false;
            for (var i = 1; i < contours.Length; i++)
            {
                if (!contours.Skip(1).Any(candidate => Matches(contours[i], candidate, twiceAxis, reflectY)))
                    return false;
            }
            return true;
        }
    }

    private static bool Matches(SectionContour first, SectionContour other, GeometryDyadic twiceAxis, bool reflectY)
    {
        if (first.CompleteCircle is { } circle)
            return other.CompleteCircle is { } target && circle.Radius == target.Radius && Point(circle.Center, target.Center);
        if (other.CompleteCircle is not null)
            return false;
        var a = first.IntegrationSegments;
        var b = other.IntegrationSegments;
        if (a.Count != b.Count)
            return false;
        for (var offset = 0; offset < b.Count; offset++)
        {
            if (MatchesRun(offset, true) || MatchesRun(offset, false))
                return true;
        }
        return false;

        bool MatchesRun(int offset, bool reverse)
        {
            for (var i = 0; i < a.Count; i++)
            {
                var x = a[i];
                var y = b[(offset + (reverse ? -i : i) + b.Count) % b.Count];
                if (!Vertex(x.Start, reverse ? y.End : y.Start))
                    return false;
                if (x.Arc is null)
                {
                    if (y.Arc is not null)
                        return false;
                }
                else if (y.Arc is not { } arc || x.Arc.Radius != arc.Radius ||
                    (reverse ? x.Arc.Direction : x.Arc.OppositeDirection) != arc.Direction ||
                    !Point(x.Arc.Center, arc.Center))
                {
                    return false;
                }
            }
            return true;
        }

        bool Vertex(BoundaryVertex x, BoundaryVertex y)
        {
            var a = x.Evaluate(128);
            var b = y.Evaluate(128);
            if (a.Y.IsExact && a.Z.IsExact && b.Y.IsExact && b.Z.IsExact)
            {
                var radial = reflectY ? a.Y + b.Y : a.Z + b.Z;
                var transverse = reflectY ? a.Z - b.Z : a.Y - b.Y;
                return transverse.Sign == 0 && radial.IsExact && radial.Lower.CompareTo(twiceAxis) == 0;
            }
            return Point(x.Stored, y.Stored);
        }

        bool Point(SectionPoint x, SectionPoint y) =>
            (reflectY ? x.Z == y.Z : x.Y == y.Y) &&
            (Coordinate(x, reflectY) + Coordinate(y, reflectY)).CompareTo(twiceAxis) == 0;
    }

    private static GeometryDyadic Coordinate(SectionPoint point, bool y) =>
        GeometryDyadic.FromDouble(y ? point.Y.Meters : point.Z.Meters);
}
