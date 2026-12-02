namespace SpanDraft.Core.Sections.Geometry;

/// <summary>Analytic intersections and ray crossings; no boundary tessellation or repair.</summary>
internal static class GeometryTopology
{
    internal static (double Value, int FrameExponent) ValidateContour(SectionContour contour)
    {
        var frame = GeometryFrame.Create([contour]);
        var segments = contour.Segments;
        for (var i = 0; i < segments.Count; i++)
        for (var j = i + 1; j < segments.Count; j++)
        {
            var adjacent = j == i + 1 || i == 0 && j == segments.Count - 1;
            if (Conflict(segments[i], segments[j], frame, adjacent))
                throw new ArgumentException("A contour must be simple, without self-intersections or overlapping segments.", nameof(contour));
        }
        var area = Math.Abs(GeometryIntegration.Integrate(contour, frame, 0, 0).Area.Value);
        return (DomainGuard.Positive(area, nameof(contour)), frame.Exponent);
    }

    internal static void ValidateHoles(SectionGeometry geometry)
    {
        if (geometry.Holes.Count == 0)
            return;
        var frame = GeometryFrame.Create(new[] { geometry.OuterContour }.Concat(geometry.Holes));
        foreach (var hole in geometry.Holes)
        {
            var outer = geometry.OuterContour;
            var contained = outer.CompleteCircle is { } enclosing && hole.CompleteCircle is { } enclosed
                ? enclosing.Radius.Meters > enclosed.Radius.Meters &&
                    CompareCircles(enclosing, enclosed, contained: true) < 0
                : !BoundariesConflict(outer, hole, frame) && ContainsBoundary(outer, hole) > 0;
            if (!contained)
                throw new ArgumentException("A hole must be strictly inside the outer contour, without touching its boundary.", nameof(geometry));
        }
        for (var i = 0; i < geometry.Holes.Count; i++)
        for (var j = i + 1; j < geometry.Holes.Count; j++)
        {
            var a = geometry.Holes[i];
            var b = geometry.Holes[j];
            var disjoint = a.CompleteCircle is { } first && b.CompleteCircle is { } second
                ? CompareCircles(first, second, contained: false) > 0
                : !BoundariesConflict(a, b, frame) &&
                    ContainsBoundary(a, b) < 0 && ContainsBoundary(b, a) < 0;
            if (!disjoint)
                throw new ArgumentException("Holes must be disjoint and cannot touch or contain one another.", nameof(geometry));
        }
    }

    private static int CompareCircles(SectionArc a, SectionArc b, bool contained)
    {
        var exponent = DistanceExponent(a.Center, b.Center, Math.Max(a.Radius.Meters, b.Radius.Meters));
        var ra = (Extended)Math.ScaleB(a.Radius.Meters, -exponent);
        var rb = (Extended)Math.ScaleB(b.Radius.Meters, -exponent);
        return CompareDistance(a.Center, b.Center, exponent, contained ? ra - rb : ra + rb);
    }

    private static int DistanceExponent(SectionPoint a, SectionPoint b, double radius) =>
        Math.ILogB(Math.Max(radius,
            Math.Max(Math.Abs(a.Y.Meters - b.Y.Meters), Math.Abs(a.Z.Meters - b.Z.Meters))));

    private static (Extended Y, Extended Z) Difference(SectionPoint a, SectionPoint b, int exponent) =>
        (((Extended)a.Y.Meters - b.Y.Meters).ScaleB(-exponent),
         ((Extended)a.Z.Meters - b.Z.Meters).ScaleB(-exponent));

    private static int CompareDistance(SectionPoint a, SectionPoint b, int exponent, Extended limit)
    {
        var (y, z) = Difference(a, b, exponent);
        return Compare(y * y + z * z, limit * limit);
    }

    private static int Compare(Extended a, Extended b, double extraError = 0)
    {
        var difference = (a - b).Value;
        // A two-component product or sum loses bits of order epsilon squared.
        // Leave headroom for the short expression and reject unresolved signs.
        var budget = 16 * GeometryMath.Epsilon * GeometryMath.Epsilon *
            Math.Max(Math.Abs(a.Value), Math.Abs(b.Value)) + extraError;
        return Math.Abs(difference) > budget ? Math.Sign(difference) : 0;
    }

