using System.Collections.Immutable;
using SpanDraft.Import.Placement;

namespace SpanDraft.Import.Topology;

internal sealed partial class SectionImportRun
{
    private readonly record struct Edge(CadMeterSegment Segment, BoundedVector Start, BoundedVector End, Box Bounds);
    private readonly record struct Box(double Left, double Bottom, double Right, double Top)
    {
        internal static Box Point(BoundedVector p) => new(Lower(p.X), Lower(p.Y), Upper(p.X), Upper(p.Y));
        internal Box Union(Box b) => new(Math.Min(Left, b.Left), Math.Min(Bottom, b.Bottom),
            Math.Max(Right, b.Right), Math.Max(Top, b.Top));
        internal bool Separate(Box b) => Right < b.Left || b.Right < Left || Top < b.Bottom || b.Top < Bottom;
        internal Box Widen(double error) => new(Math.BitDecrement(Left - error), Math.BitDecrement(Bottom - error),
            Math.BitIncrement(Right + error), Math.BitIncrement(Top + error));

        private static double Lower(Bounded coordinate) => coordinate.Error == 0 ? coordinate.Value :
            Math.BitDecrement(coordinate.Value - coordinate.Error);
        private static double Upper(Bounded coordinate) => coordinate.Error == 0 ? coordinate.Value :
            Math.BitIncrement(coordinate.Value + coordinate.Error);
    }

