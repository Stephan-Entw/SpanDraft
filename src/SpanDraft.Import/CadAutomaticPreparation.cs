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
    /// <summary>
    /// The largest repair the preparation applies without a decision, whatever connection tolerance is set. It equals the
    /// default contour tolerance: up to this size a repair changes the contour no more than the import may do anyway.
    /// A larger gap can stand for a missing element, such as the end face of a thin wall, and joining its ends removes it.
    /// </summary>
    public const double UnattendedRepairMeters = 1e-5;

    internal static bool IsUnattended(double displacementMeters, bool mayReplaceElement) =>
        displacementMeters <= UnattendedRepairMeters && !mayReplaceElement;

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

/// <summary>
/// The connection repairs found for one exact input. Up to <see cref="CadPreparationTolerances.UnattendedRepairMeters"/> the
/// preparation applies them itself. The user can exclude any of them and has to decide on the larger ones, both through a
/// <see cref="CadPreparationApproval"/>.
/// </summary>
public sealed class CadPreparationPlan
{
    internal CadPreparationPlan(CadImportSession session, CadImportDecisions decisions, CadPreparationTolerances tolerances,
        CadConnectionProposals connections)
    {
        Revision = session.Revision;
        Decisions = decisions with { AutomaticPreparation = null };
        Tolerances = tolerances;
        Connections = connections;
        DecisionRequired = [.. Enumerable.Range(0, connections.Items.Length).Where(i => !connections.Items[i].Unattended)];
    }

    private Guid Revision { get; }
    private CadImportDecisions Decisions { get; }
    private CadPreparationTolerances Tolerances { get; }
    public CadConnectionProposals Connections { get; }
    /// <summary>The repairs that are too large to be applied without a decision of the user.</summary>
    public ImmutableHashSet<int> DecisionRequired { get; }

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

/// <summary>The decision of the user: exactly the given repairs of the plan are applied, no others.</summary>
public sealed record CadPreparationApproval(CadPreparationPlan Plan,
    ImmutableHashSet<int> Connections);

internal sealed record CadAutomaticPreparation(CadPreparationTolerances Tolerances, CadPreparationApproval? Approval,
    IProgress<CadImportPhase>? Progress);
