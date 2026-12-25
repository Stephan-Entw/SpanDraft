using Avalonia;
using SpanDraft.Import;

namespace SpanDraft.Desktop;

internal enum CadSnapKind { None, Endpoint, Intersection, Corner, Tangent }

/// <summary>What the drawing shows while a line or an arc is being drawn, in drawing coordinates.</summary>
internal sealed record CadSketch(Point[] Points, PlacedPoint? Marker, CadSnapKind Snap)
{
    /// <summary>The ends whose extensions meet at the marker.</summary>
    internal Point[] Guides { get; init; } = [];
}

/// <summary>
/// The points and directions of a drawing space that a drawn element can take over. End points are those of the source
/// topology, so an element that starts at one is connected exactly and leaves no gap to repair.
/// </summary>
internal sealed class CadSnapTargets
{
    private readonly IReadOnlyList<CadSourceNode> ends;
    private readonly PlacedCurve[] curves;
    private readonly ILookup<PlacedPoint, Vector> directions;
    private readonly Dictionary<ImportEntityId, PlacedCurve> known;

    internal CadSnapTargets(IReadOnlyList<CadSourceNode> nodes, IEnumerable<PlacedCurve> spaceCurves)
    {
        ends = nodes;
        // Only straight lines and circular arcs have intersections and tangents that need no approximation.
        curves = [.. spaceCurves.Where(curve => !curve.IsDegenerate && curve is PlacedLine or PlacedConic { CircleRadius: not null })];
        known = curves.ToDictionary(curve => curve.Id);
        directions = nodes.SelectMany(node => node.Endpoints.Select(end => (node.Point, Direction: known.TryGetValue(end.Segment, out var curve) ? Outward(curve, end.Endpoint) : null)))
            .Where(end => end.Direction is not null).ToLookup(end => end.Point, end => end.Direction!.Value);
    }

    /// <summary>
    /// The end point within <paramref name="radius"/> of a position, or else the intersection there. Of end points that lie
    /// almost at the same place, the open one is meant.
    /// </summary>
    internal (CadSnapKind Kind, PlacedPoint Point)? Find(Point at, double radius, Func<CadSourceNode, bool> isOpen)
    {
        (CadSnapKind, PlacedPoint)? found = null;
        double best = radius * 1.1;
        foreach (var end in ends)
            if (Point.Distance(at, new(end.Point.X, end.Point.Y)) <= radius)
                Try(CadSnapKind.Endpoint, end.Point, isOpen(end) ? 0 : radius * 0.1);
        if (found is not null)
            return found;
        // A cluster of many elements has no clear intersection.
        var near = curves.Where(curve => DistanceTo(curve, at) <= radius).Take(9).ToArray();
        if (near.Length > 8)
            return null;
        for (int i = 0; i < near.Length; i++)
            for (int j = i + 1; j < near.Length; j++)
                foreach (var point in Intersections(near[i], near[j]))
                    if (DistanceTo(near[i], point) <= radius * 1e-3 && DistanceTo(near[j], point) <= radius * 1e-3)
                        Try(CadSnapKind.Intersection, new(point.X, point.Y, HeightOf(near[i])));
        return found;

        void Try(CadSnapKind kind, PlacedPoint point, double handicap = 0)
        {
            double distance = Point.Distance(at, new(point.X, point.Y)) + handicap;
            if (distance > best) return;
            (best, found) = (distance, (kind, point));
        }
    }

    /// <summary>
    /// The point within <paramref name="radius"/> of a position where two straight lines would meet if they went on beyond their
    /// open ends. An end is open if it is the only one there that counts.
    /// </summary>
    internal (PlacedPoint Point, PlacedPoint First, PlacedPoint Second)? Corner(Point at, double radius, Func<ImportEndpointId, bool> counts)
    {
        var rays = new List<(PlacedPoint End, Vector Direction)>();
        foreach (var node in ends)
        {
            if (node.Endpoints.Where(counts).Take(2).ToArray() is not [var end] || StraightOutward(end) is not { } direction) continue;
            var way = at - new Point(node.Point.X, node.Point.Y);
            // Only extensions that pass the position are of interest.
            if (Vector.Dot(way, direction) > 0 && Math.Abs(Cross(direction, way)) <= radius) rays.Add((node.Point, direction));
            if (rays.Count > 8) return null;
        }
        (PlacedPoint, PlacedPoint, PlacedPoint)? found = null;
        double best = radius;
        for (int i = 0; i < rays.Count; i++)
            for (int j = i + 1; j < rays.Count; j++)
                if (Meet(rays[i].End, rays[i].Direction, rays[j].End, rays[j].Direction) is { } point
                    && Point.Distance(at, new(point.X, point.Y)) is var distance && distance <= best)
                    (best, found) = (distance, (point, rays[i].End, rays[j].End));
        return found;
    }