    private (ImmutableArray<CadMaterialRegion> Regions, int Outer, int[] Holes, CadSectionImportFinding? Finding)
        SelectRegion(List<Ring> rings)
    {
        Charge(224L * rings.Count);
        var boundaries = RefineCurveTopology(rings);
        var bounds = new Box[rings.Count];
        var parent = new int[rings.Count];
        Array.Fill(parent, -1);

        var sorted = new List<(int Ring, int Index, Edge Edge)>();
        for (int i = 0; i < rings.Count; i++)
        {
            Check();
            bounds[i] = boundaries[i][0].Bounds;
            Charge(128L * boundaries[i].Length);
            for (int j = 0; j < boundaries[i].Length; j++)
            {
                Check();
                var edge = boundaries[i][j];
                sorted.Add((i, j, edge));
                bounds[i] = bounds[i].Union(edge.Bounds);
            }
        }
        int checks = 0;
        var active = new List<(int Ring, int Index, Edge Edge)>();
        double quarterGuard = quarterOutput.Count == 0 ? 0 : conversionBound;
        foreach (var next in sorted.OrderBy(e => SweepBounds(e.Edge).Left))
        {
            Check();
            for (int i = active.Count - 1; i >= 0; i--)
            {
                CheckPair();
                var prior = active[i];
                if (SweepBounds(prior.Edge).Right < SweepBounds(next.Edge).Left)
                {
                    active[i] = active[^1];
                    active.RemoveAt(active.Count - 1);
                    continue;
                }
                // The certificate already includes the final chord or shared joint of such a pair.
                if (sourceHulls.ContainsKey(prior.Edge.Segment) || sourceHulls.ContainsKey(next.Edge.Segment))
                    continue;
                bool sameRing = prior.Ring == next.Ring;
                int distances = Math.Abs(prior.Index - next.Index);
                bool adjacent = sameRing && (distances == 1 || distances == boundaries[next.Ring].Length - 1);
                if (quarterOutput.Count != 0 && !adjacent &&
                    !SweepBounds(prior.Edge).Separate(SweepBounds(next.Edge)) &&
                    !QuarterSourceDisjoint(prior.Edge.Segment.Source!.Value, next.Edge.Segment.Source!.Value))
                    throw new Refusal(CadSectionImportIssue.BoundaryRelationshipUnproved, next.Edge.Segment.Source,
                        other: prior.Edge.Segment.Source);
                if (!Disjoint(prior.Edge, next.Edge, adjacent))
                    throw new Refusal(sameRing ? CadSectionImportIssue.InvalidBoundary : CadSectionImportIssue.BoundaryRelationshipUnproved,
                        next.Edge.Segment.Source ?? rings[next.Ring].Sources[0], other: prior.Edge.Segment.Source);
            }
            active.Add(next);
        }

        for (int i = 0; i < rings.Count; i++)
        for (int j = i + 1; j < rings.Count; j++)
        {
            CheckPair();
            if (bounds[i].Separate(bounds[j]))
                continue;
            if (Contains(boundaries[i], boundaries[j][0].Start))
                Adopt(j, i);
            else if (Contains(boundaries[j], boundaries[i][0].Start))
                Adopt(i, j);
        }

        var depths = new int[rings.Count];
        Array.Fill(depths, -1);
        var stack = new Stack<int>();
        var children = new Dictionary<int, List<int>>();
        var candidates = new List<int>();
        var lookup = new Dictionary<ImportEntityId, int>();
        var order = new SourceTopologyRun.SourceIdOrder();
        var keys = new ImportEntityId[rings.Count];
        for (int i = 0; i < rings.Count; i++)
        {
            Check();
            for (int j = i; j >= 0 && depths[j] == -1; j = parent[j])
            {
                Check();
                stack.Push(j);
                depths[j] = -2;
            }
            if (stack.TryPeek(out int top))
            {
                int depth = parent[top] < 0 ? -1 : depths[parent[top]];
                if (depth < -1)
                    throw new Refusal(CadSectionImportIssue.BoundaryRelationshipUnproved, rings[i].Sources[0]);
                while (stack.TryPop(out int item))
                    depths[item] = ++depth;
            }
            keys[i] = rings[i].Sources[0];
            foreach (var id in rings[i].Sources)
            {
                Check();
                Charge(96);
                lookup.Add(id, i);
                if (order.Compare(id, keys[i]) < 0)
                    keys[i] = id;
            }
            if ((depths[i] & 1) == 0)
                candidates.Add(i);
            if (parent[i] < 0)
                continue;
            if (!children.TryGetValue(parent[i], out var list))
                children.Add(parent[i], list = []);
            list.Add(i);
        }

        var regions = candidates.OrderBy(i => keys[i], order).Select(i =>
            new CadMaterialRegion(keys[i], [.. Holes(i).Select(h => keys[h])])).ToImmutableArray();
        if (decisions.OuterBoundarySource is { } choice)
        {
            if (!lookup.TryGetValue(choice, out int requested))
                return (regions, -1, [], new(CadSectionImportIssue.StaleMaterialSelection, choice));
            if ((depths[requested] & 1) != 0)
                return (regions, -1, [], new(CadSectionImportIssue.InvalidMaterialSelection, choice));
            return (regions, requested, Holes(requested), null);
        }
        if (candidates.Count != 1)
            return (regions, -1, [], new(CadSectionImportIssue.MaterialSelectionRequired));
        return (regions, candidates[0], Holes(candidates[0]), null);

        int[] Holes(int index) => children.TryGetValue(index, out var list) ? [.. list.OrderBy(i => keys[i], order)] : [];

        void Adopt(int inner, int outer)
        {
            if (parent[inner] < 0 || Contains(boundaries[parent[inner]], boundaries[outer][0].Start))
                parent[inner] = outer;
        }

        void CheckPair()
        {
            Check();
            if (++checks > 2_000_000)
                throw new Refusal(CadSectionImportIssue.ResourceLimit);
        }

        Box SweepBounds(Edge edge) => quarterGuard == 0 ? edge.Bounds : edge.Bounds.Widen(quarterGuard);
    }

    private Edge[] MakeEdges(Ring ring)
    {
        var segments = ring.Geometry.Segments;
        if (segments.IsEmpty)
            throw new Refusal(CadSectionImportIssue.InvalidBoundary);
        Charge(320L * segments.Length);
        var edges = new Edge[segments.Length];
        for (int i = 0; i < segments.Length; i++)
        {
            Check();
            var segment = segments[i];
            var previous = segments[(segments.Length + i - 1) % segments.Length];
            var next = segments[(i + 1) % segments.Length];
            if (previous.End != segment.Start || segment.Arc is null && points[segment.Start.Value] == points[segment.End.Value] ||
                segment.Arc is { FullTurn: true } && segments.Length != 1)
                throw new Refusal(CadSectionImportIssue.InvalidBoundary, segment.Source);

            var start = Vertex(points[segment.Start.Value], previous.Arc, segment.Arc);
            var end = Vertex(points[segment.End.Value], segment.Arc, next.Arc);
            if (!start.IsFinite || !end.IsFinite)
                throw new Refusal(CadSectionImportIssue.BoundaryRelationshipUnproved, segment.Source);
            var box = Box.Point(start).Union(Box.Point(end));
            if (segment.Arc is { } arc)
            {
                foreach (var (x, y) in (ReadOnlySpan<(double, double)>)[(1, 0), (0, 1), (-1, 0), (0, -1)])
                {
                    if (OnArc(segment, new(x, y, 0)) != false)
                        box = box.Union(Box.Point(Meter(arc.Center) + new BoundedVector(x, y, 0) * arc.Radius));
                }
            }

            edges[i] = new(segment, start, end, box);
        }
        return edges;
    }

