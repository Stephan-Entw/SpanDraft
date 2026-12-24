using System.Collections.Immutable;
using SpanDraft.Import.Placement;

namespace SpanDraft.Import;

/// <summary>Places the geometry of a raw document into its drawing spaces.</summary>
public static class CadPlacement
{
    /// <summary>
    /// Deterministically expands block instances and places analytic curves. Cancellation and exhausted resource
    /// limits are reported through the status; such a result carries no geometry.
    /// </summary>
    public static CadPlacementResult Place(RawCadDocument document, CancellationToken cancellationToken = default) =>
        Place(document, PlacementLimits.Default, cancellationToken);

    internal static CadPlacementResult Place(RawCadDocument document, PlacementLimits limits,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(document);
        return PlacementRun.Run(document, limits, cancellationToken);
    }
}

public enum CadPlacementStatus { Complete, Partial, Failed, Cancelled }

public sealed class CadPlacementResult
{
    internal CadPlacementResult(CadPlacementStatus status, ImmutableArray<PlacedEntity> entities,
        ImmutableArray<PlacedCurve> curves, ImmutableArray<PlacedCurve> degenerateCurves,
        ImmutableArray<CadPlacementDiagnostic> diagnostics, long charged)
    {
        Status = status;
        Entities = entities;
        Curves = curves;
        DegenerateCurves = degenerateCurves;
        Diagnostics = diagnostics;
        Charged = charged;
    }

    public CadPlacementStatus Status { get; }
    /// <summary>Every instantiated source entity in deterministic traversal order.</summary>
    public ImmutableArray<PlacedEntity> Entities { get; }
    /// <summary>Verified placed analytic base curves, as defined by <see cref="PlacedCurve"/>.</summary>
    public ImmutableArray<PlacedCurve> Curves { get; }
    /// <summary>Preserved placed geometry that is not a usable curve.</summary>
    public ImmutableArray<PlacedCurve> DegenerateCurves { get; }
    public ImmutableArray<CadPlacementDiagnostic> Diagnostics { get; }

    /// <summary>Set when one drawing space is placed relative to a point near the selected geometry; null otherwise.</summary>
    public CadLocalOrigin? LocalOrigin { get; internal init; }

    // Estimated retained bytes charged against the placement budget.
    internal long Charged { get; }
}

/// <summary>
/// The drawing-space position of the zero point of locally placed geometry. It only changes the representation: adding
/// it to a placed point gives the position in the drawing.
/// </summary>
public readonly record struct CadLocalOrigin(RawBlockId Space, PlacedPoint Position)
{
    public PlacedPoint ToDrawing(PlacedPoint point) => new(point.X + Position.X, point.Y + Position.Y, point.Z + Position.Z);
}

public enum PlacedEntityState
{
    /// <summary>Every curve of the entity is verified.</summary>
    Curves,
    /// <summary>Only some curves or block instances of the entity are usable.</summary>
    Partial,
    /// <summary>A block reference whose declared instances were all expanded.</summary>
    Expanded,
    /// <summary>Placed source geometry that this layer does not turn into curves.</summary>
    Deferred,
    /// <summary>Nothing usable; the diagnostics name the reason.</summary>
    Unavailable,
}

/// <summary>One instance of a source entity in a drawing space.</summary>
public sealed class PlacedEntity
{
    internal PlacedEntity(ImportEntityId id, RawEntity source, RawBlockId space, AffinePlacement placement,
        ImmutableArray<PlacedClip> clips)
    {
        Id = id;
        Source = source;
        Space = space;
        Placement = placement;
        Clips = clips;
        State = PlacedEntityState.Deferred;
    }

    public ImportEntityId Id { get; }
    public RawEntity Source { get; }
    /// <summary>The model-space or paper-space block that the instance belongs to.</summary>
    public RawBlockId Space { get; }
    /// <summary>Maps the owner frame of the source entity into the drawing space.</summary>
    public AffinePlacement Placement { get; }
    /// <summary>Unresolved clips of enclosing block references, outermost first.</summary>
    public ImmutableArray<PlacedClip> Clips { get; }
    public PlacedEntityState State { get; internal set; }
}

/// <summary>An unapplied clip of one block instance, with the placements needed to apply it later.</summary>
public sealed class PlacedClip
{
    internal PlacedClip(ImportEntityId insert, ImportInstance cell, RawClip clip, AffinePlacement ownerPlacement,
        AffinePlacement blockPlacement)
    {
        Insert = insert;
        Cell = cell;
        Clip = clip;
        OwnerPlacement = ownerPlacement;
        BlockPlacement = blockPlacement;
    }

