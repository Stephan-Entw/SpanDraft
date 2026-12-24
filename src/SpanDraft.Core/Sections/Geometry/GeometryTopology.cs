namespace SpanDraft.Core.Sections.Geometry;

/// <summary>
/// Validity of analytic boundaries; no tessellation, no snapping and no repair. Two elements conflict when they cross
/// or come within the contact distance of each other, except around a joint they share. The least distance of two
/// elements that do not cross lies at an endpoint of one of them or on a common normal, so checking the crossings,
/// the endpoints and the normals is complete. Every quantity is accurate to a few units of the stored coordinates,
/// far below the contact distance: contact is always refused and a gap of twice the contact distance never is.
/// </summary>
internal static class GeometryTopology
{
    internal static void ValidateContour(SectionContour contour)
    {
        var (frame, contact) = GeometryFrame.ForContacts([contour]);
        var elements = BoundaryElement.Resolve(contour, frame, contact.Distance);
        for (var i = 0; i < elements.Length; i++)
        {
            if (elements[i].IsFullTurn && contour.Segments.Count > 1)
                throw NotSimple();
            for (var j = i + 1; j < elements.Length; j++)
            {
                if (JoinedConflict(elements[i], elements[j], contact) ?? Conflict(elements[i], elements[j], contact.Distance))
                    throw NotSimple();
            }
        }
        // The stored frame of an exact comparison is not translated, but the integration needs one near the contour.
        var local = frame == GeometryFrame.Stored ? GeometryFrame.Create([contour]) : frame;
        var area = GeometryIntegration.Integrate(BoundaryPath.Resolve(contour, local), 0, 0).Area.Value;
        DomainGuard.Positive(Math.Abs(area), nameof(contour));

        static ArgumentException NotSimple() =>
            new("A contour must be simple, without self-intersections or overlapping segments.", nameof(contour));
    }

    internal static void ValidateHoles(SectionGeometry geometry)
    {
        if (geometry.Holes.Count == 0)
            return;
        SectionContour[] contours = [geometry.OuterContour, .. geometry.Holes];
        var (frame, contact) = GeometryFrame.ForContacts(contours);
        var boundaries = Array.ConvertAll(contours, contour => BoundaryElement.Resolve(contour, frame, contact.Distance));
        for (var i = 1; i < contours.Length; i++)
        {
            if (BoundariesConflict(boundaries[0], boundaries[i], contact.Distance) ||
                !Contains(contours[0], boundaries[i][0].Start, frame))
                throw new ArgumentException("A hole must be strictly inside the outer contour, without touching its boundary.", nameof(geometry));
        }
        var bounds = Array.ConvertAll(boundaries, elements => elements.Select(element => element.Bounds).Aggregate(BoundaryBox.Union));
        for (var i = 1; i < contours.Length; i++)
        for (var j = i + 1; j < contours.Length; j++)
        {
            // Holes in separate boxes can neither touch nor contain one another.
            if (bounds[i].IsApart(bounds[j], contact.Distance))
                continue;
            if (BoundariesConflict(boundaries[i], boundaries[j], contact.Distance) ||
                Contains(contours[i], boundaries[j][0].Start, frame) ||
                Contains(contours[j], boundaries[i][0].Start, frame))
                throw new ArgumentException("Holes must be disjoint and cannot touch or contain one another.", nameof(geometry));
        }
    }

    private static bool BoundariesConflict(BoundaryElement[] a, BoundaryElement[] b, double contact)
    {
        foreach (var first in a)
        foreach (var second in b)
        {
            if (Conflict(first, second, contact))
                return true;
        }
        return false;
    }

