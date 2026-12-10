using System.Collections.Immutable;

namespace SpanDraft.Solver.Kernel;

/// <summary>
/// The verified state of the reduced coupled system: the candidate in equilibrated (<see cref="Y"/>) and full normalized
/// units (<see cref="FullState"/>, index 8 i + c in the component order of <see cref="CoupledComponent"/>) with the
/// componentwise bounds of the contraction proof. Prescribed components are exact zeros with bound zero.
/// </summary>
internal sealed record VerifiedCoupledState(CoupledSystem System, bool IsUnloaded, ImmutableArray<int> RS,
    ImmutableArray<int> CS, ImmutableArray<double> Y, ImmutableArray<double> FullState, int PrimaryIterations,
    ImmutableArray<double> Residual, ImmutableArray<double> ResidualRoundingBound, ImmutableArray<double> D,
    ImmutableArray<double> Weights, ImmutableArray<double> RawBound, ImmutableArray<double> VerifiedStateBound,
    ImmutableArray<double> FullStateBound, ImmutableArray<double> StateScaleError, ImmutableArray<double> TestedMus,
    double? SelectedMu, int AdjointSolves, int AdjointIterations, int MaxAdjointIterations)
{
    internal double State(int station, CoupledComponent component) =>
        FullState[CoupledSystem.Components * station + (int)component];

    internal double Bound(int station, CoupledComponent component) =>
        FullStateBound[CoupledSystem.Components * station + (int)component];
}

/// <summary>
/// The verified solution of the reduced coupled system (docs/NUMERICS.md#reduced-system-and-verified-solution). It reuses the
/// dimension-independent proof of the scalar solver unchanged: Ruiz equilibration, GEPP, primary refinement, the
/// certified residual with the matrix and RHS data terms, adjoint refinement and the directed contraction proof, then the
/// generic unscaling with back-scaling loss. The only coupled parts are the state layout and the contraction weights,
/// which follow the scalar formula per direction with the least normalized principal stiffness of all sections.
/// Failures keep the scalar causes: a zero pivot and a missing contraction are <see cref="KernelFailureCause.ZeroPivot"/>
/// and <see cref="KernelFailureCause.NotVerified"/>, a range failure is a <see cref="NumericalRangeException"/>. There is
/// no partial result and no fallback.
/// </summary>
internal static class CoupledStateSolver
{
    internal static VerifiedCoupledState Solve(CoupledSystem system) => Solve(system, out _);

    internal static VerifiedCoupledState Solve(CoupledSystem system, out BendingSolveContext? context)
    {
        context = null;
        int n = system.Dimension, full = system.ReducedColumns.Length;
        KernelFailureException.Require(n >= 0 && (long)n * n == system.A.Length &&
            system.K.Length == system.A.Length && system.B.Length == n && system.BB.Length == n &&
            system.FreeComponents.Length == n && system.Equations.Length == n &&
            full == (long)system.Stations.Length * CoupledSystem.Components);
        int[] fullIndex = FullIndices(system);
        for (int i = 0; i < n; i++)
        {
            FreeCoupledComponent c = system.FreeComponents[i];
            KernelFailureException.Require(c.StationIndex >= 0 && c.StationIndex < system.Stations.Length &&
                (uint)c.Component < CoupledSystem.Components && system.ReducedColumns[fullIndex[i]] == i);
        }
        // A proved zero bending state needs no solve either; unlike an unloaded beam it still has reactions.
        if (system.Preparation.IsUnloaded || system.Preparation.Scaling.Loads.IsZeroBending)
        {
            ImmutableArray<double> reducedZero = new double[n].ToImmutableArray();
            ImmutableArray<double> fullZero = new double[full].ToImmutableArray();
            return new(system, system.Preparation.IsUnloaded, [], [], reducedZero, fullZero, 0, [], [], [], [], reducedZero, reducedZero,
                fullZero, fullZero, [], null, 0, 0, 0);
        }

        EquilibratedSystem scaled = EquilibratedSystem.Create(n, system.A, system.K, system.B, system.BB);
        var lu = new DenseLu(n, scaled.S);
        var (y, iterations) = BendingStateSolver.Primary(scaled, lu);
        double[] x = BendingStateSolver.UnscaleState(full, fullIndex, scaled.CS, y);
        var (residual, rounding, d) = BendingStateSolver.ResidualAndD(scaled, y);
        double[] weights = Weights(system, x, scaled.CS);
        BendingVerification.Result verification = BendingVerification.Verify(scaled, lu, d, weights);
        var (bounds, scaleError) = BendingStateSolver.UnscaleBounds(fullIndex, scaled.CS, y, x, verification.Proof.Bound);
        context = new(scaled, lu);

        return new(system, false, scaled.RS.ToImmutableArray(), scaled.CS.ToImmutableArray(), y.ToImmutableArray(),
            x.ToImmutableArray(), iterations, residual.ToImmutableArray(), rounding.ToImmutableArray(),
            d.ToImmutableArray(), weights.ToImmutableArray(), verification.RawBound.ToImmutableArray(),
            verification.Proof.Bound.ToImmutableArray(), bounds.ToImmutableArray(), scaleError.ToImmutableArray(),
            verification.Proof.Mus, verification.Proof.Mu, verification.AdjointSolves, verification.AdjointIterations,
            verification.MaxAdjointIterations);
    }

    /// <summary>The full index 8 i + c of every reduced component.</summary>
    internal static int[] FullIndices(CoupledSystem system) =>
        system.FreeComponents.Select(c => CoupledSystem.Components * c.StationIndex + (int)c.Component).ToArray();

    /// <summary>
    /// The contraction weights (DEV-96 plan, section 3, decision D8): the scalar quantity scales of each direction j from
    /// the largest stored right-side state magnitudes of that direction, the lower excitation bound and the least
    /// normalized principal stiffness, scaled into the equilibrated column units. Candidate data only: the proof checks
    /// every weight candidate (positive normal, finite M v, mu &lt; 1), so a weight can cost acceptance, never soundness.
    /// </summary>
    internal static double[] Weights(CoupledSystem system, double[] x, int[] cs)
    {
        var maxima = new double[4, 2];
        // The final station has no right side; only the stored right-side states enter.
        for (int station = 0; station < system.Stations.Length - 1; station++)
            for (int q = 0; q < 4; q++)
                for (int j = 0; j < 2; j++)
                    maxima[q, j] = BendingStateSolver.LargerMagnitude(maxima[q, j],
                        x[CoupledSystem.Components * station + CoupledSystem.Component(q, j)]);
        double lower = system.Preparation.Scaling.Excitation.Lower;
        double least = system.Preparation.LeastStiffness;
        double[][] scales = [.. Enumerable.Range(0, 2).Select(j =>
            BendingStateSolver.QuantityScales(maxima[0, j], maxima[1, j], maxima[2, j], lower, least))];
        return BendingStateSolver.ScaleWeights(system.FreeComponents.Select(c =>
            scales[(int)c.Component % 2][(int)c.Component / 2]).ToArray(), cs);
    }
}