    // Positive means contains, negative means outside, zero means unresolved.
    private static int ContainsBoundary(SectionContour container, SectionContour boundary)
    {
        if (container.CompleteCircle is { } circle)
            return CircleContainsBoundary(circle, boundary);
        if (boundary.CompleteCircle is not { } disk)
            return Contains(container, boundary.Segments[0].Start);

        // Once the boundaries are disjoint, the center of the disk is a witness
        // only if the other boundary is outside the disk.
        var diskContainsBoundary = CircleContainsBoundary(disk, container);
        return diskContainsBoundary >= 0
            ? -diskContainsBoundary
            : Contains(container, disk.Center);
    }

    private static int CircleContainsBoundary(SectionArc circle, SectionContour boundary)
    {
        var segment = boundary.Segments.FirstOrDefault(segment => segment is SectionLine) ?? boundary.Segments[0];
        return -CircleSide(circle, segment.Start, segment as SectionArc);
    }

    private static int CircleSide(SectionArc circle, SectionPoint point, SectionArc? arc)
    {
        var exponent = DistanceExponent(point, circle.Center, circle.Radius.Meters);
        var radius = (Extended)Math.ScaleB(circle.Radius.Meters, -exponent);
        if (arc is null)
            return CompareDistance(circle.Center, point, exponent, radius);

        // A line endpoint is exact. For an arc endpoint, bound the displacement
        // from the stored point to the analytic circle along its radial direction.
        var arcExponent = Math.ILogB(arc.Radius.Meters);
        var (ay, az) = Difference(point, arc.Center, arcExponent);
        var radial = Extended.Sqrt(ay * ay + az * az);
        var analytic = Math.ScaleB(arc.Radius.Meters, -arcExponent);
        var uncertainty = Math.ScaleB(Math.Abs((radial - analytic).Value) +
            8 * GeometryMath.Epsilon * GeometryMath.Epsilon * analytic, arcExponent - exponent);
        if (CompareDistance(circle.Center, point, exponent, radius + uncertainty) > 0)
            return 1;
        return radius.Value > uncertainty && CompareDistance(circle.Center, point, exponent, radius - uncertainty) < 0
            ? -1 : 0;
    }

    private static bool BoundariesConflict(SectionContour a, SectionContour b, GeometryFrame frame)
    {
        if (a.CompleteCircle is { } first)
            return b.Segments.Any(segment => CircleConflict(first, segment));
        if (b.CompleteCircle is { } second)
            return a.Segments.Any(segment => CircleConflict(second, segment));
        return a.Segments.Any(firstSegment => b.Segments.Any(secondSegment => Conflict(firstSegment, secondSegment, frame, false)));
    }

    private static bool CircleConflict(SectionArc circle, SectionSegment segment)
    {
        if (segment is SectionArc arc)
        {
            // If the supporting circles cannot meet, neither can their arcs.
            var (larger, smaller) = circle.Radius.Meters >= arc.Radius.Meters ? (circle, arc) : (arc, circle);
            if (CompareCircles(circle, arc, contained: false) > 0 ||
                CompareCircles(larger, smaller, contained: true) < 0)
                return false;

            var start = CircleSide(circle, arc.Start, arc);
            var end = CircleSide(circle, arc.End, arc);
            if (start == 0 || end == 0 || start != end || arc.Center == circle.Center)
                return true;

            // Both endpoints are on the same side. Only an interior distance
            // extremum on the other side can produce a contact.
            var y = circle.Center.Y.Meters - arc.Center.Y.Meters;
            var z = circle.Center.Z.Meters - arc.Center.Z.Meters;
            var exponent = GeometryMath.ScaleExponent(y, z);
            var parameter = GeometryMath.ArcParameter(arc,
                start * Math.ScaleB(y, -exponent), start * Math.ScaleB(z, -exponent));
            return GeometryMath.OnArc(arc, parameter);
        }

        var lineExponent = Math.Max(DistanceExponent(segment.Start, circle.Center, circle.Radius.Meters),
            DistanceExponent(segment.End, circle.Center, circle.Radius.Meters));
        var (ay, az) = Difference(segment.Start, circle.Center, lineExponent);
        var (by, bz) = Difference(segment.End, circle.Center, lineExponent);
        var radius = (Extended)Math.ScaleB(circle.Radius.Meters, -lineExponent);
        var r2 = radius * radius;
        var sideA = Compare(ay * ay + az * az, r2);
        var sideB = Compare(by * by + bz * bz, r2);
        if (sideA == 0 || sideB == 0 || sideA != sideB)
            return true;
        if (sideA < 0)
            return false; // The disk is convex.

        var (dy, dz) = Difference(segment.End, segment.Start, lineExponent);
        // A segment with both endpoints outside can only cross at an interior closest approach.
        if (Compare(ay * dy, -az * dz) > 0 || Compare(by * dy, -bz * dz) < 0)
            return false;
        var cross = ay * dz - az * dy;
        var crossError = 8 * GeometryMath.Epsilon * GeometryMath.Epsilon *
            (Math.Abs((ay * dz).Value) + Math.Abs((az * dy).Value));
        return Compare(cross * cross, r2 * (dy * dy + dz * dz),
            crossError * (2 * Math.Abs(cross.Value) + crossError)) <= 0;
    }