    private BoundedVector Vertex(CadMeterPoint point, CadMeterArc? previous, CadMeterArc? next)
    {
        var value = Meter(point);
        if ((previous ?? next) is not { } arc)
            return value;
        bool onCircle = OnCircle(point, arc);
        if (previous is { } first && next is { } second &&
            !SharedArcPointRepresentable(point, first, second))
        {
            if (!keepRoundedArcs)
                throw new Refusal(CadSectionImportIssue.BoundaryRelationshipUnproved);
            keptRoundedArcs = true;
            // Enclose the stored joint together with its radius-defined point on either circle.
            BoundedVector a = OnRadius(first) - value, b = OnRadius(second) - value;
            return new(value.X.Widen(Math.Max(Up(a.X), Up(b.X))), value.Y.Widen(Math.Max(Up(a.Y), Up(b.Y))), 0);
        }
        // Enclose the radius-defined point for predicates only. The published joint is unchanged.
        return onCircle ? value : OnRadius(arc);

        BoundedVector OnRadius(CadMeterArc circle)
        {
            var center = Meter(circle.Center);
            var radial = value - center;
            return center + radial * ((Bounded)circle.Radius / radial.Length());
        }
    }

    // Whether two circle supports share the point exactly; otherwise it is a joint of rounded arcs.
    private static bool SharedArcPointRepresentable(CadMeterPoint point, CadMeterArc first, CadMeterArc second) =>
        first.Center == second.Center && first.Radius == second.Radius ||
        OnCircle(point, first) && OnCircle(point, second);

    private static bool OnCircle(CadMeterPoint point, CadMeterArc arc)
    {
        var radial = Vector(point, arc.Center);
        return (MeterDot(radial, radial) - (Dyadic)arc.Radius * arc.Radius).Sign == 0;
    }

    private bool Disjoint(Edge a, Edge b, bool adjacent)
    {
        if (a.Bounds.Separate(b.Bounds))
            return true;
        bool Share(CadMeterPointId id) => adjacent && (id == b.Segment.Start || id == b.Segment.End);
        if (a.Segment.Arc is null && b.Segment.Arc is null)
        {
            var direction = a.End - a.Start;
            var other = b.End - b.Start;
            if (Share(a.Segment.Start) || Share(a.Segment.End))
            {
                if (Share(a.Segment.Start) && Share(a.Segment.End))
                    return false;
                var outgoingA = Share(a.Segment.Start) ? direction : -direction;
                var outgoingB = a.Segment.Start == b.Segment.Start || a.Segment.End == b.Segment.Start ? other : -other;
                return Sign(Cross(outgoingA, outgoingB)) != 0 || Sign(outgoingA.Dot(outgoingB)) < 0;
            }
            if (Exact2(a.Start) && Exact2(a.End) && Exact2(b.Start) && Exact2(b.End))
            {
                var ax = Vector(Point(a.End), Point(a.Start));
                var bx = Vector(Point(b.End), Point(b.Start));
                int p = MeterCross(ax, Vector(Point(b.Start), Point(a.Start))).Sign;
                int q = MeterCross(ax, Vector(Point(b.End), Point(a.Start))).Sign;
                int r = MeterCross(bx, Vector(Point(a.Start), Point(b.Start))).Sign;
                int s = MeterCross(bx, Vector(Point(a.End), Point(b.Start))).Sign;
                return p * q == 1 || r * s == 1;
            }
            return Sign(Cross(direction, b.Start - a.Start)) * Sign(Cross(direction, b.End - a.Start)) == 1 ||
                Sign(Cross(other, a.Start - b.Start)) * Sign(Cross(other, a.End - b.Start)) == 1;
        }
        if (a.Segment.Arc is { } ac && b.Segment.Arc is { } bc)
        {
            // Before any exact comparison: rounding alone may put one of two equal circles inside the other.
            if (keepRoundedArcs && !ac.FullTurn && !bc.FullTurn && SameCircle(ac, bc))
                return ApartOnOneCircle(a.Segment, b.Segment, Share);
            var delta = Vector(ac.Center, bc.Center);
            Dyadic q = MeterDot(delta, delta), sum = (Dyadic)ac.Radius + bc.Radius, difference = (Dyadic)ac.Radius - bc.Radius;
            if (q.Exceeds(sum * sum) || (difference * difference).Exceeds(q))
                return true;
            if (ac.FullTurn || bc.FullTurn)
                return false;
            if (q.Sign != 0 || ac.Radius != bc.Radius || !adjacent)
                return keepRoundedArcs && ArcsDisjoint(a, ac, b, bc, Share);
            if (Share(a.Segment.Start) && Share(a.Segment.End))
                return (a.Segment.Start == b.Segment.Start) != (ac.Counterclockwise == bc.Counterclockwise);
            var aTest = Share(a.Segment.Start) ? a.Segment.End : a.Segment.Start;
            var bTest = a.Segment.Start == b.Segment.Start || a.Segment.End == b.Segment.Start
                ? b.Segment.End : b.Segment.Start;
            return OnArc(b.Segment, Meter(points[aTest.Value]) - Meter(bc.Center)) == false &&
                OnArc(a.Segment, Meter(points[bTest.Value]) - Meter(ac.Center)) == false;
        }
        return a.Segment.Arc is null ? LineArc(a, b, adjacent) : LineArc(b, a, adjacent);
    }