    /// <summary>The corner that closes the gap between two ends of straight lines, if it lies close enough to belong to it.</summary>
    internal PlacedPoint? CornerBetween(ImportEndpointId first, PlacedPoint from, ImportEndpointId second, PlacedPoint to)
    {
        if (StraightOutward(first) is not { } u || StraightOutward(second) is not { } v || Meet(from, u, to, v) is not { } point) return null;
        double gap = Length(from, to), shorter = Math.Min(Length(from, point), Length(point, to)), longer = Math.Max(Length(from, point), Length(point, to));
        // Where one side needs no extension, the straight line does the same. Lines that are nearly parallel meet anywhere.
        return shorter > gap * 1e-3 && longer <= gap * 5 ? point : null;

        static double Length(PlacedPoint a, PlacedPoint b) => Point.Distance(new(a.X, a.Y), new(b.X, b.Y));
    }

    /// <summary>The bulge of the one arc that continues the elements at both ends without a kink, up to half a circle.</summary>
    internal double? SmoothBulge(ImportEndpointId first, PlacedPoint from, ImportEndpointId second, PlacedPoint to)
    {
        if (OutwardOf(first) is not { } u || OutwardOf(second) is not { } v) return null;
        var chord = new Vector(to.X - from.X, to.Y - from.Y);
        double start = Angle(u, chord), end = Angle(chord, -v), angle = (start + end) / 2;
        // The coordinates of a drawing are rounded, so both sides may differ by an angle nobody can see.
        return Math.Abs(start - end) <= 1e-3 && Math.Abs(angle) is > 1e-3 and <= Math.PI / 2 + 1e-3 ? Math.Tan(angle / 2) : null;
    }

    private Vector? OutwardOf(ImportEndpointId end) => known.TryGetValue(end.Segment, out var curve) ? Outward(curve, end.Endpoint) : null;

    private Vector? StraightOutward(ImportEndpointId end) =>
        known.GetValueOrDefault(end.Segment) is PlacedLine line && Outward(line, end.Endpoint) is { } direction ? direction / direction.Length : null;

    // Where two rays with directions of length 1 meet.
    private static PlacedPoint? Meet(PlacedPoint first, Vector u, PlacedPoint second, Vector v)
    {
        double cross = Cross(u, v);
        if (Math.Abs(cross) <= 1e-9) return null;
        var between = new Vector(second.X - first.X, second.Y - first.Y);
        double along = Cross(between, v) / cross;
        return along > 0 && Cross(between, u) / cross > 0 ? new(first.X + u.X * along, first.Y + u.Y * along, first.Z) : null;
    }

    private static double Cross(Vector u, Vector v) => u.X * v.Y - u.Y * v.X;

    private static double Angle(Vector from, Vector to) => Math.Atan2(Cross(from, to), Vector.Dot(from, to));

    /// <summary>The height of the drawing plane for a point that takes over no other one.</summary>
    internal double Height => ends.Count > 0 ? ends[0].Point.Z : curves.Length > 0 ? HeightOf(curves[0]) : 0;

    /// <summary>The bulges of the arcs between two points that continue an element at one of them without a kink.</summary>
    internal IEnumerable<double> TangentBulges(PlacedPoint start, PlacedPoint end)
    {
        var chord = new Vector(end.X - start.X, end.Y - start.Y);
        return directions[start].Select(direction => Angle(direction, chord))
            .Concat(directions[end].Select(direction => Angle(chord, -direction)))
            // The chord and the tangent enclose half the sweep of the arc.
            .Where(angle => Math.Abs(angle) is > 1e-6 and < Math.PI - 1e-3).Select(angle => Math.Tan(angle / 2));
    }

    private static double HeightOf(PlacedCurve curve) => curve is PlacedLine line ? line.Start.Z : ((PlacedConic)curve).Center.Z;

    private static Vector? Outward(PlacedCurve curve, ImportEndpoint endpoint)
    {
        if (curve is PlacedLine line)
            return new Vector(line.End.X - line.Start.X, line.End.Y - line.Start.Y) * (endpoint == ImportEndpoint.End ? 1 : -1);
        var conic = (PlacedConic)curve;
        var (sine, cosine) = Math.SinCos(conic.StartParameter + (endpoint == ImportEndpoint.End ? conic.Sweep : 0));
        double sign = Math.Sign(conic.Sweep) * (endpoint == ImportEndpoint.End ? 1 : -1);
        return new Vector(conic.V.X * cosine - conic.U.X * sine, conic.V.Y * cosine - conic.U.Y * sine) * sign;
    }

