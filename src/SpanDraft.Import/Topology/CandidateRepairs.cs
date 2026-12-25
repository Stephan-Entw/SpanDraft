using System.Collections.Immutable;
using SpanDraft.Import.Placement;

namespace SpanDraft.Import.Topology;

internal sealed partial class CandidateRun
{
    private readonly HashSet<ImportEntityId> movedCurves = [];
    private readonly HashSet<ImportEntityId> allCurveIds = [];

    private bool Exists(ImportEntityId id) => id.SourceSegment is null ? instances.ContainsKey(id) :
        allCurveIds.Contains(id);

    private Dictionary<PlacedPoint, int> Degrees()
    {
        Charge(96L * endpoints.Count);
        var counts = new Dictionary<PlacedPoint, int>();
        foreach (var point in endpoints.Values)
        {
            Check();
            counts[point.Point] = counts.GetValueOrDefault(point.Point) + 1;
        }
        return counts;
    }

    private void Normalize(RawBlockId space)
    {
        var groups = new Dictionary<(RawBlockId Block, AffinePlacement Placement, PlacedPoint OwnerPoint),
            List<(ImportEndpointId Id, bool IsArc)>>();
        foreach (var (id, _) in endpoints)
        {
            Check();
            var curve = curves[id.Segment];
            var entity = curve.Source.Entity;
            if (entity.Space != space || !OwnerPoint(curve, id.Endpoint, out var ownerPoint, out bool arc))
                continue;
            var key = (entity.Source.Block, entity.Placement, ownerPoint);
            Charge(192); // proof key, group and endpoint incidence
            if (!groups.TryGetValue(key, out var group))
                groups.Add(key, group = []);
            group.Add((id, arc));
        }

        if (groups.Count == 0)
            return;
        var degrees = Degrees();
        // Dictionary order is irrelevant to both the decisions and their publication order.
        Charge(128L * groups.Count);
        foreach (var group in groups.Values.OrderBy(g => g[0].Id, Comparer<ImportEndpointId>.Create(CompareEndpoints)))
        {
            Check();
            if (group.Count < 2)
                continue;
            bool hasArc = false, distinctPoints = false;
            var initial = endpoints[group[0].Id].Point;
            foreach (var candidate in group)
            {
                Check();
                hasArc |= candidate.IsArc;
                distinctPoints |= endpoints[candidate.Id].Point != initial;
            }
            if (!hasArc || !distinctPoints)
                continue;
            if (group.Count != 2 || group[0].IsArc == group[1].IsArc)
            {
                Report(new(CadCandidateIssue.NormalizationAmbiguous, First: group[0].Id));
                continue;
            }

            var arc = group[0].IsArc ? group[0].Id : group[1].Id;
            var line = group[0].IsArc ? group[1].Id : group[0].Id;
            var arcPoint = endpoints[arc];
            var original = endpoints[line];
            if (degrees[arcPoint.Point] != 1 || degrees[original.Point] != 1)
            {
                Report(new(CadCandidateIssue.NormalizationAmbiguous, First: line, Second: arc));
                continue;
            }
            if (!OnStoredCircle((PlacedConic)curves[arc.Segment].Analytic!, arcPoint.Point) ||
                (arcPoint - endpoints[Other(line)]).MayBeZero)
                continue;

            double displacement = UpperMagnitude(Exact(arcPoint.Point) - Exact(original.Point));
            if (!double.IsFinite(displacement))
                continue;
            Charge(256);
            normalizations.Add(new(line, arc, original.Point, arcPoint.Point, arcPoint.Point,
                CadNormalizationReason.CommonOwnerPoint, displacement, 0,
                UpperMagnitude(new((Bounded)original.X.Error, original.Y.Error, original.Z.Error)),
                UpperMagnitude(new((Bounded)arcPoint.X.Error, arcPoint.Y.Error, arcPoint.Z.Error))));
            // The chosen representation is the ARC's stored point. Its enclosure still contains the common source point.
            endpoints[line] = arcPoint;
            degrees.Remove(original.Point);
            degrees[arcPoint.Point] = 2;
        }
    }

    private static bool OwnerPoint(CurveView curve, ImportEndpoint end, out PlacedPoint point, out bool arc)
    {
        arc = false;
        point = default;
        if (curve.Analytic is PlacedLine && curve.Source.Entity.Source.Geometry is RawLine line)
        {
            var raw = end == ImportEndpoint.Start ? line.Start : line.End;
            point = new(raw.X, raw.Y, raw.Z);
            return true;
        }

        if (curve.Analytic is not PlacedConic { CircleRadius: not null } ||
            curve.Source.Entity.Source.Geometry is not RawArc rawArc ||
            (end == ImportEndpoint.Start ? rawArc.Start : rawArc.End) != new RawAngle(0) ||
            ObjectBasis.FromNormal(BoundedVector.Exact(rawArc.Normal)) is not { } basis)
            return false;

        var owner = basis.ToOwner(BoundedVector.Exact(rawArc.Center) + BoundedVector.UnitX * rawArc.Radius);
        if (!IsExact(owner))
            return false;
        point = owner.Point;
        arc = true;
        return true;
    }

