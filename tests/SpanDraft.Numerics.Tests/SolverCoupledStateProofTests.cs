using System.Collections.Immutable;
using SpanDraft.Solver.Kernel;
using SpanDraft.Tests.SolverReference;
using Xunit;
using static SpanDraft.Tests.SolverReference.ExactRational;

namespace SpanDraft.Tests;

/// <summary>
/// The verified state of the reduced coupled system (DEV-96 block 3): every stated inequality of the reused scalar proof
/// is checked against the exact equilibrated system of the independent reference R2 (C8 residual, C9 adjoints and
/// contraction, C10 state), failures keep their causes without a result (C12), and the negative-control witnesses of
/// M14c (data term of d) and M15 (contraction bypass) are pinned.
/// </summary>
public sealed class SolverCoupledStateProofTests
{
    private static InstalledSection Section(double start, double end, double i1, double i2, double dy, double dz) =>
        new(start, end, 1, i1, i2, dy, dz);

    /// <summary>The positive state fixtures: all block 2 system fixtures, C13a/b and the oblique cantilevers K4/K8.</summary>
    internal static readonly Dictionary<string, Func<InstalledTestCase>> Fixtures = new(SolverCoupledSystemTests.Fixtures)
    {
        ["C13a fixed-fixed, two oblique sections, rho 10^4"] = () => new InstalledTestCase(1,
                Section(0, 0.5, 1e4, 1, 0.6, 0.8), Section(0.5, 1, 2e4, 2, 0.8, -0.6))
            .Fixed(0).Fixed(1).Line(0, 1, -1),
        ["C13b fixed-fixed, two oblique sections, rho 10^5"] = () => new InstalledTestCase(1,
                Section(0, 0.5, 1e5, 1, 0.6, 0.8), Section(0.5, 1, 2e5, 2, 0.8, -0.6))
            .Fixed(0).Fixed(1).Line(0, 1, -1),
        ["K4 oblique cantilever, rho 10^4"] = () => InstalledTestCase.Uniform(1, 1, 1e4, 1, 0.8, 0.6).Fixed(0).Force(1, -1),
        ["K8 oblique cantilever, rho 10^8"] = () => InstalledTestCase.Uniform(1, 1, 1e8, 1, 0.8, 0.6).Fixed(0).Force(1, -1)
    };

    public static TheoryData<string> Cases => new(Fixtures.Keys);

    internal static InstalledTestCase C14() => InstalledTestCase.Uniform(1, 1, 1e8, 1, 0.6, 0.8).Fixed(0).Fixed(1).Line(0, 1, -1);

