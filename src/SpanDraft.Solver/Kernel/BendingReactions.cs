using System.Collections.Immutable;
using static SpanDraft.Solver.Kernel.Binary64;

namespace SpanDraft.Solver.Kernel;

internal sealed class BendingSolveContext(EquilibratedSystem scaled, DenseLu lu)
{
    internal EquilibratedSystem Scaled { get; } = scaled;
    internal DenseLu Lu { get; } = lu;
    internal int FunctionalSolves { get; private set; }
    internal int FunctionalIterations { get; private set; }

    internal double Functional(VerifiedBendingState state, IReadOnlyList<(int Index, double Coefficient)> coefficients)
    {
        if (!state.IsVerified)
            throw new KernelFailureException(KernelFailureCause.NotVerified, "The state has not been verified.");
        return Count(BendingFunctional.Evaluate(Scaled, Lu, state.D, state.VerifiedStateBound, state.StateScaleError,
            state.System.ReducedColumns, coefficients));
    }

    internal double Functional(VerifiedCoupledState state, IReadOnlyList<(int Index, double Coefficient)> coefficients)
    {
        KernelFailureException.Require(!state.IsUnloaded);
        return Count(BendingFunctional.Evaluate(Scaled, Lu, state.D, state.VerifiedStateBound, state.StateScaleError,
            state.System.ReducedColumns, coefficients));
    }

    private double Count((double Bound, int? Iterations) functional)
    {
        if (functional.Iterations is int iterations)
        {
            FunctionalSolves++;
            FunctionalIterations += iterations;
        }
        return functional.Bound;
    }
}

/// <summary>
/// The verified bound of the error of a linear functional c^T x of a verified state, for any state layout: the
/// back-scaling loss of the coefficients, one refined adjoint solve R^T c and its residual and data terms against the
/// already verified state bound. Shared by the scalar and the coupled reactions in the scalar order of operations.
/// </summary>
internal static class BendingFunctional
{
    /// <summary>The bound and the adjoint iterations, or null iterations when no adjoint was needed.</summary>
    internal static (double Bound, int? Iterations) Evaluate(EquilibratedSystem scaled, DenseLu lu, ImmutableArray<double> d,
        ImmutableArray<double> verifiedStateBound, ImmutableArray<double> stateScaleError, ImmutableArray<int> reducedColumns,
        IReadOnlyList<(int Index, double Coefficient)> coefficients)
    {
        var rhs = new double[scaled.Dimension];
        double scaling = 0;
        foreach (var (k, c) in coefficients)
        {
            KernelFailureException.RequireFinite(c);
            scaling = Directed.Add(scaling, Directed.Multiply(Abs(c), stateScaleError[k], true), true);
            int i = reducedColumns[k];
            if (i < 0) continue;
            rhs[i] = ScaleByPowerOfTwo(c, scaled.CS[i]);
            if (!IsZero(c) && MagnitudeBits(rhs[i]) <= MagnitudeBits(Lambda))
                scaling = Directed.Add(scaling, Directed.Multiply(Lambda, verifiedStateBound[i], true), true);
        }
        if (!rhs.All(IsFinite))
            throw new NumericalRangeException("The functional scaling is outside its range.");
        if (rhs.All(IsZero)) return (scaling, null);

        // The state contraction is already proved; only this adjoint's defect needs enclosing.
        BendingVerification.AdjointState adjoint = BendingVerification.Adjoint(scaled, lu, d.ToArray(), rhs);
        double[] bound = verifiedStateBound.ToArray();
        double result = BendingVerification.UpperDot(adjoint.Z, d.ToArray());
        result = Directed.Add(result, scaling, true);
        result = Directed.Add(result, BendingVerification.UpperDot(adjoint.ResidualBound, bound), true);
        result = Directed.Add(result, BendingVerification.UpperDot(adjoint.Z, BendingVerification.GS(scaled, bound)), true);
        KernelFailureException.RequireFinite(result);
        return (result, adjoint.Iterations);
    }
}

internal readonly record struct NormalizedReaction(double Position, RestrainedDirections Direction,
    double Value, double Bound)
{
    internal int Component => Direction == RestrainedDirections.W ? 3 : 2;
}
internal readonly record struct BendingReaction(double Position, RestrainedDirections Direction, VerifiedOutput Output);

internal static class BendingReactions
{
    internal static ImmutableArray<NormalizedReaction> Calculate(VerifiedBendingState state, BendingSolveContext? context)
    {
        BendingSystem system = state.System;
        var result = ImmutableArray.CreateBuilder<NormalizedReaction>();
        for (int i = 0; i < system.Stations.Length; i++)
            foreach (RestrainedDirections direction in new[] { RestrainedDirections.U, RestrainedDirections.W, RestrainedDirections.Theta })
            {
                MechanicalStation station = system.Stations[i];
                if (!station.Constrains(direction)) continue;
                if (state.IsUnloaded || direction == RestrainedDirections.U)
                {
                    result.Add(new(station.Position, direction, 0, 0));
                    continue;
                }
                // Proved by statics from the net loads: the reaction opposes the station load exactly.
                if (system.Net is { } net && (net.IsZeroBending ||
                    net.IsZeroShear && direction == RestrainedDirections.W ||
                    net.IsZeroMoment && direction == RestrainedDirections.Theta))
                {
                    StationBendingLoads load = system.Loads.Stations[i];
                    (double opposed, double error) = Opposed(direction == RestrainedDirections.W ? load.Force : load.Moment);
                    result.Add(new(station.Position, direction, opposed, error));
                    continue;
                }
                KernelFailureException.Require(context is not null);
                (double value, double bound) = Jump(state, context!, i, direction);
                if (direction == RestrainedDirections.W && station.ElasticW)
                    (value, bound) = Choose((value, bound), TranslationalSpringLaw(state, i));
                else if (direction == RestrainedDirections.Theta && station.ElasticTheta)
                    (value, bound) = Choose((value, bound), RotationalSpringLaw(state, i));
                result.Add(new(station.Position, direction, value, bound));
            }
        return result.ToImmutable();
    }

