using System.Collections.Immutable;
using static SpanDraft.Solver.Kernel.Binary64;

namespace SpanDraft.Solver.Kernel;

/// <summary>
/// The support reactions of the coupled solver: the axial reaction, the forces in y and z and the moments about z
/// (conjugate to psiY, jump of Mz) and about y (conjugate to psiZ, jump of My).
/// </summary>
internal enum CoupledReactionKind { Axial, ForceY, ForceZ, MomentZ, MomentY }

/// <summary>A normalized reaction with its verified bound. A reaction exists only for a bound direction.</summary>
internal readonly record struct NormalizedCoupledReaction(double Position, CoupledReactionKind Kind, double Value, double Bound)
{
    /// <summary>The direction j of the reaction (0: y, 1: z).</summary>
    internal int Direction => Kind is CoupledReactionKind.ForceY or CoupledReactionKind.MomentZ ? 0 : 1;

    /// <summary>The quantity of the jumping state component: 3 (v) for a force, 2 (m) for a moment.</summary>
    internal int Quantity => Kind is CoupledReactionKind.ForceY or CoupledReactionKind.ForceZ ? 3 : 2;

    /// <summary>The state component whose exponent and scale the reaction shares.</summary>
    internal int Component => CoupledSystem.Component(Quantity, Direction);
}

internal readonly record struct CoupledReaction(double Position, CoupledReactionKind Kind, VerifiedOutput Output);

/// <summary>
/// Reactions of the verified coupled state (DEV-96 plan, section 5.12). Per direction j, as the scalar jump:
/// R_F = v_j+ - v_j- - P_j and R_M = m_j- - m_j+ - C_j, where the left values come from the right state of the previous
/// station through the transfer m- = m' + t v' + P2 and v- = v' + P1 (z loads only). The error of the computed jump is
/// bounded by its rounding, a verified adjoint functional of the state error and the coefficient error of t (count 1).
/// In z an elastic support also has its spring law R = -k w_z+ or -k_psi psiZ+; both enclosures must be consistent and the
/// smaller bound is delivered, the jump on a tie. Presence: Wy if RigidWy, Wz if RigidWz or ElasticWz, PsiY if RigidPsiY,
/// PsiZ if RigidPsiZ or ElasticPsiZ, axial (exact zero) where U is bound. An absent reaction is not a zero reaction.
/// </summary>
internal static class CoupledReactions
{
    private const int Components = CoupledSystem.Components;

    internal static ImmutableArray<NormalizedCoupledReaction> Calculate(VerifiedCoupledState state, BendingSolveContext? context)
    {
        CoupledSystem system = state.System;
        var result = ImmutableArray.CreateBuilder<NormalizedCoupledReaction>();
        for (int i = 0; i < system.Stations.Length; i++)
        {
            MechanicalStation station = system.Stations[i];
            foreach (CoupledReactionKind kind in Enum.GetValues<CoupledReactionKind>())
            {
                if (!IsPresent(station, kind))
                    continue;
                if (state.IsUnloaded || kind == CoupledReactionKind.Axial)
                {
                    result.Add(new(station.Position, kind, 0, 0));
                    continue;
                }
                // Proved by statics from the net loads: lateral reactions vanish, vertical ones oppose the station load.
                NetLoads net = system.Preparation.Scaling.Loads;
                if (net.IsZeroBending || net.IsZeroShear && (kind is CoupledReactionKind.ForceY or CoupledReactionKind.ForceZ) ||
                    net.IsZeroMoment && (kind is CoupledReactionKind.MomentY or CoupledReactionKind.MomentZ))
                {
                    StationBendingLoads load = system.Preparation.Loads.Stations[i];
                    (double opposed, double error) = BendingReactions.Opposed(kind switch
                    {
                        CoupledReactionKind.ForceZ => load.Force,
                        CoupledReactionKind.MomentY => load.Moment,
                        _ => default
                    });
                    result.Add(new(station.Position, kind, opposed, error));
                    continue;
                }
                KernelFailureException.Require(context is not null);
                (double value, double bound) = Jump(state, context!, i, kind);
                if (kind == CoupledReactionKind.ForceZ && station.ElasticWz)
                    (value, bound) = BendingReactions.Choose((value, bound), TranslationalSpringLaw(state, i));
                else if (kind == CoupledReactionKind.MomentY && station.ElasticPsiZ)
                    (value, bound) = BendingReactions.Choose((value, bound), RotationalSpringLaw(state, i));
                result.Add(new(station.Position, kind, value, bound));
            }
        }
        return result.ToImmutable();
    }

