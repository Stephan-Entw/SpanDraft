using SpanDraft.Import.Placement;

namespace SpanDraft.Import.Topology;

/// <summary>
/// Finds the pairs of free ends that a repair can join. The preparation and the outlook before it share this search, so that
/// both judge a connection by the same rule.
/// </summary>
internal static class ConnectionSearch
{
    // An unattended repair has to be small beside what it changes: the two sides get at least this many gap widths apart. In the
    // same way, only what is that small beside the gap itself is no feature of a side.
    private const double LeastSeparation = 10;

    /// <param name="Distance">The gap in drawing units.</param>
    /// <param name="BoundMeters">The upper bound of the gap.</param>
    /// <param name="MovementMeters">The upper bound of the way of the two ends to their joint.</param>
    /// <param name="LimitMeters">The way that no point may exceed.</param>
    internal sealed record Pair(ImportEndpointId First, ImportEndpointId Second, double Distance, double BoundMeters, bool MayReplaceElement,
        ConnectionJoint Joint, double MovementMeters, double LimitMeters, ConnectionSide FirstSide, ConnectionSide SecondSide);

    internal sealed record Result(List<Pair> Pairs, Dictionary<ImportEndpointId, CadOpenEndReason> Conflicts);

    /// <param name="endpoints">The examined ends. Ends at the same point are connected.</param>
    /// <param name="endsAt">All ends that take part at the point of an end, including itself, also of one that is not examined.</param>
    /// <param name="pointOf">The point of any end, also of one that is not examined.</param>
    /// <param name="curveOf">The analytic curve of an element, or null if it has none.</param>
    /// <param name="origin">The place in the drawing that the points are measured from, which limits their resolution, or null for its own origin.</param>
    internal static Result Find(IReadOnlyDictionary<ImportEndpointId, BoundedVector> endpoints, Func<ImportEndpointId, IReadOnlyList<ImportEndpointId>> endsAt,
        Func<ImportEndpointId, BoundedVector> pointOf, Func<ImportEntityId, PlacedCurve?> curveOf, PlacedPoint? origin, double metersPerDrawingUnit, double tolerance, Action check, Action<long> charge)
    {
        var order = Comparer<ImportEndpointId>.Create(CandidateRun.CompareEndpoints);
        var ordered = endpoints.OrderBy(pair => pair.Value.X.Value).ThenBy(pair => pair.Key, order).ToArray();
        var neighbors = new Dictionary<ImportEndpointId, List<ImportEndpointId>>();
        double maxXError = ordered.Length == 0 ? 0 : ordered.Max(p => p.Value.X.Error);
        for (int i = 0; i < ordered.Length; i++)
        {
            check();
            var (first, a) = ordered[i];
            if (!IsFree(first))
                continue;
            // A second free end already makes the place ambiguous, whatever else lies there.
            int free = 0;
            Search(-1);
            Search(1);

            void Search(int direction)
            {
                for (int j = i + direction; j >= 0 && j < ordered.Length && free < 2; j += direction)
                {
                    check();
                    charge(16); // Bound the work even when many endpoints share an X coordinate.
                    var (second, b) = ordered[j];
                    var dx = (Bounded)b.X.Value - a.X.Value;
                    double lowerX = Math.BitDecrement(Math.Abs(dx.Value) -
                        Bounded.Add(dx.Error, Bounded.Add(a.X.Error, maxXError)));
                    if (double.IsFinite(lowerX) && lowerX > 0 &&
                        ((Dyadic)lowerX * metersPerDrawingUnit).Exceeds(tolerance))
                        break;
                    var length = (a - b).Length();
                    double lower = Math.BitDecrement(length.Value - length.Error);
                    if (length.IsFinite && lower > 0 && ((Dyadic)lower * metersPerDrawingUnit).Exceeds(tolerance))
                        continue;
                    if (!neighbors.TryGetValue(first, out var near)) neighbors.Add(first, near = []);
                    near.Add(second);
                    if (IsFree(second)) free++;
                }
            }
        }

        var result = new Result([], []);
        foreach (var first in neighbors.Keys.Order(order))
        {
            check();
            var a = endpoints[first];
            var near = neighbors[first];
            if (near.Count == 1 && near[0].Segment == first.Segment)
            {
                Conflict(first, CadOpenEndReason.ElementWouldCollapse);
                continue;
            }
            if (Partner(first) is not { } second || Partner(second) != first)
            {
                Conflict(first, CadOpenEndReason.SeveralPartners);
                continue;
            }

            var b = endpoints[second];
            var distance = (a - b).Length();
            var bound = CandidateRun.Physical(CandidateRun.DistanceUpper(a - b), metersPerDrawingUnit);
            var (firstCurve, secondCurve) = (curveOf(first.Segment), curveOf(second.Segment));
            CadOpenEndReason? refusal = !(bound <= tolerance) || !(distance.Value > 0) ? CadOpenEndReason.NoPartner :
                !ConnectionSide.IsSupported(firstCurve) || !ConnectionSide.IsSupported(secondCurve) ? CadOpenEndReason.UnsupportedCurve :
                (a - pointOf(ConnectionSide.Other(second))).MayBeZero || (b - pointOf(ConnectionSide.Other(first))).MayBeZero
                    ? CadOpenEndReason.ElementWouldCollapse : null;
            if (refusal is { } reason)
                Conflict(first, reason);
            else if (order.Compare(first, second) < 0)
            {
                // A gap that closes without a question never moves anything farther than such a repair may.
                double limit = CadPreparationTolerances.IsUnattended(bound, false) ? Math.Min(tolerance, CadPreparationTolerances.UnattendedRepairMeters) : tolerance;
                // Within one line or arc, only the parts next to the gap matter. The sides of a corner are examined as a whole,
                // however many gaps divide them, so each of them is passed from its two ends only.
                bool within = IsWithinSide(first, second, distance.Value);
                double enough = within ? LeastSeparation * Math.Max(distance.Value, limit / metersPerDrawingUnit) : double.PositiveInfinity;
                var (one, two) = (Side(first, distance.Value, !within, enough), Side(second, distance.Value, !within, enough));
                var (firstSupport, secondSupport) = (one.Support(LeastSeparation * distance.Value), two.Support(LeastSeparation * distance.Value));
                double rounding = new[] { firstCurve!, secondCurve!, firstSupport, secondSupport }.Max(curve => ConnectionSide.Rounding(curve, origin)) +
                    new[] { a.X, a.Y, a.Z, b.X, b.Y, b.Z }.Max(coordinate => coordinate.Error);
                var joint = ConnectionJoint.Find(a, b, firstSupport, secondSupport, rounding, (from, to) => Movement(from, to) <= limit);
                result.Pairs.Add(new(first, second, distance.Value, bound, !within && StayClose(one, two, distance.Value),
                    joint, Math.Max(Movement(a, joint.Point), Movement(b, joint.Point)), limit, one, two));
            }
        }

        // The repairs at both ends of a side share its length.
        var movements = result.Pairs.SelectMany(pair => new[] { (pair.First, pair.MovementMeters), (pair.Second, pair.MovementMeters) }).ToDictionary();
        foreach (var pair in result.Pairs.Where(Vanishes))
        {
            Conflict(pair.First, CadOpenEndReason.ElementWouldCollapse);
            Conflict(pair.Second, CadOpenEndReason.ElementWouldCollapse);
        }
        result.Pairs.RemoveAll(Vanishes);
        return result;

        void Conflict(ImportEndpointId end, CadOpenEndReason reason)
        {
            charge(96);
            result.Conflicts.Add(end, reason);
        }

        bool Vanishes(Pair pair) => new[] { pair.FirstSide, pair.SecondSide }.Any(side =>
            !(side.Length * metersPerDrawingUnit > movements[side.Near] + movements.GetValueOrDefault(side.Far)));

        double Movement(BoundedVector from, BoundedVector to) => CandidateRun.Physical(CandidateRun.DistanceUpper(from - to), metersPerDrawingUnit);

        bool IsFree(ImportEndpointId end) => endsAt(end).Count == 1;

        // The one free end near another one. The points that divide the two sides themselves are no further partners.
        ImportEndpointId? Partner(ImportEndpointId end)
        {
            if (!neighbors.TryGetValue(end, out var near)) return null;
            var free = near.Where(IsFree).Take(2).ToArray();
            if (free is not [var partner] || partner.Segment == end.Segment) return null;
            if (near.Count == 1) return partner;
            if (!ConnectionSide.IsSupported(curveOf(end.Segment)) || !ConnectionSide.IsSupported(curveOf(partner.Segment))) return null;
            var (a, b) = (endpoints[end].Point, endpoints[partner].Point);
            double gap = ConnectionSide.Distance(a, b);
            double enough = LeastSeparation * tolerance / metersPerDrawingUnit;
            var (own, other) = (Side(end, gap, false, enough), Side(partner, gap, false, enough));
            return near.All(point => point == partner || own.Divides(point) || other.Divides(point)) ? partner : null;
        }

        // Whether both elements lie on one line or circle and run on in the same direction, so that nothing is missing beside the gap.
        bool IsWithinSide(ImportEndpointId first, ImportEndpointId second, double gap) =>
            new ConnectionSide(ConnectionSide.Other(first), last => last == first ? second : null, curveOf, gap / LeastSeparation, true, double.PositiveInfinity,
                origin, check, charge).Divides(first);

        ConnectionSide Side(ImportEndpointId end, double gap, bool acrossGaps, double enough)
        {
            return new(end, Next, curveOf, gap / LeastSeparation, acrossGaps, enough, origin, check, charge);

            // The other end at the same point, or the only one beside it: a rounding gap divides no more than a common point.
            ImportEndpointId? Next(ImportEndpointId last) => endsAt(last) switch
            {
                [var one, var two] => one == last ? two : one,
                [_] when neighbors.GetValueOrDefault(last) is [var beside] && neighbors.GetValueOrDefault(beside) is [var back] && back == last => beside,
                _ => null,
            };
        }
    }

    /// <summary>
    /// Whether two sides stay within a few gap widths of each other all along the shorter one. The sides of a wall do so, while
    /// the sides of a corner, a smooth connection or a tip soon leave the gap far behind. Only proportions count, so the answer
    /// depends neither on the scale nor on the position. It only decides whether the user is asked, and needs no proof.
    /// </summary>
    private static bool StayClose(ConnectionSide first, ConnectionSide second, double gap)
    {
        // Two arcs can meet again at their other ends, so the whole run is examined.
        const int steps = 4;
        double run = Math.Min(first.Length, second.Length);
        var distances = Enumerable.Range(1, steps).Select(i => run * i / steps).ToArray();
        return first.At(distances).Zip(second.At(distances), ConnectionSide.Distance).All(distance => distance <= LeastSeparation * gap);
    }
}
