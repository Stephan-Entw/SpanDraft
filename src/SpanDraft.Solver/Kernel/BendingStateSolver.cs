using System.Collections.Immutable;
using static SpanDraft.Solver.Kernel.Binary64;

namespace SpanDraft.Solver.Kernel;

internal static class BendingStateSolver
{
    internal static VerifiedBendingState Solve(BendingSystem system) => Solve(system, out _);

    internal static VerifiedBendingState Solve(BendingSystem system, out BendingSolveContext? context)
    {
        context = null;
        int n = system.Dimension, full = system.ReducedColumns.Length;
        KernelFailureException.Require(n >= 0 && (long)n * n == system.A.Length &&
            system.K.Length == system.A.Length && system.B.Length == n && system.BB.Length == n &&
            system.FreeComponents.Length == n && full == (long)system.Stations.Length * 4);
        for (int i = 0; i < n; i++)
        {
            FreeBendingComponent c = system.FreeComponents[i];
            KernelFailureException.Require(c.StationIndex >= 0 && c.StationIndex < system.Stations.Length &&
                (uint)c.Component < 4 && system.ReducedColumns[4 * c.StationIndex + (int)c.Component] == i);
        }
        // A proved zero bending state needs no solve either; unlike an unloaded beam it still has reactions.
        if (system.IsUnloaded || system.Net?.IsZeroBending == true)
        {
            ImmutableArray<double> reducedZero = new double[n].ToImmutableArray();
            ImmutableArray<double> fullZero = new double[full].ToImmutableArray();
            return new(system, system.IsUnloaded, true, [], [], [], [], [], [], reducedZero, fullZero, 0,
                [], [], [], reducedZero, reducedZero, fullZero, fullZero, [], null, 0, 0, 0);
        }

        EquilibratedSystem scaled = EquilibratedSystem.Create(n, system.A, system.K, system.B, system.BB);
        var lu = new DenseLu(n, scaled.S);
        var (y, iterations) = Primary(scaled, lu);
        double[] x = UnscaleState(system, scaled.CS, y);
        var (residual, rounding, d) = ResidualAndD(scaled, y);
        double[] weights = Weights(system, x, scaled.CS);
        BendingVerification.Result verification = BendingVerification.Verify(scaled, lu, d, weights);
        var (bounds, scaleError) = UnscaleBounds(system, scaled.CS, y, x, verification.Proof.Bound);
        context = new(scaled, lu);

        return new(system, false, true, scaled.RS.ToImmutableArray(), scaled.CS.ToImmutableArray(),
            scaled.S.ToImmutableArray(), scaled.DS.ToImmutableArray(), scaled.SB.ToImmutableArray(),
            scaled.DSB.ToImmutableArray(), y.ToImmutableArray(), x.ToImmutableArray(), iterations,
            residual.ToImmutableArray(), rounding.ToImmutableArray(), d.ToImmutableArray(),
            verification.RawBound.ToImmutableArray(), verification.Proof.Bound.ToImmutableArray(),
            bounds.ToImmutableArray(), scaleError.ToImmutableArray(), verification.Proof.Mus,
            verification.Proof.Mu, verification.AdjointSolves, verification.AdjointIterations,
            verification.MaxAdjointIterations);
    }

    internal static (double[] Y, int Iterations) Primary(EquilibratedSystem scaled, DenseLu lu)
    {
        int n = scaled.Dimension;
        double[] y = lu.Solve(scaled.SB);
        FlushStored(y);
        double previous = double.PositiveInfinity;
        int iterations = 0;
        for (int step = 0; step < 5; step++)
        {
            double[] dy = lu.Solve(scaled.CandidateResidual(y, scaled.SB, transpose: false));
            for (int i = 0; i < n; i++)
                y[i] += dy[i];
            FlushStored(y);
            iterations++;
            double nd = 0, ny = 0;
            for (int i = 0; i < n; i++)
            {
                nd = Math.Max(nd, Abs(dy[i]));
                ny = Math.Max(ny, Abs(y[i]));
            }
            if (StopPrimary(nd, ny, previous))
                break;
            previous = nd;
        }
        foreach (double value in y)
            KernelFailureException.RequireFinite(value);
        return (y, iterations);
    }

    internal static bool StopPrimary(double nd, double ny, double previous) =>
        IsNaN(nd) || nd <= 2 * U * ny || nd > 0.5 * previous;

    internal static void FlushStored(double[] values)
    {
        for (int i = 0; i < values.Length; i++)
            if (MagnitudeBits(values[i]) < MagnitudeBits(Lambda))
                values[i] = 0;
    }

    internal static (double[] Residual, double[] Rounding, double[] D) ResidualAndD(EquilibratedSystem scaled, double[] y)
    {
        int n = scaled.Dimension;
        var residual = new double[n];
        var rounding = new double[n];
        var d = new double[n];
        for (int i = 0; i < n; i++)
        {
            int row = i;
            (residual[i], rounding[i]) = CertifiedResidual.Evaluate(scaled.SB[i],
                scaled.Rows[i].Select(j => (scaled.S[row * n + j], y[j])));
            double data = Directed.Add(BendingVerification.UpperDot(scaled.Rows[i].Select(j =>
                (scaled.DS[row * n + j], y[j]))), scaled.DSB[i], upper: true);
            d[i] = Directed.Add(Directed.Add(Abs(residual[i]), rounding[i], upper: true), data, upper: true);
            KernelFailureException.RequireFinite(d[i]);
        }
        return (residual, rounding, d);
    }

