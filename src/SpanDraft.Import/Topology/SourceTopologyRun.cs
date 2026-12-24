using System.Collections.Immutable;
using SpanDraft.Import.Curves;

namespace SpanDraft.Import.Topology;

internal sealed partial class SourceTopologyRun(long remaining, CancellationToken token, Action? checkpoint, bool previewGraph)
{
    // 64-bit estimates include spare collection capacity and the immutable copies at publication.
    private const int RawIndexCost = 96; // indexed RawEntity reference and dictionary capacity
    private const int InventoryCost = 192; // instance ID, entry, dictionary and element publication slots
    private const int DecisionIndexCost = 128; // sort keys and temporary ordering slots
    private const int ScopeCost = 128; // block or space key and child set slots
    private const int FindingCost = 256; // reason, optional wrapped diagnostic and collection slots
    private const int CurveCost = 192; // descriptor (including two nullable XYZ points), slots and graph work index

    private long charged;
    private HashSet<ImportEntityId>? selectedInstances;
    private readonly HashSet<RawEntityId> selectedRaw = [];
    private readonly HashSet<RawBlockId> selectedBlocks = [];

    private sealed class BudgetExhausted : Exception;

    private readonly List<CadSourceFinding> findings = [];
    private readonly List<CadSourceElement> elements = [];
    private readonly List<CadSourceCurve> curves = [];
    private readonly Dictionary<ImportEntityId, Entry> inventory = [];
    private readonly Dictionary<RawBlockId, HashSet<RawBlockId>> blockSpaces = [];
    private readonly HashSet<RawBlockId> plausible = [];
    private readonly HashSet<ImportEntityId> relevantClips = [];
    private readonly HashSet<RawEntityId> excludedSolids = [];
    private readonly HashSet<RawEntityId> remainingSolids = [];
    private readonly HashSet<RawEntityId> admissionSources = [];
    private readonly Dictionary<RawEntityId, RawEntity> raw = [];

    private sealed record Entry(PlacedEntity Entity, CadSourceRole Role, CadSourceCurve? Spline,
        CadCurveDiagnostic? Refusal, bool HasEffects);

    internal static CadSourceTopologyResult Analyze(CadImportSession session, CadImportDecisions decisions,
        long budget, CancellationToken token, Action? checkpoint = null, bool previewGraph = true)
    {
        ArgumentNullException.ThrowIfNull(decisions);
        ArgumentNullException.ThrowIfNull(decisions.Classification);
        var run = new SourceTopologyRun(budget, token, checkpoint, previewGraph);
        try
        {
            run.Checkpoint();
            var placement = session.Placement;
            if (placement.Status == CadPlacementStatus.Cancelled)
                return Terminal(CadSourceTopologyStatus.Cancelled, new(CadSourceIssue.Cancelled,
                    PlacementDiagnostic: placement.Diagnostics[0]));
            if (placement.Status == CadPlacementStatus.Failed)
                return Terminal(CadSourceTopologyStatus.ResourceFailure, new(CadSourceIssue.PlacementFailed,
                    PlacementDiagnostic: placement.Diagnostics[0]));
            var result = run.Derive(session.Document, placement, decisions);
            run.Checkpoint();
            return result;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            return Terminal(CadSourceTopologyStatus.Cancelled, new(CadSourceIssue.Cancelled));
        }
        catch (BudgetExhausted)
        {
            return Terminal(CadSourceTopologyStatus.ResourceFailure, new(CadSourceIssue.ResourceLimit));
        }
    }

    private static CadSourceTopologyResult Terminal(CadSourceTopologyStatus status, CadSourceFinding finding) =>
        new(status, null, [], [], [], [], [], [finding]);

    private void Checkpoint()
    {
        checkpoint?.Invoke();
        token.ThrowIfCancellationRequested();
    }

    private void Charge(long bytes)
    {
        if (bytes > remaining)
            throw new BudgetExhausted();
        remaining -= bytes;
        charged += bytes;
    }

    private void Report(CadSourceFinding finding)
    {
        Charge(FindingCost);
        findings.Add(finding);
    }

