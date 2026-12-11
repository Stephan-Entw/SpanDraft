using Avalonia;
using SpanDraft.Core.Supports;
using SpanDraft.Desktop.Layout;
using SpanDraft.Desktop.State;
using SpanDraft.Desktop.Presentation;

namespace SpanDraft.Desktop.Controls;

public sealed record SupportVisual(Guid? Id, SupportPreview Preview, string Name, double X, bool IsPreview, bool IsMirrored);
/// <summary>AutoBounds is the offset-independent reference; Bounds is the final visible rectangle.</summary>
public sealed record EntityAnnotation(Guid? Id, bool IsSupport, string Text, Rect AutoBounds, Rect Bounds,
    bool IsPreview, bool IsInvalid, bool IsManual = false)
{
    public IReadOnlyList<Guid>? GroupedEntityIds { get; init; }
    public IReadOnlyList<Guid> EntityIds => GroupedEntityIds ?? (Id is { } id ? [id] : []);
}

/// <summary>One measured scene shared by drawing and hit testing. No station layout is generated here.</summary>
public sealed record BeamRenderState(BeamLayoutFrame Frame, IReadOnlyList<SupportVisual> Supports,
    IReadOnlyList<PointLoadVisual> Loads, IReadOnlyList<PointLoadGlyph> Glyphs,
    IReadOnlyList<EntityAnnotation> Annotations, double MinimumPaneHeight)
{
    public IReadOnlyList<DistributedLoadVisual> DistributedLoads { get; init; } = [];

    /// <summary>The moment releases (hinges) as rings on the beam axis; empty for a beam without any.</summary>
    public IReadOnlyList<MomentReleaseVisual> MomentReleases { get; init; } = [];

    /// <summary>The screen x of every segment boundary; empty for a beam of one segment.</summary>
    public IReadOnlyList<double> SegmentBoundaryXs { get; init; } = [];
    public double RequiredBelowBeamSpace { get; init; } = SchematicMetrics.BelowBeamSpace;

    public static BeamRenderState Create(EditorDocument document, BeamLayoutFrame frame, Func<string, Size> measure,
        SupportPreview? supportPreview = null, Guid? hiddenSupportId = null, string? supportName = null,
        PointLoadPreview? loadPreview = null, Guid? hiddenLoadId = null, string? loadName = null,
        EditorPresentationState? presentation = null, DistributedLoadPreview? distributedPreview = null,
        Guid? hiddenDistributedId = null, string? distributedName = null, UnitProfile? profile = null,
        bool reserveUnitWidths = false, double loadSymbolScale = 1, bool reserveLoadPreviewRow = true,
        double minimumPaneHeight = SchematicMetrics.MinimumBeamPaneHeight, ResultPresentationOptions? options = null,
        MomentReleasePreview? releasePreview = null, Guid? hiddenReleaseId = null, string? releaseName = null)
    {
        var supports = new List<SupportVisual>();
        foreach (var support in document.Supports)
        {
            bool draft = support.Id == hiddenSupportId && supportPreview is not null;
            AddSupport(support.Id, draft ? supportPreview! : new(support.Position, support.Type, false, support.Spring),
                draft ? supportName ?? support.Name : support.Name, draft);
        }
        if (supportPreview is not null && !document.Supports.Any(s => s.Id == hiddenSupportId))
            AddSupport(null, supportPreview, supportName ?? "", true);
        void AddSupport(Guid? id, SupportPreview preview, string name, bool draft) => supports.Add(
            new(id, preview, name.Trim(), frame.Layout.Transform.PhysicalToScreen(preview.Position.Meters), draft,
                preview.Type == SupportType.Fixed && FixedSupportGeometry.AtPosition(preview.Position.Meters, document.Length.Meters).IsMirrored));
        var releases = MomentReleaseSymbol.Layout(document.MomentReleases, frame, releasePreview, hiddenReleaseId, releaseName);
        var loads = PointLoadSymbol.Layout(document.Loads, frame, loadPreview, hiddenLoadId, loadName, loadSymbolScale);
        var distributed = DistributedLoadSymbol.Layout(document.DistributedLoads, frame, distributedPreview, hiddenDistributedId, distributedName, loadSymbolScale).ToList();
        if (presentation?.SelfWeightVisible != false)
        {
            // One visual per segment, all of the one self-weight entity; the loads are built once.
            var selfWeights = document.SelfWeightLoads;
            distributed.InsertRange(0, selfWeights.Select((weight, index) => DistributedLoadSymbol.CreateVisual(
                document.SelfWeight!.Id, new(weight.StartPosition, weight.EndPosition, weight.StartIntensity.NewtonsPerMeter),
                EditorSelfWeight.SegmentName(index, selfWeights.Count), frame, symbolScale: loadSymbolScale)
                with { CanDragEndpoints = false, IsSelfWeight = true }));
        }
        // The profile selects the units of all load labels; the options round given and calculated values alike.
        var results = options is null ? new ResultPresentationOptions(profile)
            : profile is null ? options : new(profile, options.SignificantDigits, options.Notation);
        if (reserveUnitWidths)
        {
            var originalMeasure = measure;
            var reserved = new Dictionary<string, Size>();
            foreach (var load in loads)
            {
                var quantity = load.Preview.Kind == PointLoadKind.Force ? QuantityKind.TransverseForce : QuantityKind.Moment;
                Reserve(PointLoadSymbol.Label(load.Preview, load.Name, results), quantity,
                    u => PointLoadSymbol.Label(load.Preview, load.Name, new(results.Profile.WithUnit(quantity, u), results.SignificantDigits, results.Notation)));
            }
            foreach (var load in distributed)
                Reserve(DistributedLoadSymbol.Label(load, results), QuantityKind.DistributedLoad,
                    u => DistributedLoadSymbol.Label(load, new(results.Profile.WithUnit(QuantityKind.DistributedLoad, u), results.SignificantDigits, results.Notation)));
            void Reserve(string label, QuantityKind quantity, Func<UnitDefinition, string> inUnit)
            {
                var sizes = UnitCatalog.All.Where(u => u.Dimension == UnitCatalog.DimensionOf(quantity))
                    .Select(u => originalMeasure(inUnit(u))).ToArray();
                reserved[label] = new(sizes.Max(s => s.Width), sizes.Max(s => s.Height));
            }
            measure = text => reserved.TryGetValue(text, out var size) ? size : originalMeasure(text);
        }
        var annotations = new List<EntityAnnotation>();
        double above = Place(loads.Select((v, i) => (Ids(v.Id), Text: PointLoadSymbol.Label(v.Preview, v.Name, results),
            v.X, v.IsPreview, v.Preview.IsInvalid, Order: i)).Concat(distributed.Select((v, i) =>
            (Ids(v.Id), Text: DistributedLoadSymbol.Label(v, results), X: v.CenterX,
                v.IsPreview, v.Preview.IsInvalid, Order: loads.Count + i))), false);
        // A hinge label shares the support rows below the beam.
        double below = Place(SupportLabels().Concat(releases.Select((v, i) =>
            (Ids(v.Id), Text: v.Name, v.X, v.IsPreview, v.Preview.IsInvalid, Order: supports.Count + i))), true);
        // Establish every reference anchor before considering any offsets. A manual
        // label can never move its own anchor through the obstacle pass below.
        for (int i = 0; i < annotations.Count; i++)
            if (ManualOffsets(annotations[i].EntityIds) is [var offset])
                annotations[i] = annotations[i] with
                {
                    Bounds = annotations[i].AutoBounds.Translate(new Vector(offset.Dx, offset.Dy)), IsManual = true
                };
        var manual = annotations.Where(a => a.IsManual).Select(a => a.Bounds).ToArray();
        if (manual.Length > 0)
        {
            AvoidManual(false);
            AvoidManual(true);
        }
        above = Math.Max(above, Math.Max(0, annotations.Select(a => frame.Viewport.BeamY - a.Bounds.Top)
            .DefaultIfEmpty(0).Max()) + SchematicMetrics.EntityLabelPadding);
        below = Math.Max(below, Math.Max(0, annotations.Select(a => a.Bounds.Bottom - frame.Viewport.BeamY)
            .DefaultIfEmpty(0).Max()));
        // Reserve one fixed support row below the beam. Only actual overflow
        // (e.g. manual offsets or overlapping support labels) needs extra space.
        below = Math.Max(below, SchematicMetrics.BelowBeamSpace);
        // Offsets remain unrestricted. Saturate only the requested pane height.
        double visibleHeight = Math.Min(double.MaxValue, above + below);
        return new(frame, supports.AsReadOnly(), loads, PointLoadSymbol.Group(loads), annotations.AsReadOnly(),
            Math.Max(visibleHeight, minimumPaneHeight))
            {
                DistributedLoads = distributed.AsReadOnly(), RequiredBelowBeamSpace = below, MomentReleases = releases,
                SegmentBoundaryXs = document.SegmentBoundaries.Select(b => frame.Layout.Transform.PhysicalToScreen(b.Meters)).ToArray()
            };

        static IReadOnlyList<Guid> Ids(Guid? id) => id is { } value ? [value] : [];

        AnnotationOffset[] ManualOffsets(IReadOnlyList<Guid> ids) => presentation is null ? []
            : ids.Where(presentation.AnnotationOffsets.ContainsKey).Select(id => presentation.AnnotationOffsets[id]).Distinct().ToArray();

        IEnumerable<(IReadOnlyList<Guid> EntityIds, string Text, double X, bool IsPreview, bool IsInvalid, int Order)> SupportLabels()
        {
            foreach (var station in supports.Select((visual, order) => (Visual: visual, Order: order))
                .GroupBy(v => v.Visual.Preview.Position))
            {
                var members = station.ToArray();
                var ids = members.Where(m => m.Visual.Id is not null).Select(m => m.Visual.Id!.Value).ToArray();
                if (members.Length == 2 && ids.Length == 2
                    && members.All(m => m.Visual.Preview.Type == SupportType.Spring)
                    && SupportStations.IsAllowedStation(members.Select(m => (m.Visual.Preview.Type, m.Visual.Preview.Spring)).ToArray())
                    // Different manual positions are user intent: keep both labels until the conflict is resolved.
                    && ManualOffsets(ids).Length <= 1)
                {
                    yield return (ids, string.Join(" + ", members.Select(m => m.Visual.Name)), members[0].Visual.X,
                        members.Any(m => m.Visual.IsPreview), members.Any(m => m.Visual.Preview.IsInvalid), members[0].Order);
                }
                else
                    foreach (var member in members)
                        yield return (Ids(member.Visual.Id), member.Visual.Name, member.Visual.X,
                            member.Visual.IsPreview, member.Visual.Preview.IsInvalid, member.Order);
            }
        }

        void AvoidManual(bool support)
        {
            double line = annotations.Where(a => a.IsSupport == support).Select(a => a.AutoBounds.Height)
                .DefaultIfEmpty(SchematicMetrics.AxisLabelLineHeight).Max() + SchematicMetrics.EntityLabelPadding;
            var placed = new List<Rect>();
            for (int i = 0; i < annotations.Count; i++)
            {
                var label = annotations[i];
                if (label.IsSupport != support || label.IsManual) continue;
                int lane = 0;
                Rect candidate;
                do
                {
                    double y = support ? frame.Viewport.BeamY + SchematicMetrics.SupportLabelTopOffset + lane * line
                        : frame.Viewport.BeamY - SchematicMetrics.ForceTopOffset * loadSymbolScale - 8 - label.AutoBounds.Height - lane * line;
                    candidate = new(label.AutoBounds.X, y, label.AutoBounds.Width, label.AutoBounds.Height);
                    lane++;
                }
                while (manual.Concat(placed).Any(bounds => candidate.Inflate(SchematicMetrics.EntityLabelPadding).Intersects(bounds)));
                annotations[i] = label with { Bounds = candidate };
                placed.Add(candidate);
            }
        }

        double Place(IEnumerable<(IReadOnlyList<Guid> EntityIds, string Text, double X, bool IsPreview, bool IsInvalid, int Order)> source, bool support)
        {
            var measured = source.Select(v => (Value: v, Size: measure(v.Text))).ToArray();
            double rowHeight = Math.Max(SchematicMetrics.AxisLabelLineHeight,
                measured.Select(v => v.Size.Height).DefaultIfEmpty(SchematicMetrics.AxisLabelLineHeight).Max());
            double line = rowHeight + SchematicMetrics.EntityLabelPadding;
            var ends = new List<double>();
            foreach (var item in measured.OrderBy(v => Left(v.Value.X, v.Size.Width)).ThenBy(v => v.Value.Order))
            {
                double left = Left(item.Value.X, item.Size.Width);
                int lane = ends.FindIndex(end => left - end >= SchematicMetrics.EntityLabelPadding);
                if (lane < 0) { lane = ends.Count; ends.Add(left + item.Size.Width); }
                else ends[lane] = left + item.Size.Width;
                double y = support ? frame.Viewport.BeamY + SchematicMetrics.SupportLabelTopOffset + lane * line
                    : frame.Viewport.BeamY - SchematicMetrics.ForceTopOffset * loadSymbolScale - 8 - item.Size.Height - lane * line;
                var bounds = new Rect(left, y, item.Size.Width, item.Size.Height);
                annotations.Add(new(item.Value.EntityIds.Count == 1 ? item.Value.EntityIds[0] : null,
                    support, item.Value.Text, bounds, bounds, item.Value.IsPreview, item.Value.IsInvalid)
                    { GroupedEntityIds = item.Value.EntityIds.Count > 1 ? item.Value.EntityIds : null });
            }
            // Only put spacing between support rows; the axis provides the lower
            // clearance. Keep one support row available even before placement.
            if (support)
                return SchematicMetrics.SupportLabelTopOffset + rowHeight + Math.Max(0, ends.Count - 1) * line;
            // Reserve a load preview row for stable hover/leave height in the editor; reports opt out.
            return SchematicMetrics.ForceTopOffset * loadSymbolScale + 16 + (ends.Count + (reserveLoadPreviewRow ? 1 : 0)) * line;
        }
        double Left(double x, double width) => Math.Clamp(x - width / 2, 8, Math.Max(8, frame.Viewport.Width - width - 8));
    }

    public EntityAnnotation? HitTestLabel(double x, double y) =>
        Annotations.LastOrDefault(a => a.Bounds.Contains(new Point(x, y)));

    public IReadOnlyList<EntityAnnotation> HitTestLabels(double x, double y) =>
        Annotations.Where(a => a.EntityIds.Count > 0 && a.Bounds.Contains(new Point(x, y))).ToArray();

    /// <summary>The distinct entities with a label under the point; several labels of one entity count once.</summary>
    public IReadOnlyList<Guid> HitTestLabelEntities(double x, double y) =>
        HitTestLabels(x, y).SelectMany(a => a.EntityIds).Distinct().ToArray();

    /// <summary>Local scene hits only. Labels take precedence; all different symbol entities are equal candidates.</summary>
    public IReadOnlyList<Guid> HitTestEntities(double x, double y)
    {
        var labels = HitTestLabelEntities(x, y);
        if (labels.Count > 0) return labels;
        // The ring is tiny and usually sits on a support symbol: a hit on the ring itself is a hit on the hinge alone.
        var rings = MomentReleases.Where(r => r.Id is not null
            && MomentReleaseSymbol.Contains(r, Frame.Viewport.BeamY, x, y, padding: 0)).Select(r => r.Id!.Value).ToArray();
        if (rings.Length > 0) return rings;
        return Supports.Where(s => s.Id is not null && SupportSymbol.Contains(s.Preview, Frame.Layout.Transform, Frame.Viewport.BeamY, x, y))
            .Select(s => s.Id!.Value)
            .Concat(MomentReleases.Where(r => r.Id is not null && MomentReleaseSymbol.Contains(r, Frame.Viewport.BeamY, x, y)).Select(r => r.Id!.Value))
            .Concat(Loads.Where(l => l.Id is not null && PointLoadSymbol.Contains(l, x, y)).Select(l => l.Id!.Value))
            .Concat(DistributedLoads.Where(l => l.Id is not null && DistributedLoadSymbol.Contains(l, x, y)).Select(l => l.Id!.Value))
            .Distinct().ToArray();
    }
}