    /// <summary>The exact opposite of a station load, with an unsigned exact zero.</summary>
    internal static (double Value, double Bound) Opposed(Bounded load) =>
        (Binary64.IsZero(load.Value) ? 0 : Negate(load.Value), load.Error);

    /// <summary>The reaction as a jump of the shear force (W) or the bending moment (Theta), with its verified bound.</summary>
    internal static (double Value, double Bound) Jump(VerifiedBendingState state, BendingSolveContext context, int i,
        RestrainedDirections direction)
    {
        BendingSystem system = state.System;
        int q = direction == RestrainedDirections.W ? 3 : 2;
        double sign = q == 3 ? 1 : -1;
        var coefficients = new List<(int Index, RoundCounted Coefficient)>();
        if (i < system.Stations.Length - 1)
            coefficients.Add((4 * i + q, new(sign)));
        Bounded constant = default;
        if (i > 0)
        {
            int previous = 4 * (i - 1);
            coefficients.Add((previous + q, new(-sign)));
            if (q == 2)
            {
                RoundCounted a = RoundCounted.Distance(system.Stations[i].Position,
                    system.Stations[i - 1].Position, system.EL);
                coefficients.Add((previous + 3, sign == 1 ? -a : a));
            }
            constant = LoadTerm(system.Loads.Segments[i - 1].Integral(system.Stations[i].Position, 4 - q), q);
        }
        Bounded estimate = default;
        double coefficientError = 0;
        foreach (var (k, c) in coefficients)
        {
            estimate += new Bounded(c.Value) * new Bounded(state.FullState[k]);
            coefficientError = Directed.Add(coefficientError, Directed.Multiply(c.Bound(),
                Directed.Add(Abs(state.FullState[k]), state.FullStateBound[k], true), true), true);
        }
        StationBendingLoads stationLoad = system.Loads.Stations[i];
        estimate = estimate + constant - (q == 3 ? stationLoad.Force : stationLoad.Moment);
        double bound = Directed.Add(Directed.Add(estimate.Error, context.Functional(state,
            coefficients.Select(c => (c.Index, c.Coefficient.Value)).ToArray()), true), coefficientError, true);
        KernelFailureException.RequireFinite(estimate.Value);
        KernelFailureException.RequireFinite(bound);
        return (estimate.Value, bound);
    }

    /// <summary>
    /// The load term of a jump: -P1 for a force (quantity 3) and +P2 for a moment (quantity 2), shared by the scalar and
    /// the coupled path. The sign is applied to the stored bits (B4-F2): the former product -sign * P read a subnormal
    /// integral as zero under DAZ or flushed it under FTZ. The construction new Bounded(value, Error) is kept, so the
    /// magnitude is that of the signed value; in gradual mode the result is bit identical to the former product.
    /// </summary>
    internal static Bounded LoadTerm(Bounded load, int quantity) =>
        new(quantity == 3 ? Negate(load.Value) : load.Value, load.Error);

    /// <summary>
    /// The transverse spring law R = -k·w+ of a spring station. The stiffness is an exact power-of-two scaling and the
    /// state bound already includes the unscaling, so only the product's own rounding is added.
    /// </summary>
    internal static (double Value, double Bound) TranslationalSpringLaw(VerifiedBendingState state, int station) =>
        SpringLaw(state, 4 * station, BendingPreparation.ScaleTranslationalStiffness(
            state.System.Stations[station].Springs.Translational, state.System.EL, state.System.EEI));

    /// <summary>The rotational spring law C = -k_theta·theta+ of a spring station, evaluated like the transverse law.</summary>
    internal static (double Value, double Bound) RotationalSpringLaw(VerifiedBendingState state, int station) =>
        SpringLaw(state, 4 * station + 1, BendingPreparation.ScaleRotationalStiffness(
            state.System.Stations[station].Springs.Rotational, state.System.EL, state.System.EEI));

    private static (double Value, double Bound) SpringLaw(VerifiedBendingState state, int index, RoundCounted stiffness)
    {
        Bounded law = -(new Bounded(stiffness.Value) * new Bounded(state.FullState[index], state.FullStateBound[index]));
        KernelFailureException.RequireFinite(law.Value);
        KernelFailureException.RequireFinite(law.Error);
        return (law.Value, law.Error);
    }

    /// <summary>
    /// A spring reaction has two exact evaluations, the jump and the spring law. Both are enclosed by their own verified
    /// bound, and their difference is the residual of the spring row, so it cannot exceed the sum of the bounds.
    /// The value with the smaller bound is delivered, the jump on equality.
    /// </summary>
    internal static (double Value, double Bound) Choose((double Value, double Bound) jump, (double Value, double Bound) law)
    {
        double difference = Math.Max(Directed.Subtract(jump.Value, law.Value, upper: true),
            Directed.Subtract(law.Value, jump.Value, upper: true));
        if (!(difference <= Directed.Add(jump.Bound, law.Bound, upper: true)))
            throw new KernelFailureException(KernelFailureCause.InternalInconsistency,
                "The spring reaction from the jump and from the spring law are inconsistent.");
        return law.Bound < jump.Bound ? law : jump;
    }
}
