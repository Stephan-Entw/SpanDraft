using SpanDraft.Import.Curves;

namespace SpanDraft.Import.Topology;

internal sealed partial class SourceTopologyRun
{
    private static bool IsAuxiliary(RawEntity source) =>
        source.Role != RawEntityRole.Drawing ||
        source.Geometry is RawDimension or RawHatch or RawViewport or RawAttribute ||
        source.Geometry is RawUnsupported { SourceType: "DIMENSION" or "HATCH" or "VIEWPORT" or
            "TEXT" or "MTEXT" or "LEADER" or "MULTILEADER" or "POINT" or "TOLERANCE" or "ATTRIB" or "ATTDEF" };

    private readonly Dictionary<RawEntityId, (SplineDefinition.Source? Source, CadCurveIssue? Issue, string? Message)> splineDefinitions = [];
    private readonly Dictionary<RawEntityId, CadDiagnostic> localizedLoss = [];

    private Entry Classify(PlacedEntity entity, bool inspect)
    {
        var source = entity.Source;
        if (IsAuxiliary(source))
            return new(entity, CadSourceRole.Auxiliary, null, null, false);

        bool effects = inspect && HasSourceEffects(source.Geometry);
        if (source.Support == RawSupport.Incomplete)
            return new(entity, CadSourceRole.Unavailable, null, null, effects);
        if (source.Support == RawSupport.Unsupported || source.Geometry is RawUnsupported)
            return new(entity, CadSourceRole.Unsupported, null, null, effects);
        if (entity.State == PlacedEntityState.Unavailable)
            return new(entity, CadSourceRole.Unavailable, null, null, effects);
        if (source.Geometry is RawInsert)
            return new(entity, entity.State == PlacedEntityState.Expanded ? CadSourceRole.Container
                : CadSourceRole.Unavailable, null, null, false);
        if (source.Geometry is RawSpline spline && inspect)
        {
            try
            {
                if (!splineDefinitions.TryGetValue(source.Id, out var validated))
                {
                    Charge(192); // cached definition or refusal, keyed by raw definition
                    try
                    {
                        validated = (SplineDefinition.ValidateSource(spline, Checkpoint), null, null);
                    }
                    catch (CurveRefusal refusal)
                    {
                        validated = (null, refusal.Issue, refusal.Message);
                    }
                    splineDefinitions.Add(source.Id, validated);
                }
                if (validated.Issue is { } invalid)
                    throw new CurveRefusal(invalid, validated.Message!);
                var prepared = validated.Source!;
                var definition = prepared.Definition;
                var (start, end) = prepared.PlaceEndpoints(entity.Placement);
                Charge(CurveCost);
                return new(entity, CadSourceRole.ContourCandidate,
                    new(entity.Id, entity, definition.IsClosed, definition.IsClosed ? null : start.Point,
                        definition.IsClosed ? null : end.Point, false) { PreparedSpline = (definition, start, end) },
                    null, false);
            }
            catch (CurveRefusal refusal)
            {
                Charge(FindingCost);
                return new(entity, CadSourceRole.Unavailable, null,
                    new(refusal.Issue, entity.Id, refusal.Message), false);
            }
        }

        return new(entity, entity.State is PlacedEntityState.Curves or PlacedEntityState.Partial ||
            source.Geometry is RawSpline ? CadSourceRole.ContourCandidate : CadSourceRole.Unsupported, null, null, effects);
    }

    private bool HasSourceEffects(RawGeometry geometry)
    {
        if (HasEntityEffect(geometry))
            return true;
        if (geometry is not RawPolyline polyline || polyline.Vertices.IsDefault)
            return false;
        foreach (var vertex in polyline.Vertices)
        {
            Checkpoint();
            if (HasWidth(vertex))
                return true;
        }
        return false;
    }

    private static bool HasEntityEffect(RawGeometry geometry) => geometry switch
    {
        RawLine line => line.Thickness != 0,
        RawArc arc => arc.Thickness != 0,
        RawCircle circle => circle.Thickness != 0,
        RawEllipse ellipse => Nonzero(ellipse.Thickness),
        RawPolyline poly => Nonzero(poly.Thickness) || Nonzero(poly.StartWidth) ||
            Nonzero(poly.EndWidth) || Nonzero(poly.ConstantWidth),
        _ => false,
    };

    private static bool HasWidth(RawVertex vertex) => Nonzero(vertex.StartWidth) || Nonzero(vertex.EndWidth);
    private static bool Nonzero(RawField<double> field) => field.HasValue && field.Value != 0;

    private static bool Usable(Entry entry) =>
        (entry.Role is CadSourceRole.ContourCandidate or CadSourceRole.Included) && entry.Entity.Clips.IsEmpty;

    private void AddCurve(PlacedCurve source, Entry entry)
    {
        Charge(CurveCost);
        bool hasEffect = entry.HasEffects && (HasEntityEffect(entry.Entity.Source.Geometry) ||
            entry.Entity.Source.Geometry is RawPolyline poly && source.Id.SourceSegment is { } segment &&
            HasWidth(poly.Vertices[segment]));
        bool usable = Usable(entry) && !source.IsDegenerate && !hasEffect;
        curves.Add(source switch
        {
            PlacedLine line => new(source.Id, source.Entity, false, line.Start, line.End, usable),
            PlacedConic conic => new(source.Id, source.Entity, conic.IsClosed, conic.Start, conic.End, usable),
            _ => throw new InvalidOperationException("Unknown placed curve type."),
        });
    }

