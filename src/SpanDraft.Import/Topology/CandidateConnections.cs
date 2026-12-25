using System.Collections.Immutable;
using SpanDraft.Import.Placement;

namespace SpanDraft.Import.Topology;

internal sealed partial class CandidateRun
{
    private CadConnectionProposals? connectionProposals;
    private readonly List<CadMovedEnd> movedEnds = [];
    private readonly List<CadConnectionProposal> appliedConnections = [];

    private void Connect(RawBlockId space)
    {
        if (decisions.ConnectionToleranceMeters is null && decisions.Connections is null)
            return;
        if (decisions.ConnectionToleranceMeters is not { } tolerance || !Positive(tolerance) ||
            decisions.Scale is not { } scale || scale.Space != space || !Positive(scale.MetersPerDrawingUnit) ||
            !decisions.Merges.IsDefaultOrEmpty || !decisions.GapCloses.IsDefaultOrEmpty)
        {
            Report(new(CadCandidateIssue.InvalidRepair));
            return;
        }

        Charge(256L * (endpoints.Count + (long)selected.Count));
        var selection = selected.Select(c => c.Id).ToImmutableHashSet();
        var confirmation = decisions.Connections;
        if (confirmation is not null &&
            (confirmation.Proposals.Revision != session.Revision || confirmation.Proposals.Scale != scale ||
             confirmation.Proposals.ToleranceMeters != tolerance ||
             confirmation.Proposals.OuterBoundary != decisions.OuterBoundarySource ||
             !confirmation.Proposals.Selection.SetEquals(selection) ||
             !SameSelection(confirmation.Proposals.ExplicitSelection, decisions.SelectedElements)))
        {
            Report(new(CadCandidateIssue.StaleConnections));
            return;
        }

        var search = ConnectionSearch.Find(endpoints, EndsAt(), id => endpoints[id], id => curves[id].Analytic, session.Placement.LocalOrigin?.Position,
            scale.MetersPerDrawingUnit, tolerance, Check, Charge);
        var proposals = ImmutableArray.CreateBuilder<CadConnectionProposal>();
        foreach (var pair in search.Pairs)
        {
            Check();
            Charge(192);
            proposals.Add(new(pair.First, pair.Second, endpoints[pair.First].Point, endpoints[pair.Second].Point, pair.Distance * scale.MetersPerDrawingUnit,
                pair.MovementMeters, pair.Joint.KeepsShape ? CadConnectionKind.Extension : CadConnectionKind.Approximation, pair.Joint.Point.Point)
                { GapBoundMeters = pair.BoundMeters, MayReplaceElement = pair.MayReplaceElement });
        }

        connectionProposals = new(session.Revision, scale, tolerance, decisions.OuterBoundarySource,
            selection, decisions.SelectedElements, proposals.ToImmutable(), search.Conflicts.ToImmutableDictionary());
        ImmutableHashSet<int> included;
        if (confirmation is null)
        {
            if (decisions.AutomaticPreparation is null)
                return;
            // Not a confirmation: these repairs are admissible without one. The larger ones stay open.
            included = [.. Enumerable.Range(0, proposals.Count).Where(i => proposals[i].Unattended)];
        }
        else if (!confirmation.Proposals.Items.SequenceEqual(connectionProposals.Items) ||
            confirmation.Included.Any(index => index < 0 || index >= proposals.Count))
        {
            Report(new(CadCandidateIssue.StaleConnections));
            return;
        }
        else
            included = confirmation.Included;

        if (confirmation is { AllowApproximation: false } && included.Any(i => proposals[i].Kind == CadConnectionKind.Approximation))
        {
            var refused = proposals[included.Order().First(i => proposals[i].Kind == CadConnectionKind.Approximation)];
            Report(new(CadCandidateIssue.InvalidRepair, First: refused.First, Second: refused.Second));
            return;
        }
        var moves = Moves([.. included.Order().Select(i => search.Pairs[i])], scale.MetersPerDrawingUnit);
        foreach (var (id, point) in moves)
        {
            Check();
            // The search leaves every side enough length, so this only guards the result.
            var (before, after) = (endpoints[id] - endpoints[Other(id)], point - moves.GetValueOrDefault(Other(id), endpoints[Other(id)]));
            if (after.MayBeZero || curves[id.Segment].Analytic is PlacedLine && !(before.Dot(after).Value > 0))
            {
                Report(new(CadCandidateIssue.InvalidRepair, First: id, Second: Other(id)));
                return;
            }
        }
        appliedConnections.AddRange(included.Order().Select(i => proposals[i]));
        foreach (var (id, point) in moves.OrderBy(move => move.Key, Comparer<ImportEndpointId>.Create(CompareEndpoints)))
        {
            Check();
            Charge(384);
            var original = endpoints[id];
            endpoints[id] = point;
            if (point.Point == original.Point)
                continue;
            movedEnds.Add(new(id, original.Point, point.Point, DistanceUpper(Exact(point.Point) - original)));
            movedCurves.Add(id.Segment);
        }

        static bool SameSelection(ImmutableHashSet<ImportEntityId>? first, ImmutableHashSet<ImportEntityId>? second) =>
            first is null ? second is null : second is not null && first.SetEquals(second);
    }

