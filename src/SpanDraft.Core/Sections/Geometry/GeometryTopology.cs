using static SpanDraft.Core.Sections.Geometry.GeometryBoundary;

namespace SpanDraft.Core.Sections.Geometry;

/// <summary>Intersections and ray crossings of the resolved analytic boundary.</summary>
internal static class GeometryTopology
{
    internal static void ValidateContour(SectionContour contour)
    {
        var segments = contour.Boundary;
        for (var i = 0; i < segments.Count; i++)
        {
            var a = segments[i];
            if (a.FullCircle && segments.Count > 1)
                throw new ArgumentException("A closed circular arc must be the only segment of its contour.", nameof(contour));
            if (a.Arc is null && !(a.Start.IsInputPoint && a.End.IsInputPoint) &&
                Decide(p => Sign((a.End.Evaluate(p) - a.Start.Evaluate(p)).Squared)) == 0)
                throw new ArgumentException("A resolved straight segment has zero length.", nameof(contour));
            if (a.Arc is { } arc && !a.FullCircle)
                Decide(p =>
                {
                    var start = a.Start.DirectionFrom(arc, p);
                    var end = a.End.DirectionFrom(arc, p);
                    if (Sign(start.Cross(end)) == 0 && Sign(start.Dot(end)) >= 0)
                        throw new ArgumentException("The resolved arc endpoints define the same radial direction.");
                    return true;
                });
            for (var j = i + 1; j < segments.Count; j++)
            {
                if (Conflict(a, segments[j]))
                    throw new ArgumentException("A contour must be simple, without self-intersections or overlapping segments.", nameof(contour));
            }
        }
    }

    internal static void ValidateHoles(SectionGeometry geometry)
    {
        foreach (var hole in geometry.Holes)
        {
            var outer = geometry.OuterContour;
            var contained = outer.CompleteCircle is { } enclosing && hole.CompleteCircle is { } enclosed
                ? enclosing.Radius.Meters > enclosed.Radius.Meters && CircleRelations(enclosing, enclosed).Internal < 0
                : !BoundariesConflict(outer, hole) && Contains(outer, hole.Boundary[0].Start);
            if (!contained)
                throw new ArgumentException("A hole must be strictly inside the outer contour, without touching its boundary.", nameof(geometry));
        }

        for (var i = 0; i < geometry.Holes.Count; i++)
        for (var j = i + 1; j < geometry.Holes.Count; j++)
        {
            var a = geometry.Holes[i];
            var b = geometry.Holes[j];
            var disjoint = a.CompleteCircle is { } first && b.CompleteCircle is { } second
                ? CircleRelations(first, second).External > 0
                : !BoundariesConflict(a, b) && !Contains(a, b.Boundary[0].Start) && !Contains(b, a.Boundary[0].Start);
            if (!disjoint)
                throw new ArgumentException("Holes must be disjoint and cannot touch or contain one another.", nameof(geometry));
        }
    }

    private static IReadOnlyList<BoundarySegment> Supports(SectionContour contour) =>
        contour.CompleteCircle is { } circle
            ? [new(contour.Boundary[0].Start, contour.Boundary[0].Start, circle, true)]
            : contour.IntegrationSegments;

    private static bool BoundariesConflict(SectionContour a, SectionContour b) =>
        Supports(a).Any(first => Supports(b).Any(second => Conflict(first, second)));

    private static bool Conflict(BoundarySegment a, BoundarySegment b)
    {
        if (a.Arc is null && b.Arc is null &&
            a.Start.IsInputPoint && a.End.IsInputPoint && b.Start.IsInputPoint && b.End.IsInputPoint)
            return ExactLines(a, b);

        if (a.Arc is { } arcA && b.Arc is { } arcB && !SameSupport(arcA, arcB))
        {
            var (external, internalContact) = CircleRelations(arcA, arcB);
            if (external > 0 || internalContact < 0)
                return false;
            return Decide(p => Circles(a, b, external == 0 || internalContact == 0, p));
        }

        return Decide(p =>
        {
            if (a.Arc is null && b.Arc is null)
                return Lines(a, b, p);
            if (a.Arc is null)
                return LineCircle(a, b, p);
            if (b.Arc is null)
                return LineCircle(b, a, p);
            return CoCircular(a, b, p);
        });
    }

