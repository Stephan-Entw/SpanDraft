using SpanDraft.Import.Placement;

namespace SpanDraft.Import.Topology;

/// <summary>
/// The places of all ends after a set of repairs. A repair joins two ends, but the straight line or arc that ends there can
/// consist of many elements and contain further gaps. It moves as a whole, so that it stays straight or round. Every side is
/// found once and from the drawing alone, whichever repairs belong to it, so none of them can take precedence over another.
/// </summary>
/// <param name="drawn">The ends of all elements that take part, as drawn.</param>
/// <param name="endsAt">All ends at the point of an end, including itself.</param>
/// <param name="toleranceMeters">The connection tolerance.</param>
internal sealed class RepairedSides(IReadOnlyDictionary<ImportEndpointId, BoundedVector> drawn, Func<ImportEndpointId, IReadOnlyList<ImportEndpointId>> endsAt,
    Func<ImportEntityId, PlacedCurve?> curveOf, PlacedPoint? origin, double metersPerDrawingUnit, double toleranceMeters, Action check, Action<long> charge)
{
    // What lies beside a line by no more than a repair may move it anyway is no corner. It keeps its place beside the line.
    private readonly double allowance = Math.Min(toleranceMeters, CadPreparationTolerances.UnattendedRepairMeters) / metersPerDrawingUnit;
    private readonly Dictionary<ImportEndpointId, (ImportEndpointId End, bool GivesWay, bool KeepsShape, double LimitMeters)> repairs = [];
    private readonly HashSet<ImportEntityId> seen = [];

    /// <summary>The new places. An end that is missing here stays where it was drawn.</summary>
    internal Dictionary<ImportEndpointId, BoundedVector> Places { get; } = [];

    /// <summary>Where an arc ends on its own circle if it was lengthened or shortened, before the side it belongs to moved.</summary>
    internal Dictionary<ImportEndpointId, PlacedPoint> OnCircle { get; } = [];

    /// <summary>The ends at gaps within a side that left the line or circle of their element, because the whole side did.</summary>
    internal HashSet<ImportEndpointId> Turned { get; } = [];

    /// <summary>A run of elements that continue each other. Point k lies between the elements k - 1 and k.</summary>
    private sealed record Chain(IReadOnlyList<ImportEndpointId> Starts)
    {
        internal ImportEndpointId Before(int k) => ConnectionSide.Other(Starts[k - 1]);
        internal ImportEndpointId After(int k) => Starts[k];
    }

    internal void Move(IReadOnlyList<ConnectionSearch.Pair> pairs)
    {
        foreach (var pair in pairs)
        {
            Places[pair.First] = Places[pair.Second] = pair.Joint.Point;
            repairs.Add(pair.First, (pair.Second, pair.Joint.FirstGivesWay, pair.Joint.KeepsShape, pair.LimitMeters));
            repairs.Add(pair.Second, (pair.First, pair.Joint.SecondGivesWay, pair.Joint.KeepsShape, pair.LimitMeters));
        }
        Slide(pairs);
        foreach (var (end, place) in Places)
            if (curveOf(end.Segment) is PlacedConic && !GivesWay(end))
                OnCircle.Add(end, place.Point);
        foreach (var end in pairs.SelectMany(pair => new[] { pair.First, pair.Second }))
            if (!seen.Contains(end.Segment))
                Turn(end);
    }

    // Division points stay where they are along a side, unless the last part is too short to be lengthened or shortened alone.
    private void Slide(IReadOnlyList<ConnectionSearch.Pair> pairs)
    {
        var slides = new Dictionary<ImportEndpointId, (SpaceVector Way, double LimitMeters)>();
        foreach (var pair in pairs)
            foreach (var side in new[] { pair.FirstSide, pair.SecondSide })
            {
                check();
                var (near, joint) = (Drawn(side.Near), SpaceVector.Of(pair.Joint.Point));
                if (curveOf(side.Near.Segment) is PlacedConic arc)
                {
                    var (center, normal) = (SpaceVector.Of(arc.Center), Normal(arc));
                    var (from, to) = (near - center, joint - center);
                    double turn = Math.Atan2(from.Cross(to).Dot(normal), from.Dot(to));
                    if (side.FirstLength < 2 * Math.Abs(turn) * arc.CircleRadius!.Value)
                        Add(point => normal.Cross(point - center) * turn);
                }
                else
                {
                    var along = (Drawn(side.Far) - near).Normalized();
                    var way = along * (joint - near).Dot(along);
                    if (side.FirstLength < 2 * way.Length)
                        Add(_ => way);
                }

                void Add(Func<SpaceVector, SpaceVector> way)
                {
                    foreach (var (left, right, share) in side.Divisions())
                    {
                        charge(96);
                        foreach (var end in new[] { left, right })
                        {
                            var (sum, limit) = slides.GetValueOrDefault(end);
                            slides[end] = (sum + way(Drawn(end)) * (1 - share), Math.Max(limit, pair.LimitMeters));
                        }
                    }
                }
            }
        foreach (var (end, (way, limit)) in slides)
        {
            check();
            // Two ends at one point move together. Across a gap that stays open, each goes on its own.
            var next = Next(end);
            if (next is { } other && CandidateRun.CompareEndpoints(other, end) < 0) continue;
            var place = SpaceVector.Of(Place(end)) + way;
            // Along an arc means on its circle.
            if (curveOf(end.Segment) is PlacedConic arc)
            {
                var center = SpaceVector.Of(arc.Center);
                place = center + (place - center) * ((SpaceVector.Of(Place(end)) - center).Length / (place - center).Length);
            }
            if (new[] { end, next ?? end }.All(moved => Reaches(moved, place, Math.Max(limit, LimitOf(moved)))))
                Places[end] = Places[next ?? end] = place.InPlaceOf(drawn[end], Resolution(end));
        }
    }

    // Finds the chain of an element and aligns the sides it consists of.
    private void Turn(ImportEndpointId end)
    {
        bool closed = false;
        var first = end;
        while (Continuation(first) is { } next)
        {
            check();
            first = ConnectionSide.Other(next);
            if (closed = next.Segment == end.Segment) break;
        }
        var starts = new List<ImportEndpointId> { first };
        seen.Add(first.Segment);
        while (Continuation(ConnectionSide.Other(starts[^1])) is { } next && seen.Add(next.Segment))
        {
            check();
            charge(96);
            starts.Add(next);
        }
        // The same digits, whichever end was found first.
        if (!closed && Compare(ConnectionSide.Other(starts[^1]), starts[0]) < 0)
            starts = [.. Enumerable.Reverse(starts).Select(ConnectionSide.Other)];
        // Without any corner, only the gaps themselves can divide the run.
        if (closed)
        {
            int gap = starts.FindIndex(repairs.ContainsKey);
            starts = [.. starts.Skip(gap), .. starts.Take(gap)];
        }

        // before[k] counts the repairs at the points up to k - 1.
        int count = starts.Count;
        var before = new int[count + 2];
        for (int k = 0; k <= count; k++)
            before[k + 1] = before[k] + (repairs.ContainsKey(k == 0 ? starts[0] : ConnectionSide.Other(starts[k - 1])) ? 1 : 0);
        var chain = new Chain(starts);
        var ranges = new Stack<(int From, int To)>();
        if (closed) Divide(0, count, Gaps(0, count));
        else ranges.Push((0, count));
        while (ranges.TryPop(out var range))
        {
            check();
            var (from, to) = range;
            // A single element has no division point, and a side without a repair stays as it is.
            if (to - from < 2 || before[to + 1] == before[from]) continue;
            if (Corners(from, to) is { Count: > 0 } corners) Divide(from, to, corners);
            // Farther than the limit nothing may move. Then the gaps within the side divide it as well.
            else if (!Align(chain, from, to) && before[to] > before[from + 1]) Divide(from, to, Gaps(from, to));
        }

        List<int> Gaps(int from, int to) => [.. Enumerable.Range(from + 1, to - from - 1).Where(k => repairs.ContainsKey(chain.After(k)))];

        void Divide(int from, int to, List<int> at)
        {
            foreach (int k in at)
            {
                ranges.Push((from, k));
                from = k;
            }
            ranges.Push((from, to));
        }

        // The points that lie farthest beside the straight connection of both ends, if that is too far for one line.
        List<int> Corners(int from, int to)
        {
            if (curveOf(chain.After(from).Segment) is not PlacedLine line) return [];
            charge(8L * (to - from));
            var (start, last) = (Drawn(chain.After(from)), Drawn(chain.Before(to)));
            double rounding = ConnectionSide.Rounding(line, origin), farthest = allowance + rounding;
            var corners = new List<int>();
            for (int k = from + 1; k < to; k++)
            {
                check();
                double distance = Math.Max(Beside(Drawn(chain.Before(k))), Beside(Drawn(chain.After(k))));
                if (distance > farthest + rounding) corners.Clear();
                if (distance >= farthest - rounding && distance > allowance + rounding) corners.Add(k);
                farthest = Math.Max(farthest, distance);
            }
            return corners;

            double Beside(SpaceVector point)
            {
                var along = last - start;
                double square = along.Dot(along);
                return (point - start - along * (square > 0 ? Math.Clamp((point - start).Dot(along) / square, 0, 1) : 0)).Length;
            }
        }
    }

    /// <summary>
    /// Aligns the division points of one side if it leaves its line or circle at an end or at a gap within it. A line stays
    /// straight and an arc round; what was drawn beside them keeps its distance. False if a point had to go too far.
    /// </summary>
    private bool Align(Chain chain, int from, int to)
    {
        var (near, far) = (chain.After(from), chain.Before(to));
        var inner = Enumerable.Range(from + 1, to - from - 1);
        if (!GivesWay(near) && !GivesWay(far) && !inner.Any(IsStep)) return true;

        // An arc is lengthened or shortened on its circle first, and what remains changes the circle.
        var (first, last) = curveOf(near.Segment) is PlacedConic ? (OnCurve(near), OnCurve(far)) : (Drawn(near), Drawn(far));
        var (atNear, atFar) = (SpaceVector.Of(Place(near)) - first, SpaceVector.Of(Place(far)) - last);
        double limit = inner.Select(k => LimitOf(chain.After(k))).Append(LimitOf(near)).Append(LimitOf(far)).Max();
        var arc = curveOf(near.Segment) as PlacedConic;
        var carrier = arc is null ? default : SpaceVector.Of(arc.Center);
        // A gap whose ends lie beside each other is a step in the side. All of them together are spread over its whole length.
        var drawnAlong = Enumerable.Range(from, to - from).Aggregate(default(SpaceVector), (sum, k) => sum + Drawn(chain.Before(k + 1)) - Drawn(chain.After(k))).Normalized();
        var steps = inner.Select(k => IsStep(k) ? Step(k) : default).ToArray();
        var allSteps = steps.Aggregate(default(SpaceVector), (sum, step) => sum + step);
        var along = (arc is null ? last - allSteps - first : last - first).Normalized();
        double length = chain.Starts.Skip(from).Take(to - from).Sum(LengthOf), covered = 0;
        var passed = default(SpaceVector);
        var placed = new List<(ImportEndpointId Before, ImportEndpointId After, SpaceVector Point, bool Turned)>();
        var onCircle = new List<(ImportEndpointId, PlacedPoint)>();
        foreach (int k in inner)
        {
            check();
            charge(192);
            var step = steps[k - from - 1];
            var place = SpaceVector.Of(Place(chain.Before(k)));
            covered += LengthOf(chain.After(k - 1));
            var point = arc is null ? OnLine(place, passed + step * .5) : OnArc(place, covered / length, (passed + step * .5).X);
            passed += step;
            var element = curveOf(chain.Before(k).Segment)!;
            double beside = element is PlacedConic own ? Math.Abs((point - SpaceVector.Of(own.Center)).Length - own.CircleRadius!.Value)
                : Across(point - place, along).Length;
            if (IsStep(k) && arc is not null)
                foreach (var side in new[] { chain.Before(k), chain.After(k) })
                    onCircle.Add((side, Nearest((PlacedConic)curveOf(side.Segment)!, place)));
            placed.Add((chain.Before(k), chain.After(k), point, beside > ConnectionSide.Rounding(element, origin)));
        }
        if (!placed.All(move => Reaches(move.Before, move.Point, limit) && Reaches(move.After, move.Point, limit)))
            return false;
        foreach (var (side, point) in onCircle)
            OnCircle[side] = point;
        foreach (var (before, after, point, turned) in placed)
        {
            Places[before] = Places[after] = point.InPlaceOf(drawn[before], Resolution(before));
            if (!turned || !repairs.ContainsKey(before)) continue;
            Turned.Add(before);
            Turned.Add(after);
        }
        return true;

        SpaceVector OnCurve(ImportEndpointId end) => GivesWay(end) ? Drawn(end) : SpaceVector.Of(Place(end));
        bool IsStep(int k) => repairs.TryGetValue(chain.After(k), out var repair) && !repair.KeepsShape;

        // Across a line as a vector, across an arc as the difference of the radii.
        SpaceVector Step(int k)
        {
            var (a, b) = (Drawn(chain.Before(k)), Drawn(chain.After(k)));
            return arc is null ? Across(b - a, drawnAlong) : new((b - carrier).Length - (a - carrier).Length, 0, 0);
        }

        static PlacedPoint Nearest(PlacedConic arc, SpaceVector point)
        {
            var center = SpaceVector.Of(arc.Center);
            var nearest = center + (point - center) * (arc.CircleRadius!.Value / (point - center).Length);
            return new(nearest.X, nearest.Y, nearest.Z);
        }

        static SpaceVector Across(SpaceVector way, SpaceVector along) => way - along * way.Dot(along);

        SpaceVector OnLine(SpaceVector point, SpaceVector steps)
        {
            double start = atNear.Dot(along), end = (last + atFar - first).Dot(along);
            double share = ((point - first).Dot(along) - start) / (end - start);
            return point + Across(atNear, along) * (1 - share) + Across(atFar + allSteps, along) * share - steps;
        }

        // The similar arc through the new ends, as for an undivided one.
        SpaceVector OnArc(SpaceVector point, double share, double steps)
        {
            var (chord, change, offset, normal) = (first - last, atNear - atFar, point - last, Normal(arc!));
            double size = chord.Dot(chord);
            var similar = point + atFar + offset * (change.Dot(chord) / size) + normal.Cross(offset) * (change.Dot(normal.Cross(chord)) / size);
            return similar + (point - carrier).Normalized() * (allSteps.X * share - steps);
        }
    }

    // The end that continues at the given one, at the same point or across a gap that is closed.
    private ImportEndpointId? Next(ImportEndpointId end) => repairs.TryGetValue(end, out var repair) ? repair.End
        : endsAt(end) is [var one, var two] ? one == end ? two : one : null;

    // The same, but only if both elements can belong to one side. Where a run of lines turns is decided for the whole run.
    private ImportEndpointId? Continuation(ImportEndpointId end)
    {
        if (Next(end) is not { } next || next.Segment == end.Segment) return null;
        var (one, two) = (curveOf(end.Segment), curveOf(next.Segment));
        bool alike = (one, two) switch
        {
            (PlacedLine, PlacedLine) => true,
            (PlacedConic { CircleRadius: { } first } a, PlacedConic { CircleRadius: { } second } b) =>
                Math.Abs(first - second) <= allowance + ConnectionSide.Rounding(a, origin) &&
                ConnectionSide.Distance(a.Center, b.Center) <= allowance + ConnectionSide.Rounding(a, origin),
            _ => false,
        };
        return alike && ConnectionSide.GoesOn(one!, end.Endpoint, two!, next.Endpoint) ? next : null;
    }

    private bool Reaches(ImportEndpointId end, SpaceVector place, double limitMeters) =>
        double.IsFinite(place.Length) && CandidateRun.Physical(CandidateRun.DistanceUpper(place.InPlaceOf(drawn[end], Resolution(end)) - drawn[end]), metersPerDrawingUnit) <= limitMeters;

    private bool GivesWay(ImportEndpointId end) => repairs.TryGetValue(end, out var repair) && repair.GivesWay;
    private double LimitOf(ImportEndpointId end) => repairs.TryGetValue(end, out var repair) ? repair.LimitMeters : 0;
    private BoundedVector Place(ImportEndpointId end) => Places.GetValueOrDefault(end, drawn[end]);
    private SpaceVector Drawn(ImportEndpointId end) => SpaceVector.Of(drawn[end]);
    private double LengthOf(ImportEndpointId start) => ConnectionSide.LengthOf(curveOf(start.Segment)!);
    private double Resolution(ImportEndpointId end) => CandidateRun.UpperMagnitude(drawn[end]) * Bounded.UnitRoundoff * 8;
    private static SpaceVector Normal(PlacedConic arc) => SpaceVector.Of(arc.Shape.U).Cross(SpaceVector.Of(arc.Shape.V)).Normalized();

    private int Compare(ImportEndpointId a, ImportEndpointId b)
    {
        var (first, second) = (drawn[a].Point, drawn[b].Point);
        return (first.X, first.Y, first.Z).CompareTo((second.X, second.Y, second.Z));
    }
}
