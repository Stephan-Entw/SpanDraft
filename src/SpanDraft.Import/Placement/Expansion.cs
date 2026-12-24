using System.Collections.Immutable;

namespace SpanDraft.Import.Placement;

// The budget counts estimated retained bytes. Depth counts nested block instances.
internal sealed record PlacementLimits(long Budget, int Depth = 64, Action? Checkpoint = null)
{
    internal static PlacementLimits Default { get; } = new(256L << 20);
}

// Estimated retained bytes of the placement data structures, including their collection slots.
internal static class PlacementCost
{
    internal const int Entity = 160;
    internal const int Line = 224;
    internal const int Conic = 768;
    internal const int Instance = 320;
    internal const int Clip = 128;
    internal const int Diagnostic = 128;

    internal static int Path(int depth) => 32 + 12 * depth;
}

// One deterministic traversal of the drawing spaces of a document.
internal sealed partial class PlacementRun
{
    private sealed class Abort(CadPlacementStatus status, CadPlacementDiagnostic diagnostic) : Exception
    {
        internal CadPlacementStatus Status { get; } = status;
        internal CadPlacementDiagnostic Diagnostic { get; } = diagnostic;
    }

    private readonly PlacementLimits limits;
    private readonly CancellationToken token;
    private readonly Dictionary<RawBlockId, RawBlock> blocks;
    private readonly Dictionary<RawEntityId, RawEntity> sources;
    private readonly HashSet<RawEntityId> unavailable;
    private readonly HashSet<RawBlockId> active = [];
    private readonly ImmutableArray<PlacedEntity>.Builder entities = ImmutableArray.CreateBuilder<PlacedEntity>();
    private readonly ImmutableArray<PlacedCurve>.Builder curves = ImmutableArray.CreateBuilder<PlacedCurve>();
    private readonly ImmutableArray<PlacedCurve>.Builder degenerate = ImmutableArray.CreateBuilder<PlacedCurve>();
    private readonly ImmutableArray<CadPlacementDiagnostic>.Builder diagnostics =
        ImmutableArray.CreateBuilder<CadPlacementDiagnostic>();
    private long charged;

    private readonly CadLocalOrigin? origin;

    private PlacementRun(RawCadDocument document, PlacementLimits limits, CadLocalOrigin? origin, CancellationToken token)
    {
        this.origin = origin;
        this.limits = limits;
        this.token = token;
        blocks = document.Blocks.ToDictionary(block => block.Id);
        sources = document.Entities.ToDictionary(entity => entity.Id);
        // The raw support state is authoritative; its explanatory diagnostics only add to it.
        unavailable = [.. document.Diagnostics
            .Where(d => d.Impact == CadImpact.GeometryUnavailable && d.Scope.Entity is not null)
            .Select(d => d.Scope.Entity!.Value)];
    }

    internal static CadPlacementResult Run(RawCadDocument document, PlacementLimits limits, CancellationToken token,
        CadLocalOrigin? origin = null)
    {
        PlacementRun? run = null;
        try
        {
            Checkpoint(limits, token);
            run = new(document, limits, origin, token);
            run.Spaces(document);
            // A cancellation during the last entity must not pass as a finished result.
            Checkpoint(limits, token);
            return new(run.diagnostics.Count == 0 ? CadPlacementStatus.Complete : CadPlacementStatus.Partial,
                run.entities.ToImmutable(), run.curves.ToImmutable(), run.degenerate.ToImmutable(),
                run.diagnostics.ToImmutable(), run.charged) { LocalOrigin = origin };
        }
        catch (Abort abort)
        {
            return new(abort.Status, [], [], [], [abort.Diagnostic], run?.charged ?? 0);
        }
    }

    private static void Checkpoint(PlacementLimits limits, CancellationToken token)
    {
        limits.Checkpoint?.Invoke();
        if (token.IsCancellationRequested)
            throw new Abort(CadPlacementStatus.Cancelled,
                new(CadPlacementIssue.Cancelled, null, "Placement was cancelled."));
    }

    private void Checkpoint() => Checkpoint(limits, token);