    internal static double[] UnscaleState(BendingSystem system, int[] cs, double[] y) =>
        UnscaleState(system.ReducedColumns.Length, FullIndices(system), cs, y);

    /// <summary>The full index 4 i + q of every reduced component of the scalar system.</summary>
    internal static int[] FullIndices(BendingSystem system) =>
        system.FreeComponents.Select(c => 4 * c.StationIndex + (int)c.Component).ToArray();

    /// <summary>
    /// Unscales the reduced state y by the column exponents into the full normalized state, for any state layout: reduced
    /// component i goes to the full index fullIndex[i]; prescribed components stay exact zeros.
    /// </summary>
    internal static double[] UnscaleState(int fullLength, IReadOnlyList<int> fullIndex, int[] cs, double[] y)
    {
        var x = new double[fullLength];
        for (int i = 0; i < fullIndex.Count; i++)
        {
            double value = ScaleByPowerOfTwo(y[i], cs[i]);
            if (!IsFinite(value))
                throw new NumericalRangeException("The unscaled normalized state is outside its range.");
            x[fullIndex[i]] = value;
        }
        return x;
    }

    internal static double[] Weights(BendingSystem system, double[] x, int[] cs)
    {
        var maxima = new double[4];
        // The final station has no right side; weights() uses only the stored right-side states.
        for (int station = 0; station < system.Stations.Length - 1; station++)
            for (int q = 0; q < 4; q++)
                maxima[q] = LargerMagnitude(maxima[q], x[4 * station + q]);
        double[] sq = QuantityScales(maxima[0], maxima[1], maxima[2], system.Excitation.Lower, system.LeastEI.Value);
        return ScaleWeights(system.FreeComponents.Select(c => sq[(int)c.Component]).ToArray(), cs);
    }

    /// <summary>The larger of a stored maximum magnitude and the magnitude of a value, compared by bits.</summary>
    internal static double LargerMagnitude(double maximum, double value)
    {
        double magnitude = Abs(value);
        return MagnitudeBits(magnitude) > MagnitudeBits(maximum) ? magnitude : maximum;
    }

    /// <summary>
    /// The positive weight scales [w, theta, m, v] of one bending direction from the largest stored right-side state
    /// magnitudes, the lower excitation bound and the least normalized stiffness. They are candidate data only: the
    /// contraction proof uses them as the positive floor 2^-200 w of its weight candidates and checks every candidate.
    /// </summary>
    internal static double[] QuantityScales(double w, double theta, double m, double excitationLower, double least)
    {
        double f = Math.Max(excitationLower, Lambda);
        double sm = Math.Max(m, f);
        double sv = Math.Max(sm, f);
        // The least stiffness bounds the rotation scale from above, as it does the largest curvature.
        double st = Math.Max(theta, sm / least);
        double sw = Math.Max(Math.Max(w, sm / least), st);
        return [sw, st, sm, sv];
    }

    /// <summary>The weight of every reduced component: its quantity scale in the equilibrated column units.</summary>
    internal static double[] ScaleWeights(IReadOnlyList<double> scales, int[] cs)
    {
        var d = new double[scales.Count];
        try
        {
            for (int i = 0; i < d.Length; i++)
                d[i] = ScaleByPowerOfTwo(scales[i], checked(-cs[i]));
        }
        catch (OverflowException)
        {
            throw new NumericalRangeException("The weight exponents exceed the integer range.");
        }
        return d;
    }

    internal static (double[] Bound, double[] ScaleError) UnscaleBounds(BendingSystem system, int[] cs,
        double[] y, double[] x, double[] stateBound) =>
        UnscaleBounds(FullIndices(system), cs, y, x, stateBound);

    /// <summary>
    /// Unscales the verified reduced bounds into full normalized bounds for any state layout, adding lambda where a nonzero
    /// reduced component lands at or below the normal boundary, and then flushes the stored full state.
    /// </summary>
    internal static (double[] Bound, double[] ScaleError) UnscaleBounds(IReadOnlyList<int> fullIndex, int[] cs,
        double[] y, double[] x, double[] stateBound)
    {
        var bound = new double[x.Length];
        var scaleError = new double[x.Length];
        for (int i = 0; i < fullIndex.Count; i++)
        {
            int k = fullIndex[i];
            double b = Directed.DirectedScale(stateBound[i], cs[i], upper: true);
            double loss = !IsZero(y[i]) && MagnitudeBits(x[k]) <= MagnitudeBits(Lambda) ? Lambda : 0;
            scaleError[k] = loss;
            bound[k] = IsZero(loss) ? b : Directed.Add(b, loss, upper: true);
            if (!IsFinite(bound[k]))
                throw new NumericalRangeException("The unscaled normalized state bound is outside its range.");
        }
        FlushStored(x);
        return (bound, scaleError);
    }
}
