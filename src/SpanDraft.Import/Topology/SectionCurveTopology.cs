using System.Collections.Immutable;
using SpanDraft.Import.Curves;
using SpanDraft.Import.Placement;

namespace SpanDraft.Import.Topology;

internal sealed partial class SectionImportRun
{
    private sealed record CurveHull(Edge Edge, int Ring, int Index, bool Approximate,
        ImmutableArray<BoundedVector> Source, ImmutableArray<BoundedVector> Metres, Box Bounds);

    private Edge[][] RefineCurveTopology(List<Ring> rings)
    {
        int visits = 0;
        for (int pass = 0; ; pass++)
        {
            Check();
            var boundaries = rings.Select(MakeEdges).ToArray();
            if (sourceHulls.Count == 0)
                return boundaries;
            var split = new HashSet<CadMeterSegment>();
            var failure = ProveApproximationTopology(boundaries, split, ref visits);
            if (failure is null)
                return boundaries;
            if (pass == 11 || split.Count == 0)
                throw new Refusal(failure.Issue, failure.Subject, other: failure.Other);
            for (int i = 0; i < rings.Count; i++)
            {
                Check();
                var ring = rings[i];
                if (!ring.Geometry.Segments.Any(split.Contains))
                    continue;
                var output = ImmutableArray.CreateBuilder<CadMeterSegment>();
                foreach (var segment in ring.Geometry.Segments)
                {
                    Check();
                    Charge(144);
                    if (!split.Contains(segment))
                    {
                        output.Add(segment);
                        continue;
                    }
                    var hull = sourceHulls[segment];
                    var (left, right) = CurveDerivationRun.Split(hull.AsSpan(), .5);
                    var internalPoint = left[^1].Euclidean();
                    var (point, error) = Project(internalPoint);
                    if (point == points[segment.Start.Value] || point == points[segment.End.Value])
                        throw new Refusal(CadSectionImportIssue.InsufficientPrecision, segment.Source);
                    var middle = AddPoint(point);
                    conversionBound = Math.Max(conversionBound, error);
                    sourceHulls.Remove(segment);
                    Add(segment with { End = middle }, left);
                    Add(segment with { Start = middle }, right);
                }
                rings[i] = ring with { Geometry = new(output.ToImmutable()) };

                void Add(CadMeterSegment segment, HomogeneousPoint[] hull)
                {
                    Charge(240 + 128L * hull.Length);
                    var a = Meter(points[segment.Start.Value]);
                    var b = Meter(points[segment.End.Value]);
                    for (int i = 0; i < hull.Length; i++)
                    {
                        var local = (frame.Position(hull[i].Euclidean()) * scale) with { Z = 0 };
                        double error = CurveDerivationRun.ChordDistance(local, a, b, b - a);
                        if (i == 0)
                            error = Math.Max(error, EndpointError(local - a));
                        if (i == hull.Length - 1)
                            error = Math.Max(error, EndpointError(local - b));
                        if (!(error <= tolerance))
                            throw new Refusal(CadSectionImportIssue.InsufficientPrecision, segment.Source);
                        refinementBound = Math.Max(refinementBound, error);
                    }
                    sourceHulls.Add(segment, [.. hull]);
                    output.Add(segment);

                    static double EndpointError(BoundedVector delta) => Bounded.Add(Up(delta.X), Up(delta.Y));
                }
            }
        }
    }

