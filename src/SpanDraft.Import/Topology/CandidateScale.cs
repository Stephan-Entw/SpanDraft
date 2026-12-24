using SpanDraft.Import.Placement;

namespace SpanDraft.Import.Topology;

internal sealed partial class CandidateRun
{
    private void DeriveScale(RawBlockId space, Planarity.ProvedFrame? frame)
    {
        if (decisions.Scale is not { } confirmation)
            Report(new(CadCandidateIssue.ScaleConfirmationRequired));
        else if (confirmation.Space != space)
            Report(new(CadCandidateIssue.StaleScale));
        else if (!Positive(confirmation.MetersPerDrawingUnit))
            Report(new(CadCandidateIssue.InvalidScale));
        else
            confirmedScale = confirmation.MetersPerDrawingUnit;

        var evidence = new Dictionary<double, List<CadScaleEvidence>>();
        if (decisions.ReferenceMeasurement is { } reference)
        {
            bool first = Lookup(reference.First, out var a), second = Lookup(reference.Second, out var b);
            if (first && second)
            {
                var distance = (a - b).Length();
                double factor = reference.Meters / distance.Value;
                if (reference.First == reference.Second || !Positive(reference.Meters) || !distance.IsFinite ||
                    distance.MayBeZero || !Positive(factor))
                    Report(new(CadCandidateIssue.InvalidReferenceMeasurement, First: reference.First, Second: reference.Second));
                else
                    Add(factor, new(CadScaleEvidenceKind.ReferenceMeasurement, Reference: reference));
            }
        }

        if (session.Document.Blocks.Any(block => block.Id == space && block.Kind == RawBlockKind.ModelSpace))
        {
            Charge(96L * endpoints.Count);
            var anchors = new HashSet<PlacedPoint>();
            foreach (var point in endpoints.Values)
            {
                Check();
                anchors.Add(point.Point);
            }
            foreach (var element in source.Elements)
            {
                Check();
                if (DimensionScale(element.Entity, anchors) is { } dimension)
                    Add(dimension.Factor, dimension.Evidence);
            }
        }

        if (evidence.Count > 1)
            Report(new(CadCandidateIssue.ConflictingScaleEvidence));

        if (session.Document.Header.InsertionUnits is { Presence: RawPresence.Stored, Value: var code } &&
            Metres(code) is { } metres)
            Add(metres, new(CadScaleEvidenceKind.InsertionUnits, UnitCode: code));
        Add(.001, new(CadScaleEvidenceKind.MillimeterFallback));

        Box? bound = null;
        if (frame is { } plane)
        {
            foreach (var curve in selected)
            {
                Check();
                var next = Bounds(curve, plane, repaired: true);
                bound = bound?.Union(next) ?? next;
            }
        }

        if (confirmedScale is { } applied && bound is { IsFinite: true } actual)
        {
            double x = (actual.X.Max - actual.X.Min) * applied, y = (actual.Y.Max - actual.Y.Min) * applied;
            if (double.IsFinite(x) && double.IsFinite(y))
                physicalExtent = new(x, y);
        }

        Charge(96L * evidence.Count);
        foreach (var (factor, items) in evidence.OrderBy(item => item.Value[0].Kind)
            .ThenByDescending(item => item.Value.Count(e => e.Kind is CadScaleEvidenceKind.ReferenceMeasurement
                or CadScaleEvidenceKind.AlignedDimension)).ThenBy(item => item.Key))
        {
            Check();
            PlaneCoordinate? extent = null;
            if (bound is { IsFinite: true } box)
            {
                double x = (box.X.Max - box.X.Min) * factor, y = (box.Y.Max - box.Y.Min) * factor;
                if (double.IsFinite(x) && double.IsFinite(y))
                    extent = new(x, y);
            }
            scaleCandidates.Add(new(factor, [.. items], extent));
        }

        void Add(double factor, CadScaleEvidence item)
        {
            Charge(224); // evidence, candidate group, ordering and publication slots
            if (!evidence.TryGetValue(factor, out var entries))
                evidence.Add(factor, entries = []);
            entries.Add(item);
        }
    }

    private static (double Factor, CadScaleEvidence Evidence)? DimensionScale(PlacedEntity entity, HashSet<PlacedPoint> anchors)
    {
        if (!entity.Id.Path.IsEmpty || entity.Source.Role != RawEntityRole.Drawing ||
            entity.Source.Support != RawSupport.Extracted || !entity.Clips.IsEmpty ||
            entity.Source.Geometry is not RawDimension { Kind: RawDimensionKind.Aligned } dimension ||
            dimension.StoredMeasurement is not { Presence: RawPresence.Stored, Value: var measured } || !Positive(measured) ||
            dimension.TextOverride.Presence == RawPresence.Unavailable ||
            dimension.TextOverride.HasValue && dimension.TextOverride.Value is not (null or "" or "<>") ||
            dimension.Style is not { HasOverrides: false, LinearFactor: { HasValue: true, Value: var factor },
                Rounding: { HasValue: true, Value: 0 }, LinearUnitFormat: { HasValue: true, Value: 3 or 4 } } ||
            !Positive(factor) || dimension.ReferencePoints.Length != 2)
            return null;

        var a = dimension.ReferencePoints[0];
        var b = dimension.ReferencePoints[1];
        if (a.Role != RawDimensionPointRole.First || b.Role != RawDimensionPointRole.Second ||
            a.Location.Frame != RawFrame.Owner || b.Location.Frame != RawFrame.Owner)
            return null;
        var first = entity.Placement.Point(BoundedVector.Exact(a.Location.Point));
        var second = entity.Placement.Point(BoundedVector.Exact(b.Location.Point));
        if (!first.IsFinite || !second.IsFinite || !anchors.Contains(first.Point) || !anchors.Contains(second.Point))
            return null;
        var distance = (second - first).Length();
        double result = factor * .0254;
        if (!distance.IsFinite || distance.MayBeZero || !(distance - measured).MayBeZero || !Positive(result))
            return null;
        return (result, new(CadScaleEvidenceKind.AlignedDimension, entity.Id, StoredMeasurement: measured, LinearFactor: factor));
    }

    private static bool Positive(double value) => double.IsFinite(value) && value > 0;

    private static double? Metres(int code) => code switch
    {
        1 => .0254, 2 => .3048, 3 => 1609.344, 4 => .001, 5 => .01, 6 => 1, 7 => 1000,
        8 => .0000000254, 9 => .0000254, 10 => .9144, 11 => 1e-10, 12 => 1e-9, 13 => 1e-6,
        14 => .1, 15 => 10, 16 => 100, 17 => 1e9,
        _ => null,
    };
}