    private static Abort Exhausted(ImportEntityId subject, string description) =>
        new(CadPlacementStatus.Failed, new(CadPlacementIssue.ResourceLimit, subject, description));

    private void Charge(long bytes, ImportEntityId subject)
    {
        if (bytes > limits.Budget - charged)
            throw Exhausted(subject, "The placement data budget is exhausted.");
        charged += bytes;
    }

    private void Report(CadPlacementIssue issue, ImportEntityId subject, string description)
    {
        Charge(PlacementCost.Diagnostic, subject);
        diagnostics.Add(new(issue, subject, description));
    }

    private PlacedEntityState Refuse(CadPlacementIssue issue, ImportEntityId subject, string description)
    {
        Report(issue, subject, description);
        return PlacedEntityState.Unavailable;
    }

    private void Spaces(RawCadDocument document)
    {
        foreach (var kind in (ReadOnlySpan<RawBlockKind>)[RawBlockKind.ModelSpace, RawBlockKind.PaperSpace])
            foreach (var space in document.Blocks.Where(b => b.Kind == kind).OrderBy(b => b.Id.Value))
            {
                active.Add(space.Id);
                Walk(space, space.Id, origin is { } local && local.Space == space.Id
                    ? AffinePlacement.RelativeTo(local.Position) : AffinePlacement.Identity, [], []);
                active.Remove(space.Id);
            }

        // Graphics without a known owner have no placement and are only reported.
        foreach (var block in document.Blocks.Where(b => b.Kind == RawBlockKind.Unassigned).OrderBy(b => b.Id.Value))
            foreach (var entity in block.Entities)
            {
                Checkpoint();
                Report(CadPlacementIssue.SourceGeometryUnavailable, new(entity),
                    "The graphic has no established owner and cannot be placed.");
            }
    }

    private void Walk(RawBlock block, RawBlockId space, AffinePlacement placement,
        ImmutableArray<ImportInstance> path, ImmutableArray<PlacedClip> clips)
    {
        foreach (var entityId in block.Entities)
        {
            Checkpoint();
            var source = sources[entityId];
            var id = new ImportEntityId(entityId, path);
            Charge(PlacementCost.Entity, id);
            var placed = new PlacedEntity(id, source, space, placement, clips);
            entities.Add(placed);
            if (source.Role != RawEntityRole.Drawing)
                continue;
            if (source.Support != RawSupport.Extracted || unavailable.Contains(entityId))
            {
                placed.State = Refuse(CadPlacementIssue.SourceGeometryUnavailable, id,
                    "The raw geometry is incomplete or unsupported.");
                continue;
            }
            placed.State = source.Geometry switch
            {
                RawInsert insert => Instances(placed, insert),
                RawLine line => Line(placed, line),
                RawArc arc => Arc(placed, arc),
                RawCircle circle => Circle(placed, circle),
                RawEllipse ellipse => Ellipse(placed, ellipse),
                RawPolyline polyline => Polyline(placed, polyline),
                RawUnsupported => Refuse(CadPlacementIssue.SourceGeometryUnavailable, id,
                    "The graphic has no raw geometry."),
                _ => PlacedEntityState.Deferred,
            };
        }
    }

