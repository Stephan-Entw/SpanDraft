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

        var endsAt = EndsAt();
        var search = ConnectionSearch.Find(endpoints, endsAt, id => endpoints[id], id => curves[id].Analytic, session.Placement.LocalOrigin?.Position,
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
        var sides = new RepairedSides(endpoints, endsAt, id => curves[id].Analytic, session.Placement.LocalOrigin?.Position, scale.MetersPerDrawingUnit, tolerance, Check, Charge);
        sides.Move([.. included.Order().Select(i => search.Pairs[i])]);
        var moves = sides.Places;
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
        // A gap within a side goes with it, which the proposal for this gap alone could not know.
        appliedConnections.AddRange(included.Order().Select(i => moves[proposals[i].First] is var place && place.Point == proposals[i].Joint ? proposals[i] : proposals[i] with
        {
            Joint = place.Point, DisplacementBoundMeters = Math.Max(Way(proposals[i].First, place), Way(proposals[i].Second, place)),
            Kind = sides.Turned.Contains(proposals[i].First) ? CadConnectionKind.Approximation : proposals[i].Kind,
        }));
        foreach (var (id, point) in moves.OrderBy(move => move.Key, Comparer<ImportEndpointId>.Create(CompareEndpoints)))
        {
            Check();
            Charge(384);
            var original = endpoints[id];
            endpoints[id] = point;
            if (point.Point == original.Point)
                continue;
            movedEnds.Add(new(id, original.Point, point.Point, DistanceUpper(Exact(point.Point) - original))
                { OnCircle = sides.OnCircle.TryGetValue(id, out var onCircle) ? onCircle : null });
            movedCurves.Add(id.Segment);
        }

        double Way(ImportEndpointId end, BoundedVector place) => Physical(DistanceUpper(place - endpoints[end]), scale.MetersPerDrawingUnit);

        static bool SameSelection(ImmutableHashSet<ImportEntityId>? first, ImmutableHashSet<ImportEntityId>? second) =>
            first is null ? second is null : second is not null && first.SetEquals(second);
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