    private static bool ExactLines(BoundarySegment a, BoundarySegment b)
    {
        var p = a.Start.Stored;
        var q = a.End.Stored;
        var r = b.Start.Stored;
        var s = b.End.Stored;
        if (Separated(p.Y.Meters, q.Y.Meters, r.Y.Meters, s.Y.Meters) ||
            Separated(p.Z.Meters, q.Z.Meters, r.Z.Meters, s.Z.Meters))
            return false;

        var ab = Difference(q, p);
        var cd = Difference(s, r);
        var sideR = Side(ab, Difference(r, p));
        var sideS = Side(ab, Difference(s, p));
        var sideP = Side(cd, Difference(p, r));
        var sideQ = Side(cd, Difference(q, r));
        if (sideR == 0 && sideS == 0)
        {
            var useY = p.Y != q.Y;
            var a0 = useY ? p.Y.Meters : p.Z.Meters;
            var a1 = useY ? q.Y.Meters : q.Z.Meters;
            var b0 = useY ? r.Y.Meters : r.Z.Meters;
            var b1 = useY ? s.Y.Meters : s.Z.Meters;
            var low = Math.Max(Math.Min(a0, a1), Math.Min(b0, b1));
            var high = Math.Min(Math.Max(a0, a1), Math.Max(b0, b1));
            return low < high || low == high && !Shared(a, b).Any();
        }
        return !Shared(a, b).Any() && sideR * sideS <= 0 && sideP * sideQ <= 0;

        static bool Separated(double a, double b, double c, double d) =>
            Math.Max(a, b) < Math.Min(c, d) || Math.Max(c, d) < Math.Min(a, b);
        static int Side((GeometryDyadic Y, GeometryDyadic Z) v, (GeometryDyadic Y, GeometryDyadic Z) w) =>
            (v.Y * w.Z - v.Z * w.Y).Sign;
    }

    private static bool Lines(BoundarySegment a, BoundarySegment b, int p)
    {
        var start = a.Start.Evaluate(p);
        var end = a.End.Evaluate(p);
        var other = b.Start.Evaluate(p);
        var otherEnd = b.End.Evaluate(p);
        var u = end - start;
        var v = otherEnd - other;
        var joined = Shared(a, b).FirstOrDefault();
        if (joined is not null)
        {
            var away1 = (a.Start == joined ? end : start) - joined.Evaluate(p);
            var away2 = (b.Start == joined ? otherEnd : other) - joined.Evaluate(p);
            return Sign(away1.Cross(away2)) == 0 && Sign(away1.Dot(away2)) > 0;
        }

        var d = other - start;
        var side1 = Sign(u.Cross(d));
        var side2 = Sign(u.Cross(otherEnd - start));
        if (side1 * side2 > 0)
            return false;
        var side3 = Sign(v.Cross(start - other));
        var side4 = Sign(v.Cross(end - other));
        if (side3 * side4 > 0)
            return false;
        if (side1 != 0 || side2 != 0 || side3 != 0 || side4 != 0)
            return true;
        var axis = Sign(u.Y) != 0;
        var first = axis ? start.Y : start.Z;
        var last = axis ? end.Y : end.Z;
        var next = axis ? other.Y : other.Z;
        var nextEnd = axis ? otherEnd.Y : otherEnd.Z;
        return Sign(GeometryBounds.Min(GeometryBounds.Max(first, last), GeometryBounds.Max(next, nextEnd)) -
            GeometryBounds.Max(GeometryBounds.Min(first, last), GeometryBounds.Min(next, nextEnd))) >= 0;
    }

    private static bool CoCircular(BoundarySegment a, BoundarySegment b, int p)
    {
        if (a.FullCircle || b.FullCircle)
            return true;
        var other = b.Arc!;
        if (a.Start == b.Start && a.End == b.End)
            return a.Arc!.Direction == other.Direction;
        if (a.Start == b.End && a.End == b.Start)
            return a.Arc!.Direction != other.Direction;
        return Hits(a.Start, b) || Hits(a.End, b) || Hits(b.Start, a) || Hits(b.End, a);

        bool Hits(BoundaryVertex at, BoundarySegment arc) =>
            at != arc.Start && at != arc.End && OnArc(arc, at.DirectionFrom(arc.Arc!, p), p);
    }

    private static bool Circles(BoundarySegment a, BoundarySegment b, bool tangent, int p)
    {
        var shared = Shared(a, b).ToArray();
        if (shared.Length >= 2 || tangent && shared.Length == 1)
            return false;
        var centerA = GeometryVector.Point(a.Arc!.Center, p);
        var centerB = GeometryVector.Point(b.Arc!.Center, p);
        if (shared.Length == 1)
        {
            var radial = shared[0].DirectionFrom(a.Arc, p);
            var side = Sign((centerB - centerA).Cross(radial));
            return Hits(-side);
        }
        return tangent ? Hits(0) : Hits(1) || Hits(-1);

        bool Hits(int root)
        {
            var point = CircleRoot(a.Arc, b.Arc, root, p);
            return OnArc(a, point - centerA, p) && OnArc(b, point - centerB, p);
        }
    }