    private PlacedEntityState Instances(PlacedEntity entity, RawInsert insert)
    {
        var id = entity.Id;
        var reference = insert.Reference;
        if (reference.Status != RawReferenceStatus.Resolved || reference.Target is not { } targetId ||
            !blocks.TryGetValue(targetId, out var target) || target.Kind != RawBlockKind.Definition)
            return Refuse(CadPlacementIssue.UnresolvedReference, id,
                $"The block reference is not resolved to a local definition ({reference.Status}).");
        if (active.Contains(targetId))
            return Refuse(CadPlacementIssue.UnresolvedReference, id, "The block reference is cyclic.");
        if (id.Path.Length >= limits.Depth)
            throw Exhausted(id, "The block nesting depth limit is exceeded.");
        if (target.BasePoint is not { HasValue: true } basePoint || !IsFinite(basePoint.Value))
            return Refuse(CadPlacementIssue.UnusableBlockBasePoint, id, "The block base point is not usable.");
        if (!IsSupported(insert.Rotation))
            return Refuse(CadPlacementIssue.UnsupportedAngle, id, "The insert rotation is not a supported angle.");
        var scale = insert.Scale;
        if (!IsFinite(scale) || scale.X == 0 || scale.Y == 0 || scale.Z == 0 || !IsFinite(insert.InsertionPoint))
            return Refuse(CadPlacementIssue.InvalidInsert, id, "The insert scale or insertion point is not usable.");
        if (ObjectBasis.FromNormal(BoundedVector.Exact(insert.Normal)) is not { } basis)
            return Refuse(CadPlacementIssue.DegenerateNormal, id, "The insert normal defines no object coordinates.");
        if (insert.Rows < 1 || insert.Columns < 1 ||
            insert.Columns > 1 && !double.IsFinite(insert.ColumnSpacing) ||
            insert.Rows > 1 && !double.IsFinite(insert.RowSpacing))
            return Refuse(CadPlacementIssue.InvalidArray, id, "The insert array is not usable.");

        // The declared product is checked before iteration and cannot overflow.
        if ((long)insert.Rows * insert.Columns > (limits.Budget - charged) / PlacementCost.Instance)
            throw Exhausted(id, "The insert array exceeds the placement data budget.");

        var clip = insert.Clip.HasValue ? insert.Clip.Value : null;
        if (clip is not null)
            Report(CadPlacementIssue.UnresolvedClip, id, "The block instance is clipped; the clip is not applied.");

        var (sine, cosine) = Trigonometry.SinCos(insert.Rotation.Value);
        var scales = BoundedVector.Exact(scale);
        var insertion = BoundedVector.Exact(insert.InsertionPoint);
        var origin = BoundedVector.Exact(basePoint.Value);
        int failed = 0;
        active.Add(targetId);
        // Every declared array position stays a separate instance, even where spacing makes instances coincide.
        for (int row = 0; row < insert.Rows; row++)
            for (int column = 0; column < insert.Columns; column++)
            {
                Checkpoint();
                var cell = new ImportInstance(id.Entity, row, column);
                Charge(PlacementCost.Instance + PlacementCost.Path(id.Path.Length + 1), id);
                var path = id.Path.Add(cell);
                // The first row and column have no offset, so their spacing is never evaluated.
                var gridX = column == 0 ? (Bounded)0 : (Bounded)column * insert.ColumnSpacing;
                var gridY = row == 0 ? (Bounded)0 : (Bounded)row * insert.RowSpacing;
                var local = AffinePlacement.TryCreateInsertCell(
                    basis, insertion, sine, cosine, scales, origin, gridX, gridY);
                if (local is null || entity.Placement.TryCompose(local) is not { } composed)
                {
                    failed++;
                    Report(CadPlacementIssue.NonFiniteResult, new(id.Entity, path),
                        "The composed placement is not finite and provably non-singular.");
                    continue;
                }
                var clips = entity.Clips;
                if (clip is not null)
                {
                    Charge(PlacementCost.Clip + 8L * (clips.Length + 1), id);
                    clips = clips.Add(new(id, cell, clip, entity.Placement, composed));
                }
                Walk(target, entity.Space, composed, path, clips);
            }
        active.Remove(targetId);

        if (failed == 0)
            return PlacedEntityState.Expanded;
        return failed < (long)insert.Rows * insert.Columns ? PlacedEntityState.Partial : PlacedEntityState.Unavailable;
    }

    private static bool IsSupported(RawAngle angle) =>
        angle.Unit == RawAngleUnit.Radians && Math.Abs(angle.Value) <= Trigonometry.MaximumAngle;

    private static bool IsFinite(RawPoint point) =>
        double.IsFinite(point.X) && double.IsFinite(point.Y) && double.IsFinite(point.Z);

    private static bool IsFinite(RawVector vector) =>
        double.IsFinite(vector.X) && double.IsFinite(vector.Y) && double.IsFinite(vector.Z);
}
