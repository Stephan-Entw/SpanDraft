using System.Collections.Immutable;
using SpanDraft.Import.Placement;

namespace SpanDraft.Import.Topology;

internal sealed partial class CandidateRun
{
    private CadConnectionProposals? connectionProposals;
    private readonly List<CadAppliedMerge> approximateMerges = [];
    private readonly List<CadConnectionProposal> appliedConnections = [];

    private void Connect(RawBlockId space)
    {
        if (decisions.ConnectionToleranceMeters is null && decisions.Connections is null)
            return;
        if (decisions.ConnectionToleranceMeters is not { } tolerance || !Positive(tolerance) ||
            decisions.Scale is not { } scale || scale.Space != space || !Positive(scale.MetersPerDrawingUnit) ||
            !decisions.Merges.IsDefaultOrEmpty || !decisions.GapCloses.IsDefaultOrEmpty ||
            !decisions.QuarterArcRepairs.IsDefaultOrEmpty)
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

        var degrees = Degrees();
        var ordered = endpoints.OrderBy(pair => pair.Value.X.Value)
            .ThenBy(pair => pair.Key, Comparer<ImportEndpointId>.Create(CompareEndpoints)).ToArray();
        var neighbors = new Dictionary<ImportEndpointId, (int Count, ImportEndpointId Partner)>();
        double maxXError = ordered.Length == 0 ? 0 : ordered.Max(p => p.Value.X.Error);
        for (int i = 0; i < ordered.Length; i++)
        {
            Check();
            var (first, a) = ordered[i];
            if (degrees[a.Point] != 1)
                continue;
            Search(-1);
            Search(1);

            void Search(int direction)
            {
                for (int j = i + direction; j >= 0 && j < ordered.Length; j += direction)
                {
                    Check();
                    Charge(16); // Bound the work even when many endpoints share an X coordinate.
                    var (second, b) = ordered[j];
                    var dx = (Bounded)b.X.Value - a.X.Value;
                    double lowerX = Math.BitDecrement(Math.Abs(dx.Value) -
                        Bounded.Add(dx.Error, Bounded.Add(a.X.Error, maxXError)));
                    if (double.IsFinite(lowerX) && lowerX > 0 &&
                        ((Dyadic)lowerX * scale.MetersPerDrawingUnit).Exceeds(tolerance))
                        break;
                    var length = (a - b).Length();
                    double lower = Math.BitDecrement(length.Value - length.Error);
                    if (length.IsFinite && lower > 0 && ((Dyadic)lower * scale.MetersPerDrawingUnit).Exceeds(tolerance))
                        continue;
                    AddNeighbor(first, second);
                }
            }
        }

        var proposals = ImmutableArray.CreateBuilder<CadConnectionProposal>();
        var conflicts = ImmutableDictionary.CreateBuilder<ImportEndpointId, CadOpenEndReason>();
        foreach (var first in neighbors.Keys.Order(Comparer<ImportEndpointId>.Create(CompareEndpoints)))
        {
            Check();
            var a = endpoints[first];
            if (degrees[a.Point] != 1)
                continue;
            var (count, second) = neighbors[first];
            var b = endpoints[second];
            if (count != 1 || degrees[b.Point] != 1 || neighbors.GetValueOrDefault(second).Count != 1 || first.Segment == second.Segment)
            {
                Conflict(first, count == 1 && first.Segment == second.Segment
                    ? CadOpenEndReason.ElementWouldCollapse : CadOpenEndReason.SeveralPartners);
                continue;
            }

            var distance = (a - b).Length();
            var bound = Physical(DistanceUpper(a - b), scale.MetersPerDrawingUnit);
            var firstCurve = curves[first.Segment].Analytic;
            var secondCurve = curves[second.Segment].Analytic;
            CadOpenEndReason? refusal = !(bound <= tolerance) || !(distance.Value > 0) ? CadOpenEndReason.NoPartner :
                !Supported(firstCurve) || !Supported(secondCurve) ? CadOpenEndReason.UnsupportedCurve :
                (a - endpoints[Other(second)]).MayBeZero || (b - endpoints[Other(first)]).MayBeZero
                    ? CadOpenEndReason.ElementWouldCollapse : null;
            if (refusal is { } reason)
            {
                Conflict(first, reason);
                continue;
            }
            if (CompareEndpoints(first, second) >= 0)
                continue;

            // Prefer a circular endpoint, then stable source order. Arc moves need the existing exact proof.
            var merge = firstCurve is PlacedLine && secondCurve is PlacedConic
                ? new CadEndpointMerge(first, second) : new CadEndpointMerge(second, first);
            bool distinct = !(a - b).MayBeZero;
            bool exact = distinct && CanMerge(merge);
            if (!exact && distinct)
            {
                var reverse = new CadEndpointMerge(merge.Target, merge.Moved);
                if (CanMerge(reverse))
                {
                    merge = reverse;
                    exact = true;
                }
            }
            Charge(192);
            proposals.Add(new(first, second, a.Point, b.Point, distance.Value * scale.MetersPerDrawingUnit,
                bound, exact ? CadConnectionKind.EndpointMerge : CadConnectionKind.Approximation, merge));
        }

        var quarters = FindQuarters(proposals, degrees, scale.MetersPerDrawingUnit, tolerance);
        connectionProposals = new(session.Revision, scale, tolerance, decisions.OuterBoundarySource,
            selection, decisions.SelectedElements, proposals.ToImmutable(), conflicts.ToImmutable(), quarters);
        ImmutableHashSet<int> included;
        if (confirmation is null)
        {
            if (decisions.AutomaticPreparation is null)
                return;
            // Not a confirmation: these repairs are admissible without one. The larger ones stay open.
            included = [.. Enumerable.Range(0, proposals.Count).Where(i => proposals[i].Unattended)];
        }
        else if (!confirmation.Proposals.Items.SequenceEqual(connectionProposals.Items) ||
            !confirmation.Proposals.QuarterArcRepairs.SequenceEqual(quarters) ||
            confirmation.Included.Any(index => index < 0 || index >= proposals.Count))
        {
            Report(new(CadCandidateIssue.StaleConnections));
            return;
        }
        else
            included = confirmation.Included;

        // Quarter edits share the existing whole-ring proof and are confirmed as a group.
        int selectedQuarters = included.Count(i => proposals[i].Kind == CadConnectionKind.QuarterArc);
        if (selectedQuarters != 0 && selectedQuarters != proposals.Count(p => p.Kind == CadConnectionKind.QuarterArc))
        {
            Report(new(CadCandidateIssue.ConflictingRepair));
            return;
        }
        bool acceptQuarters = selectedQuarters != 0;
        var exactMerges = ImmutableArray.CreateBuilder<CadEndpointMerge>();
        var moves = new Dictionary<ImportEndpointId, BoundedVector>();
        foreach (int i in included.Order())
        {
            Check();
            var proposal = proposals[i];
            if (acceptQuarters && proposal.Kind == CadConnectionKind.QuarterArc)
                continue;
            var merge = proposal.Merge;
            if (proposal.Kind == CadConnectionKind.Approximation && confirmation is { AllowApproximation: false })
            {
                Report(new(CadCandidateIssue.InvalidRepair, First: proposal.First, Second: proposal.Second));
                return;
            }
            Charge(384);
            moves.Add(merge.Moved, endpoints[merge.Target]);
            if (proposal.Kind != CadConnectionKind.Approximation)
                exactMerges.Add(merge);
        }
        if (acceptQuarters)
        {
            foreach (var edit in quarters)
            {
                Check();
                Charge(640);
                if (!TryQuarter(edit, out var first, out var last, out _))
                {
                    Report(new(CadCandidateIssue.InvalidRepair, edit.Arc));
                    return;
                }
                moves.Add(new(edit.Arc, ImportEndpoint.Start), first);
                moves.Add(new(edit.Arc, ImportEndpoint.End), last);
                moves.Add(edit.StartLine, first);
                moves.Add(edit.EndLine, last);
            }
        }
        foreach (var (id, point) in moves)
        {
            Check();
            if ((point - moves.GetValueOrDefault(Other(id), endpoints[Other(id)])).MayBeZero)
            {
                Report(new(CadCandidateIssue.InvalidRepair, First: id, Second: Other(id)));
                return;
            }
        }
        int before = findings.Count;
        Repair(exactMerges.ToImmutable(), acceptQuarters ? quarters : []);
        if (before != findings.Count)
            return;
        foreach (int i in included.Order())
        {
            Check();
            var proposal = proposals[i];
            appliedConnections.Add(proposal);
            if (proposal.Kind != CadConnectionKind.Approximation)
                continue;
            var merge = proposal.Merge;
            var original = endpoints[merge.Moved];
            var target = moves[merge.Moved];
            approximateMerges.Add(new(merge, original.Point, target.Point)
                { DisplacementBound = DistanceUpper(Exact(target.Point) - original) });
            endpoints[merge.Moved] = target;
            movedCurves.Add(merge.Moved.Segment);
        }

        void Conflict(ImportEndpointId end, CadOpenEndReason reason)
        {
            Charge(96);
            conflicts.Add(end, reason);
        }

        void AddNeighbor(ImportEndpointId first, ImportEndpointId second)
        {
            var entry = neighbors.GetValueOrDefault(first);
            neighbors[first] = (Math.Min(2, entry.Count + 1), second);
        }

        static bool SameSelection(ImmutableHashSet<ImportEntityId>? first, ImmutableHashSet<ImportEntityId>? second) =>
            first is null ? second is null : second is not null && first.SetEquals(second);

        static bool Supported(PlacedCurve? curve) => curve is PlacedLine or PlacedConic { CircleRadius: not null };
    }