    /// <summary>Two elements without a common joint: any crossing or contact.</summary>
    private static bool Conflict(BoundaryElement a, BoundaryElement b, double contact)
    {
        // Every point lies in the box of its element up to rounding, so elements in boxes farther apart than the
        // contact distance have at least this distance.
        if (a.Bounds.IsApart(b.Bounds, contact))
            return false;
        // Without a contact distance both elements are axis-parallel lines, which are their boxes.
        if (contact == 0)
            return true;
        if (b.DistanceTo(a.Start) <= contact || b.DistanceTo(a.End) <= contact ||
            a.DistanceTo(b.Start) <= contact || a.DistanceTo(b.End) <= contact)
            return true;
        if (a.IsArc && b.IsArc)
            return ArcsMeet(a, b, contact);
        if (a.IsArc || b.IsArc)
            return a.IsArc ? LineMeetsArc(b, a, contact) : LineMeetsArc(a, b, contact);
        var u = a.End - a.Start;
        var v = b.End - b.Start;
        return OppositeSides(u, b.Start - a.Start, b.End - a.Start) && OppositeSides(v, a.Start - b.Start, a.End - b.Start);

        static bool OppositeSides(Point2 direction, Point2 first, Point2 second) =>
            Math.Sign(GeometryMath.Cross(direction, first).Value) * Math.Sign(GeometryMath.Cross(direction, second).Value) < 0;
    }

    /// <summary>
    /// Two elements that meet in a joint, or null when they have none. Their joint is no conflict; a free endpoint on the
    /// other element and a second intersection are. The stored joint is taken as the known intersection: solving for it
    /// again would be ill-conditioned at a tangent joint, whose rounded circles may just miss or cross each other.
    /// </summary>
    private static bool? JoinedConflict(BoundaryElement a, BoundaryElement b, ContactDistance contact)
    {
        bool startJoined = a.StartJoint == b.StartJoint || a.StartJoint == b.EndJoint;
        bool endJoined = a.EndJoint == b.StartJoint || a.EndJoint == b.EndJoint;
        if (!startJoined && !endJoined)
            return null;
        if (startJoined && endJoined)
        {
            // The two elements close the contour. Two lines enclose nothing, and two arcs must be distinct.
            return a.IsArc && b.IsArc ? b.DistanceTo(a.PointAt(a.Sweep / 2)) <= contact.Distance : !a.IsArc && !b.IsArc;
        }
        bool otherStartJoined = b.StartJoint == a.StartJoint || b.StartJoint == a.EndJoint;
        if (b.DistanceTo(startJoined ? a.End : a.Start) <= contact.Distance ||
            a.DistanceTo(otherStartJoined ? b.End : b.Start) <= contact.Distance)
            return true;
        if (a.IsArc && b.IsArc)
            return ArcsMeetAgain(a, startJoined, b, otherStartJoined, contact.Joint);
        if (a.IsArc)
            return LineMeetsArcAgain(b, otherStartJoined, a, startJoined, contact.Joint);
        return b.IsArc && LineMeetsArcAgain(a, startJoined, b, otherStartJoined, contact.Joint);
    }

    private static bool LineMeetsArc(BoundaryElement line, BoundaryElement arc, double contact)
    {
        var direction = line.End - line.Start;
        double length = GeometryMath.Hypot(direction.Y, direction.Z);
        direction *= 1 / length;
        double along = GeometryMath.Dot(arc.Center - line.Start, direction).Value;
        // The foot of the centre is the only point of the line whose normal is a normal of the circle.
        var foot = line.Start + direction * along;
        double offset = arc.OffsetFromCircle(foot);
        if (Math.Abs(offset) <= contact)
            return along >= 0 && along <= length && arc.Covers(foot);
        if (offset > 0)
            return false;
        double half = Math.Sqrt(-offset * (2 * arc.Radius + offset));
        return Meets(along - half) || Meets(along + half);

        bool Meets(double position) =>
            position >= 0 && position <= length && arc.Covers(line.Start + direction * position);
    }

    /// <summary>
    /// A line and an arc cross again behind their joint if they separate in between by more than the coordinates near the
    /// joint are rounded. Rounding makes about half of all tangent joints cross again, but only behind a gap that is
    /// far thinner. The distance to the second intersection does not tell the cases apart: it grows with the radius.
    /// </summary>
    private static bool LineMeetsArcAgain(BoundaryElement line, bool lineFromStart, BoundaryElement arc, bool arcFromStart, double depth)
    {
        var joint = lineFromStart ? line.Start : line.End;
        var direction = (lineFromStart ? line.End : line.Start) - joint;
        double length = GeometryMath.Hypot(direction.Y, direction.Z);
        direction *= 1 / length;
        double chord = -2 * GeometryMath.Dot(joint - arc.Center, direction).Value;
        var second = joint + direction * chord;
        return chord > 0 && chord <= length && arc.Covers(second) && arc.HeightTo(second, arcFromStart) > depth;
    }