    internal static bool IsPresent(MechanicalStation station, CoupledReactionKind kind) => kind switch
    {
        CoupledReactionKind.Axial => station.Directions.HasFlag(RestrainedDirections.U),
        CoupledReactionKind.ForceY => station.RigidWy,
        CoupledReactionKind.ForceZ => station.RigidWz || station.ElasticWz,
        CoupledReactionKind.MomentZ => station.RigidPsiY,
        CoupledReactionKind.MomentY => station.RigidPsiZ || station.ElasticPsiZ,
        _ => throw new ArgumentOutOfRangeException(nameof(kind))
    };

    /// <summary>The reaction as a jump of the shear force (force) or the bending moment (moment), with its verified bound.</summary>
    internal static (double Value, double Bound) Jump(VerifiedCoupledState state, BendingSolveContext context, int i,
        CoupledReactionKind kind)
    {
        CoupledSystem system = state.System;
        var probe = new NormalizedCoupledReaction(0, kind, 0, 0);
        int j = probe.Direction, q = probe.Quantity;
        // The signs are applied by flipping the sign bit (B4-F2): a native product with -1 reads a subnormal operand as
        // zero under DAZ or flushes a subnormal result under FTZ. The load term is the shared BendingReactions.LoadTerm.
        double sign = q == 3 ? 1 : -1;
        var coefficients = new List<(int Index, RoundCounted Coefficient)>();
        if (i < system.Stations.Length - 1)
            coefficients.Add((Components * i + CoupledSystem.Component(q, j), new(sign)));
        Bounded constant = default;
        if (i > 0)
        {
            int previous = Components * (i - 1);
            coefficients.Add((previous + CoupledSystem.Component(q, j), new(Negate(sign))));
            if (q == 2)
            {
                RoundCounted t = system.Preparation.Intervals[i - 1].T;
                coefficients.Add((previous + CoupledSystem.Component(3, j), sign == 1 ? -t : t));
            }
            if (j == 1)
            {
                constant = BendingReactions.LoadTerm(system.Preparation.Loads.Segments[i - 1].Integral(system.Stations[i].Position, 4 - q), q);
            }
        }
        Bounded estimate = default;
        double coefficientError = 0;
        foreach (var (k, c) in coefficients)
        {
            estimate += new Bounded(c.Value) * new Bounded(state.FullState[k]);
            coefficientError = Directed.Add(coefficientError, Directed.Multiply(c.Bound(),
                Directed.Add(Abs(state.FullState[k]), state.FullStateBound[k], true), true), true);
        }
        estimate += constant;
        if (j == 1)
        {
            StationBendingLoads stationLoad = system.Preparation.Loads.Stations[i];
            estimate -= q == 3 ? stationLoad.Force : stationLoad.Moment;
        }
        double bound = Directed.Add(Directed.Add(estimate.Error, context.Functional(state,
            coefficients.Select(c => (c.Index, c.Coefficient.Value)).ToArray()), true), coefficientError, true);
        KernelFailureException.RequireFinite(estimate.Value);
        KernelFailureException.RequireFinite(bound);
        return (estimate.Value, bound);
    }

    /// <summary>The z spring law R = -k w_z+ of a spring station; the scaled stiffness is an exact power of two times k.</summary>
    internal static (double Value, double Bound) TranslationalSpringLaw(VerifiedCoupledState state, int station) =>
        SpringLaw(state, Components * station + (int)CoupledComponent.Wz, BendingPreparation.ScaleTranslationalStiffness(
            state.System.Stations[station].Springs.Translational, state.System.Preparation.EL, state.System.Preparation.EK));

    /// <summary>The rotational spring law C = -k_psi psiZ+ of a spring station.</summary>
    internal static (double Value, double Bound) RotationalSpringLaw(VerifiedCoupledState state, int station) =>
        SpringLaw(state, Components * station + (int)CoupledComponent.PsiZ, BendingPreparation.ScaleRotationalStiffness(
            state.System.Stations[station].Springs.Rotational, state.System.Preparation.EL, state.System.Preparation.EK));

    private static (double Value, double Bound) SpringLaw(VerifiedCoupledState state, int index, RoundCounted stiffness)
    {
        Bounded law = -(new Bounded(stiffness.Value) * new Bounded(state.FullState[index], state.FullStateBound[index]));
        KernelFailureException.RequireFinite(law.Value);
        KernelFailureException.RequireFinite(law.Error);
        return (law.Value, law.Error);
    }
}
