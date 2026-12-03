using System.Collections.Immutable;

namespace SpanDraft.Import;

public enum CadCurveDerivationStatus { Complete, Partial, Failed, Cancelled }

public enum CadCurveIssue
{
    PlacementFailed, InvalidSpline, UnsupportedSpline, FitOnlyUnqualified, InsufficientPrecision, ResourceLimit, Cancelled,
}

public sealed record CadCurveDiagnostic(CadCurveIssue Issue, ImportEntityId? Subject, string Description);

public sealed class CadCurveDerivationResult
{
    internal CadCurveDerivationResult(CadCurveDerivationStatus status, ImmutableArray<PlacedCurve> exactCurves,
        ImmutableArray<CadCurveApproximation> approximations, ImmutableArray<CadCurveDiagnostic> diagnostics)
    {
        Status = status;
        ExactCurves = exactCurves;
        Approximations = approximations;
        Diagnostics = diagnostics;
    }

    public CadCurveDerivationStatus Status { get; }
    public ImmutableArray<PlacedCurve> ExactCurves { get; }
    public ImmutableArray<CadCurveApproximation> Approximations { get; }
    public ImmutableArray<CadCurveDiagnostic> Diagnostics { get; }
}

/// <summary>One verified source curve in drawing-space coordinates.</summary>
public sealed class CadCurveApproximation
{
    internal CadCurveApproximation(PlacedEntity entity, ImportEntityId id, bool isClosed,
        ImmutableArray<PlacedPoint> nodes, ImmutableArray<CadApproximationSegment> segments, double maxDeviation)
    {
        Entity = entity;
        Id = id;
        IsClosed = isClosed;
        Nodes = nodes;
        Segments = segments;
        MaxDeviation = maxDeviation;
    }

    public PlacedEntity Entity { get; }
    public ImportEntityId Id { get; }
    public bool IsClosed { get; }
    public PlacedPoint? SourceStart => IsClosed ? null : Nodes[0];
    public PlacedPoint? SourceEnd => IsClosed ? null : Nodes[^1];
    /// <summary>Ordered nodes. A closed approximation repeats its internal first node at the end.</summary>
    public ImmutableArray<PlacedPoint> Nodes { get; }
    /// <summary>Segment i joins nodes i and i + 1. Subdivision does not change the source ID.</summary>
    public ImmutableArray<CadApproximationSegment> Segments { get; }
    /// <summary>The largest segment bound in drawing units.</summary>
    public double MaxDeviation { get; }
}

/// <summary>A parameter interval and its upper bound on curve-to-segment distance in drawing units.</summary>
public readonly record struct CadApproximationSegment(double StartParameter, double EndParameter, double MaxDeviation);

/// <summary>Derives source curves from verified placement in drawing-space coordinates.</summary>
public static class CadCurveDerivation
{
    public static CadCurveDerivationResult Derive(CadPlacementResult placement, double tolerance,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(placement);
        if (!(tolerance > 0) || !double.IsFinite(tolerance))
            throw new ArgumentOutOfRangeException(nameof(tolerance), "The drawing-unit tolerance must be finite and positive.");
        if (cancellationToken.IsCancellationRequested || placement.Status == CadPlacementStatus.Cancelled)
            return new(CadCurveDerivationStatus.Cancelled, [], [], [new(CadCurveIssue.Cancelled, null, "Derivation was cancelled.")]);
        if (placement.Status == CadPlacementStatus.Failed)
            return new(CadCurveDerivationStatus.Failed, [], [], [new(CadCurveIssue.PlacementFailed, null, "Placement failed.")]);

        var exact = ImmutableArray.CreateBuilder<PlacedCurve>();
        var diagnostics = ImmutableArray.CreateBuilder<CadCurveDiagnostic>();
        foreach (var curve in placement.Curves)
        {
            if (cancellationToken.IsCancellationRequested)
                return new(CadCurveDerivationStatus.Cancelled, [], [], [new(CadCurveIssue.Cancelled, null, "Derivation was cancelled.")]);
            if (curve is PlacedLine or PlacedConic { CircleRadius: not null })
                exact.Add(curve);
            else
                diagnostics.Add(new(CadCurveIssue.InsufficientPrecision, curve.Id, "This conic has no verified approximation."));
        }

        return new(placement.Status == CadPlacementStatus.Partial || diagnostics.Count != 0
            ? CadCurveDerivationStatus.Partial : CadCurveDerivationStatus.Complete, exact.ToImmutable(), [], diagnostics.ToImmutable());
    }
}
