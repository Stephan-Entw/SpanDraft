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
                throw new Refusal(failure.Issue, failure.Subject);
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
                bool proved = sameRing && EarlierPrecedes(earlier, next) ? Adjacent(earlier, next) :
                    sameRing && EarlierPrecedes(next, earlier) ? Adjacent(next, earlier) : Separate(earlier, next);
                if (!proved)
                {
                    var issue = sameRing ? CadSectionImportIssue.InvalidBoundary : CadSectionImportIssue.BoundaryRelationshipUnproved;
                    if (earlier.Approximate)
                        Mark(issue, earlier.Edge.Segment);
                    if (next.Approximate)
                        Mark(issue, next.Edge.Segment);
                }
            }
            active.Add(next);
        }
        return failure;

        void Mark(CadSectionImportIssue issue, CadMeterSegment segment)
        {
            if (split.Add(segment))
                Charge(96);
            failure ??= new(issue, segment.Source);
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

    private static bool Adjacent(CurveHull first, CurveHull second)
    {
        if (first.Metres.IsEmpty || second.Metres.IsEmpty || first.Edge.Segment.End != second.Edge.Segment.Start)
            return false;
        // A shared parameter or a validated closed seam establishes identity inside one source curve.
        // Joins across sources require exact matching source endpoint coordinates.
        if (first.Edge.Segment.Source != second.Edge.Segment.Source &&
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

    private static bool Separate(CurveHull first, CurveHull second)
    {
        if (first.Metres.IsEmpty || second.Metres.IsEmpty)
            return false;
        var a = first.Edge.End - first.Edge.Start;
        var b = second.Edge.End - second.Edge.Start;
        return OnAxis(new(-a.Y, a.X, 0)) || OnAxis(new(-b.Y, b.X, 0)) ||
            OnAxis(second.Edge.Start + second.Edge.End - first.Edge.Start - first.Edge.End);

        bool OnAxis(BoundedVector direction)
        {
            // Translate both hulls by the same exact rounded origin before projecting.
            var origin = Meter(Point(first.Edge.Start));
            var axis = Unit(direction);
            var one = Projection(first, origin, axis);
            var two = Projection(second, origin, axis);
            return one.Max < two.Min || two.Max < one.Min;
        }

        static (double Min, double Max) Projection(CurveHull hull, BoundedVector origin, BoundedVector axis)
        {
            double min = double.PositiveInfinity;
            double max = double.NegativeInfinity;
            Add(hull.Edge.Start);
            Add(hull.Edge.End);
            foreach (var point in hull.Metres)
                Add(point);
            return (min, max);

            void Add(BoundedVector point)
            {
                var projection = (point - origin).Dot(axis);
                min = Math.Min(min, Math.BitDecrement(projection.Value - projection.Error));
                max = Math.Max(max, Math.BitIncrement(projection.Value + projection.Error));
            }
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
