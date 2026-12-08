using System.Collections.Immutable;

namespace SpanDraft.Solver.Kernel;

internal static class SolverKernel
{
    /// <summary>
    /// The scalar solve. Without net loads this is the planar reference path; the global bending dispatch passes the net
    /// loads of its beam.
    /// </summary>
    internal static BendingResult Solve(MechanicalInput input, NetLoads? net = null)
    {
        BendingSystem system = BuildSystem(input, net);
        VerifiedBendingState state = BendingStateSolver.Solve(system, out BendingSolveContext? context);
        BendingFields fields = BendingFields.From(state);
        ImmutableArray<NormalizedReaction> normalized = BendingReactions.Calculate(state, context);
        BendingQuality quality = BendingOutputQuality.Evaluate(state, fields, system.EventStations, normalized, context);
        ImmutableArray<BendingPiece> pieces = quality.Pieces.Select(p => BendingPiece.Create(fields, p)).ToImmutableArray();
        // Each piece is evaluated once; the global and the per-section searches offer the same candidates in order.
        ImmutableArray<PieceExtremumCandidates> candidates =
            pieces.Select(piece => BendingExtrema.Candidates(fields, piece)).ToImmutableArray();
        BendingExtrema extrema = BendingExtrema.Find(candidates);
        // Boundaries are event stations, so every piece lies inside exactly one section; the comparison is exact.
        ImmutableArray<BendingExtrema> sectionExtrema = input.Sections.Select(section => BendingExtrema.Find(
            candidates.Where(c => ExactOrder.GreaterOrEqual(c.Piece.Start, section.Start) &&
                ExactOrder.LessOrEqual(c.Piece.End, section.End)))).ToImmutableArray();
        ImmutableArray<BendingStation> stations = system.EventStations.Select(e =>
        {
            BendingJump jumps = BendingJump.None;
            if (!e.PointForces.IsEmpty) jumps |= BendingJump.PointForce;
            if (!e.PointMoments.IsEmpty) jumps |= BendingJump.PointMoment;
            if (e.MechanicalStation?.ConstrainsW == true) jumps |= BendingJump.ReactionY;
            if (e.MechanicalStation?.ConstrainsTheta == true) jumps |= BendingJump.ReactionMoment;
            if (e.MechanicalStation?.Release == true) jumps |= BendingJump.Release;
            return new BendingStation(e.Position,
                ExactOrder.Equal(e.Position, 0) ? null : fields.EvaluateAt(e.Position, FieldSide.Left),
                ExactOrder.Equal(e.Position, input.Length) ? null : fields.EvaluateAt(e.Position, FieldSide.Right), jumps);
        }).ToImmutableArray();
        ImmutableArray<BendingReaction> reactions = normalized.Select(r => new BendingReaction(r.Position, r.Direction,
            r.Direction == RestrainedDirections.U ? default : BendingFields.ToSi(r.Value, r.Bound,
                system.StateExponents[r.Component], system.IsUnloaded ||
                    // A proved exact zero of the net load path stays one in SI units.
                    system.Net is not null && Binary64.IsZero(r.Value) && Binary64.IsZero(r.Bound)))).ToImmutableArray();
        return new(fields, stations, reactions, pieces, extrema, sectionExtrema, quality);
    }

    internal static VerifiedBendingState SolveSystem(BendingSystem system) => BendingStateSolver.Solve(system);

    /// <summary>
    /// Exact mechanism check of the restraints and releases alone; it reads neither stiffness nor loads. The length
    /// only places the releases inside the beam.
    /// </summary>
    internal static void RequireStable(IEnumerable<RigidRestraint> restraints,
        IEnumerable<ElasticRestraint>? elastic = null, IEnumerable<InternalMomentRelease>? releases = null,
        double length = 1) =>
        RequireStable(StationModel.Create(new MechanicalInput(length, 1, restraints, [], [], [], elastic, releases)));

    private static void RequireStable(StationModel stations)
    {
        MechanicalStability stability = MechanicalStability.Check(stations);
        if (!stability.IsStable)
            throw new MechanicalMechanismException(stability);
    }

    internal static BendingSystem BuildSystem(MechanicalInput input, NetLoads? net = null)
    {
        StationModel stations = StationModel.Create(input);
        RequireStable(stations);

        BendingPreparation preparation = BendingPreparation.Create(input, stations, net);
        PreparedBendingLoads loads = net is null ? PreparedBendingLoads.Create(input, stations, preparation)
            : PreparedBendingLoads.Create(net, stations, preparation.EL, preparation.ForceExponent,
                preparation.MomentExponent, preparation.LineLoadExponent);
        return BendingSystemBuilder.Build(stations, preparation, loads);
    }
}
