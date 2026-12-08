using System.Collections.Immutable;
using System.Numerics;
using static SpanDraft.Solver.Kernel.Binary64;

namespace SpanDraft.Solver.Kernel;

/// <summary>The solve path of a prepared installed beam (DEV-96 plan, sections 6.2 to 6.4).</summary>
internal enum InstalledPath { ScalarFastPath, Coupled }

/// <summary>
/// Internal solve options. <see cref="ForceGeneral"/> is a test seam only: it sends a fully decoupled beam through the
/// coupled kernel for the three-way comparison of verification E2; there is no public dispatch override.
/// </summary>
internal readonly record struct InstalledSolveOptions(bool ForceGeneral = false);

/// <summary>
/// A prepared installed beam: its station model after the exact stability check, its scaling after the path-specific range check
/// and the chosen path. An unloaded beam is no separate path: both kernels return their exact zeros only after their
/// complete setup (verification M19).
/// </summary>
internal sealed record InstalledPlan(InstalledMechanicalInput Input, StationModel Stations, InstalledScaling Scaling,
    InstalledPath Path)
{
    internal bool IsUnloaded => Scaling.IsUnloaded;
}

/// <summary>
/// A prepared beam with manual sections: its station model after the exact stability check and its scaling after the
/// known-data range check. It has one path, the scalar vertical solve.
/// </summary>
internal sealed record ManualPlan(ManualCompatibleInput Input, StationModel Stations, InstalledScaling Scaling);

/// <summary>Per-thread counters of entered solve paths, so tests can show that a rejection entered none.</summary>
internal static class InstalledSolverDiagnostics
{
    [ThreadStatic] private static int scalarEntries;
    [ThreadStatic] private static int coupledEntries;

    internal static (int Scalar, int Coupled) PathEntries => (scalarEntries, coupledEntries);

    internal static void Enter(InstalledPath path)
    {
        if (path == InstalledPath.ScalarFastPath)
            scalarEntries++;
        else
            coupledEntries++;
    }
}

/// <summary>
/// The installed dispatch (docs/COUPLED_SOLVER_DESIGN.md, section 3; DEV-96 plan, section 6.4): station model, exact
/// stability (axial, lateral, vertical), bit classification, the range check of the selected path, then either the scalar
/// fast path for a beam whose every section is decoupled or the coupled kernel for the whole beam. No local principal-axis
/// solve, segmentwise fallback or threshold on a projected product moment.
/// </summary>
internal static class InstalledSolver
{
    internal static InstalledPlan Prepare(InstalledMechanicalInput input, InstalledSolveOptions options = default)
    {
        StationModel stations = input.Stations();
        InstalledStability.Require(stations);
        bool decoupled = input.Sections.All(InstalledClassification.IsDecoupled);
        bool verticalOnly = decoupled && !options.ForceGeneral;
        InstalledScaling scaling = InstalledRange.Check(input, stations, verticalOnly);
        return new(input, stations, scaling, verticalOnly ? InstalledPath.ScalarFastPath : InstalledPath.Coupled);
    }

    internal static InstalledResult Solve(InstalledMechanicalInput input, InstalledSolveOptions options = default) =>
        Solve(Prepare(input, options));

    internal static InstalledResult Solve(InstalledPlan plan)
    {
        InstalledSolverDiagnostics.Enter(plan.Path);
        return plan.Path == InstalledPath.Coupled
            ? InstalledResult.FromCoupled(CoupledKernel.Solve(plan.Input, plan.Stations, plan.Scaling), plan)
            : InstalledResult.FromScalar(SolverKernel.Solve(VerticalInput(plan.Input), plan.Scaling.Loads), plan);
    }

    /// <summary>
    /// A beam with manual sections (docs/AUTOMATIC_BENDING_COMPATIBILITY.md, section 4): station model, exact stability,
    /// known-data range check, then one scalar solve. A coupled section is an internal inconsistency here.
    /// </summary>
    internal static ManualPlan Prepare(ManualCompatibleInput input)
    {
        StationModel stations = input.Stations();
        InstalledStability.Require(stations);
        return new(input, stations, InstalledRange.Check(input, stations));
    }

    internal static InstalledResult Solve(ManualCompatibleInput input) => Solve(Prepare(input));

