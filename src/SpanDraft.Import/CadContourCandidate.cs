using System.Collections.Immutable;
using SpanDraft.Import.Placement;
using SpanDraft.Import.Topology;

namespace SpanDraft.Import;

public enum CadCropPointRole { Start, End, ConicCenter, ConicUPoint, ConicVPoint, SplineControlPoint }
public readonly record struct CadCropAnchor(ImportEntityId Curve, CadCropPointRole Role, int ControlIndex = 0);
public sealed record CadCropRectangle(RawBlockId Space, CadCropAnchor First, CadCropAnchor Second,
    CadCropAnchor Third, PlaneCoordinate Minimum, PlaneCoordinate Maximum);

public readonly record struct CadEndpointMerge(ImportEndpointId Moved, ImportEndpointId Target);
public readonly record struct CadGapClose(ImportEndpointId First, ImportEndpointId Second);
public readonly record struct CadReferenceMeasurement(ImportEndpointId First, ImportEndpointId Second, double Meters);
public readonly record struct CadScaleConfirmation(RawBlockId Space, double MetersPerDrawingUnit);

public enum CadConnectionKind
{
    /// <summary>Both elements are only lengthened or shortened: lines keep their direction, arcs their center and radius.</summary>
    Extension,
    /// <summary>The elements do not meet on their lines and circles within the limit, so their ends meet in the middle of the gap.</summary>
    Approximation,
}

/// <param name="DistanceMeters">The width of the gap.</param>
/// <param name="DisplacementBoundMeters">The upper bound of the way of either end to the joint.</param>
/// <param name="Joint">The point at which both elements end afterwards.</param>
public sealed record CadConnectionProposal(ImportEndpointId First, ImportEndpointId Second,
    PlacedPoint FirstOriginal, PlacedPoint SecondOriginal, double DistanceMeters,
    double DisplacementBoundMeters, CadConnectionKind Kind, PlacedPoint Joint)
{
    internal double GapBoundMeters { get; init; }
    /// <summary>
    /// The two elements stay so close beside each other that the gap is no small detail between them. It can then be the place
    /// of a missing element, such as the end face of a thin wall, and joining the ends would let the wall run out to a point.
    /// </summary>
    public bool MayReplaceElement { get; init; }
    /// <summary>Whether the automatic preparation may apply this repair without a decision of the user.</summary>
    public bool Unattended => !ExceedsUnattendedLimit && !MayReplaceElement;
    /// <summary>Whether the gap or the way of an end is too large for a repair without a decision.</summary>
    public bool ExceedsUnattendedLimit => !CadPreparationTolerances.IsUnattended(Math.Max(GapBoundMeters, DisplacementBoundMeters), false);
}

public enum CadOpenEndReason
{
    /// <summary>No other end lies within the connection tolerance.</summary>
    NoPartner,
    /// <summary>Several ends or joints lie within the connection tolerance.</summary>
    SeveralPartners,
    /// <summary>One of the two ends belongs to a curve whose ends are not repaired.</summary>
    UnsupportedCurve,
    /// <summary>Both ends belong to one element, or joining them would leave an element without length.</summary>
    ElementWouldCollapse,
    /// <summary>The repair is known, but too large to be applied without a decision, or an element may be missing there.</summary>
    DecisionRequired,
    /// <summary>The user excluded the repair.</summary>
    Excluded,
}

/// <summary>A contour end that is still open after the automatic preparation, with the nearest other open end.</summary>
public sealed record CadOpenEnd(ImportEndpointId Endpoint, PlacedPoint Point, CadOpenEndReason Reason,
    ImportEndpointId? Nearest, double? NearestDistanceMeters);

public sealed class CadConnectionProposals
{
    internal CadConnectionProposals(Guid revision, CadScaleConfirmation scale, double toleranceMeters,
        ImportEntityId? outerBoundary, ImmutableHashSet<ImportEntityId> selection,
        ImmutableHashSet<ImportEntityId>? explicitSelection,
        ImmutableArray<CadConnectionProposal> items, ImmutableDictionary<ImportEndpointId, CadOpenEndReason> conflicts)
    {
        Revision = revision;
        Scale = scale;
        ToleranceMeters = toleranceMeters;
        OuterBoundary = outerBoundary;
        Selection = selection;
        ExplicitSelection = explicitSelection;
        Items = items;
        Conflicts = conflicts;
    }

