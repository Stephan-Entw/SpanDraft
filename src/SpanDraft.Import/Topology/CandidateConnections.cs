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
        var search = ConnectionSearch.Find(endpoints, EndsAt(), id => endpoints[id], id => curves[id].Analytic, scale.MetersPerDrawingUnit, tolerance, Check, Charge);
        var proposals = ImmutableArray.CreateBuilder<CadConnectionProposal>();
        foreach (var (first, second, distance, bound, mayReplaceElement) in search.Pairs)
        {
            Check();
            var (a, b) = (endpoints[first], endpoints[second]);
            var (firstCurve, secondCurve) = (curves[first.Segment].Analytic, curves[second.Segment].Analytic);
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
            proposals.Add(new(first, second, a.Point, b.Point, distance * scale.MetersPerDrawingUnit,
                bound, exact ? CadConnectionKind.EndpointMerge : CadConnectionKind.Approximation, merge) { MayReplaceElement = mayReplaceElement });
        }

        var quarters = FindQuarters(proposals, degrees, scale.MetersPerDrawingUnit, tolerance);
        connectionProposals = new(session.Revision, scale, tolerance, decisions.OuterBoundarySource,
            selection, decisions.SelectedElements, proposals.ToImmutable(), search.Conflicts.ToImmutableDictionary(), quarters);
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
        var joints = Enumerable.Range(0, proposals.Count)
            .Where(i => bounds.ContainsKey(proposals[i].First.Segment) || bounds.ContainsKey(proposals[i].Second.Segment)).ToArray();
        // The alignment moves more than the gaps. It must not turn a gap that closes without a decision into a question.
        if (decisions.AutomaticPreparation is not null && maximum > CadPreparationTolerances.UnattendedRepairMeters &&
            joints.Any(i => proposals[i].Unattended))
            return [];
        // The repairs of a ring are applied together, so one question among them concerns all.
        bool mayReplaceElement = joints.Any(i => proposals[i].MayReplaceElement);
        foreach (int i in joints)
            proposals[i] = proposals[i] with { Kind = CadConnectionKind.QuarterArc, DisplacementBoundMeters = maximum, MayReplaceElement = mayReplaceElement };
        return edits.ToImmutable();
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