    internal static InstalledResult Solve(ManualPlan plan)
    {
        MechanicalInput vertical = VerticalInput(plan.Input);
        InstalledSolverDiagnostics.Enter(InstalledPath.ScalarFastPath);
        return InstalledResult.FromScalar(SolverKernel.Solve(vertical, plan.Scaling.Loads), plan);
    }

    /// <summary>The scalar input of the vertical problem of a beam with manual sections.</summary>
    internal static MechanicalInput VerticalInput(ManualCompatibleInput input) => new(input.Length,
        input.Sections.Select(s => new StiffnessSection(s.Start, s.End, VerticalStiffness(s.E, s.VerticalSecondMoment))),
        input.Primitives);

    /// <summary>
    /// The scalar input of the vertical problem of a decoupled beam: the stored primitives and, per section, the vertical
    /// stiffness <see cref="VerticalStiffness"/>. No artificial planar beam model or section-axis selection.
    /// </summary>
    internal static MechanicalInput VerticalInput(InstalledMechanicalInput input) => new(input.Length,
        input.Sections.Select(s => new StiffnessSection(s.Start, s.End, VerticalStiffness(s))), input.Primitives);

    /// <summary>
    /// E times the vertical principal moment, rounded once from the exact product (DEV-96 plan, P2): not the native
    /// normal-operand product, since a principal moment may be subnormal. The path-specific range check has bounded the exact
    /// product to [lambda, MaxDouble], so the rounded value is normal and finite; the scalar data error is one rounding.
    /// </summary>
    internal static double VerticalStiffness(InstalledSection section) =>
        VerticalStiffness(section.E, InstalledClassification.VerticalSecondMoment(section));

    /// <summary>The exact product of stored E and I, rounded once.</summary>
    private static double VerticalStiffness(double e, double i)
    {
        double ei = RoundExact(ExactUnits(e) * ExactUnits(i), BigInteger.One, 2L * UnitExponent);
        KernelFailureException.Require(IsNormal(ei) && IsPositive(ei));
        return ei;
    }
}

/// <summary>
/// The result of a global bending solve in the coupled component order [Wy, Wz, PsiY, PsiZ, Mz, My, Vy, Vz], from either
/// path and either form of the input.
/// For the scalar fast path the vertical components are the scalar ones (w, theta, M, V as Wz, PsiZ, My, Vz) and every
/// lateral component is the exact +0 with bound +0: with every section decoupled, H_yz vanishes exactly, there is no
/// lateral load, spring or moment, and the lateral problem is stable, so its unique solution is zero. Reactions exist
/// exactly for the bound directions of <see cref="CoupledReactions.IsPresent"/>; the lateral ones of the fast path and
/// every axial reaction are +0.
/// </summary>
internal sealed class InstalledResult
{
    private static readonly VerifiedOutput ExactZero = default;
    private readonly Func<double, FieldSide, CoupledOutputField> evaluate;

    private InstalledResult(InstalledPath path, RegularInput input, NetLoads loads, ImmutableArray<CoupledStation> stations,
        ImmutableArray<CoupledReaction> reactions, CoupledExtrema extrema, ImmutableArray<CoupledExtrema> sectionExtrema,
        Func<double, FieldSide, CoupledOutputField> evaluate, CoupledResult? coupled, BendingResult? scalar)
    {
        Path = path;
        Snapshot = input;
        Loads = loads;
        Stations = stations;
        Reactions = reactions;
        Extrema = extrema;
        SectionExtrema = sectionExtrema;
        this.evaluate = evaluate;
        Coupled = coupled;
        Scalar = scalar;
    }

    internal InstalledPath Path { get; }
    /// <summary>The immutable mechanical snapshot this result was solved from, for postprocessing.</summary>
    internal RegularInput Snapshot { get; }
    /// <summary>The exact net loads the beam was solved with.</summary>
    internal NetLoads Loads { get; }
    /// <summary>The snapshot of a beam of geometric sections only; a beam with manual sections has no such input.</summary>
    internal InstalledMechanicalInput Input => Snapshot as InstalledMechanicalInput ?? throw new KernelFailureException(
        KernelFailureCause.InternalInconsistency, "A beam with manual sections has no installed input.");
    /// <summary>The net loads are exactly zero: every field and reaction is an exact zero.</summary>
    internal bool IsUnloaded => Coupled?.Quality.IsUnloaded ?? Scalar!.Quality.IsUnloaded;
    internal ImmutableArray<CoupledStation> Stations { get; }
    internal ImmutableArray<CoupledReaction> Reactions { get; }
    internal CoupledExtrema Extrema { get; }
    internal ImmutableArray<CoupledExtrema> SectionExtrema { get; }
    internal CoupledResult? Coupled { get; }
    internal BendingResult? Scalar { get; }