    private CadSectionImportFinding? ProveApproximationTopology(Edge[][] rings, HashSet<CadMeterSegment> split, ref int visits)
    {
        CadSectionImportFinding? failure = null;

        var hulls = new List<CurveHull>();
        for (int ring = 0; ring < rings.Length; ring++)
        for (int i = 0; i < rings[ring].Length; i++)
        {
            Check();
            var edge = rings[ring][i];
            var segment = edge.Segment;
            bool approximate = sourceHulls.TryGetValue(segment, out var hull);
            ImmutableArray<BoundedVector> source = approximate ? [.. hull.Select(p => p.Euclidean())] : default;
            if (!approximate && segment.Source is { } id && analytic.GetValueOrDefault(id) is PlacedLine line)
            {
                var start = joints[new(id, ImportEndpoint.Start)];
                var end = joints[new(id, ImportEndpoint.End)];
                BoundedVector first = LineEnd(ImportEndpoint.Start, line.StartBounds, start);
                BoundedVector last = LineEnd(ImportEndpoint.End, line.EndBounds, end);
                source = segment.Start == start.Id ? [first, last] : [last, first];

                BoundedVector LineEnd(ImportEndpoint endpoint, BoundedVector original, Joint joint) =>
                    moved.Contains(new(id, endpoint)) ? Exact(joint.Placed) : original;
            }
            else if (segment.Gap is { } gap)
            {
                var a = joints[gap.First];
                var b = joints[gap.Second];
                source = segment.Start == a.Id ? [Exact(a.Placed), Exact(b.Placed)] : [Exact(b.Placed), Exact(a.Placed)];
            }

            var box = edge.Bounds;
            ImmutableArray<BoundedVector> controls = [];
            if (!source.IsDefaultOrEmpty)
            {
                Charge(208 + 128L * source.Length);
                var projected = ImmutableArray.CreateBuilder<BoundedVector>(source.Length);
                foreach (var point in source)
                {
                    var local = (frame.Position(point) * scale) with { Z = 0 };
                    if (!local.IsFinite)
                        throw new Refusal(CadSectionImportIssue.InsufficientPrecision, edge.Segment.Source);
                    projected.Add(local);
                    box = box.Union(Box.Point(local));
                }
                controls = projected.MoveToImmutable();
                if (approximate && !Ordered(controls, edge.End - edge.Start))
                    Mark(CadSectionImportIssue.InvalidBoundary, edge.Segment);
            }
            else
            {
                Charge(208);
                // Exact arcs still carry a numerical enclosure through the final representation change.
                box = box.Widen(conversionBound);
            }
            hulls.Add(new(edge, ring, i, approximate, source, controls, box));
        }

        var active = new List<CurveHull>();
        foreach (var next in hulls.OrderBy(h => h.Bounds.Left))
        {
            Check();
            for (int i = active.Count - 1; i >= 0; i--)
            {
                Check();
                if (++visits > 2_000_000)
                    throw new Refusal(CadSectionImportIssue.ResourceLimit);
                var earlier = active[i];
                if (earlier.Bounds.Right < next.Bounds.Left)
                {
                    active[i] = active[^1];
                    active.RemoveAt(active.Count - 1);
                    continue;
                }
                if ((!next.Approximate && !earlier.Approximate) || next.Bounds.Separate(earlier.Bounds))
                    continue;
                bool sameRing = next.Ring == earlier.Ring;
                bool EarlierPrecedes(CurveHull first, CurveHull second) =>
                    (first.Index + 1) % rings[first.Ring].Length == second.Index;
                bool forward = sameRing && EarlierPrecedes(earlier, next);
                bool backward = sameRing && EarlierPrecedes(next, earlier);
                if (earlier.Edge.Segment.Arc is null && next.Edge.Segment.Arc is null &&
                    (IsPolygonalRepair(earlier) || IsPolygonalRepair(next)) &&
                    !Disjoint(earlier.Edge, next.Edge, forward || backward))
                    throw new Refusal(sameRing ? CadSectionImportIssue.InvalidBoundary :
                        CadSectionImportIssue.BoundaryRelationshipUnproved, next.Edge.Segment.Source, other: earlier.Edge.Segment.Source);
                bool proved = forward ? ProveAdjacent(earlier, next) :
                    backward ? ProveAdjacent(next, earlier) : Separate(earlier, next);
                if (!proved)
                {
                    var issue = sameRing ? CadSectionImportIssue.InvalidBoundary : CadSectionImportIssue.BoundaryRelationshipUnproved;
                    if (earlier.Approximate)
                        Mark(issue, earlier.Edge.Segment, next.Edge.Segment);
                    if (next.Approximate)
                        Mark(issue, next.Edge.Segment, earlier.Edge.Segment);
                }
            }
            active.Add(next);
        }
        return failure;

        bool IsPolygonalRepair(CurveHull hull) =>
            hull.Edge.Segment.Source is { } id && polygonalCircles.Contains(id);

        bool ProveAdjacent(CurveHull first, CurveHull second)
        {
            var joint = first.Edge.Segment.End;
            if (joint != second.Edge.Segment.Start)
                return false;
            if (repairedJoints.Contains(joint))
                return Disjoint(first.Edge, second.Edge, adjacent: true);

            // The ring uses the candidate's existing shared placed endpoint. The original source
            // controls still have to enclose that point and pass the directional separation proof.
            bool commonPlacedPoint = polygonalJoints.TryGetValue(joint, out var point) &&
                !first.Source.IsDefaultOrEmpty && !second.Source.IsDefaultOrEmpty &&
                (first.Source[^1] - Exact(point)).MayBeZero && (second.Source[0] - Exact(point)).MayBeZero;
            return Adjacent(first, second, commonPlacedPoint);
        }

        void Mark(CadSectionImportIssue issue, CadMeterSegment segment, CadMeterSegment? other = null)
        {
            if (split.Add(segment))
                Charge(96);
            failure ??= new(issue, segment.Source, other?.Source);
        }
    }