    /// <summary>
    /// The new places of all ends that the repairs move together: the ends at the gaps, and the points that divide a side if it
    /// has to follow them. All of them are derived from the drawing itself, so the order of the repairs does not matter.
    /// </summary>
    private Dictionary<ImportEndpointId, BoundedVector> Moves(IReadOnlyList<ConnectionSearch.Pair> pairs, double metersPerDrawingUnit)
    {
        var moves = new Dictionary<ImportEndpointId, BoundedVector>();
        var sides = new Dictionary<ImportEndpointId, (ConnectionSide Side, bool GivesWay, double LimitMeters)>();
        foreach (var pair in pairs)
        {
            moves[pair.First] = moves[pair.Second] = pair.Joint.Point;
            sides.Add(pair.First, (pair.FirstSide, pair.Joint.FirstGivesWay, pair.LimitMeters));
            sides.Add(pair.Second, (pair.SecondSide, pair.Joint.SecondGivesWay, pair.LimitMeters));
        }

        // A side with a repair at both ends moves once, with both of them. Beside the smaller gap fewer parts may count as one
        // side, so the end that reaches the other one speaks for both.
        var joints = moves.ToDictionary();
        var done = new HashSet<ImportEndpointId>();
        foreach (var (end, (side, givesWay, limitMeters)) in sides.OrderByDescending(entry => sides.ContainsKey(entry.Value.Side.Far))
            .ThenBy(entry => entry.Key, Comparer<ImportEndpointId>.Create(CompareEndpoints)))
        {
            Check();
            bool both = sides.TryGetValue(side.Far, out var other);
            if (!done.Add(end) || both && !done.Add(side.Far))
                continue;
            double limit = both ? Math.Min(limitMeters, other.LimitMeters) : limitMeters;
            var followed = side.Follow(SpaceVector.Of(joints[end]), SpaceVector.Of(joints.GetValueOrDefault(side.Far, endpoints[side.Far])),
                givesWay || both && other.GivesWay, id => SpaceVector.Of(joints.GetValueOrDefault(id, endpoints[id])), id => SpaceVector.Of(endpoints[id])).ToArray();
            var placed = followed.Select(point => (point.Left, point.Right,
                Point: point.Point.InPlaceOf(endpoints[point.Left], UpperMagnitude(endpoints[point.Left]) * Bounded.UnitRoundoff * 8))).ToArray();
            Charge(192L * placed.Length);
            // The limit holds for every point. The middle of an arc of more than half a turn can move farther than its ends.
            if (placed.Any(point => Farther(point.Left, point.Point) || Farther(point.Right, point.Point)))
                continue;
            foreach (var (left, right, point) in placed)
                moves[left] = moves[right] = point;

            bool Farther(ImportEndpointId id, BoundedVector point) => !(Physical(DistanceUpper(point - endpoints[id]), metersPerDrawingUnit) <= limit);
        }
        return moves;
    }

    private Func<ImportEndpointId, IReadOnlyList<ImportEndpointId>> EndsAt()
    {
        Charge(96L * endpoints.Count);
        var ends = new Dictionary<PlacedPoint, List<ImportEndpointId>>();
        foreach (var (id, point) in endpoints)
        {
            Check();
            if (!ends.TryGetValue(point.Point, out var at)) ends.Add(point.Point, at = []);
            at.Add(id);
        }
        return id => ends[endpoints[id].Point];
    }

    internal static double DistanceUpper(BoundedVector delta)
    {
        var length = delta.Length();
        return length.IsFinite ? Bounded.Add(length.Value, length.Error) : UpperMagnitude(delta);
    }

    internal static double Physical(double drawingUnits, double scale)
    {
        if (!double.IsFinite(drawingUnits))
            return double.PositiveInfinity;
        Dyadic physical = (Dyadic)drawingUnits * scale;
        double rounded = physical.ToDouble();
        return double.IsFinite(rounded) && physical.Exceeds(rounded) ? Math.BitIncrement(rounded) : rounded;
    }
}