    internal CoupledOutputField EvaluateAt(double x, FieldSide side) => evaluate(x, side);

    internal static InstalledResult FromCoupled(CoupledResult result, InstalledPlan plan) => new(InstalledPath.Coupled,
        plan.Input, plan.Scaling.Loads, result.Stations, result.Reactions, result.Extrema, result.SectionExtrema, result.EvaluateAt, result, null);

    internal static InstalledResult FromScalar(BendingResult result, InstalledPlan plan) =>
        FromScalar(result, plan.Input, plan.Stations, plan.Scaling.Loads);

    internal static InstalledResult FromScalar(BendingResult result, ManualPlan plan) =>
        FromScalar(result, plan.Input, plan.Stations, plan.Scaling.Loads);

    private static InstalledResult FromScalar(BendingResult result, RegularInput input, StationModel model, NetLoads loads)
    {
        ImmutableArray<CoupledStation> stations = [.. result.Stations.Select(s =>
            new CoupledStation(s.Position, Lift(s.Left), Lift(s.Right), s.Jumps))];
        CoupledExtrema extrema = new(Zero(0), result.Extrema);
        ImmutableArray<SectionSpan> spans = input.Spans;
        KernelFailureException.Require(result.SectionExtrema.Length == spans.Length);
        ImmutableArray<CoupledExtrema> sectionExtrema = [.. spans.Select((section, i) =>
            new CoupledExtrema(Zero(Binary64.IsZero(section.Start) ? 0d : section.Start), result.SectionExtrema[i]))];
        return new(InstalledPath.ScalarFastPath, input, loads, stations, ScalarReactions(result, model), extrema,
            sectionExtrema, (x, side) => Lift(result.EvaluateAt(x, side))!, null, result);
    }

    /// <summary>The scalar field as a coupled field with exact +0 lateral components.</summary>
    private static CoupledOutputField? Lift(BendingField? field) => field is null ? null : new(field.Position, field.Side,
        [ExactZero, field.Bending[0], ExactZero, field.Bending[1], ExactZero, field.Bending[2], ExactZero, field.Bending[3]]);

    /// <summary>
    /// The extrema of an exact zero field: every candidate ties, so the tie rule takes the first, the right side of the
    /// start of the range. A stored section start of -0 is the station +0, as on the coupled path (block 6 review R2).
    /// </summary>
    private static BendingExtrema Zero(double start)
    {
        BendingExtremum zero = new(start, FieldSide.Right, ExactZero);
        BendingExtremumRange range = new(zero, zero);
        return new(range, range, range);
    }

    /// <summary>
    /// The reactions in the coupled order (station, then kind): axial and lateral reactions are +0, the vertical force and
    /// moment are the scalar W and Theta reactions of the same station, matched by exact position.
    /// </summary>
    private static ImmutableArray<CoupledReaction> ScalarReactions(BendingResult result, StationModel stations)
    {
        var reactions = ImmutableArray.CreateBuilder<CoupledReaction>();
        int used = 0;
        foreach (MechanicalStation station in stations.MechanicalStations)
            foreach (CoupledReactionKind kind in Enum.GetValues<CoupledReactionKind>())
            {
                if (!CoupledReactions.IsPresent(station, kind))
                    continue;
                VerifiedOutput output = ExactZero;
                RestrainedDirections? direction = kind switch
                {
                    CoupledReactionKind.Axial => RestrainedDirections.U,
                    CoupledReactionKind.ForceZ => RestrainedDirections.W,
                    CoupledReactionKind.MomentY => RestrainedDirections.Theta,
                    _ => null
                };
                if (direction is { } d)
                {
                    BendingReaction[] matches = [.. result.Reactions.Where(r => r.Direction == d &&
                        ExactOrder.Equal(r.Position, station.Position))];
                    KernelFailureException.Require(matches.Length == 1);
                    output = kind == CoupledReactionKind.Axial ? ExactZero : matches[0].Output;
                    used++;
                }
                reactions.Add(new(station.Position, kind, output));
            }
        KernelFailureException.Require(used == result.Reactions.Length);
        return reactions.ToImmutable();
    }
}