    private static bool Ordered(ImmutableArray<BoundedVector> controls, BoundedVector direction)
    {
        bool strict = false;
        for (int i = 1; i < controls.Length; i++)
        {
            var projection = (controls[i] - controls[i - 1]).Dot(direction);
            if (!projection.IsFinite || projection.Value < projection.Error)
                return false;
            strict |= projection.Value > projection.Error;
        }
        return strict;
    }

    private static bool Adjacent(CurveHull first, CurveHull second, bool commonPlacedPoint)
    {
        if (first.Metres.IsEmpty || second.Metres.IsEmpty || first.Edge.Segment.End != second.Edge.Segment.Start)
            return false;
        // A shared parameter or a validated closed seam establishes identity inside one source curve.
        // Joins across sources require exact matching source endpoint coordinates.
        if (!commonPlacedPoint && first.Edge.Segment.Source != second.Edge.Segment.Source &&
            (!Exact3(first.Source[^1]) || !Exact3(second.Source[0]) || first.Source[^1].Point != second.Source[0].Point))
            return false;

        var incoming = first.Metres[^1] - first.Metres[^2];
        var outgoing = second.Metres[1] - second.Metres[0];
        var u = Unit(incoming);
        var v = Unit(outgoing);
        return Prove(u + v) || Prove(u) || Prove(v) ||
            Prove(Unit(first.Edge.End - first.Edge.Start) + Unit(second.Edge.End - second.Edge.Start));

        bool Prove(BoundedVector axis)
        {
            if (!Positive((first.Edge.End - first.Edge.Start).Dot(axis)) ||
                !Positive((second.Edge.End - second.Edge.Start).Dot(axis)))
                return false;
            for (int i = 0; i < first.Metres.Length - 1; i++)
                if (!Positive((first.Metres[^1] - first.Metres[i]).Dot(axis)))
                    return false;
            for (int i = 1; i < second.Metres.Length; i++)
                if (!Positive((second.Metres[i] - second.Metres[0]).Dot(axis)))
                    return false;
            return true;
        }

        static bool Exact3(BoundedVector point) => Exact2(point) && point.Z.Error == 0;
    }

