using SpanDraft.Import.Placement;

namespace SpanDraft.Import.Topology;

/// <summary>
/// Finds the pairs of free ends that a repair can join. The preparation and the outlook before it share this search, so that
/// both judge a connection by the same rule.
/// </summary>
internal static class ConnectionSearch
{
    // An unattended repair has to be small beside what it changes: the two elements get at least this many gap widths apart.
    private const double LeastSeparation = 10;

    /// <param name="Distance">The gap in drawing units.</param>
    /// <param name="BoundMeters">The upper bound of the gap.</param>
    internal readonly record struct Pair(ImportEndpointId First, ImportEndpointId Second, double Distance, double BoundMeters, bool MayReplaceElement);

    internal sealed record Result(List<Pair> Pairs, Dictionary<ImportEndpointId, CadOpenEndReason> Conflicts);

    /// <param name="endpoints">The examined ends. Ends at the same point are connected.</param>
    /// <param name="degrees">The number of ends at each of these points.</param>
    /// <param name="pointOf">The point of any end, also of one that is not examined.</param>
    /// <param name="curveOf">The analytic curve of an element, or null if it has none.</param>
    internal static Result Find(IReadOnlyDictionary<ImportEndpointId, BoundedVector> endpoints, IReadOnlyDictionary<PlacedPoint, int> degrees,
        Func<ImportEndpointId, BoundedVector> pointOf, Func<ImportEntityId, PlacedCurve?> curveOf, double metersPerDrawingUnit, double tolerance, Action check, Action<long> charge)
    {
        var order = Comparer<ImportEndpointId>.Create(CandidateRun.CompareEndpoints);
        var ordered = endpoints.OrderBy(pair => pair.Value.X.Value).ThenBy(pair => pair.Key, order).ToArray();
        var neighbors = new Dictionary<ImportEndpointId, (int Count, ImportEndpointId Partner)>();
        double maxXError = ordered.Length == 0 ? 0 : ordered.Max(p => p.Value.X.Error);
        for (int i = 0; i < ordered.Length; i++)
        {
            check();
            var (first, a) = ordered[i];
            if (degrees[a.Point] != 1)
                continue;
            Search(-1);
            Search(1);

            void Search(int direction)
            {
                for (int j = i + direction; j >= 0 && j < ordered.Length; j += direction)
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
                    neighbors[first] = (Math.Min(2, neighbors.GetValueOrDefault(first).Count + 1), second);
                }
            }
        }

        var result = new Result([], []);
        foreach (var first in neighbors.Keys.Order(order))
        {
            check();
            var a = endpoints[first];
            var (count, second) = neighbors[first];
            var b = endpoints[second];
            if (count != 1 || degrees[b.Point] != 1 || neighbors.GetValueOrDefault(second).Count != 1 || first.Segment == second.Segment)
            {
                Conflict(first, count == 1 && first.Segment == second.Segment
                    ? CadOpenEndReason.ElementWouldCollapse : CadOpenEndReason.SeveralPartners);
                continue;
            }

            var distance = (a - b).Length();
            var bound = CandidateRun.Physical(CandidateRun.DistanceUpper(a - b), metersPerDrawingUnit);
            var (firstCurve, secondCurve) = (curveOf(first.Segment), curveOf(second.Segment));
            CadOpenEndReason? refusal = !(bound <= tolerance) || !(distance.Value > 0) ? CadOpenEndReason.NoPartner :
                !Supported(firstCurve) || !Supported(secondCurve) ? CadOpenEndReason.UnsupportedCurve :
                (a - pointOf(Other(second))).MayBeZero || (b - pointOf(Other(first))).MayBeZero
                    ? CadOpenEndReason.ElementWouldCollapse : null;
            if (refusal is { } reason)
                Conflict(first, reason);
            else if (order.Compare(first, second) < 0)
                result.Pairs.Add(new(first, second, distance.Value, bound, StayClose(firstCurve!, first.Endpoint, secondCurve!, second.Endpoint, distance.Value)));
        }
        return result;

        void Conflict(ImportEndpointId end, CadOpenEndReason reason)
        {
            charge(96);
            result.Conflicts.Add(end, reason);
        }

        static ImportEndpointId Other(ImportEndpointId id) =>
            new(id.Segment, id.Endpoint == ImportEndpoint.Start ? ImportEndpoint.End : ImportEndpoint.Start);

        static bool Supported(PlacedCurve? curve) => curve is PlacedLine or PlacedConic { CircleRadius: not null };
    }

    /// <summary>
    /// Whether two elements stay within a few gap widths of each other all along the shorter one. The sides of a wall do so,
    /// while the sides of a corner, a smooth connection or a tip soon leave the gap far behind. Only proportions count, so the
    /// answer depends neither on the scale nor on the position. It only decides whether the user is asked, and needs no proof.
    /// </summary>
    private static bool StayClose(PlacedCurve first, ImportEndpoint firstEnd, PlacedCurve second, ImportEndpoint secondEnd, double gap)
    {
        // Two arcs can meet again at their other ends, so the whole run is examined.
        const int steps = 4;
        double run = Math.Min(Length(first), Length(second));
        for (int i = 1; i <= steps; i++)
            if (Distance(At(first, firstEnd, run * i / steps), At(second, secondEnd, run * i / steps)) > LeastSeparation * gap)
                return false;
        return true;

        static double Length(PlacedCurve curve) => curve is PlacedConic arc ? arc.CircleRadius!.Value * Math.Abs(arc.Sweep)
            : Distance(((PlacedLine)curve).Start, ((PlacedLine)curve).End);

        static PlacedPoint At(PlacedCurve curve, ImportEndpoint from, double length)
        {
            double share = length / Length(curve);
            if (from == ImportEndpoint.End) share = 1 - share;
            if (curve is PlacedConic arc) return arc.PointAt(arc.StartParameter + arc.Sweep * share);
            var (start, end) = (((PlacedLine)curve).Start, ((PlacedLine)curve).End);
            return new(start.X + (end.X - start.X) * share, start.Y + (end.Y - start.Y) * share, start.Z + (end.Z - start.Z) * share);
        }
    }

    private static double Distance(PlacedPoint a, PlacedPoint b) =>
        Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y) + (a.Z - b.Z) * (a.Z - b.Z));
}
