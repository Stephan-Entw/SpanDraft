using SpanDraft.Import.Placement;

namespace SpanDraft.Import.Topology;

/// <summary>
/// The straight line or circular arc that ends at a gap, however many elements a CAD system has divided it into. It follows
/// the elements themselves and ends at the first corner, branch, change of curvature or open end.
/// </summary>
internal sealed class ConnectionSide
{
    private readonly List<(PlacedCurve Curve, ImportEndpoint From, double Length)> parts = [];
    private readonly HashSet<ImportEndpointId> joints = [];

    /// <param name="next">The end that alone continues at the given one, or null at a corner of several elements or an open end.</param>
    /// <param name="allowance">How far a division point may lie beside the line or arc. Rounded coordinates put it there.</param>
    /// <param name="origin">See <see cref="Rounding"/>.</param>
    internal ConnectionSide(ImportEndpointId end, Func<ImportEndpointId, ImportEndpointId?> next, Func<ImportEntityId, PlacedCurve?> curveOf,
        double allowance, PlacedPoint? origin, Action check, Action<long> charge)
    {
        allowance = Math.Max(allowance, Rounding(curveOf(end.Segment)!, origin));
        Near = end;
        Add(curveOf(end.Segment)!, end.Endpoint);
        var start = At(0);
        // The longest part so far tells best where the line or arc runs. The start keeps a chain of short parts from drifting away.
        var longest = parts[0];
        // A full circle comes back to its first part.
        for (var last = Other(end); next(last) is { } first && first.Segment != end.Segment && curveOf(first.Segment) is { } curve && IsSupported(curve); last = Other(first))
        {
            check();
            charge(96);
            var previous = parts[^1];
            var part = (Curve: curve, From: first.Endpoint, Length: LengthOf(curve));
            allowance = Math.Max(allowance, Rounding(curve, origin));
            // Parts of one line or arc go on in the same direction or turn back. Everything between is a corner, however short.
            if (Distance(PointAt(previous, 1), PointAt(part, 0)) > allowance || !(Cosine(Direction(previous, 1), Direction(part, 0)) > .5) ||
                !(part.Length > longest.Length ? Lies(start, part) && Contains(part, longest) : Contains(longest, part)))
                break;
            joints.Add(last);
            joints.Add(first);
            Add(part.Curve, part.From);
            if (part.Length > longest.Length) longest = part;
        }

        void Add(PlacedCurve curve, ImportEndpoint from)
        {
            parts.Add((curve, from, LengthOf(curve)));
            Length += parts[^1].Length;
        }

        bool Contains((PlacedCurve, ImportEndpoint, double) carrier, (PlacedCurve, ImportEndpoint, double) part) =>
            Lies(PointAt(part, 0), carrier) && Lies(PointAt(part, .5), carrier) && Lies(PointAt(part, 1), carrier);

        bool Lies(PlacedPoint point, (PlacedCurve Curve, ImportEndpoint, double) carrier) => (carrier.Curve switch
        {
            PlacedConic arc => Math.Abs(Distance(point, arc.Center) - arc.CircleRadius!.Value),
            PlacedLine line => Beside(point, line.Start, line.End),
            _ => double.PositiveInfinity,
        }) <= allowance;
    }

    internal double Length { get; private set; }

    internal ImportEndpointId Near { get; }

    /// <summary>The other end of the whole side.</summary>
    internal ImportEndpointId Far => Other(new(parts[^1].Curve.Id, parts[^1].From));

    /// <summary>The element that tells where the line or circle runs near the gap: the last one, unless it is too short beside the gap.</summary>
    internal PlacedCurve Support(double least) => parts[0].Length >= least ? parts[0].Curve : parts.MaxBy(part => part.Length).Curve;

    /// <summary>
    /// Where the division points go if the ends of the side move. They have no meaning of their own, so they stay as long as
    /// they can. If the side leaves its line or circle, they follow, or it would get a bend at the first of them. The same
    /// holds if a last part is too short to give way alone.
    /// </summary>
    /// <param name="divisionOf">The place of a division point, after its own repair if there is a gap as well.</param>
    /// <param name="drawn">The place of an end in the drawing.</param>
    internal IEnumerable<(ImportEndpointId Left, ImportEndpointId Right, SpaceVector Point)> Follow(SpaceVector near, SpaceVector far,
        bool givesWay, Func<ImportEndpointId, SpaceVector> divisionOf, Func<ImportEndpointId, SpaceVector> drawn)
    {
        var (first, last) = (drawn(Near), drawn(Far));
        var (atNear, atFar) = (near - first, far - last);
        if (parts.Count < 2 || !givesWay && parts[0].Length >= 2 * atNear.Length && parts[^1].Length >= 2 * atFar.Length)
            yield break;
        double covered = 0;
        for (int i = 1; i < parts.Count; i++)
        {
            covered += parts[i - 1].Length;
            var (left, right) = (Other(new(parts[i - 1].Curve.Id, parts[i - 1].From)), new ImportEndpointId(parts[i].Curve.Id, parts[i].From));
            yield return (left, right, Moved(divisionOf(left), covered / Length));
        }

        SpaceVector Moved(SpaceVector point, double share)
        {
            if (parts[0].Curve is not PlacedConic arc)
                return point + atNear * (1 - share) + atFar * share;
            var normal = SpaceVector.Of(arc.Shape.U).Cross(SpaceVector.Of(arc.Shape.V)).Normalized();
            if (givesWay)
            {
                // The similar arc through the new ends, as for an undivided one.
                var (chord, change, offset) = (first - last, atNear - atFar, point - last);
                double size = chord.Dot(chord);
                return point + atFar + offset * (change.Dot(chord) / size) + normal.Cross(offset) * (change.Dot(normal.Cross(chord)) / size);
            }
            var center = SpaceVector.Of(arc.Center);
            var (sine, cosine) = Math.SinCos(Turn(first, near) * (1 - share) + Turn(last, far) * share);
            var radial = point - center;
            return center + radial * cosine + normal.Cross(radial) * sine;

            double Turn(SpaceVector from, SpaceVector to) =>
                Math.Atan2((from - center).Cross(to - center).Dot(normal), (from - center).Dot(to - center));
        }
    }