    private bool Separate(CurveHull first, CurveHull second)
    {
        var a = first.Edge.End - first.Edge.Start;
        var b = second.Edge.End - second.Edge.Start;
        bool separated = HasProjection(first) && HasProjection(second) &&
            (OnAxis(new(-a.Y, a.X, 0)) || OnAxis(new(-b.Y, b.X, 0)) ||
             OnAxis(second.Edge.Start + second.Edge.End - first.Edge.Start - first.Edge.End) ||
             RadialAxis(first, second) || RadialAxis(second, first));
        return separated || InsideCircle(first, second) || InsideCircle(second, first);

        bool InsideCircle(CurveHull curve, CurveHull circle)
        {
            if (!curve.Approximate || curve.Metres.IsEmpty || circle.Approximate ||
                circle.Edge.Segment.Arc is not { } arc)
                return false;

            // Use the same source and repair enclosure as the analytic projection.
            // Projected controls enclose the positive-weight source curve. Its output
            // chord is enclosed separately by its stored and predicate endpoints.
            double guard = Bounded.Add(conversionBound, repairBound);
            return StrictlyInsideCircle(arc, guard, curve.Metres.AsSpan(),
                curve.Edge.Start, curve.Edge.End,
                points[curve.Edge.Segment.Start.Value], points[curve.Edge.Segment.End.Value]);
        }

        bool HasProjection(CurveHull hull) => !hull.Metres.IsEmpty ||
            (polygonalCircles.Count != 0 && hull.Edge.Segment.Arc is not null);

        bool RadialAxis(CurveHull circle, CurveHull other) => circle.Edge.Segment.Arc is { } arc &&
            OnAxis((other.Edge.Start + other.Edge.End) * .5 - Meter(arc.Center));

        bool OnAxis(BoundedVector direction)
        {
            // Translate both hulls by the same exact rounded origin before projecting.
            var origin = Meter(Point(first.Edge.Start));
            var axis = Unit(direction);
            var one = Projection(first, origin, axis);
            var two = Projection(second, origin, axis);
            return one.Max < two.Min || two.Max < one.Min;
        }

        (double Min, double Max) Projection(CurveHull hull, BoundedVector origin, BoundedVector axis)
        {
            double min = double.PositiveInfinity;
            double max = double.NegativeInfinity;
            Add(hull.Edge.Start);
            Add(hull.Edge.End);
            foreach (var point in hull.Metres)
                Add(point);
            if (hull.Metres.IsEmpty && hull.Edge.Segment.Arc is { } arc)
            {
                // Use the extrema in this direction, including either extremum whose angular
                // membership is uncertain. Enclose both the analytic output and its source.
                var center = (Meter(arc.Center) - origin).Dot(axis);
                var radius = axis.Length() * arc.Radius;
                if (OnArc(hull.Edge.Segment, axis) != false)
                    Include(center + radius);
                if (OnArc(hull.Edge.Segment, -axis) != false)
                    Include(center - radius);
                double guard = Bounded.Multiply(Bounded.Add(conversionBound, repairBound), Up(axis.Length()));
                min = Math.BitDecrement(min - guard);
                max = Math.BitIncrement(max + guard);
            }
            return (min, max);

            void Add(BoundedVector point) => Include((point - origin).Dot(axis));

            void Include(Bounded projection)
            {
                min = Math.Min(min, Math.BitDecrement(projection.Value - projection.Error));
                max = Math.Max(max, Math.BitIncrement(projection.Value + projection.Error));
            }
        }
    }

    internal static bool StrictlyInsideCircle(CadMeterArc arc, double guard,
        ReadOnlySpan<BoundedVector> controls, BoundedVector first, BoundedVector last,
        CadMeterPoint storedFirst, CadMeterPoint storedLast)
    {
        if (controls.IsEmpty || !double.IsFinite(guard) || !double.IsFinite(arc.Radius) || guard >= arc.Radius)
            return false;
        var center = Meter(arc.Center);
        foreach (var control in controls)
            if (!Inside(control))
                return false;
        return Inside(first) && Inside(last) && Inside(Meter(storedFirst)) && Inside(Meter(storedLast));

        bool Inside(BoundedVector point)
        {
            // The common projection is XY. Vertical plane reconciliation has no
            // effect on these components, and their existing errors are enclosed.
            var length = ((point - center) with { Z = 0 }).Length();
            return length.IsFinite && Bounded.Add(Up(length), guard) < arc.Radius;
        }
    }

    private static bool Positive(Bounded value) => value.IsFinite && value.Value > value.Error;

    private static BoundedVector Unit(BoundedVector direction)
    {
        double length = double.Hypot(direction.X.Value, direction.Y.Value);
        return length > 0 && double.IsFinite(length)
            ? new(direction.X.Value / length, direction.Y.Value / length, 0) : default;
    }
}