    // Centres and radii of one divided circle differ by no more than the certified rounding.
    private bool SameCircle(CadMeterArc a, CadMeterArc b)
    {
        var delta = Meter(b.Center) - Meter(a.Center);
        return Bounded.Add(Bounded.Add(Up(delta.X), Up(delta.Y)), Math.Abs(a.Radius - b.Radius)) <= conversionBound;
    }

    /// <summary>
    /// Whether two arcs of one divided circle meet only in their shared joints. The rounded circles have no meaningful
    /// intersections. The arcs overlap exactly if one contains an end of the other or both joints close the same way round.
    /// </summary>
    private bool ApartOnOneCircle(CadMeterSegment a, CadMeterSegment b, Func<CadMeterPointId, bool> shared)
    {
        keptRoundedArcs |= a.Arc!.Value.Center != b.Arc!.Value.Center || a.Arc.Value.Radius != b.Arc.Value.Radius;
        if (shared(a.Start) && shared(a.End))
            return (a.Start == b.Start) != (a.Arc.Value.Counterclockwise == b.Arc.Value.Counterclockwise);
        return Off(a, b.Start) && Off(a, b.End) && Off(b, a.Start) && Off(b, a.End);

        bool Off(CadMeterSegment arc, CadMeterPointId id) => shared(id) && (id == arc.Start || id == arc.End) ||
            OnArc(arc, Meter(points[id.Value]) - Meter(arc.Arc!.Value.Center)) == false;
    }

    /// <summary>Whether two open arcs on circles that are not separated as a whole meet only in their shared joints.</summary>
    private bool ArcsDisjoint(Edge a, CadMeterArc ac, Edge b, CadMeterArc bc, Func<CadMeterPointId, bool> shared)
    {
        bool aStart = shared(a.Segment.Start), aEnd = shared(a.Segment.End);
        var delta = Meter(bc.Center) - Meter(ac.Center);
        var square = delta.Dot(delta);
        if (Sign(square) <= 0)
            return false;
        // Distinct circles have at most two common points, which are then the two joints.
        if (aStart && aEnd)
            return true;
        var normal = new BoundedVector(-delta.Y, delta.X, 0);
        if (aStart || aEnd)
        {
            // The second intersection is the mirror image of the joint across the line of centres.
            var id = aStart ? a.Segment.Start : a.Segment.End;
            var joint = Meter(points[id.Value]);
            var step = normal * ((joint - Meter(ac.Center)).Dot(normal) * -2 / square);
            double chord = Bounded.Add(Up(step.X), Up(step.Y));
            return chord <= conversionBound || Misses(joint + step) ||
                OnlyBehindJoint(a.Segment, id, step) && OnlyBehindJoint(b.Segment, id, step) && WithinRounding(chord, Math.Min(ac.Radius, bc.Radius) / 2);
        }
        var along = (square + (Bounded)ac.Radius * ac.Radius - (Bounded)bc.Radius * bc.Radius) / (square * 2);
        var height = (Bounded)ac.Radius * ac.Radius / square - along * along;
        if (Sign(height) <= 0)
            return Sign(height) < 0;
        var root = Bounded.Sqrt(height);
        var foot = Meter(ac.Center) + delta * along;
        return Misses(foot + normal * root) && Misses(foot - normal * root);

        bool Misses(BoundedVector point) => OnArc(a.Segment, point - Meter(ac.Center)) == false ||
            OnArc(b.Segment, point - Meter(bc.Center)) == false;
    }