    internal Guid Revision { get; }
    internal CadScaleConfirmation Scale { get; }
    internal double ToleranceMeters { get; }
    internal ImportEntityId? OuterBoundary { get; }
    internal ImmutableHashSet<ImportEntityId> Selection { get; }
    internal ImmutableHashSet<ImportEntityId>? ExplicitSelection { get; }
    public ImmutableArray<CadConnectionProposal> Items { get; }
    /// <summary>Ends with a partner within the tolerance that cannot be joined, with the reason.</summary>
    public ImmutableDictionary<ImportEndpointId, CadOpenEndReason> Conflicts { get; }
    public int ConflictCount => Conflicts.Count;
}

public sealed record CadConnectionConfirmation(CadConnectionProposals Proposals,
    ImmutableHashSet<int> Included, bool AllowApproximation);

public sealed partial record CadImportDecisions
{
    private readonly ImmutableDictionary<ImportEntityId, CadClassificationDecision> cropBoundary =
        ImmutableDictionary<ImportEntityId, CadClassificationDecision>.Empty;

    public bool ExperimentalXyPlaneReconciliation { get; init; }
    public double ExperimentalPlaneToleranceMeters { get; init; }
    public CadCropRectangle? Crop { get; init; }
    public ImmutableDictionary<ImportEntityId, CadClassificationDecision> CropBoundary
    {
        get => cropBoundary;
        init => cropBoundary = value.WithComparers(EqualityComparer<ImportEntityId>.Default);
    }
    public ImmutableArray<CadEndpointMerge> Merges { get; init; } = [];
    public ImmutableArray<CadGapClose> GapCloses { get; init; } = [];
    public double? ConnectionToleranceMeters { get; init; }
    public CadConnectionConfirmation? Connections { get; init; }
    public double? RepairLimitMeters { get; init; }
    public Guid? Revision { get; init; }
    public CadReferenceMeasurement? ReferenceMeasurement { get; init; }
    public CadScaleConfirmation? Scale { get; init; }
}

public enum CadCropRelation { NotApplied, Inside, Outside, Straddling, Unknown }
public enum CadCandidateSelection { Selected, Excluded, Unresolved, Auxiliary }
public enum CadCandidateIssue
{
    InvalidCrop, StaleCropAnchor, CropAnchorOutsideSelection, CropPlaneRefused, CropBoundaryRequired,
    CropUnknown, StaleCropDecision, InvalidCropDecision, PlaneRefused, NoSelectedGeometry,
    NormalizationAmbiguous, StaleEndpoint, EndpointOutsideSelection, InvalidRepair, ConflictingRepair,
    OpenChain, BranchedTopology, InvalidReferenceMeasurement, ScaleConfirmationRequired, StaleScale,
    StaleConnections, InvalidScale, ConflictingScaleEvidence, ResourceLimit, Cancelled,
}

public sealed record CadCandidateFinding(CadCandidateIssue Issue, ImportEntityId? Subject = null,
    ImportEndpointId? First = null, ImportEndpointId? Second = null);
public sealed record CadCandidateElement(ImportEntityId Id, CadCandidateSelection Selection, CadCropRelation Crop);
public sealed record CadExperimentalPlaneEvidence(int ContourCount, int PlaneCount, double MinimumHeight, double MaximumHeight,
    double TargetHeight, double ProjectionBoundMeters, double ToleranceMeters);
public sealed record CadCandidatePlane(CadPlaneStatus Status, CadPlaneFrame? Frame, CadPlaneEvidence? Evidence);
public enum CadNormalizationReason { CommonOwnerPoint }
public sealed record CadEndpointNormalization(ImportEndpointId First, ImportEndpointId Second,
    PlacedPoint FirstOriginal, PlacedPoint SecondOriginal, PlacedPoint Shared, CadNormalizationReason Reason,
    double FirstDisplacementBound, double SecondDisplacementBound, double FirstErrorBound, double SecondErrorBound);