    /// <summary>Whether the end is a division point within this side.</summary>
    internal bool Divides(ImportEndpointId end) => joints.Contains(end);

    /// <summary>The points at the given distances from the gap, measured along the side. The distances increase.</summary>
    internal IEnumerable<PlacedPoint> At(IEnumerable<double> distances)
    {
        int i = 0;
        double before = 0;
        foreach (double distance in distances)
        {
            while (i < parts.Count - 1 && distance > before + parts[i].Length) before += parts[i++].Length;
            yield return PointAt(parts[i], Math.Min(1, (distance - before) / parts[i].Length));
        }
    }

    private PlacedPoint At(double share) => PointAt(parts[0], share);

    internal static ImportEndpointId Other(ImportEndpointId id) =>
        new(id.Segment, id.Endpoint == ImportEndpoint.Start ? ImportEndpoint.End : ImportEndpoint.Start);

    internal static bool IsSupported(PlacedCurve? curve) => curve is PlacedLine or PlacedConic { CircleRadius: not null };

    /// <summary>
    /// Points of a line or arc and those calculated from it agree within a few units in the last digit of its coordinates.
    /// Below that nothing can be told apart, however narrow a gap is.
    /// </summary>
    /// <param name="origin">The place in the drawing that the points are measured from, or null for the origin of the drawing itself.</param>
    internal static double Rounding(PlacedCurve curve, PlacedPoint? origin)
    {
        double extent = Math.Max(origin is { } at ? Largest(at) : 0, curve is PlacedConic arc ? Largest(arc.Center) + arc.CircleRadius!.Value
            : Math.Max(Largest(((PlacedLine)curve).Start), Largest(((PlacedLine)curve).End)));
        return 8 * (Math.BitIncrement(extent) - extent);

        static double Largest(PlacedPoint point) => Math.Max(Math.Abs(point.X), Math.Max(Math.Abs(point.Y), Math.Abs(point.Z)));
    }

    private static double LengthOf(PlacedCurve curve) => curve is PlacedConic arc ? arc.CircleRadius!.Value * Math.Abs(arc.Sweep)
        : Distance(((PlacedLine)curve).Start, ((PlacedLine)curve).End);

    // The share counts in the direction away from the gap.
    private static PlacedPoint PointAt((PlacedCurve Curve, ImportEndpoint From, double) part, double share)
    {
        if (part.From == ImportEndpoint.End) share = 1 - share;
        if (part.Curve is PlacedConic arc) return arc.PointAt(arc.StartParameter + arc.Sweep * share);
        var (start, end) = (((PlacedLine)part.Curve).Start, ((PlacedLine)part.Curve).End);
        return new(start.X + (end.X - start.X) * share, start.Y + (end.Y - start.Y) * share, start.Z + (end.Z - start.Z) * share);
    }

    private static (double X, double Y, double Z) Direction((PlacedCurve Curve, ImportEndpoint From, double) part, double share)
    {
        if (part.Curve is not PlacedConic arc) return Between(PointAt(part, 0), PointAt(part, 1));
        // The tangent of an arc is its radius a quarter turn further.
        double turn = Math.Sign(arc.Sweep) * (part.From == ImportEndpoint.Start ? 1 : -1) * Math.PI / 2;
        return Between(arc.Center, arc.PointAt(arc.StartParameter + arc.Sweep * (part.From == ImportEndpoint.End ? 1 - share : share) + turn));
    }

    private static double Cosine((double X, double Y, double Z) a, (double X, double Y, double Z) b) => Dot(a, b) / Math.Sqrt(Dot(a, a) * Dot(b, b));
    private static double Dot((double X, double Y, double Z) a, (double X, double Y, double Z) b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;
    private static (double X, double Y, double Z) Between(PlacedPoint from, PlacedPoint to) => (to.X - from.X, to.Y - from.Y, to.Z - from.Z);

    private static double Beside(PlacedPoint point, PlacedPoint start, PlacedPoint end)
    {
        var (along, to) = (Between(start, end), Between(start, point));
        double share = Dot(along, to) / Dot(along, along);
        return Distance(point, new(start.X + along.X * share, start.Y + along.Y * share, start.Z + along.Z * share));
    }

    internal static double Distance(PlacedPoint a, PlacedPoint b) => Math.Sqrt(Dot(Between(a, b), Between(a, b)));
}