    private static bool LineCircle(BoundarySegment line, BoundarySegment segment, int p)
    {
        var arc = segment.Arc!;
        var startShared = Shared(line, segment).Contains(line.Start);
        var endShared = Shared(line, segment).Contains(line.End);
        if (line.Start.LiesOn(arc) && line.End.LiesOn(arc))
            return !startShared && OnArc(segment, line.Start.DirectionFrom(arc, p), p) ||
                !endShared && OnArc(segment, line.End.DirectionFrom(arc, p), p);
        var center = GeometryVector.Point(arc.Center, p);
        var a = line.Start.Evaluate(p) - center;
        var b = line.End.Evaluate(p) - center;
        var d = b - a;
        var radius = GeometryBounds.Exact(arc.Radius.Meters, p);
        if (GeometryBounds.DefinitelyLess(radius, GeometryBounds.Min(a.Y, b.Y)) ||
            GeometryBounds.DefinitelyLess(GeometryBounds.Max(a.Y, b.Y), -radius) ||
            GeometryBounds.DefinitelyLess(radius, GeometryBounds.Min(a.Z, b.Z)) ||
            GeometryBounds.DefinitelyLess(GeometryBounds.Max(a.Z, b.Z), -radius))
            return false;
        var length = d.Squared;
        var one = GeometryBounds.Exact(1, p);
        if (startShared || endShared)
        {
            var join = startShared ? line.Start : line.End;
            var free = startShared ? line.End : line.Start;
            var radial = startShared ? a : b;
            var away = startShared ? d : d * -one;
            var dot = radial.Dot(away);
            var sign = dot.Sign ?? join.TangentDirectionSign(arc, free) ?? throw new GeometryIndeterminateException();
            if (sign >= 0)
                return false;
            var t = -dot.ScaleB(1) / length;
            return Sign(t - one) <= 0 && OnArc(segment, radial + away * t, p);
        }

        var sideA = Sign(a.Squared - radius.Square());
        var sideB = Sign(b.Squared - radius.Square());
        if (sideA < 0 && sideB < 0)
            return false;
        if (sideA > 0 && sideB > 0 && (Sign(a.Dot(d)) > 0 || Sign(b.Dot(d)) < 0))
            return false;
        var along = -a.Dot(d);
        var discriminant = radius.Square() * length - a.Cross(d).Square();
        var side = Sign(discriminant);
        if (side < 0)
            return false;
        var root = discriminant.Sqrt();
        return Hits(along - root) || side > 0 && Hits(along + root);

        bool Hits(GeometryBounds numerator) => Sign(numerator) >= 0 && Sign(numerator - length) <= 0 &&
            OnArc(segment, a + d * (numerator / length), p);
    }

    private static IEnumerable<BoundaryVertex> Shared(BoundarySegment a, BoundarySegment b)
    {
        if (a.Start == b.Start || a.Start == b.End)
            yield return a.Start;
        if (a.End != a.Start && (a.End == b.Start || a.End == b.End))
            yield return a.End;
    }

    private static bool Contains(SectionContour contour, BoundaryVertex witness)
    {
        return Decide(p =>
        {
            try
            {
                return Cast(p, false);
            }
            catch (GeometryIndeterminateException)
            {
                return Cast(p, true);
            }
        });

        bool Cast(int p, bool vertical)
        {
            var point = witness.Evaluate(p);
            var crossings = 0;
            foreach (var segment in Supports(contour))
            {
                var a = Chart(segment.Start.Evaluate(p) - point);
                var b = Chart(segment.End.Evaluate(p) - point);
                if (segment.Arc is not { } arc)
                {
                    if ((Sign(a.Z) > 0) != (Sign(b.Z) > 0) && Sign(a.Cross(b)) == Sign(b.Z - a.Z))
                        crossings++;
                    continue;
                }

                var center = Chart(GeometryVector.Point(arc.Center, p) - point);
                var radius = GeometryBounds.Exact(arc.Radius.Meters, p);
                if (Sign(center.Z - radius) > 0 || Sign(center.Z + radius) < 0)
                    continue;

                var orientation = arc.Direction == ArcDirection.Counterclockwise ? 1 : -1;
                var startOnRay = !segment.FullCircle && Sign(a.Z) == 0;
                var endOnRay = !segment.FullCircle && Sign(b.Z) == 0;
                var startSide = startOnRay ? Sign(a.Y - center.Y) : 0;
                var endSide = endOnRay ? Sign(b.Y - center.Y) : 0;
                if (startOnRay && Sign(a.Y) > 0 && EntersAbove(startSide * orientation))
                    crossings++;
                if (endOnRay && Sign(b.Y) > 0 && EntersAbove(-endSide * orientation))
                    crossings++;

                var radicand = radius.Square() - center.Z.Square();
                if (Sign(radicand) <= 0)
                    continue;
                var right = radicand.Sqrt();
                if (startSide != 1 && endSide != 1 && Hits(right))
                    crossings++;
                if (startSide != -1 && endSide != -1 && Hits(-right))
                    crossings++;

                bool Hits(GeometryBounds y)
                {
                    var direction = new GeometryVector(y, -center.Z);
                    if (vertical)
                        direction = direction.Perpendicular;
                    return Sign(center.Y + y) > 0 && OnArc(segment, direction, p, strict: true);
                }

                bool EntersAbove(int derivative) => derivative > 0 || derivative == 0 && Sign(center.Z) > 0;
            }

            return crossings % 2 == 1;

            GeometryVector Chart(GeometryVector v) => vertical ? new(v.Z, -v.Y) : v;
        }
    }
}
