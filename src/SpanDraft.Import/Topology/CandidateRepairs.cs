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

    private void Repair(ImmutableArray<CadEndpointMerge>? connections = null,
        ImmutableArray<CadQuarterArcRepair>? quarters = null)
    {
        var mergeDecisions = connections ?? (decisions.Merges.IsDefault ? [] : decisions.Merges);
        var gapDecisions = decisions.GapCloses.IsDefault ? [] : decisions.GapCloses;
        var quarterDecisions = quarters ?? (decisions.QuarterArcRepairs.IsDefault ? [] : decisions.QuarterArcRepairs);
        if (mergeDecisions.IsEmpty && gapDecisions.IsEmpty && quarterDecisions.IsEmpty)
            return;
        Charge(480L * (mergeDecisions.Length + (long)gapDecisions.Length) + 1024L * quarterDecisions.Length);
        var used = new HashSet<ImportEndpointId>();
        var moves = new Dictionary<ImportEndpointId, BoundedVector>();
        var degrees = Degrees();
        var stagedMerges = new List<CadAppliedMerge>();
        var stagedGaps = new List<CadGapEdge>();
        var stagedQuarters = new List<CadAppliedQuarterArcRepair>();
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
                DisplacementBound = connections.HasValue ? DistanceUpper(Exact(b.Point) - a) : UpperMagnitude(b - a),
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
        foreach (var edit in quarterDecisions)
        {
            Check();
            var start = new ImportEndpointId(edit.Arc, ImportEndpoint.Start);
            var end = new ImportEndpointId(edit.Arc, ImportEndpoint.End);
            if (!Pair(start, edit.StartLine, out var a, out var firstLine, allowExistingJoint: true) ||
                !Pair(end, edit.EndLine, out var b, out var lastLine, allowExistingJoint: true))
                continue;
            if (!TryQuarter(edit, out var repairedFirst, out var repairedLast, out double displacement))
            {
                Report(new(CadCandidateIssue.InvalidRepair, edit.Arc));
                continue;
            }
            moves.Add(start, repairedFirst);
            moves.Add(edit.StartLine, repairedFirst);
            moves.Add(end, repairedLast);
            moves.Add(edit.EndLine, repairedLast);
            stagedQuarters.Add(new(edit, a.Point, b.Point, firstLine.Point, lastLine.Point,
                repairedFirst.Point, repairedLast.Point, displacement));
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
        quarterArcRepairs.AddRange(stagedQuarters.OrderBy(q => q.Decision.Arc, SourceOrder));
        gaps.AddRange(stagedGaps.OrderBy(g => g.Id.First, Comparer<ImportEndpointId>.Create(CompareEndpoints))
            .ThenBy(g => g.Id.Second, Comparer<ImportEndpointId>.Create(CompareEndpoints)));

        bool Pair(ImportEndpointId first, ImportEndpointId second, out BoundedVector a, out BoundedVector b, bool allowExistingJoint = false)
        {
            bool hasA = Lookup(first, out a), hasB = Lookup(second, out b);
            if (!hasA || !hasB)
                return false;
            bool validIncidence = allowExistingJoint && a.Point == b.Point ? degrees[a.Point] == 2 :
                degrees[a.Point] == 1 && degrees[b.Point] == 1 && (allowExistingJoint || !(a - b).MayBeZero);
            if (first == second || !validIncidence)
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

    private bool TryQuarter(CadQuarterArcRepair edit, out BoundedVector first, out BoundedVector last,
        out double displacement)
    {
        first = last = default;
        displacement = double.PositiveInfinity;
        if (edit.StartQuadrant is < 0 or > 3 ||
            curves[edit.Arc].Analytic is not PlacedConic { CircleRadius: { } radius } arc ||
            arc.Entity.Source.Geometry is not RawArc raw || curves[edit.StartLine.Segment].Analytic is not PlacedLine ||
            curves[edit.EndLine.Segment].Analytic is not PlacedLine || !QuarterSupport(arc.Shape, radius))
            return false;

        var shape = arc.Shape;
        double angular = Math.Max(Upper(Deviation(raw, end: false, edit.StartQuadrant)),
            Upper(Deviation(raw, end: true, edit.StartQuadrant + 1)));
        if (!(angular < Math.PI / 4) || shape.SweepBounds.Value <= shape.SweepBounds.Error ||
            Upper(shape.SweepBounds) >= Math.PI)
            return false;

        first = shape.Center + QuarterRadial(shape, edit.StartQuadrant);
        last = shape.Center + QuarterRadial(shape, edit.StartQuadrant + 1);
        displacement = Math.Max(Bounded.Multiply(radius, angular),
            Math.Max(UpperMagnitude(first - OriginalLinePoint(edit.StartLine)),
                UpperMagnitude(last - OriginalLinePoint(edit.EndLine))));
        return true;

        BoundedVector OriginalLinePoint(ImportEndpointId id) => id.Endpoint == ImportEndpoint.Start
            ? curves[id.Segment].Start!.Value : curves[id.Segment].End!.Value;

        static Bounded Deviation(RawArc raw, bool end, int quadrants)
        {
            var quarter = Trigonometry.FullTurn.ScaleB(-2);
            Bounded source = end ? raw.End.Value : raw.Start.Value;
            if (raw.DxfDegrees is { } degrees)
            {
                double angle = end ? degrees.End : degrees.Start;
                double parseError = Math.Max(Math.BitIncrement(angle) - angle, angle - Math.BitDecrement(angle));
                source = new Bounded(angle, parseError) * (Trigonometry.FullTurn / 360);
            }
            var delta = quarter * quadrants - source;
            return delta - Trigonometry.FullTurn * Math.Round(delta.Value / Math.Tau);
        }

        static double Upper(Bounded value) => Bounded.Add(Math.Abs(value.Value), value.Error);
    }

    internal static BoundedVector QuarterRadial(ConicShape shape, int quadrant) => (quadrant & 3) switch
    {
        0 => shape.U,
        1 => shape.V,
        2 => -shape.U,
        _ => -shape.V,
    };

    private static bool QuarterSupport(ConicShape shape, double radius) =>
        IsExact(shape.Center) && IsExact(shape.U) && IsExact(shape.V) &&
        shape.U == new BoundedVector(radius, 0, 0) && shape.V == new BoundedVector(0, radius, 0);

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