    private CadSourceTopologyResult Derive(RawCadDocument document, CadPlacementResult placement,
        CadImportDecisions decisions)
    {
        Charge(ScopeCost * (long)document.Blocks.Length);
        RawBlock[] spaces = [.. document.Blocks.Where(b => b.Kind is RawBlockKind.ModelSpace or RawBlockKind.PaperSpace)
            .OrderBy(b => b.Kind == RawBlockKind.ModelSpace ? 0 : 1).ThenBy(b => b.Id.Value)];
        foreach (var space in spaces)
            Scope(space.Id, space.Id);

        foreach (var source in document.Entities)
        {
            Checkpoint();
            Charge(RawIndexCost);
            raw.Add(source.Id, source);
        }

        if (decisions.SelectedElements is { } selection)
        {
            selectedInstances = [];
            foreach (var id in selection)
            {
                selectedInstances.Add(id);
                for (int i = 0; i < id.Path.Length; i++)
                    selectedInstances.Add(new ImportEntityId(id.Path[i].Insert, id.Path.Take(i).ToImmutableArray()));
            }
            foreach (var entity in placement.Entities.Where(e => selectedInstances.Contains(e.Id)))
            {
                selectedRaw.Add(entity.Source.Id);
                selectedBlocks.Add(entity.Source.Block);
                selectedBlocks.Add(entity.Space);
                if (entity.Source.Geometry is RawInsert { Reference.Target: { } target }) selectedBlocks.Add(target);
            }
            if (decisions.Classification.Count != 0) Report(new(CadSourceIssue.InvalidClassification));
            foreach (var id in selection)
            {
                var entity = placement.Entities.FirstOrDefault(e => e.Id == id);
                if (id.SourceSegment is not null || entity is null) Report(new(CadSourceIssue.StaleClassification, Subject: id));
                else if (decisions.DrawingSpace is { } space && entity.Space != space)
                    Report(new(CadSourceIssue.StaleDrawingSpace, space, id));
            }
        }
        foreach (var entity in placement.Entities)
        {
            Checkpoint();
            Charge(InventoryCost);
            Scope(entity.Source.Block, entity.Space);
            if (entity.State is PlacedEntityState.Expanded or PlacedEntityState.Partial &&
                entity.Source.Geometry is RawInsert { Reference.Target: { } target })
                Scope(target, entity.Space);
            bool overridden = decisions.Classification.TryGetValue(entity.Id, out var decision);
            bool inspect = decisions.DrawingSpace is null || decisions.DrawingSpace == entity.Space || overridden;
            var entry = selectedInstances is not null && !selectedInstances.Contains(entity.Id)
                ? new Entry(entity, CadSourceRole.Excluded, null, null, false)
                : Classify(entity, inspect);
            if (decisions.SelectedElements?.Contains(entity.Id) == true && entry.Role is CadSourceRole.Auxiliary or CadSourceRole.Container)
                Report(new(CadSourceIssue.InvalidClassification, entity.Space, entity.Id));
            bool potential = entry.Role is not (CadSourceRole.Auxiliary or CadSourceRole.Container);
            bool clipped = potential && !entity.Clips.IsEmpty;

            if (overridden)
            {
                bool identifiedFitOnlyExclusion = decision == CadClassificationDecision.Exclude &&
                    entry.Refusal?.Issue == CadCurveIssue.FitOnlyUnqualified;
                bool identifiedSolidExclusion = decision == CadClassificationDecision.Exclude &&
                    entry.Role == CadSourceRole.Unsupported && entity.Source.Geometry is RawUnsupported { IdentifiedSolid: true };
                if ((!identifiedFitOnlyExclusion && !identifiedSolidExclusion && entry.Role != CadSourceRole.ContourCandidate) ||
                    entry.HasEffects ||
                    entity.State == PlacedEntityState.Partial || clipped ||
                    decision is not (CadClassificationDecision.Include or CadClassificationDecision.Exclude))
                    Report(new(CadSourceIssue.InvalidClassification, entity.Space, entity.Id));
                else
                    entry = entry with { Role = decision == CadClassificationDecision.Include
                        ? CadSourceRole.Included : CadSourceRole.Excluded, Refusal = null };
            }

            if (clipped)
            {
                foreach (var clip in entity.Clips)
                {
                    Checkpoint();
                    if (relevantClips.Add(clip.Insert))
                        Charge(ScopeCost);
                }
            }
            inventory.Add(entity.Id, entry);
            if (potential && entry.Role != CadSourceRole.Excluded)
                plausible.Add(entity.Space);
        }

        Charge(DecisionIndexCost * (long)decisions.Classification.Count);
        foreach (var id in decisions.Classification.Keys.Where(Missing).Order(new SourceIdOrder()))
        {
            Checkpoint();
            Report(new(CadSourceIssue.StaleClassification, Subject: id));
        }

        foreach (var diagnostic in document.Diagnostics)
        {
            Checkpoint();
            if (selectedInstances is null && IsSourceLoss(diagnostic) && DiagnosticBlock(diagnostic) is { } block &&
                blockSpaces.TryGetValue(block, out var affected))
            {
                foreach (var space in affected)
                {
                    Checkpoint();
                    plausible.Add(space);
                }
            }
        }

        var choices = spaces.Where(b => plausible.Contains(b.Id)).Select(b => b.Id).ToImmutableArray();
        RawBlockId? selected = decisions.DrawingSpace;
        if (selected is { } explicitSpace && !spaces.Any(b => b.Id == explicitSpace))
        {
            Report(new(CadSourceIssue.StaleDrawingSpace, explicitSpace));
            selected = null;
        }
        else if (selected is null)
        {
            if (choices.Length == 1)
                selected = choices[0];
            else if (choices.Length > 1)
                Report(new(CadSourceIssue.DrawingSpaceRequired));
            else
                Report(new(CadSourceIssue.NoRelevantGeometry));
        }

        if (selected is null)
        {
            RawFindings(document, placement, selected);
            return Result(null, choices);
        }
        foreach (var entity in placement.Entities)
        {
            Checkpoint();
            if (entity.Space != selected)
                continue;
            if (inventory[entity.Id].Role is CadSourceRole.Unavailable or CadSourceRole.Unsupported &&
                admissionSources.Add(entity.Source.Id))
                Charge(ScopeCost);
            if (entity.Source.Geometry is not RawUnsupported { IdentifiedSolid: true })
                continue;
            var set = inventory[entity.Id].Role == CadSourceRole.Excluded ? excludedSolids : remainingSolids;
            if (set.Add(entity.Source.Id))
                Charge(ScopeCost);
        }
        RawFindings(document, placement, selected);
        PlacementFindings(placement, selected.Value);
        if (!plausible.Contains(selected.Value))
            Report(new(CadSourceIssue.NoRelevantGeometry, selected));

        foreach (var entity in placement.Entities)
        {
            Checkpoint();
            if (entity.Space != selected)
                continue;
            var entry = inventory[entity.Id];
            elements.Add(new(entity, entry.Role));
            if (entry.HasEffects && entry.Role is not (CadSourceRole.Auxiliary or CadSourceRole.Container))
                Report(new(CadSourceIssue.UnsupportedSourceEffect, entity.Space, entity.Id));
            if (entry.Refusal is { } refusal)
                Report(new(refusal.Issue == CadCurveIssue.FitOnlyUnqualified ? CadSourceIssue.FitOnlyUnqualified :
                    CadSourceIssue.SplineRefused, entity.Space, entity.Id, CurveDiagnostic: refusal));
            else if (entry.Role != CadSourceRole.Excluded && entity.Source.Geometry is RawInsert { Clip.Presence: RawPresence.Unavailable })
                Report(new(CadSourceIssue.UnresolvedClip, entity.Space, entity.Id,
                    RawDiagnostic: localizedLoss.GetValueOrDefault(entity.Source.Id)));
            else if (entry.Role is CadSourceRole.Unavailable or CadSourceRole.Unsupported)
                Report(new(entry.Role == CadSourceRole.Unavailable ? CadSourceIssue.SourceUnavailable :
                    CadSourceIssue.UnsupportedRelevance, entity.Space, entity.Id,
                    RawDiagnostic: localizedLoss.GetValueOrDefault(entity.Source.Id)));
        }

        // Stage 4 preserves source order for analytic curves. Merge in deferred splines at their entity positions.
        // Each analytic series (verified and degenerate) has the same entity traversal order.
        int analytic = 0, degenerate = 0;
        foreach (var entity in placement.Entities)
        {
            Checkpoint();
            var entry = inventory[entity.Id];
            if (entry.Spline is { } spline && spline.Entity.Space == selected)
            {
                Charge(CurveCost);
                curves.Add(spline with { UsableForTopology = Usable(entry) });
            }
            while (true)
            {
                var verified = At(placement.Curves, analytic);
                var refused = At(placement.DegenerateCurves, degenerate);
                if (verified is null && refused is null)
                    break;
                bool takeVerified = refused is null || verified is not null &&
                    (verified.Id.SourceSegment ?? -1) < (refused.Id.SourceSegment ?? -1);
                var source = takeVerified ? verified! : refused!;
                if (takeVerified)
                    analytic++;
                else
                    degenerate++;
                if (source.Entity.Space == selected && entry.Role != CadSourceRole.Excluded)
                    AddCurve(source, entry);
                Checkpoint();
            }

            PlacedCurve? At(ImmutableArray<PlacedCurve> series, int index) =>
                index < series.Length && series[index].Entity.Id == entity.Id ? series[index] : null;
        }

        if (!previewGraph)
            return Result(selected, choices);
        var (nodes, components) = EndpointGraph.Build(PreviewEdges(), preview: true, Checkpoint, Charge);
        foreach (var component in components)
        {
            Checkpoint();
            if (component.Kind is CadSourceComponentKind.Branched or CadSourceComponentKind.OpenChain)
                Report(new(component.Kind == CadSourceComponentKind.Branched ? CadSourceIssue.BranchedTopology :
                    CadSourceIssue.OpenChain, selected, component.Seed));
        }
        return Result(selected, choices, nodes, [.. components.Select(c => new CadSourceComponent(c.Kind, c.Members))]);

        IEnumerable<EndpointGraph.EdgeInput> PreviewEdges()
        {
            foreach (var curve in curves)
            {
                Checkpoint();
                if (curve.UsableForTopology)
                    yield return new(curve.Id, null, curve.Start, curve.End);
            }
        }

        bool Missing(ImportEntityId id)
        {
            Checkpoint();
            return !inventory.ContainsKey(id);
        }
    }