    private static bool Conflict(SectionSegment a, SectionSegment b, GeometryFrame frame, bool allowSharedEndpoints)
    {
        if (a is SectionLine lineA && b is SectionLine lineB)
            return LinesConflict(lineA, lineB, frame, allowSharedEndpoints);

        if (a is SectionLine line && b is SectionArc arc)
            return LineArcIntersections(line, arc, frame).Any(point => !Allowed(point));
        if (a is SectionArc arcA && b is SectionLine otherLine)
            return LineArcIntersections(otherLine, arcA, frame).Any(point => !Allowed(point));

        var first = (SectionArc)a;
        var second = (SectionArc)b;
        var centerA = frame.Point(first.Center);
        var centerB = frame.Point(second.Center);
        var radiusA = frame.Radius(first);
        var radiusB = frame.Radius(second);
        var commonEndpoints = first.Start == second.Start || first.Start == second.End ||
            first.End == second.Start || first.End == second.End;
        if (centerA == centerB && (radiusA == radiusB ||
            commonEndpoints && Math.Abs(radiusA - radiusB) <= GeometryMath.Roundoff * Math.Max(radiusA, radiusB)))
        {
            if (first.Start == first.End || second.Start == second.End ||
                Interior(first, second.Start) || Interior(first, second.End) ||
                Interior(second, first.Start) || Interior(second, first.End) ||
                InteriorPoint(first, second) || InteriorPoint(second, first))
                return true;
            return new[] { first.Start, first.End }.Any(point =>
                OnCircleArc(second, frame.Point(point), frame) && !Allowed(frame.Point(point)));
        }
        return ArcIntersections(first, second, frame).Any(point => !Allowed(point));

        bool Allowed(Point2 point) => SharedEndpointAllowed(a, b, point, frame, allowSharedEndpoints);

        bool Interior(SectionArc target, SectionPoint point)
        {
            var relative = frame.Point(point) - frame.Point(target.Center);
            return GeometryMath.OnArc(target, GeometryMath.ArcParameter(target, relative.Y, relative.Z), true);
        }

        bool InteriorPoint(SectionArc source, SectionArc target)
        {
            var point = frame.ArcPoint(source, Math.Abs(source.SweepRadians) / 2);
            var relative = point - frame.Point(target.Center);
            return GeometryMath.OnArc(target, GeometryMath.ArcParameter(target, relative.Y, relative.Z), true);
        }
    }

    private static bool LinesConflict(SectionLine a, SectionLine b, GeometryFrame frame, bool allowSharedEndpoints)
    {
        var start = frame.Point(a.Start);
        var direction = frame.Point(a.End) - start;
        var other = frame.Point(b.Start);
        var otherDirection = frame.Point(b.End) - other;
        var separation = other - start;
        var determinant = GeometryMath.Cross(direction, otherDirection);
        if (determinant.Value == 0)
        {
            if (GeometryMath.Cross(separation, direction).Value != 0)
                return false;
            var useY = Math.Abs(direction.Y) >= Math.Abs(direction.Z);
            var t0 = useY ? separation.Y / direction.Y : separation.Z / direction.Z;
            var difference = frame.Point(b.End) - start;
            var t1 = useY ? difference.Y / direction.Y : difference.Z / direction.Z;
            var low = Math.Max(0, Math.Min(t0, t1));
            var high = Math.Min(1, Math.Max(t0, t1));
            if (low > high)
                return false;
            if (low < high)
                return true;
            return !SharedEndpointAllowed(a, b, start + direction * low, frame, allowSharedEndpoints);
        }

        var t = (GeometryMath.Cross(separation, otherDirection) / determinant).Value;
        var u = (GeometryMath.Cross(separation, direction) / determinant).Value;
        if (!InSegment(t) || !InSegment(u))
            return false;
        return !SharedEndpointAllowed(a, b, start + direction * t, frame, allowSharedEndpoints);
    }