    private static bool ArcsMeet(BoundaryElement a, BoundaryElement b, double contact)
    {
        var separation = b.Center - a.Center;
        double distance = GeometryMath.Hypot(separation.Y, separation.Z);
        // Concentric arcs have a constant distance, which their endpoints already decide.
        if (distance == 0)
            return false;
        var direction = separation * (1 / distance);
        if (NormalContact(direction) || NormalContact(direction * -1))
            return true;
        double along = ((a.Radius - b.Radius) * ((a.Radius + b.Radius) / distance) + distance) / 2;
        double heightSquared = (a.Radius - along) * (a.Radius + along);
        if (!(heightSquared > 0))
            return false;
        var height = new Point2(-direction.Z, direction.Y) * Math.Sqrt(heightSquared);
        var middle = a.Center + direction * along;
        return Meets(middle + height) || Meets(middle - height);

        bool NormalContact(Point2 normal) => a.Covers(a.Center + normal * a.Radius) &&
            b.DistanceTo(a.PointAt(a.ParameterOf(a.Center + normal * a.Radius))) <= contact;

        bool Meets(Point2 point) => a.Covers(point) && b.Covers(point);
    }

    /// <summary>As for a line and an arc; the heights of both arcs stand on their common chord.</summary>
    private static bool ArcsMeetAgain(BoundaryElement a, bool aFromStart, BoundaryElement b, bool bFromStart, double depth)
    {
        var separation = b.Center - a.Center;
        double distance = GeometryMath.Hypot(separation.Y, separation.Z);
        if (distance == 0)
            return false;
        // The second intersection is the mirror image of the joint across the line of centres.
        var joint = aFromStart ? a.Start : a.End;
        var normal = new Point2(-separation.Z / distance, separation.Y / distance);
        var second = joint - normal * (2 * GeometryMath.Dot(joint - a.Center, normal).Value);
        if (!a.Covers(second) || !b.Covers(second))
            return false;
        double first = a.HeightTo(second, aFromStart), other = b.HeightTo(second, bFromStart);
        bool sameSide = a.IsCounterclockwise == aFromStart == (b.IsCounterclockwise == bFromStart);
        return (sameSide ? Math.Abs(first - other) : first + other) > depth;
    }

    private static bool Contains(SectionContour contour, Point2 point, GeometryFrame frame)
    {
        var crossings = 0;
        foreach (var segment in contour.Segments)
        {
            if (segment is SectionLine)
            {
                var a = frame.Point(segment.Start);
                var b = frame.Point(segment.End);
                if ((a.Z > point.Z) != (b.Z > point.Z))
                {
                    var y = a.Y + (point.Z - a.Z) * (b.Y - a.Y) / (b.Z - a.Z);
                    if (y > point.Y)
                        crossings++;
                }
                continue;
            }

            var arc = (SectionArc)segment;
            var parameters = new List<double> { 0, Math.Abs(arc.SweepRadians) };
            foreach (var direction in new[] { new Point2(0, 1), new Point2(0, -1) })
            {
                var t = GeometryMath.ArcParameter(arc, direction.Y, direction.Z);
                if (GeometryMath.OnArc(arc, t, true))
                    parameters.Add(t);
            }
            parameters.Sort();
            var center = frame.Point(arc.Center);
            var radius = frame.Radius(arc);
            for (var i = 0; i + 1 < parameters.Count; i++)
            {
                var a = frame.ArcPoint(arc, parameters[i]);
                var b = frame.ArcPoint(arc, parameters[i + 1]);
                if ((a.Z > point.Z) == (b.Z > point.Z))
                    continue;
                var middle = frame.ArcPoint(arc, (parameters[i] + parameters[i + 1]) / 2);
                var dz = Math.Abs(point.Z - center.Z);
                var squared = (radius - dz) * (radius + dz);
                var root = Math.Sqrt(Math.Max(0, squared));
                var y = center.Y + Math.CopySign(root, middle.Y - center.Y);
                if (y > point.Y)
                    crossings++;
            }
        }
        return crossings % 2 == 1;
    }
}
