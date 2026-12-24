using System.Collections.Immutable;
using SpanDraft.Import.Curves;
using SpanDraft.Import.Placement;
using SpanDraft.Import.Topology;

namespace SpanDraft.Import;

/// <summary>One raw document and its decision-independent placement. Create a new session to retry interrupted placement.</summary>
public sealed class CadImportSession
{
    private readonly PlacementLimits limits;

    private CadImportSession(RawCadDocument document, CadPlacementResult placement, PlacementLimits limits,
        CadImportParameters? parameters = null) =>
        (Document, Placement, this.limits, Parameters) = (document, placement, limits, parameters);

    public RawCadDocument Document { get; }
    public Guid Revision { get; private init; } = Guid.NewGuid();
    public CadImportParameters? Parameters { get; }
    public CadPlacementResult Placement { get; }

    public CadImportSession WithParameters(CadImportParameters parameters)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        return Parameters?.ContourToleranceMeters == parameters.ContourToleranceMeters
            ? this : new(Document, Placement, limits, parameters);
    }

    // The same session with the selected geometry placed near zero, see LocalPlacement.
    internal CadImportSession Near(ImmutableHashSet<ImportEntityId>? selection, CancellationToken token) =>
        selection is null || LocalPlacement.OriginOf(Placement, selection) is not { } origin ? this
            : new(Document, PlacementRun.Run(Document, limits, token, origin), limits, Parameters) { Revision = Revision };

    public static CadImportSession Create(RawCadDocument document, CancellationToken cancellationToken = default) =>
        Create(document, PlacementLimits.Default, cancellationToken);

    public static CadImportSession Create(RawCadDocument document, CadImportParameters parameters,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        return new(document, CadPlacement.Place(document, cancellationToken), PlacementLimits.Default, parameters);
    }

    internal static CadImportSession Create(RawCadDocument document, PlacementLimits limits, CancellationToken token) =>
        new(document, CadPlacement.Place(document, limits, token), limits);
}

public enum CadClassificationDecision { Include, Exclude }

/// <summary>Classification keys address whole placed entity instances. IDs are local to the session document.</summary>
public sealed partial record CadImportDecisions(RawBlockId? DrawingSpace = null)
{
    private readonly ImmutableDictionary<ImportEntityId, CadClassificationDecision> classification =
        ImmutableDictionary<ImportEntityId, CadClassificationDecision>.Empty;

    /// <summary>Whole placed instances explicitly selected for import; null retains legacy behavior.</summary>
    public ImmutableHashSet<ImportEntityId>? SelectedElements { get; init; }

    public ImmutableDictionary<ImportEntityId, CadClassificationDecision> Classification
    {
        get => classification;
        init => classification = value.WithComparers(EqualityComparer<ImportEntityId>.Default);
    }
}

public enum CadSourceTopologyStatus { Analyzed, DecisionRequired, Blocked, ResourceFailure, Cancelled }
public enum CadSourceRole { ContourCandidate, Auxiliary, Container, Unavailable, Unsupported, Included, Excluded }
public enum CadSourceComponentKind { ClosedCycle, OpenChain, Branched, IntrinsicallyClosed }
public enum CadSourceIssue
{
    DrawingSpaceRequired, NoRelevantGeometry, StaleDrawingSpace, StaleClassification, InvalidClassification,
    SourceUnavailable, UnsupportedRelevance, SourceCompletenessUncertain, UnresolvedClip, UnsupportedSourceEffect,
    SplineRefused, FitOnlyUnqualified, OpenChain, BranchedTopology, PlacementFailed, ResourceLimit, Cancelled,
}

public sealed record CadSourceFinding(CadSourceIssue Issue, RawBlockId? Space = null, ImportEntityId? Subject = null,
    CadDiagnostic? RawDiagnostic = null, CadPlacementDiagnostic? PlacementDiagnostic = null,
    CadCurveDiagnostic? CurveDiagnostic = null);

public sealed record CadSourceElement(PlacedEntity Entity, CadSourceRole Role);

/// <summary>The placed source curve, before projection or subdivision. A closed source has no endpoint IDs.</summary>
public sealed record CadSourceCurve(ImportEntityId Id, PlacedEntity Entity, bool IsClosed,
    PlacedPoint? Start, PlacedPoint? End, bool UsableForTopology)
{
    internal (SplineDefinition Definition, BoundedVector Start, BoundedVector End)? PreparedSpline { get; init; }
}

public sealed record CadSourceNode(PlacedPoint Point, ImmutableArray<ImportEndpointId> Endpoints);
/// <summary>Deterministic connectivity membership. Members are not in directed contour order.</summary>
public sealed record CadSourceComponent(CadSourceComponentKind Kind, ImmutableArray<ImportEntityId> Members);

/// <summary>Connectivity evidence only. An analyzed cycle can still be geometrically invalid.</summary>
public sealed class CadSourceTopologyResult
{
    internal CadSourceTopologyResult(CadSourceTopologyStatus status, RawBlockId? space,
        ImmutableArray<RawBlockId> plausibleSpaces, ImmutableArray<CadSourceElement> elements,
        ImmutableArray<CadSourceCurve> curves, ImmutableArray<CadSourceNode> nodes,
        ImmutableArray<CadSourceComponent> components, ImmutableArray<CadSourceFinding> findings) =>
        (Status, Space, PlausibleSpaces, Elements, Curves, Nodes, Components, Findings) =
        (status, space, plausibleSpaces, elements, curves, nodes, components, findings);

    internal long Charged { get; init; }
    public CadSourceTopologyStatus Status { get; }
    public RawBlockId? Space { get; }
    public ImmutableArray<RawBlockId> PlausibleSpaces { get; }
    public ImmutableArray<CadSourceElement> Elements { get; }
    public ImmutableArray<CadSourceCurve> Curves { get; }
    public ImmutableArray<CadSourceNode> Nodes { get; }
    public ImmutableArray<CadSourceComponent> Components { get; }
    public ImmutableArray<CadSourceFinding> Findings { get; }
}

public static class CadSourceTopology
{
    public static CadSourceTopologyResult Analyze(CadImportSession session, CadImportDecisions decisions,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(session);
        return SourceTopologyRun.Analyze(session, decisions,
            PlacementLimits.Default.Budget - session.Placement.Charged, cancellationToken);
    }
}