    // Rounding lets the neighbours of a tangent joint cross again close behind it. The distance to that crossing grows with
    // the radius and says nothing by itself. What counts is how far the elements separate in between: at most the sagitta
    // s^2 / (4 r) of the common chord s <= r. Two arcs add theirs, so they pass half of the smaller radius. Within the
    // certified error of the stored points this is no separate crossing; the Core then checks the joint it represents.
    private bool WithinRounding(double chord, double radius)
    {
        if (!keepRoundedArcs || !(chord <= radius) || Bounded.Multiply(chord, chord) > 4 * radius * conversionBound)
            return false;
        return keptRoundedArcs = true;
    }

    // Whether an arc can have a close point of its circle only right behind the joint. An arc of up to three quarters of a
    // turn never comes back to the joint. A longer one must leave the joint towards that point: from the other side it
    // reaches the point after almost a full turn, and the crossing is a real one.
    private bool OnlyBehindJoint(CadMeterSegment segment, CadMeterPointId joint, BoundedVector step)
    {
        var arc = segment.Arc!.Value;
        var start = Vector(points[segment.Start.Value], arc.Center);
        var end = Vector(points[segment.End.Value], arc.Center);
        if (MeterCross(start, end).Sign * (arc.Counterclockwise ? 1 : -1) >= 0 || MeterDot(start, end).Sign <= 0)
            return true;
        var turn = Cross(Meter(points[joint.Value]) - Meter(arc.Center), step);
        return Sign(arc.Counterclockwise == (joint == segment.Start) ? turn : -turn) > 0;
    }

    private bool LineArc(Edge line, Edge circle, bool adjacent)
    {
        var arc = circle.Segment.Arc!.Value;
        var center = Meter(arc.Center);
        var delta = line.End - line.Start;
        var p = line.Start - center;
        var q = line.End - center;
        var length = delta.Dot(delta);
        if (Sign(length) <= 0)
            return false;
        bool Shares(CadMeterPointId id) => adjacent && (id == circle.Segment.Start || id == circle.Segment.End);
        bool hasStart = Shares(line.Segment.Start), hasEnd = Shares(line.Segment.End);
        if (hasStart && hasEnd)
            return true; // a chord has no third circle point
        if (hasStart || hasEnd)
        {
            var radial = hasStart ? p : q;
            var direction = hasStart ? delta : -delta;
            var numerator = -2 * radial.Dot(direction);
            double chord = Math.Abs(length.Value) > length.Error ? Math.Sqrt(Math.BitDecrement(length.Value - length.Error)) : 0;
            // Within the certified error of the stored points, the second circle point is the joint itself.
            if (numerator is { Value: 0, Error: 0 } || Up(numerator) <= conversionBound * chord)
                return true;
            if (chord > 0 && OnlyBehindJoint(circle.Segment, hasStart ? line.Segment.Start : line.Segment.End, direction * numerator) &&
                WithinRounding(Math.BitIncrement(Up(numerator) / chord), arc.Radius))
                return true;
            return Misses(radial, direction, numerator / length);
        }

        var half = p.Dot(delta);
        var radius = (Bounded)arc.Radius;
        var discriminant = half * half - length * (p.Dot(p) - radius * radius);
        if (Sign(discriminant) < 0)
            return true;
        if (Sign(discriminant) == 0 && discriminant.Error != 0)
            return false;
        var root = Bounded.Sqrt(discriminant);
        return Misses(p, delta, (-half - root) / length) && Misses(p, delta, (-half + root) / length);

        bool Misses(BoundedVector origin, BoundedVector direction, Bounded parameter) =>
            parameter.IsFinite && (Sign(parameter) < 0 || Sign(parameter - 1) > 0 ||
                OnArc(circle.Segment, origin + direction * parameter) == false);
    }