public sealed record CadAppliedMerge(CadEndpointMerge Decision, PlacedPoint Original, PlacedPoint Target)
{
    internal double DisplacementBound { get; init; }
}
/// <summary>An end or a division point of an element that the connection repairs moved.</summary>
internal readonly record struct CadMovedEnd(ImportEndpointId End, PlacedPoint Original, PlacedPoint Target, double DisplacementBound)
{
    /// <summary>Where an arc ends that was lengthened or shortened on its own circle, before it changed together with its side.</summary>
    internal PlacedPoint? OnCircle { get; init; }
}
/// <summary>A repair edge identity, in canonical endpoint-ID order.</summary>
public readonly record struct CadGapId(ImportEndpointId First, ImportEndpointId Second);
public sealed record CadGapEdge(CadGapId Id, PlacedPoint Start, PlacedPoint End)
{
    internal double LengthBound { get; init; }
}

/// <summary>A directed processing step addressing either a source curve or an explicitly added straight edge.</summary>
public readonly record struct CadChainStep(ImportEntityId? Curve, CadGapId? Gap, bool Reversed);
public sealed record CadCandidateChain(CadSourceComponentKind Kind, ImmutableArray<CadChainStep> Steps);
public enum CadScaleEvidenceKind { ReferenceMeasurement, AlignedDimension, InsertionUnits, MillimeterFallback }
public sealed record CadScaleEvidence(CadScaleEvidenceKind Kind, ImportEntityId? Subject = null,
    int? UnitCode = null, CadReferenceMeasurement? Reference = null, double? StoredMeasurement = null,
    double? LinearFactor = null);
public sealed record CadScaleCandidate(double MetersPerDrawingUnit, ImmutableArray<CadScaleEvidence> Evidence,
    PlaneCoordinate? IndicativeExtentMeters);

public sealed class CadContourCandidateResult
{
    public CadSourceTopologyStatus Status { get; internal init; }
    public CadSourceTopologyResult? Source { get; internal init; }
    public CadCandidatePlane? CropPlane { get; internal init; }
    public CadCandidatePlane? Plane { get; internal init; }
    public CadExperimentalPlaneEvidence? ExperimentalPlane { get; internal init; }
    public string? ExperimentalPlaneRefusal { get; internal init; }
    public ImmutableArray<CadCandidateElement> Elements { get; internal init; } = [];
    /// <summary>The zero point of all positions in this result if the selection lies far from the drawing origin.</summary>
    public CadLocalOrigin? LocalOrigin { get; internal init; }
    public ImmutableArray<CadSourceNode> Nodes { get; internal init; } = [];
    public ImmutableArray<CadCandidateChain> Chains { get; internal init; } = [];
    public ImmutableArray<CadEndpointNormalization> Normalizations { get; internal init; } = [];
    public ImmutableArray<CadAppliedMerge> Merges { get; internal init; } = [];
    public ImmutableArray<CadGapEdge> GapEdges { get; internal init; } = [];
    public ImmutableArray<CadScaleCandidate> ScaleCandidates { get; internal init; } = [];
    /// <summary>The connection repairs the automatic preparation found, applied or not.</summary>
    public CadPreparationPlan? Preparation { get; internal init; }
    /// <summary>Whether only repairs that need a decision of the user are missing for closed contours.</summary>
    public bool DecisionPending { get; internal init; }
    public ImmutableArray<CadOpenEnd> OpenEnds { get; internal init; } = [];
    public PlaneCoordinate? PhysicalExtentMeters { get; internal init; }
    public double? ConfirmedMetersPerDrawingUnit { get; internal init; }
    public ImmutableArray<CadCandidateFinding> Findings { get; internal init; } = [];

    public CadConnectionProposals? ConnectionProposals { get; internal init; }
    public ImmutableArray<CadConnectionProposal> AppliedConnections { get; internal init; } = [];
    internal ImmutableArray<CadMovedEnd> MovedEnds { get; init; } = [];

    internal Planarity.ProvedFrame? ProvedFrame { get; init; }
    internal long Charged { get; init; }

    internal CadContourCandidateResult() { }
}

public static class CadContourCandidate
{
    public static CadContourCandidateResult Derive(CadImportSession session, CadImportDecisions decisions,
        CancellationToken cancellationToken = default) =>
        CandidateRun.Run(session.Near(decisions.SelectedElements, cancellationToken), decisions, PlacementLimits.Default.Budget,
            cancellationToken);
}