    private static IEnumerable<Point2> LineArcIntersections(SectionLine line, SectionArc arc, GeometryFrame frame)
    {
        var start = frame.Point(line.Start);
        var direction = frame.Point(line.End) - start;
        var relative = start - frame.Point(arc.Center);
        var radius = frame.Radius(arc);
        var a = GeometryMath.Dot(direction, direction);
        var b = 2 * GeometryMath.Dot(relative, direction);
        var c = GeometryMath.Dot(relative, relative) - Extended.Product(radius, radius);
        // Declared shared endpoints are known roots. Factoring them avoids an
        // ill-conditioned discriminant at shallow, almost tangent arc/chord joins.
        var startShared = line.Start == arc.Start || line.Start == arc.End;
        var endShared = line.End == arc.Start || line.End == arc.End;
        if (startShared || endShared)
        {
            if (startShared)
                yield return start;
            if (endShared)
                yield return frame.Point(line.End);
            if (!(startShared && endShared))
            {
                var other = (-b / a).Value - (startShared ? 0 : 1);
                if (InSegment(other))
                {
                    var point = start + direction * other;
                    if (OnCircleArc(arc, point, frame))
                        yield return point;
                }
            }
            yield break;
        }
        var discriminant = b * b - 4 * a * c;
        if (discriminant.Value < 0)
            yield break;
        var root = Math.Sqrt(discriminant.Value);
        var q = -0.5 * (b.Value + Math.CopySign(root, b.Value));
        if (q == 0)
        {
            var t = (-b / (2 * a)).Value;
            if (InSegment(t))
            {
                var point = start + direction * t;
                if (OnCircleArc(arc, point, frame))
                    yield return point;
            }
            yield break;
        }
        foreach (var t in new[] { ((Extended)q / a).Value, (c / q).Value })
        {
            if (InSegment(t))
            {
                var point = start + direction * t;
                if (OnCircleArc(arc, point, frame))
                    yield return point;
            }
        }
    }

    private static IEnumerable<Point2> ArcIntersections(SectionArc a, SectionArc b, GeometryFrame frame)
    {
        var centerA = frame.Point(a.Center);
        var centerB = frame.Point(b.Center);
        var separation = centerB - centerA;
        var distance = GeometryMath.Hypot(separation.Y, separation.Z);
        if (distance == 0)
            yield break;

        // Shared endpoints are known intersections. Reflecting one across the
        // centre line finds the other without an ill-conditioned square root
        // at tangency. A full circle has only one distinct endpoint.
        var startShared = a.Start == b.Start || a.Start == b.End;
        var endShared = a.End == b.Start || a.End == b.End;
        if (startShared || endShared)
        {
            var shared = frame.Point(startShared ? a.Start : a.End);
            yield return shared;
            if (startShared && endShared && a.Start != a.End)
            {
                yield return frame.Point(a.End);
                yield break;
            }

            var reflectionNormal = new Point2(-separation.Z / distance, separation.Y / distance);
            var offset = GeometryMath.Dot(shared - centerA, reflectionNormal);
            var reflected = shared - reflectionNormal * (2 * offset).Value;
            if (OnCircleArc(a, reflected, frame) && OnCircleArc(b, reflected, frame))
                yield return reflected;
            yield break;
        }

        var ra = frame.Radius(a);
        var rb = frame.Radius(b);
        if (distance > (ra + rb) * (1 + GeometryMath.Roundoff) ||
            distance < Math.Abs(ra - rb) * (1 - GeometryMath.Roundoff))
            yield break;
        var along = ((Extended.Product(ra, ra) - Extended.Product(rb, rb) +
            GeometryMath.Dot(separation, separation)) / (2 * distance)).Value;
        var heightSquared = Extended.Product(ra - along, ra + along).Value;
        if (heightSquared < -GeometryMath.Roundoff * ra * ra)
            yield break;
        var height = Math.Sqrt(Math.Max(0, heightSquared));
        var direction = separation * (1 / distance);
        var midpoint = centerA + direction * along;
        var normal = new Point2(-direction.Z, direction.Y);
        foreach (var point in new[] { midpoint + normal * height, midpoint - normal * height })
        {
            if (OnCircleArc(a, point, frame) && OnCircleArc(b, point, frame))
                yield return point;
        }
    }