    private ImmutableArray<CadQuarterArcRepair> FindQuarters(ImmutableArray<CadConnectionProposal>.Builder proposals,
        Dictionary<PlacedPoint, int> degrees, double scale, double tolerance)
    {
        if (proposals.Count == 0 || selected.Any(c => c.Source.IsClosed ||
            c.Analytic is not (PlacedLine or PlacedConic { CircleRadius: not null })))
            return [];

        Charge(256L * endpoints.Count);
        var partner = new Dictionary<ImportEndpointId, ImportEndpointId>();
        foreach (var group in endpoints.GroupBy(e => e.Value.Point))
        {
            Check();
            if (degrees[group.Key] > 2)
                return [];
            if (degrees[group.Key] == 2)
            {
                var ids = group.Select(e => e.Key).ToArray();
                partner.Add(ids[0], ids[1]);
                partner.Add(ids[1], ids[0]);
            }
        }
        foreach (var proposal in proposals)
        {
            Check();
            partner.Add(proposal.First, proposal.Second);
            partner.Add(proposal.Second, proposal.First);
        }
        if (partner.Count != endpoints.Count)
            return [];

        // The analytic quarter contract permits one complete line-and-quarter ring.
        var visited = new HashSet<ImportEntityId>();
        var initial = partner.Keys.First();
        var next = initial;
        do
        {
            Check();
            if (!visited.Add(next.Segment))
                return [];
            next = partner[Other(next)];
        } while (next != initial);
        if (visited.Count != selected.Count)
            return [];

        var edits = ImmutableArray.CreateBuilder<CadQuarterArcRepair>();
        var bounds = new Dictionary<ImportEntityId, double>();
        var destinations = new Dictionary<ImportEndpointId, BoundedVector>();
        foreach (var curve in selected.OrderBy(c => c.Id, SourceOrder))
        {
            Check();
            if (curve.Analytic is not PlacedConic)
                continue;
            var start = new ImportEndpointId(curve.Id, ImportEndpoint.Start);
            var end = new ImportEndpointId(curve.Id, ImportEndpoint.End);
            for (int quadrant = 0; quadrant < 4; quadrant++)
            {
                var edit = new CadQuarterArcRepair(curve.Id, quadrant, partner[start], partner[end]);
                if (!TryQuarter(edit, out var first, out var last, out double displacement))
                    continue;
                double bound = Physical(displacement, scale);
                if (!(bound <= tolerance))
                    continue;
                edits.Add(edit);
                bounds.Add(curve.Id, bound);
                destinations.Add(start, first);
                destinations.Add(end, last);
                destinations.Add(edit.StartLine, first);
                destinations.Add(edit.EndLine, last);
                break;
            }
            if (!bounds.ContainsKey(curve.Id))
                return [];
        }
        if (edits.Count == 0 || !proposals.Any(p => bounds.ContainsKey(p.First.Segment) || bounds.ContainsKey(p.Second.Segment)))
            return [];

        foreach (var (id, point) in destinations)
        {
            Check();
            if ((point - destinations.GetValueOrDefault(Other(id), endpoints[Other(id)])).MayBeZero)
                return [];
            if (point.Point == endpoints[id].Point)
                continue;
            foreach (var (other, original) in endpoints)
            {
                Check();
                Charge(16);
                if (other == id || other == partner[id])
                    continue;
                var distance = (point - original).Length();
                double lower = Math.BitDecrement(distance.Value - distance.Error);
                if (!distance.IsFinite || lower <= 0 || !((Dyadic)lower * scale).Exceeds(tolerance))
                    return [];
                if (destinations.TryGetValue(other, out var otherPoint) && (point - otherPoint).MayBeZero)
                    return [];
            }
        }
        double maximum = bounds.Values.Max();
        for (int i = 0; i < proposals.Count; i++)
        {
            var proposal = proposals[i];
            if (bounds.ContainsKey(proposal.First.Segment) || bounds.ContainsKey(proposal.Second.Segment))
                proposals[i] = proposal with { Kind = CadConnectionKind.QuarterArc, DisplacementBoundMeters = maximum };
        }
        return edits.ToImmutable();
    }

    internal static double DistanceUpper(BoundedVector delta)
    {
        var length = delta.Length();
        return length.IsFinite ? Bounded.Add(length.Value, length.Error) : UpperMagnitude(delta);
    }

    private static double Physical(double drawingUnits, double scale)
    {
        if (!double.IsFinite(drawingUnits))
            return double.PositiveInfinity;
        Dyadic physical = (Dyadic)drawingUnits * scale;
        double rounded = physical.ToDouble();
        return double.IsFinite(rounded) && physical.Exceeds(rounded) ? Math.BitIncrement(rounded) : rounded;
    }
}
