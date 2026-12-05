using System.Collections.Immutable;

namespace SpanDraft.Import;

public enum CadDrawingUnit { Millimeter, Centimeter, Meter, Inch }

public readonly record struct CadDrawingScale(CadDrawingUnit Unit, double Drawing, double Actual)
{
    public bool TryMetersPerDrawingUnit(out double factor)
    {
        double unit = Unit switch
        {
            CadDrawingUnit.Millimeter => .001,
            CadDrawingUnit.Centimeter => .01,
            CadDrawingUnit.Meter => 1,
            CadDrawingUnit.Inch => .0254,
            _ => double.NaN,
        };
        factor = unit * (Actual / Drawing);
        return Positive(Drawing) && Positive(Actual) && Positive(factor);
    }

    private static bool Positive(double value) => value > 0 && double.IsFinite(value);
}

public sealed record CadPreparationTolerances
{
    public CadPreparationTolerances(double connectionMeters, double planeMeters)
    {
        if (!(connectionMeters > 0) || !double.IsFinite(connectionMeters))
            throw new ArgumentOutOfRangeException(nameof(connectionMeters));
        if (!(planeMeters > 0) || !double.IsFinite(planeMeters))
            throw new ArgumentOutOfRangeException(nameof(planeMeters));
        ConnectionMeters = connectionMeters;
        PlaneMeters = planeMeters;
    }

    public double ConnectionMeters { get; }
    public double PlaneMeters { get; }
}

public enum CadImportPhase { Analyze, Plane, Connections, Conversion, Topology, Core }

public sealed class CadPreparationPlan
{
    internal CadPreparationPlan(CadImportSession session, CadImportDecisions decisions, CadPreparationTolerances tolerances,
        CadExperimentalPlaneEvidence? plane, CadConnectionProposals? connections)
    {
        Revision = session.Revision;
        Decisions = decisions with { AutomaticPreparation = null };
        Tolerances = tolerances;
        Plane = plane;
        Connections = connections;
    }

    private Guid Revision { get; }
    private CadImportDecisions Decisions { get; }
    private CadPreparationTolerances Tolerances { get; }
    public CadExperimentalPlaneEvidence? Plane { get; }
    public CadConnectionProposals? Connections { get; }

    internal bool Matches(CadImportSession session, CadImportDecisions decisions, CadPreparationTolerances tolerances) =>
        Revision == session.Revision && Tolerances == tolerances &&
        Decisions.DrawingSpace == decisions.DrawingSpace && Decisions.Scale == decisions.Scale &&
        Decisions.OuterBoundarySource == decisions.OuterBoundarySource &&
        (Decisions.SelectedElements is { } selected ? decisions.SelectedElements is { } other && selected.SetEquals(other) :
            decisions.SelectedElements is null) &&
        Decisions.Crop == decisions.Crop && Decisions.ReferenceMeasurement == decisions.ReferenceMeasurement &&
        Decisions.CropBoundary.Count == decisions.CropBoundary.Count &&
        Decisions.CropBoundary.All(entry => decisions.CropBoundary.TryGetValue(entry.Key, out var value) && value == entry.Value) &&
        Decisions.Classification.Count == decisions.Classification.Count &&
        Decisions.Classification.All(entry => decisions.Classification.TryGetValue(entry.Key, out var value) && value == entry.Value) &&
        Decisions.Merges.SequenceEqual(decisions.Merges) && Decisions.GapCloses.SequenceEqual(decisions.GapCloses) &&
        Decisions.QuarterArcRepairs.SequenceEqual(decisions.QuarterArcRepairs) && Decisions.RepairLimitMeters == decisions.RepairLimitMeters;
}

public sealed record CadPreparationApproval(CadPreparationPlan Plan, bool AllowPlaneShift,
    ImmutableHashSet<int> Connections);

internal sealed record CadAutomaticPreparation(CadPreparationTolerances Tolerances, CadPreparationApproval? Approval,
    IProgress<CadImportPhase>? Progress);