    private static double DistanceTo(PlacedCurve curve, Point at)
    {
        if (curve is PlacedLine line)
        {
            Point from = new(line.Start.X, line.Start.Y), to = new(line.End.X, line.End.Y);
            var d = to - from;
            double t = Math.Clamp(((at.X - from.X) * d.X + (at.Y - from.Y) * d.Y) / (d.X * d.X + d.Y * d.Y), 0, 1);
            return Point.Distance(at, from + d * t);
        }
        var conic = (PlacedConic)curve;
        var offset = new Vector(at.X - conic.Center.X, at.Y - conic.Center.Y);
        // The parameter whose direction is that of the position, in the basis of the arc.
        double parameter = Math.Atan2(offset.X * conic.V.X + offset.Y * conic.V.Y, offset.X * conic.U.X + offset.Y * conic.U.Y);
        double along = (parameter - conic.StartParameter) * Math.Sign(conic.Sweep) % Math.Tau;
        if (along < 0) along += Math.Tau;
        if (conic.IsClosed || along <= Math.Abs(conic.Sweep))
            return Math.Abs(offset.Length - conic.CircleRadius!.Value);
        return Math.Min(To(conic.StartParameter), To(conic.StartParameter + conic.Sweep));

        double To(double end) => conic.PointAt(end) is var point ? Point.Distance(at, new(point.X, point.Y)) : 0;
    }

    private static IEnumerable<Point> Intersections(PlacedCurve first, PlacedCurve second)
    {
        if (first is PlacedLine a && second is PlacedLine b)
        {
            var (from, r) = Ray(a);
            var (to, s) = Ray(b);
            double cross = r.X * s.Y - r.Y * s.X;
            if (Math.Abs(cross) <= 1e-12 * r.Length * s.Length) return [];
            var w = to - from;
            return [from + r * ((w.X * s.Y - w.Y * s.X) / cross)];
        }
        if (first is PlacedConic one && second is PlacedConic other)
        {
            // Both circles lie on their common chord.
            var c = Center(one);
            Vector d = Center(other) - c;
            double distance = d.Length, r = one.CircleRadius!.Value, s = other.CircleRadius!.Value;
            if (distance <= 1e-12 * (r + s)) return [];
            double along = (distance * distance + r * r - s * s) / (2 * distance);
            return OnCircle(c, r, c + d * (along / distance), new(-d.Y, d.X));
        }
        var (line, circle) = first is PlacedLine l ? (l, (PlacedConic)second) : ((PlacedLine)second, (PlacedConic)first);
        var (start, direction) = Ray(line);
        var center = Center(circle);
        var toCenter = center - start;
        double t = (toCenter.X * direction.X + toCenter.Y * direction.Y) / (direction.X * direction.X + direction.Y * direction.Y);
        return OnCircle(center, circle.CircleRadius!.Value, start + direction * t, direction);

        static (Point, Vector) Ray(PlacedLine line) => (new(line.Start.X, line.Start.Y), new(line.End.X - line.Start.X, line.End.Y - line.Start.Y));
        static Point Center(PlacedConic conic) => new(conic.Center.X, conic.Center.Y);

        // The points of a circle on a line whose point nearest to the centre is known.
        static IEnumerable<Point> OnCircle(Point center, double radius, Point nearest, Vector direction)
        {
            double square = radius * radius - ((nearest - center) is var d ? d.X * d.X + d.Y * d.Y : 0);
            if (square < 0) return [];
            var half = direction * (Math.Sqrt(square) / direction.Length);
            return [nearest + half, nearest - half];
        }
    }
}

/// <summary>An arc between two points, given by its bulge: the tangent of a quarter of the counter-clockwise sweep.</summary>
internal static class CadSketchArc
{
    /// <summary>The bulge of the arc through a third point, or null where the points lie on a line.</summary>
    internal static double? Through(PlacedPoint start, PlacedPoint end, Point point)
    {
        Vector toStart = new(start.X - point.X, start.Y - point.Y), toEnd = new(end.X - point.X, end.Y - point.Y);
        double cross = toStart.X * toEnd.Y - toStart.Y * toEnd.X, dot = toStart.X * toEnd.X + toStart.Y * toEnd.Y;
        // The chord is seen under the same angle from every point of the arc.
        double seen = Math.Atan2(Math.Abs(cross), dot), bulge = Math.Tan((Math.PI - seen) / 2);
        return bulge is > 1e-6 and < 1e3 ? Math.CopySign(bulge, -cross) : null;
    }

    internal static double Radius(PlacedPoint start, PlacedPoint end, double bulge) =>
        new Vector(end.X - start.X, end.Y - start.Y).Length * (1 + bulge * bulge) / (4 * Math.Abs(bulge));

    internal static Point[] Points(PlacedPoint start, PlacedPoint end, double bulge)
    {
        const int count = 64;
        var chord = new Vector(end.X - start.X, end.Y - start.Y);
        double offset = (1 / bulge - bulge) / 4;
        var center = new Point(start.X, start.Y) + chord / 2 + new Vector(-chord.Y, chord.X) * offset;
        var from = new Point(start.X, start.Y) - center;
        double sweep = 4 * Math.Atan(bulge);
        return [.. Enumerable.Range(0, count + 1).Select(i =>
        {
            var (sine, cosine) = Math.SinCos(sweep * i / count);
            return center + new Vector(from.X * cosine - from.Y * sine, from.X * sine + from.Y * cosine);
        })];
    }
}