    private static bool InSegment(double parameter) =>
        parameter >= -GeometryMath.Roundoff && parameter <= 1 + GeometryMath.Roundoff;

    private static bool OnCircleArc(SectionArc arc, Point2 point, GeometryFrame frame)
    {
        var relative = point - frame.Point(arc.Center);
        return GeometryMath.OnArc(arc, GeometryMath.ArcParameter(arc, relative.Y, relative.Z));
    }

    private static bool SharedEndpointAllowed(SectionSegment a, SectionSegment b, Point2 point,
        GeometryFrame frame, bool allow)
    {
        if (!allow)
            return false;
        foreach (var endpoint in new[] { a.Start, a.End })
        {
            if (endpoint != b.Start && endpoint != b.End)
                continue;
            var shared = frame.Point(endpoint);
            var error = GeometryMath.Hypot(point.Y - shared.Y, point.Z - shared.Z);
            if (error <= GeometryMath.Roundoff * Math.Max(1, GeometryMath.Hypot(shared.Y, shared.Z)))
                return true;
        }
        return false;
    }

    private static int Contains(SectionContour contour, SectionPoint point)
    {
        var crossings = 0;
        foreach (var segment in contour.Segments)
        {
            if (segment is SectionLine)
            {
                var a = segment.Start;
                var b = segment.End;
                if ((a.Z.Meters > point.Z.Meters) == (b.Z.Meters > point.Z.Meters))
                    continue;

                var exponent = Math.Max(DistanceExponent(a, b, 0), DistanceExponent(a, point, 0));
                var (dy, dz) = Difference(b, a, exponent);
                var (py, pz) = Difference(point, a, exponent);
                var side = Compare(dy * pz, dz * py);
                if (side == 0)
                    return 0;
                if (side == Math.Sign(dz.Value))
                    crossings++;
                continue;
            }

            var arc = (SectionArc)segment;
            var arcExponent = DistanceExponent(point, arc.Center, arc.Radius.Meters);
            var (y, z) = Difference(point, arc.Center, arcExponent);
            var radius = (Extended)Math.ScaleB(arc.Radius.Meters, -arcExponent);
            if ((z - radius).Value > 0 || (z + radius).Value < 0)
                continue;

            var parameters = new List<(double T, bool Above)>
            {
                (0, arc.Start.Z.Meters > point.Z.Meters), (Math.Abs(arc.SweepRadians), arc.End.Z.Meters > point.Z.Meters)
            };
            foreach (var direction in new[] { 1, -1 })
            {
                var t = GeometryMath.ArcParameter(arc, 0, direction);
                if (GeometryMath.OnArc(arc, t, true))
                    parameters.Add((t, (radius * direction - z).Value > 0));
            }
            parameters.Sort((a, b) => a.T.CompareTo(b.T));
            for (var i = 0; i + 1 < parameters.Count; i++)
            {
                if (parameters[i].Above == parameters[i + 1].Above)
                    continue;

                var t = (parameters[i].T + parameters[i + 1].T) / 2;
                var (sine, cosine) = Math.SinCos(arc.Direction == ArcDirection.Clockwise ? -t : t);
                var rightRoot = arc.StartYDirection * cosine - arc.StartZDirection * sine > 0;
                // Compare with the correct root of y² + z² = r² without rounding
                // the intersection coordinate (or translating it into the contour frame).
                if (rightRoot != (y.Value >= 0))
                {
                    if (rightRoot)
                        crossings++;
                    continue;
                }

                var side = Compare(y * y + z * z, radius * radius);
                if (side == 0)
                    return 0;
                if (rightRoot ? side < 0 : side > 0)
                    crossings++;
            }
        }
        return crossings % 2 == 1 ? 1 : -1;
    }
}