    private bool IsSourceLoss(CadDiagnostic diagnostic)
    {
        if (diagnostic.Code == CadDiagnosticCode.UnresolvedClip)
            return diagnostic.Scope.Entity is not { } clip || !raw.TryGetValue(clip, out var item) ||
                item.Geometry is not RawInsert { Clip.HasValue: true };
        return (diagnostic.Impact is CadImpact.GeometryUnavailable or CadImpact.ContourCompletenessUncertain
            or CadImpact.ReferenceUnresolved) &&
            (diagnostic.Scope.Entity is not { } id || !raw.TryGetValue(id, out var source) || !IsAuxiliary(source));
    }

    private RawBlockId? DiagnosticBlock(CadDiagnostic diagnostic) => diagnostic.Scope.Block ??
        (diagnostic.Scope.Entity is { } id && raw.TryGetValue(id, out var source) ? source.Block : null);

    private void RawFindings(RawCadDocument document, CadPlacementResult placement, RawBlockId? selected)
    {
        Charge(ScopeCost * (long)document.Blocks.Length);
        var blocks = document.Blocks.ToDictionary(b => b.Id);
        foreach (var diagnostic in document.Diagnostics)
        {
            Checkpoint();
            if (selectedInstances is not null)
            {
                if (diagnostic is { Code: CadDiagnosticCode.ReaderNotice, Severity: CadDiagnosticSeverity.Warning,
                    ReaderException: null, Scope: { Block: null, Entity: null } }) continue;
                if (diagnostic.Severity != CadDiagnosticSeverity.Error && diagnostic.ReaderException is null)
                {
                    if (diagnostic.Scope.Entity is { } scopedEntity && !selectedRaw.Contains(scopedEntity)) continue;
                    if (diagnostic.Scope.Entity is null && diagnostic.Scope.Block is { } scopedBlock && !selectedBlocks.Contains(scopedBlock)) continue;
                }
            }
            if (!IsSourceLoss(diagnostic) && diagnostic.Severity != CadDiagnosticSeverity.Error && diagnostic.ReaderException is null)
                continue;
            if (diagnostic.Code == CadDiagnosticCode.UnsupportedEntity &&
                diagnostic.Scope.Entity is { } excluded && excludedSolids.Contains(excluded) && !remainingSolids.Contains(excluded))
                continue;
            var block = DiagnosticBlock(diagnostic);
            bool unscoped = block is null || !blocks.TryGetValue(block.Value, out var owner) ||
                owner.Kind == RawBlockKind.Unassigned;
            if (!unscoped && diagnostic.Scope.Entity is { } subject && admissionSources.Contains(subject) &&
                raw[subject].Block == block && (diagnostic.Impact is CadImpact.GeometryUnavailable ||
                    diagnostic.Code is CadDiagnosticCode.UnresolvedClip or CadDiagnosticCode.SourceInventoryMismatch))
            {
                if (localizedLoss.TryAdd(subject, diagnostic))
                    Charge(ScopeCost);
                continue; // the affected occurrence publishes the blocking admission finding
            }
            if (unscoped || selected is { } space && blockSpaces.TryGetValue(block!.Value, out var owners) &&
                owners.Contains(space))
                Report(new(diagnostic.Code == CadDiagnosticCode.UnresolvedClip ? CadSourceIssue.UnresolvedClip :
                    CadSourceIssue.SourceCompletenessUncertain, unscoped ? null : selected, RawDiagnostic: diagnostic));
        }

        foreach (var diagnostic in placement.Diagnostics)
        {
            Checkpoint();
            if (selectedInstances is null && diagnostic.Subject is { } id && !inventory.ContainsKey(id) &&
                raw.TryGetValue(id.Entity, out var entity) &&
                blocks.TryGetValue(entity.Block, out var block) && block.Kind == RawBlockKind.Unassigned &&
                !IsAuxiliary(entity))
                Report(new(CadSourceIssue.SourceUnavailable, Subject: id, PlacementDiagnostic: diagnostic));
        }
    }

    private void PlacementFindings(CadPlacementResult placement, RawBlockId selected)
    {
        foreach (var diagnostic in placement.Diagnostics)
        {
            Checkpoint();
            if (diagnostic.Subject is not { } id)
                continue;
            var owner = new ImportEntityId(id.Entity, id.Path);
            if (selectedInstances is not null && !selectedInstances.Contains(owner) &&
                (id.Path.IsEmpty || id.Path[^1].Insert != id.Entity ||
                 !selectedInstances.Contains(new(id.Entity, id.Path.RemoveAt(id.Path.Length - 1))))) continue;
            if (!inventory.TryGetValue(owner, out var entry) && !id.Path.IsEmpty && id.Path[^1].Insert == id.Entity)
                inventory.TryGetValue(new(id.Entity, id.Path.RemoveAt(id.Path.Length - 1)), out entry);
            if (entry is null || entry.Entity.Space != selected ||
                entry.Role is CadSourceRole.Auxiliary or CadSourceRole.Excluded)
                continue;
            if (diagnostic.Issue == CadPlacementIssue.SourceGeometryUnavailable &&
                entry.Role is CadSourceRole.Unsupported or CadSourceRole.Unavailable)
                continue; // the raw/admission finding carries this cause
            if (diagnostic.Issue == CadPlacementIssue.UnresolvedClip && !relevantClips.Contains(owner))
                continue;
            Report(new(diagnostic.Issue == CadPlacementIssue.UnresolvedClip ? CadSourceIssue.UnresolvedClip :
                CadSourceIssue.SourceUnavailable, selected, id, PlacementDiagnostic: diagnostic));
        }
    }
}