    [Theory]
    [MemberData(nameof(Cases))]
    public void StateProofEnclosesTheExactReducedSolution(string name)
    {
        // C8 and C10, and the C9 preconditions on the weights and mu.
        InstalledTestCase test = Fixtures[name]();
        CoupledSystem system = CoupledSetup.Build(test.Snapshot());
        VerifiedCoupledState state = CoupledStateSolver.Solve(system);
        var exact = new ExactSystem(test, system, state.RS, state.CS);
        int n = system.Dimension;
        Assert.False(state.IsUnloaded);
        Assert.Equal(n, state.Y.Length);
        Assert.Equal(CoupledSystem.Components * system.Stations.Length, state.FullState.Length);
        Assert.True(state.SelectedMu is < 1 and >= 0, $"{name}: mu {state.SelectedMu}");
        Assert.All(state.Weights, w => Assert.True(Binary64.IsPositive(w) && Binary64.IsNormal(w), $"{name}: weight {w:R}"));

        // C8: d >= |b* - A* y| exactly, in equilibrated units.
        for (int r = 0; r < n; r++)
            Assert.True(exact.Residual(r, state.Y).CompareTo(SolverExactNumber.From(state.D[r])) <= 0,
                $"{name}: d[{r}] = {state.D[r]:R} misses the exact residual.");

        // C10: the exact reduced and full solution lie in the reported bounds; prescribed components are exact zeros.
        double worst = 0;
        for (int i = 0; i < n; i++)
        {
            SolverExactNumber error = (exact.Y[i] - SolverExactNumber.From(state.Y[i])).Abs();
            Assert.True(error.CompareTo(SolverExactNumber.From(state.VerifiedStateBound[i])) <= 0, $"{name}: reduced {i}.");
        }
        for (int k = 0; k < state.FullState.Length; k++)
        {
            int column = system.ReducedColumns[k];
            if (column < 0)
            {
                Assert.True(Binary64.IsZero(state.FullState[k]) && Binary64.IsZero(state.FullStateBound[k]),
                    $"{name}: prescribed component {k} must be an exact zero.");
                Assert.True(IsZero(exact.FullState[k]), $"{name}: the exact prescribed component {k} is zero.");
                continue;
            }
            SolverExactNumber error = (exact.FullState[k] - SolverExactNumber.From(state.FullState[k])).Abs();
            Assert.True(error.CompareTo(SolverExactNumber.From(state.FullStateBound[k])) <= 0,
                $"{name}: component {k % 8} at station {k / 8}: {state.FullState[k]:R} ± {state.FullStateBound[k]:R} " +
                $"misses {ToDouble(exact.FullState[k]):R}.");
            if (!IsZero(exact.FullState[k]))
                worst = Math.Max(worst, state.FullStateBound[k] / Math.Abs(ToDouble(exact.FullState[k])));
        }
        TestContext.Current.TestOutputHelper?.WriteLine(
            $"{name}: n {n}, mu {state.SelectedMu:R}, tested {string.Join(", ", state.TestedMus)}, " +
            $"max bound/|x*| over nonzero x* {worst:E2}, adjoints {state.AdjointSolves}/{state.AdjointIterations}/{state.MaxAdjointIterations}");
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void AdjointsAndContractionEncloseTheExactValues(string name)
    {
        // C9: with the adjoint rows z_i of R, raw_i >= sum |z_ik| d_k, the exact |I - R A*| v <= M v, M v <= mu v with v
        // positive normal and mu < 1, and the bound >= raw + M v / (1 - mu), all decided exactly.
        InstalledTestCase test = Fixtures[name]();
        CoupledSystem system = CoupledSetup.Build(test.Snapshot());
        VerifiedCoupledState state = CoupledStateSolver.Solve(system, out BendingSolveContext? context);
        Assert.NotNull(context);
        var exact = new ExactSystem(test, system, state.RS, state.CS);
        int n = system.Dimension;
        double[] d = [.. state.D];
        var z = new double[n][];
        var sb = new double[n][];
        for (int i = 0; i < n; i++)
        {
            BendingVerification.AdjointState adjoint = BendingVerification.Adjoint(context.Scaled, context.Lu, d, i);
            (z[i], sb[i]) = (adjoint.Z, adjoint.ResidualBound);
        }
        double[] raw = [.. state.RawBound];
        BendingVerification.Contraction proof = BendingVerification.VerifyContraction(context.Scaled, z, sb, raw, [.. state.Weights]);
        Assert.Equal(state.VerifiedStateBound, proof.Bound);
        Assert.Equal(state.SelectedMu, (double?)proof.Mu);
        SolverExactNumber mu = SolverExactNumber.From(proof.Mu);
        Assert.True(mu.CompareTo(One) < 0);
        SolverExactNumber[] v = [.. proof.V.Select(value =>
        {
            Assert.True(Binary64.IsPositive(value) && Binary64.IsNormal(value));
            return SolverExactNumber.From(value);
        })];
        // B3-F1: the selected candidate dominates the raw bound componentwise, exactly. Without v >= RawBound the bound
        // raw + M v / (1 - mu) is not valid (RawBoundBelowTheCandidateWouldInvalidateTheBound).
        for (int i = 0; i < n; i++)
            Assert.True(SolverExactNumber.From(raw[i]).CompareTo(v[i]) <= 0, $"{name}: RawBound {i} exceeds v.");
        for (int i = 0; i < n; i++)
        {
            SolverExactNumber rawExact = Zero;
            for (int k = 0; k < n; k++)
                rawExact = Reduced(rawExact + SolverExactNumber.From(z[i][k]).Abs() * SolverExactNumber.From(d[k]));
            Assert.True(rawExact.CompareTo(SolverExactNumber.From(raw[i])) <= 0, $"{name}: raw bound {i}.");

            SolverExactNumber mv = Zero;
            for (int j = 0; j < n; j++)
            {
                SolverExactNumber entry = i == j ? One : Zero;
                for (int k = 0; k < n; k++)
                    if (z[i][k] != 0 && !IsZero(exact.A[k, j]))
                        entry = Reduced(entry - SolverExactNumber.From(z[i][k]) * exact.A[k, j]);
                mv = Reduced(mv + entry.Abs() * v[j]);
            }
            SolverExactNumber mvStored = SolverExactNumber.From(proof.MV[i]);
            Assert.True(mv.CompareTo(mvStored) <= 0, $"{name}: |I - R A*| v exceeds M v in row {i}.");
            Assert.True(mvStored.CompareTo(mu * v[i]) <= 0, $"{name}: M v <= mu v fails in row {i}.");
            SolverExactNumber bound = SolverExactNumber.From(raw[i]) + mvStored / (One - mu);
            Assert.True(bound.CompareTo(SolverExactNumber.From(proof.Bound[i])) <= 0, $"{name}: directed bound {i}.");
        }
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void ProofTermsEncloseTheirExactValuesIndividually(string name)
    {
        // B3-F2: every term of the proof is checked on its own against its exact value, so a composite bound cannot hide
        // a wrong term. Stored S, SB are the equilibrated system; S*, SB* the exact one of R2.
        InstalledTestCase test = Fixtures[name]();
        CoupledSystem system = CoupledSetup.Build(test.Snapshot());
        VerifiedCoupledState state = CoupledStateSolver.Solve(system, out BendingSolveContext? context);
        Assert.NotNull(context);
        EquilibratedSystem scaled = context.Scaled;
        var exact = new ExactSystem(test, system, state.RS, state.CS);
        int n = system.Dimension;
        double[] y = [.. state.Y], d = [.. state.D];
        for (int i = 0; i < n; i++)
        {
            // Primary residual: |(SB - S y)_exact - residual| <= rounding bound.
            SolverExactNumber stored = SolverExactNumber.From(scaled.SB[i]);
            for (int j = 0; j < n; j++)
                if (!Binary64.IsZero(scaled.S[i * n + j]) && !Binary64.IsZero(y[j]))
                    stored = Reduced(stored - SolverExactNumber.From(scaled.S[i * n + j]) * SolverExactNumber.From(y[j]));
            Assert.True((stored - SolverExactNumber.From(state.Residual[i])).Abs()
                .CompareTo(SolverExactNumber.From(state.ResidualRoundingBound[i])) <= 0, $"{name}: residual rounding {i}.");

            // Matrix data term: sum_j |S*_ij - S_ij| |y_j| <= UpperDot(DS_i, |y|); RHS data term: |SB*_i - SB_i| <= DSB_i.
            SolverExactNumber matrixError = Zero;
            for (int j = 0; j < n; j++)
                if (!Binary64.IsZero(y[j]))
                    matrixError = Reduced(matrixError + (exact.A[i, j] - SolverExactNumber.From(scaled.S[i * n + j])).Abs() *
                        SolverExactNumber.From(y[j]).Abs());
            double matrixTerm = BendingVerification.UpperDot(scaled.Rows[i].Select(j => (scaled.DS[i * n + j], y[j])));
            Assert.True(matrixError.CompareTo(SolverExactNumber.From(matrixTerm)) <= 0, $"{name}: matrix data term {i}.");
            Assert.True((exact.B[i] - SolverExactNumber.From(scaled.SB[i])).Abs()
                .CompareTo(SolverExactNumber.From(scaled.DSB[i])) <= 0, $"{name}: RHS data term {i}.");

            // d is at least the exact sum of its terms.
            SolverExactNumber sum = SolverExactNumber.From(Binary64.Abs(state.Residual[i])) +
                SolverExactNumber.From(state.ResidualRoundingBound[i]) + SolverExactNumber.From(matrixTerm) +
                SolverExactNumber.From(scaled.DSB[i]);
            Assert.True(sum.CompareTo(SolverExactNumber.From(d[i])) <= 0, $"{name}: d {i} below its terms.");
        }

        // Adjoint residuals: for each column j, |(e_i - S^T z_i)_j exact - r| <= dr and ResidualBound = up(|r| + dr).
        var z = new double[n][];
        var sb = new double[n][];
        for (int i = 0; i < n; i++)
        {
            BendingVerification.AdjointState adjoint = BendingVerification.Adjoint(scaled, context.Lu, d, i);
            (z[i], sb[i]) = (adjoint.Z, adjoint.ResidualBound);
            for (int j = 0; j < n; j++)
            {
                int column = j, row = i;
                var (r, dr) = CertifiedResidual.Evaluate(i == j ? 1 : 0,
                    scaled.Columns[j].Select(k => (scaled.S[k * n + column], z[row][k])));
                Assert.Equal(Directed.Add(Binary64.Abs(r), dr, upper: true), sb[i][j]);
                SolverExactNumber residual = i == j ? One : Zero;
                for (int k = 0; k < n; k++)
                    if (!Binary64.IsZero(scaled.S[k * n + j]) && !Binary64.IsZero(z[i][k]))
                        residual = Reduced(residual - SolverExactNumber.From(scaled.S[k * n + j]) * SolverExactNumber.From(z[i][k]));
                Assert.True((residual - SolverExactNumber.From(r)).Abs().CompareTo(SolverExactNumber.From(dr)) <= 0,
                    $"{name}: adjoint {i} residual rounding in column {j}.");
            }
        }

        // Contraction terms for the selected candidate: |S* - S| v <= GS(v) and |I - Z S| v <= sb v, row by row.
        BendingVerification.Contraction proof = BendingVerification.VerifyContraction(scaled, z, sb, [.. state.RawBound],
            [.. state.Weights]);
        double[] gs = BendingVerification.GS(scaled, proof.V);
        for (int k = 0; k < n; k++)
        {
            SolverExactNumber dataError = Zero;
            for (int j = 0; j < n; j++)
                dataError = Reduced(dataError + (exact.A[k, j] - SolverExactNumber.From(scaled.S[k * n + j])).Abs() *
                    SolverExactNumber.From(proof.V[j]));
            Assert.True(dataError.CompareTo(SolverExactNumber.From(gs[k])) <= 0, $"{name}: matrix data term of M, row {k}.");
        }
        for (int i = 0; i < n; i++)
        {
            SolverExactNumber adjointPart = Zero;
            for (int j = 0; j < n; j++)
            {
                SolverExactNumber entry = i == j ? One : Zero;
                for (int k = 0; k < n; k++)
                    if (!Binary64.IsZero(scaled.S[k * n + j]) && !Binary64.IsZero(z[i][k]))
                        entry = Reduced(entry - SolverExactNumber.From(z[i][k]) * SolverExactNumber.From(scaled.S[k * n + j]));
                adjointPart = Reduced(adjointPart + entry.Abs() * SolverExactNumber.From(proof.V[j]));
            }
            Assert.True(adjointPart.CompareTo(SolverExactNumber.From(BendingVerification.UpperDot(sb[i], proof.V))) <= 0,
                $"{name}: adjoint residual term of M, row {i}.");
        }
    }

    [Fact]
    public void RawBoundBelowTheCandidateWouldInvalidateTheBound()
    {
        // B3-F1 negative control: the exact scalar system 1 x = 2 with candidate x = 0 and the approximate inverse R = 1/2
        // has M = |1 - R| = 1/2 and raw = |R| |2 - 0| = 1; the exact error is 2. A candidate v >= raw gives the valid
        // bound raw + M v / (1 - mu) = 2. A candidate below raw still satisfies M v <= mu v with mu = 1/2 < 1, but its
        // bound 1 + 2^-10 misses the exact error: the precondition v >= RawBound carries the proof.
        var scaled = new EquilibratedSystem(1, [0], [0], [1], [0], [2], [0]);
        double[][] z = [[0.5]], sb = [[0.5]];
        double raw = BendingVerification.UpperDot([0.5], [2]);
        Assert.True(raw >= 1 && raw < 1.001, "the directed raw bound is 1 up to outward rounding");
        SolverExactNumber exactError = SolverExactNumber.Integer(2);
        BendingVerification.Contraction proof = BendingVerification.VerifyContraction(scaled, z, sb, [raw], [1]);
        Assert.True(SolverExactNumber.From(raw).CompareTo(SolverExactNumber.From(proof.V[0])) <= 0);
        Assert.True(exactError.CompareTo(SolverExactNumber.From(proof.Bound[0])) <= 0, "the verified bound is valid");

        double small = Math.ScaleB(1, -10);
        double mv = BendingVerification.MV(scaled, z, sb, [small])[0];
        double mu = Directed.Divide(mv, small, upper: true);
        Assert.True(mu < 1, "M v <= mu v holds with mu below one");
        double mutant = Directed.Add(raw, Directed.Divide(mv, Directed.Subtract(1, mu, upper: false), upper: true), upper: true);
        Assert.True(mutant < 1.01, $"bound {mutant:R}");
        Assert.True(exactError.CompareTo(SolverExactNumber.From(mutant)) > 0, "without v >= raw the bound is invalid");
    }

    [Fact]
    public void UnloadedBeamHasTheExactZeroState()
    {
        InstalledTestCase test = InstalledTestCase.Uniform(1, 1, 100, 1, 0.6, 0.8).Fixed(0).Roller(1);
        CoupledSystem system = CoupledSetup.Build(test.Snapshot());
        VerifiedCoupledState state = CoupledStateSolver.Solve(system, out BendingSolveContext? context);
        Assert.True(state.IsUnloaded);
        Assert.Null(context);
        Assert.All(state.FullState, x => Assert.Equal(0UL, BitConverter.DoubleToUInt64Bits(x)));
        Assert.All(state.FullStateBound, x => Assert.Equal(0UL, BitConverter.DoubleToUInt64Bits(x)));
        Assert.Equal(system.Dimension, state.Y.Length);
    }

    [Fact]
    public void C14EitherFailsTheContractionOrEnclosesTheExactState()
    {
        // C14 (verification, section C): stable, in range and with the exact initial resultants [Mz, My, Vy, Vz] =
        // [0, -1/12, 0, 1/2]. The state proof either fails the contraction (NotVerified, a contractual IllConditionedSystem)
        // or encloses the exact state; the final IllConditionedSystem is decided in block 4.
        InstalledTestCase test = C14();
        CoupledReferenceModel model = test.Reference();
        SolverExactNumber[,] states = CoupledReducedTransferReference.Create(model).Solve();
        SolverExactNumber[] resultants = [states[0, 4], states[0, 5], states[0, 6], states[0, 7]];
        SolverExactNumber[] expected = [Zero, R(-1, 12), Zero, R(1, 2)];
        Assert.True(resultants.Zip(expected).All(p => Same(p.First, p.Second)),
            $"C14 initial resultants {string.Join(", ", resultants.Select(Format))}");
        CoupledField start = model.Oracle().Solve().FieldAt(Zero);
        Assert.True(Same(start.M.Z, R(-1, 12)) && Same(start.V.Z, R(1, 2)) && IsZero(start.M.Y) && IsZero(start.V.Y));

        StationModel stations = test.Snapshot().Stations();
        Assert.True(InstalledStability.Check(stations).IsStable);
        CoupledSystem system = CoupledSetup.Build(test.Snapshot());
        string phase;
        try
        {
            VerifiedCoupledState state = CoupledStateSolver.Solve(system);
            var exact = new ExactSystem(test, system, state.RS, state.CS);
            for (int k = 0; k < state.FullState.Length; k++)
                Assert.True((exact.FullState[k] - SolverExactNumber.From(state.FullState[k])).Abs()
                    .CompareTo(SolverExactNumber.From(state.FullStateBound[k])) <= 0, $"C14 component {k}.");
            phase = $"contraction proved, mu {state.SelectedMu:R}; the output gate decides in block 4";
        }
        catch (KernelFailureException failure)
        {
            Assert.Equal(KernelFailureCause.NotVerified, failure.Cause);
            phase = $"contraction failed (NotVerified), tested mu {string.Join(", ", failure.TestedMus)}";
        }
        TestContext.Current.TestOutputHelper?.WriteLine($"C14: {phase}");
    }

    [Fact]
    public void ResidualDataTermCoversWhatTheRoundingTermsMiss()
    {
        // M14c: d without Delta A |y| (mutant) must miss the exact residual somewhere. The oblique fixed-fixed beam with
        // rho = 10^6 is tried first (DEV-96 plan, M14c): its d encloses the exact residual, but the per-product rounding
        // bound of the certified residual alone already covers the count-1 data errors there (no row is missed). As the
        // plan provides, the synthetic 2x2 witness below pins the decision of the data term.
        InstalledTestCase test = InstalledTestCase.Uniform(1, 1, 1e6, 1, 0.6, 0.8).Fixed(0).Fixed(1).Line(0, 1, -1);
        CoupledSystem system = CoupledSetup.Build(test.Snapshot());
        EquilibratedSystem scaled = EquilibratedSystem.Create(system.Dimension, system.A, system.K, system.B, system.BB);
        var lu = new DenseLu(system.Dimension, scaled.S);
        var (y, _) = BendingStateSolver.Primary(scaled, lu);
        var (residual, rounding, d) = BendingStateSolver.ResidualAndD(scaled, y);
        var exact = new ExactSystem(test, system, [.. scaled.RS], [.. scaled.CS]);
        int missed = 0;
        for (int r = 0; r < system.Dimension; r++)
        {
            SolverExactNumber actual = exact.Residual(r, y);
            Assert.True(actual.CompareTo(SolverExactNumber.From(d[r])) <= 0, $"d[{r}] misses the exact residual.");
            double mutant = Directed.Add(Directed.Add(Binary64.Abs(residual[r]), rounding[r], upper: true), scaled.DSB[r],
                upper: true);
            if (actual.CompareTo(SolverExactNumber.From(mutant)) > 0)
                missed++;
        }
        TestContext.Current.TestOutputHelper?.WriteLine($"rho 10^6 fixed-fixed: rows missed without Delta A |y|: {missed}");

        // Synthetic witness: S = [[1, 1], [0, 1]] with 2^20 roundings on S_01, so the exact entry may be 1 + 2^-34;
        // y = [0, 1] makes the stored residual and its rounding exact zeros up to the per-product rounding bound, while
        // the exact residual of A* = [[1, 1 + 2^-34], [0, 1]] is 2^-34 in row 0.
        double[] a = [1, 1, 0, 1];
        long[] k = [0, 1L << 20, 0, 0];
        EquilibratedSystem witness = EquilibratedSystem.Create(2, a, k, [1, 1], [0, 0]);
        Assert.Equal([0, 0], witness.RS);
        Assert.Equal([0, 0], witness.CS);
        SolverExactNumber exactEntry = One + SolverExactNumber.PowerOfTwo(-34);
        Assert.True((exactEntry - One).CompareTo(SolverExactNumber.From(witness.DS[1])) <= 0, "A* lies in the data box");
        double[] candidate = [0, 1];
        var (r0, round0, d0) = BendingStateSolver.ResidualAndD(witness, candidate);
        SolverExactNumber exactResidual = (One - exactEntry * One).Abs();
        Assert.True(exactResidual.CompareTo(SolverExactNumber.From(d0[0])) <= 0, "d encloses the exact residual");
        double withoutData = Directed.Add(Binary64.Abs(r0[0]), round0[0], upper: true);
        Assert.True(exactResidual.CompareTo(SolverExactNumber.From(withoutData)) > 0,
            $"without Delta A |y| the bound {withoutData:R} misses the exact residual");
    }

    [Fact]
    public void ForcedBadInverseIsNotVerifiedAndItsRawBoundWouldMissTheExactError()
    {
        // M15: R = 0 gives M >= I and raw = 0. The contraction must fail; a bypass would report the zero raw bound, which
        // misses the exact error of the rounded candidate.
        InstalledTestCase test = Fixtures["C13a fixed-fixed, two oblique sections, rho 10^4"]();
        CoupledSystem system = CoupledSetup.Build(test.Snapshot());
        VerifiedCoupledState state = CoupledStateSolver.Solve(system, out BendingSolveContext? context);
        Assert.NotNull(context);
        int n = system.Dimension;
        double[][] z = [.. Enumerable.Range(0, n).Select(_ => new double[n])];
        double[][] sb = [.. Enumerable.Range(0, n).Select(i => Enumerable.Range(0, n).Select(j => i == j ? 1.0 : 0).ToArray())];
        double[] raw = [.. Enumerable.Range(0, n).Select(i => BendingVerification.UpperDot(z[i], [.. state.D]))];
        Assert.All(raw, r => Assert.Equal(0, r));
        var failure = Assert.Throws<KernelFailureException>(() =>
            BendingVerification.VerifyContraction(context.Scaled, z, sb, raw, [.. state.Weights]));
        Assert.Equal(KernelFailureCause.NotVerified, failure.Cause);
        var exact = new ExactSystem(test, system, state.RS, state.CS);
        Assert.Contains(Enumerable.Range(0, n), i => !Same(exact.Y[i], SolverExactNumber.From(state.Y[i])));
    }

    [Fact]
    public void ZeroPivotKeepsItsCauseWithoutAResult()
    {
        // C12: two identical rows make the stored system exactly singular; GEPP meets an exact zero pivot.
        CoupledSystem system = CoupledSetup.Build(Fixtures["F2 z spring at midspan"]().Snapshot());
        int n = system.Dimension;
        double[] a = [.. system.A];
        long[] k = [.. system.K];
        double[] b = [.. system.B], bb = [.. system.BB];
        int target = Enumerable.Range(1, n - 1).First(r => Enumerable.Range(0, n).Any(c => a[r * n + c] != 0));
        for (int c = 0; c < n; c++)
        {
            a[target * n + c] = a[c];
            k[target * n + c] = k[c];
        }
        (b[target], bb[target]) = (b[0], bb[0]);
        CoupledSystem singular = system with
        {
            A = [.. a], K = [.. k], B = [.. b], BB = [.. bb]
        };
        var failure = Assert.Throws<KernelFailureException>(() => CoupledStateSolver.Solve(singular));
        Assert.Equal(KernelFailureCause.ZeroPivot, failure.Cause);
    }

    [Fact]
    public void LargeDataBoundsFailTheContractionWithoutAResult()
    {
        // C12: 2^50 roundings per stored entry make the matrix box too wide for any contraction: NotVerified, no fallback.
        CoupledSystem system = CoupledSetup.Build(Fixtures["C13a fixed-fixed, two oblique sections, rho 10^4"]().Snapshot());
        CoupledSystem wide = system with { K = [.. system.K.Select(count => count == 0 ? 0 : 1L << 50)] };
        var failure = Assert.Throws<KernelFailureException>(() => CoupledStateSolver.Solve(wide));
        Assert.Equal(KernelFailureCause.NotVerified, failure.Cause);
        Assert.NotEmpty(failure.TestedMus);
        Assert.All(failure.TestedMus, mu => Assert.False(mu < 1));
    }

    [Fact]
    public void GenericUnscalingRejectsAnOverflowingStateOrBound()
    {
        // C12 range: the coupled layout (full index 8 i + c) unscales with the scalar rules; an overflow is a typed range
        // failure, a nonzero component landing at or below lambda carries the back-scaling loss.
        int[] index = [9, 3];
        Assert.Throws<NumericalRangeException>(() => BendingStateSolver.UnscaleState(16, index, [1100, 0], [1, 1]));
        double[] x = BendingStateSolver.UnscaleState(16, index, [-1100, 0], [1, 2]);
        Assert.Equal(Math.ScaleB(1, -1100), x[9]);
        Assert.Equal(2, x[3]);
        var (bound, loss) = BendingStateSolver.UnscaleBounds(index, [-1100, 0], [1, 2], x, [0.5, 0.25]);
        Assert.Equal(Binary64.Lambda, loss[9]);
        Assert.True(bound[9] >= Binary64.Lambda);
        Assert.Equal(0, x[9]);
        Assert.Equal(0.25, bound[3]);
        Assert.Throws<NumericalRangeException>(() =>
            BendingStateSolver.UnscaleBounds(index, [1100, 0], [1, 2], new double[16], [1, 1]));
    }

    [Fact]
    public void WeightsUseTheLeastPrincipalStiffnessPerDirection()
    {
        // D8: the scalar weight formula per direction with min(K1, K2) / K* of all sections; the stiffest section sets K*.
        InstalledTestCase test = Fixtures["C13a fixed-fixed, two oblique sections, rho 10^4"]();
        CoupledSystem system = CoupledSetup.Build(test.Snapshot());
        Assert.Equal(Math.ScaleB(1, -14), system.Preparation.LeastStiffness);
        VerifiedCoupledState state = CoupledStateSolver.Solve(system);
        double[] weights = CoupledStateSolver.Weights(system, [.. state.FullState], [.. state.CS]);
        Assert.Equal(state.Weights, weights);
        for (int i = 0; i < system.Dimension; i++)
        {
            FreeCoupledComponent c = system.FreeComponents[i];
            int q = (int)c.Component / 2, j = (int)c.Component % 2;
            double[] largest = new double[3];
            for (int station = 0; station < system.Stations.Length - 1; station++)
                for (int p = 0; p < 3; p++)
                    largest[p] = Math.Max(largest[p], Math.Abs(state.State(station, (CoupledComponent)(2 * p + j))));
            double[] scales = BendingStateSolver.QuantityScales(largest[0], largest[1], largest[2],
                system.Preparation.Scaling.Excitation.Lower, system.Preparation.LeastStiffness);
            Assert.Equal(Math.ScaleB(scales[q], -state.CS[i]), weights[i]);
        }
    }

    /// <summary>
    /// The exact equilibrated system A* = 2^(rs_i + cs_j) A_n and b* = 2^rs_i b_n of the reference R2 in normalized units,
    /// with its exact solution in full normalized (<see cref="FullState"/>) and equilibrated (<see cref="Y"/>) units.
    /// </summary>
    private sealed class ExactSystem
    {
        internal ExactSystem(InstalledTestCase test, CoupledSystem system, IReadOnlyList<int> rs, IReadOnlyList<int> cs)
        {
            var reference = CoupledReducedTransferReference.Create(test.Reference());
            IReadOnlyList<int> exponents = system.Preparation.Scaling.StateExponents;
            int n = system.Dimension;
            Assert.Equal(reference.Unknowns, system.FreeComponents.Select(f => (f.StationIndex, (int)f.Component)));
            A = new SolverExactNumber[n, n];
            B = new SolverExactNumber[n];
            for (int r = 0; r < n; r++)
            {
                for (int c = 0; c < n; c++)
                    A[r, c] = Reduced(reference.NormalizedCoefficient(reference.Equations[r], reference.Unknowns[c], exponents) *
                        SolverExactNumber.PowerOfTwo(rs[r] + cs[c]));
                B[r] = Reduced(reference.NormalizedRhs(reference.Equations[r], exponents) * SolverExactNumber.PowerOfTwo(rs[r]));
            }
            SolverExactNumber[,] states = reference.Solve();
            FullState = new SolverExactNumber[system.ReducedColumns.Length];
            for (int i = 0; i < system.Stations.Length; i++)
                for (int c = 0; c < CoupledSystem.Components; c++)
                    FullState[CoupledSystem.Components * i + c] = Reduced(states[i, c] *
                        SolverExactNumber.PowerOfTwo(-exponents[c / 2]));
            Y = [.. system.FreeComponents.Select((f, i) => Reduced(
                FullState[CoupledSystem.Components * f.StationIndex + (int)f.Component] * SolverExactNumber.PowerOfTwo(-cs[i])))];
        }

        internal SolverExactNumber[,] A { get; }
        internal SolverExactNumber[] B { get; }
        internal SolverExactNumber[] FullState { get; }
        internal SolverExactNumber[] Y { get; }

        internal SolverExactNumber Residual(int row, ImmutableArray<double> y) => Residual(row, y.AsSpan().ToArray());

        internal SolverExactNumber Residual(int row, double[] y)
        {
            SolverExactNumber sum = B[row];
            for (int c = 0; c < y.Length; c++)
                if (y[c] != 0 && !IsZero(A[row, c]))
                    sum = Reduced(sum - A[row, c] * SolverExactNumber.From(y[c]));
            return sum.Abs();
        }
    }
}
