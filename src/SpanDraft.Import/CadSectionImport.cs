using System.Collections.Immutable;
using SpanDraft.Import.Placement;
using SpanDraft.Import.Topology;

namespace SpanDraft.Import;

public sealed class CadImportParameters
{
    public CadImportParameters(double contourToleranceMeters)
    {
        if (!(contourToleranceMeters > 0) || !double.IsFinite(contourToleranceMeters))
            throw new ArgumentOutOfRangeException(nameof(contourToleranceMeters));
        ContourToleranceMeters = contourToleranceMeters;
    }

    public double ContourToleranceMeters { get; }
}

public sealed partial record CadImportDecisions
{
    public ImportEntityId? OuterBoundarySource { get; init; }
}

public readonly record struct CadMeterPoint(double X, double Y);
/// <summary>Index into the immutable point table of one result. Never used as a decision ID.</summary>
public readonly record struct CadMeterPointId(int Value);
public readonly record struct CadMeterArc(CadMeterPoint Center, double Radius, bool Counterclockwise, bool FullTurn);

public sealed record CadMeterSegment(CadMeterPointId Start, CadMeterPointId End, CadMeterArc? Arc,
    ImportEntityId? Source, CadGapId? Gap);
public sealed record CadMeterRing(ImmutableArray<CadMeterSegment> Segments);

public sealed record CadSectionImportSummary(double ContourToleranceMeters, double Stage5BoundMeters,
    double ConversionBoundMeters, double TotalBoundMeters, int NormalizationCount, double NormalizationBoundMeters,
    int MergeCount, int GapCloseCount, int ApproximationSegmentCount)
{
    public double RepairBoundMeters { get; init; }
    public int QuarterArcRepairCount { get; init; }
    public double TopologyRefinementBoundMeters { get; init; }
}

public sealed record CadSectionSnapshot(ImmutableArray<CadMeterPoint> Points, CadMeterRing Outer,
    ImmutableArray<CadMeterRing> Holes, CadSectionImportSummary Summary);

public enum CadSectionImportStatus { Verified, DecisionRequired, Blocked, ResourceFailure, Cancelled }
public enum CadSectionImportIssue
{
    MissingParameters, CandidateUnresolved, CandidateBlocked, ToleranceUnrepresentable, InsufficientPrecision,
    CurveDerivationRefused, ArcSweepChanged, InvalidBoundary, BoundaryRelationshipUnproved, MaterialSelectionRequired,
    StaleMaterialSelection, InvalidMaterialSelection, ResourceLimit, Cancelled, RepairLimitRequired, RepairLimitExceeded,
    StaleDecisionRevision,
}

public sealed record CadSectionImportFinding(CadSectionImportIssue Issue, ImportEntityId? Subject = null);
public sealed record CadMaterialRegion(ImportEntityId OuterSource, ImmutableArray<ImportEntityId> HoleSources);

public sealed class CadSectionImportResult
{
    internal CadSectionImportResult() { }

    public CadSectionImportStatus Status { get; internal init; }
    public CadSectionSnapshot? Snapshot { get; internal init; }
    public CadContourCandidateResult? Candidate { get; internal init; }
    public ImmutableArray<CadMaterialRegion> Regions { get; internal init; } = [];
    public ImmutableArray<CadCurveDiagnostic> CurveDiagnostics { get; internal init; } = [];
    public ImmutableArray<CadSectionImportFinding> Findings { get; internal init; } = [];
    public long EstimatedChargedBytes { get; internal init; }
}

public static class CadSectionImport
{
    public static CadSectionImportResult Derive(CadImportSession session, CadImportDecisions decisions,
        CancellationToken cancellationToken = default) =>
        SectionImportRun.Run(session, decisions, PlacementLimits.Default.Budget, cancellationToken);
}