    private bool Contains(Edge[] ring, BoundedVector witness)
    {
        Check();
        if (ring is [{ Segment.Arc: { FullTurn: true } circle }])
        {
            var radial = witness - Meter(circle.Center);
            var residual = radial.Dot(radial) - (Bounded)circle.Radius * circle.Radius;
            return Sign(residual) switch
            {
                -1 => true, 1 => false, _ => throw new Refusal(CadSectionImportIssue.BoundaryRelationshipUnproved),
            };
        }
        return Ray(false) ?? Ray(true) ?? throw new Refusal(CadSectionImportIssue.BoundaryRelationshipUnproved);

        bool? Ray(bool swap)
        {
            bool odd = false;
            foreach (var edge in ring)
            {
                Check();
                var point = Coords(witness, swap);
                var a = Coords(edge.Start, swap);
                var b = Coords(edge.End, swap);
                if (edge.Segment.Arc is not { } arc)
                {
                    bool? topA = Above(a.Y - point.Y), topB = Above(b.Y - point.Y);
                    if (topA is null || topB is null)
                        return null;
                    if (topA == topB)
                        continue;
                    var t = (point.Y - a.Y) / (b.Y - a.Y);
                    int side = Sign(a.X + (b.X - a.X) * t - point.X);
                    if (side == 0)
                        return null;
                    odd ^= side > 0;
                    continue;
                }

                var c = Coords(Meter(arc.Center), swap);
                var y = point.Y - c.Y;
                var width = (Bounded)arc.Radius * arc.Radius - y * y;
                if (Sign(width) < 0 || width is { Value: 0, Error: 0 })
                    continue;
                if (Sign(width) == 0)
                    return null;
                if (Sign(a.Y - point.Y) == 0 || Sign(b.Y - point.Y) == 0)
                    return null;
                var x = Bounded.Sqrt(width);
                foreach (var radial in (ReadOnlySpan<BoundedVector>)[new(x, y, 0), new(-x, y, 0)])
                {
                    bool? onArc = OnArc(edge.Segment, Coords(radial, swap));
                    int side = Sign(c.X + radial.X - point.X);
                    if (onArc is null || onArc.Value && side == 0)
                        return null;
                    odd ^= onArc.Value && side > 0;
                }
            }
            return odd;
        }

        static bool? Above(Bounded v) => v is { Value: 0, Error: 0 } ? false :
            Sign(v) == 0 ? null : Sign(v) > 0;
        static BoundedVector Coords(BoundedVector p, bool swap) => swap ? new(p.Y, p.X, 0) : p;
    }

    private bool? OnArc(CadMeterSegment segment, BoundedVector radial)
    {
        var arc = segment.Arc!.Value;
        if (arc.FullTurn)
            return true;
        var start = points[(arc.Counterclockwise ? segment.Start : segment.End).Value];
        var end = points[(arc.Counterclockwise ? segment.End : segment.Start).Value];
        int sweep = MeterCross(Vector(start, arc.Center), Vector(end, arc.Center)).Sign;
        var a = Meter(start) - Meter(arc.Center);
        var b = Meter(end) - Meter(arc.Center);
        var left = Cross(a, radial);
        var right = Cross(radial, b);
        int l = Sign(left), r = Sign(right);
        if (sweep < 0)
            return l > 0 || r > 0 ? true : l < 0 && r < 0 ? false : null;
        return l < 0 || r < 0 ? false : l > 0 && r > 0 ? true : null;
    }

    private static BoundedVector Meter(CadMeterPoint point) => new(point.X, point.Y, 0);
    private static CadMeterPoint Point(BoundedVector point) => new(point.X.Value, point.Y.Value);
    private static bool Exact2(BoundedVector point) => point.X.Error == 0 && point.Y.Error == 0;
    private static Bounded Cross(BoundedVector a, BoundedVector b) => a.X * b.Y - a.Y * b.X;
}