    private void Scope(RawBlockId block, RawBlockId space)
    {
        if (!blockSpaces.TryGetValue(block, out var set))
        {
            Charge(ScopeCost);
            blockSpaces.Add(block, set = []);
        }
        if (set.Add(space))
            Charge(ScopeCost);
    }

    private CadSourceTopologyResult Result(RawBlockId? space, ImmutableArray<RawBlockId> choices,
        ImmutableArray<CadSourceNode> nodes = default, ImmutableArray<CadSourceComponent> components = default)
    {
        var status = CadSourceTopologyStatus.Analyzed;
        foreach (var finding in findings)
        {
            Checkpoint();
            if (finding.Issue is CadSourceIssue.SourceUnavailable or CadSourceIssue.UnsupportedRelevance or
                CadSourceIssue.SourceCompletenessUncertain or CadSourceIssue.UnresolvedClip or
                CadSourceIssue.UnsupportedSourceEffect or CadSourceIssue.SplineRefused or CadSourceIssue.FitOnlyUnqualified)
                status = CadSourceTopologyStatus.Blocked;
            else if (status == CadSourceTopologyStatus.Analyzed)
                status = CadSourceTopologyStatus.DecisionRequired;
        }

        return new(status, space, choices, [.. elements], [.. curves], nodes.IsDefault ? [] : nodes,
            components.IsDefault ? [] : components, [.. findings]) { Charged = charged };
    }

    internal sealed class SourceIdOrder : IComparer<ImportEntityId>
    {
        public int Compare(ImportEntityId x, ImportEntityId y)
        {
            int order = x.Entity.Value.CompareTo(y.Entity.Value);
            if (order != 0)
                return order;
            for (int i = 0; i < Math.Min(x.Path.Length, y.Path.Length); i++)
            {
                var a = x.Path[i];
                var b = y.Path[i];
                order = a.Insert.Value.CompareTo(b.Insert.Value);
                if (order == 0) order = a.Row.CompareTo(b.Row);
                if (order == 0) order = a.Column.CompareTo(b.Column);
                if (order != 0) return order;
            }
            order = x.Path.Length.CompareTo(y.Path.Length);
            return order != 0 ? order : Nullable.Compare(x.SourceSegment, y.SourceSegment);
        }
    }
}