    private static bool OnStoredCircle(PlacedConic arc, PlacedPoint point)
    {
        if (arc.CircleRadius is not { } radius)
            return false;
        var shape = arc.Shape;
        var u = DyadicVector.Values(shape.U);
        var v = DyadicVector.Values(shape.V);
        var radial = DyadicVector.Values(Exact(point)) - DyadicVector.Values(shape.Center);
        Dyadic squared = (Dyadic)radius * radius;
        return (u.Dot(u) - squared).Sign == 0 && (v.Dot(v) - squared).Sign == 0 &&
            u.Dot(v).Sign == 0 && radial.Dot(u.Cross(v)).Sign == 0 && (radial.Dot(radial) - squared).Sign == 0;
    }

    private static ImportEndpointId Other(ImportEndpointId id) =>
        new(id.Segment, id.Endpoint == ImportEndpoint.Start ? ImportEndpoint.End : ImportEndpoint.Start);

    private bool CanMerge(CadEndpointMerge merge) => curves[merge.Moved.Segment].Analytic is PlacedLine ||
        curves[merge.Moved.Segment].Analytic is PlacedConic arc && endpoints[merge.Target] is var b &&
        IsExact(b) && IsExact(arc.Shape.Center) && IsExact(arc.Shape.U) && IsExact(arc.Shape.V) &&
        OnStoredCircle(arc, b.Point);

    private void Repair()
    {
        var mergeDecisions = decisions.Merges.IsDefault ? [] : decisions.Merges;
        var gapDecisions = decisions.GapCloses.IsDefault ? [] : decisions.GapCloses;
        if (mergeDecisions.IsEmpty && gapDecisions.IsEmpty)
            return;
        Charge(480L * (mergeDecisions.Length + (long)gapDecisions.Length));
        var used = new HashSet<ImportEndpointId>();
        var moves = new Dictionary<ImportEndpointId, BoundedVector>();
        var degrees = Degrees();
        var stagedMerges = new List<CadAppliedMerge>();
        var stagedGaps = new List<CadGapEdge>();
        int before = findings.Count;
        foreach (var merge in mergeDecisions)
        {
            Check();
            if (!Pair(merge.Moved, merge.Target, out var a, out var b))
                continue;
            if (!CanMerge(merge))
            {
                Report(new(CadCandidateIssue.InvalidRepair, First: merge.Moved, Second: merge.Target));
                continue;
            }
            moves.Add(merge.Moved, b);
            stagedMerges.Add(new(merge, a.Point, b.Point)
            {
                DisplacementBound = UpperMagnitude(b - a),
            });
        }
        foreach (var gap in gapDecisions)
        {
            Check();
            if (!Pair(gap.First, gap.Second, out var a, out var b))
                continue;
            CadGapEdge edge = CompareEndpoints(gap.First, gap.Second) < 0
                ? new(new(gap.First, gap.Second), a.Point, b.Point)
                : new(new(gap.Second, gap.First), b.Point, a.Point);
            stagedGaps.Add(edge with { LengthBound = UpperMagnitude(b - a) });
        }
        foreach (var (id, point) in moves)
        {
            Check();
            var other = Other(id);
            if ((point - moves.GetValueOrDefault(other, endpoints[other])).MayBeZero)
                Report(new(CadCandidateIssue.InvalidRepair, First: id, Second: other));
        }

        if (findings.Count != before)
            return;
        foreach (var (id, point) in moves)
        {
            Check();
            endpoints[id] = point;
            movedCurves.Add(id.Segment);
        }
        merges.AddRange(stagedMerges.OrderBy(m => m.Decision.Moved, Comparer<ImportEndpointId>.Create(CompareEndpoints)));
        gaps.AddRange(stagedGaps.OrderBy(g => g.Id.First, Comparer<ImportEndpointId>.Create(CompareEndpoints))
            .ThenBy(g => g.Id.Second, Comparer<ImportEndpointId>.Create(CompareEndpoints)));

        bool Pair(ImportEndpointId first, ImportEndpointId second, out BoundedVector a, out BoundedVector b)
        {
            bool hasA = Lookup(first, out a), hasB = Lookup(second, out b);
            if (!hasA || !hasB)
                return false;
            if (first == second || degrees[a.Point] != 1 || degrees[b.Point] != 1 || (a - b).MayBeZero)
            {
                Report(new(CadCandidateIssue.InvalidRepair, First: first, Second: second));
                return false;
            }
            bool firstUnused = used.Add(first), secondUnused = used.Add(second);
            if (firstUnused && secondUnused)
                return true;
            Report(new(CadCandidateIssue.ConflictingRepair, First: first, Second: second));
            return false;
        }

    }

    private bool Lookup(ImportEndpointId id, out BoundedVector point)
    {
        if (endpoints.TryGetValue(id, out point))
            return true;
        bool outside = Exists(id.Segment) && id.Endpoint is ImportEndpoint.Start or ImportEndpoint.End &&
            (!curves.TryGetValue(id.Segment, out var curve) || !curve.Source.IsClosed);
        Report(new(outside ? CadCandidateIssue.EndpointOutsideSelection : CadCandidateIssue.StaleEndpoint, First: id));
        return false;
    }
}