    public ImportEntityId Insert { get; }
    public ImportInstance Cell { get; }
    public RawClip Clip { get; }
    public AffinePlacement OwnerPlacement { get; }
    public AffinePlacement BlockPlacement { get; }
}

/// <summary>
/// A placed analytic base curve. Source thickness is retained in <see cref="PlacedEntity.Source"/>.
/// Placement leaves thickness unapplied.
/// </summary>
public abstract class PlacedCurve
{
    private protected PlacedCurve(PlacedEntity entity, ImportEntityId id, bool isDegenerate)
    {
        Entity = entity;
        Id = id;
        IsDegenerate = isDegenerate;
    }

    /// <summary>The instance-aware source identity, including the source segment of a polyline.</summary>
    public ImportEntityId Id { get; }
    public PlacedEntity Entity { get; }
    public bool IsDegenerate { get; }
}

public sealed class PlacedLine : PlacedCurve
{
    internal PlacedLine(PlacedEntity entity, ImportEntityId id, bool isDegenerate, BoundedVector start, BoundedVector end)
        : base(entity, id, isDegenerate)
    {
        StartBounds = start;
        EndBounds = end;
    }

    public PlacedPoint Start => StartBounds.Point;
    public PlacedPoint End => EndBounds.Point;

    internal BoundedVector StartBounds { get; }
    internal BoundedVector EndBounds { get; }
}

/// <summary>
/// An exact conic arc P(t) = Center + U cos(t) + V sin(t) for t from <see cref="StartParameter"/> to
/// StartParameter + <see cref="Sweep"/>. U and V need not be orthogonal or equally long.
/// </summary>
public sealed class PlacedConic : PlacedCurve
{
    internal PlacedConic(PlacedEntity entity, ImportEntityId id, bool isDegenerate, ConicShape shape, Bounded? circleRadius)
        : base(entity, id, isDegenerate)
    {
        Shape = shape;
        CircleRadius = circleRadius?.Value;
    }

    public PlacedPoint Center => Shape.Center.Point;
    public PlacedVector U => Shape.U.Vector;
    public PlacedVector V => Shape.V.Vector;
    public double StartParameter => Shape.StartParameter;
    /// <summary>The signed parameter sweep in source order.</summary>
    public double Sweep => Shape.SweepBounds.Value;
    public bool IsClosed => Shape.IsClosed;
    /// <summary>The source endpoints. A closed conic has none.</summary>
    public PlacedPoint? Start => Shape.Start?.Point;
    public PlacedPoint? End => Shape.End?.Point;
    /// <summary>Set only where the placed in-plane basis is circular within the placement roundoff.</summary>
    public double? CircleRadius { get; }

    public PlacedPoint PointAt(double parameter)
    {
        var (sine, cosine) = Trigonometry.SinCos(parameter);
        return (Shape.Center + Shape.U * cosine + Shape.V * sine).Point;
    }

    internal ConicShape Shape { get; }
}

public enum CadPlacementIssue
{
    SourceGeometryUnavailable, UnresolvedReference, UnresolvedClip, DegenerateNormal, InvalidInsert, InvalidArray,
    UnusableBlockBasePoint, UnsupportedAngle, NonFiniteResult, InvalidCurve, DegenerateCurve,
    UnsupportedPolylineVariant, ResourceLimit, Cancelled,
}

public enum CadPlacementCategory { SourceLoss, Reference, Clip, Placement, Run }

public sealed record CadPlacementDiagnostic(CadPlacementIssue Issue, ImportEntityId? Subject, string Description)
{
    public CadPlacementCategory Category => Issue switch
    {
        CadPlacementIssue.SourceGeometryUnavailable => CadPlacementCategory.SourceLoss,
        CadPlacementIssue.UnresolvedReference => CadPlacementCategory.Reference,
        CadPlacementIssue.UnresolvedClip => CadPlacementCategory.Clip,
        CadPlacementIssue.ResourceLimit or CadPlacementIssue.Cancelled => CadPlacementCategory.Run,
        _ => CadPlacementCategory.Placement,
    };

    public CadDiagnosticSeverity Severity =>
        Issue == CadPlacementIssue.ResourceLimit ? CadDiagnosticSeverity.Error : CadDiagnosticSeverity.Warning;

    public CadImpact Impact => Issue switch
    {
        CadPlacementIssue.UnresolvedReference => CadImpact.ReferenceUnresolved,
        CadPlacementIssue.UnresolvedClip => CadImpact.ContourCompletenessUncertain,
        _ => CadImpact.GeometryUnavailable,
    };
}
