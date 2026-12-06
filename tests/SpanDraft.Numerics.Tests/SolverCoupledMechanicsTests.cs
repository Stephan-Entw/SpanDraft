using SpanDraft.Solver.Kernel;
using SpanDraft.Tests.SolverReference;
using Xunit;
using static SpanDraft.Tests.SolverReference.ExactRational;

namespace SpanDraft.Tests;

/// <summary>
/// The complete coupled kernel (DEV-96 block 4) on the mandatory positive fixtures of the plan (section 8.3) and the
/// acceptance matrix A1-A10: every fixture is accepted by the output gate, and every reported field on both sides of
/// every event, at interior positions of every piece and every reaction encloses the exact Hermite oracle value. C14 is
/// rejected as IllConditionedSystem by a directly checked gate decision.
/// </summary>
public sealed class SolverCoupledMechanicsTests
{
    private static InstalledSection Section(double start, double end, double e, double i1, double i2, double dy, double dz) =>
        new(start, end, e, i1, i2, dy, dz);

    // The frozen rectangle J0 = diag(2/3, 1/6) scaled by 6 (I1 = 4, I2 = 1) and the sharp L scaled by 12 (I1 = 15, I2 = 7):
    // all exact. J = (I1 dperp dperp^T + I2 d d^T) / |d|^2, so d is the principal axis of I2.
    internal static readonly Dictionary<string, (Func<InstalledTestCase> Test, int Scale, SolverExactNumber[] Tip)> Literals = new()
    {
        ["rectangle 0"] = (() => InstalledTestCase.Uniform(1, 1, 4, 1, 0, 1).Fixed(0).Force(1, -1), 6,
            [Zero, R(-2), Zero, R(-3)]),
        ["rectangle +90"] = (() => InstalledTestCase.Uniform(1, 1, 4, 1, 1, 0).Fixed(0).Force(1, -1), 6,
            [Zero, R(-1, 2), Zero, R(-3, 4)]),
        ["rectangle +alpha"] = (() => InstalledTestCase.Uniform(1, 1, 4, 1, -3, 4).Fixed(0).Force(1, -1), 6,
            [R(18, 25), R(-73, 50), R(27, 25), R(-219, 100)]),
        ["rectangle -alpha"] = (() => InstalledTestCase.Uniform(1, 1, 4, 1, 3, 4).Fixed(0).Force(1, -1), 6,
            [R(-18, 25), R(-73, 50), R(-27, 25), R(-219, 100)]),
        ["sharp L"] = (() => InstalledTestCase.Uniform(1, 1, 15, 7, 1, 1).Fixed(0).Force(1, -1), 12,
            [R(-16, 105), R(-44, 105), R(-8, 35), R(-22, 35)]),
        ["rectangle +alpha, tip moment"] = (() => InstalledTestCase.Uniform(1, 1, 4, 1, -3, 4).Fixed(0).Moment(1, 1), 6,
            [R(-27, 25), R(219, 100), R(-54, 25), R(219, 50)]),
        ["+alpha then -alpha"] = (() => new InstalledTestCase(1, SolverCoupledSystemTests.Alpha(0, 0.5),
            SolverCoupledSystemTests.MinusAlpha(0.5, 1)).Fixed(0).Force(1, -1), 6,
            [R(27, 50), R(-73, 50), R(27, 50), R(-219, 100)])
    };

    /// <summary>The positive fixtures: plan section 8.3 and the block 2 system fixtures.</summary>
    internal static readonly Dictionary<string, Func<InstalledTestCase>> Positive = new(SolverCoupledStateProofTests.Fixtures)
    {
        ["C5-4 subnormal principal moments, normal products"] = () => InstalledTestCase.Uniform(1, Math.ScaleB(1, 1000),
            2 * double.Epsilon, double.Epsilon, Math.Cos(0.3), Math.Sin(0.3)).Fixed(0).Force(1, -1),
        ["F5 three spans, rho 100"] = () => InstalledTestCase.Uniform(3, 1, 100, 1, 0.6, 0.8).Pinned(0).Roller(1).Roller(2)
            .Roller(3).Line(0, 3, -1),
        ["F6 fixed and roller, rho 100"] = () => InstalledTestCase.Uniform(1, 1, 100, 1, 0.6, 0.8).Fixed(0).Roller(1)
            .Line(0, 1, -1),
        ["Tip moment and interior moment"] = () => InstalledTestCase.Uniform(1, 1, 4, 1, -3, 4).Fixed(0).Moment(0.5, -2)
            .Moment(1, 1),
        ["Constant load on an oblique cantilever"] = () => InstalledTestCase.Uniform(1, 1, 4, 1, -3, 4).Fixed(0).Line(0, 1, -1)
    };

    public static TheoryData<string> PositiveCases => new(Positive.Keys);
    public static TheoryData<string> LiteralCases => new(Literals.Keys);

    [Theory]
    [MemberData(nameof(PositiveCases))]
    public void PositiveFixtureIsAcceptedAndEnclosesTheExactOracle(string name)
    {
        InstalledTestCase test = Positive[name]();
        CoupledResult result = CoupledKernel.Solve(test.Snapshot());
        Assert.True(result.Quality.GatePassed);
        int checks = CoupledResultChecks.Check(test, result, name);
        TestContext.Current.TestOutputHelper?.WriteLine($"{name}: {checks} checks; {CoupledResultChecks.Profile(result)}");
    }

    [Theory]
    [MemberData(nameof(LiteralCases))]
    public void FrozenLiteralsAreEnclosed(string name)
    {
        // A1, A2, A3 (tip moment) and A6: the frozen tip values of COUPLED_BENDING.md, divided by the exact J scale.
        var (create, scale, tip) = Literals[name];
        InstalledTestCase test = create();
        CoupledResult result = CoupledKernel.Solve(test.Snapshot());
        CoupledOutputField end = result.EvaluateAt(1, FieldSide.Left);
        CoupledComponent[] kinematics = [CoupledComponent.Wy, CoupledComponent.Wz, CoupledComponent.PsiY, CoupledComponent.PsiZ];
        for (int c = 0; c < 4; c++)
            CoupledResultChecks.Encloses(tip[c] / R(scale), end[kinematics[c]], $"{name} {kinematics[c]}(L)");
        CoupledResultChecks.Check(test, result, name);
        if (name == "+alpha then -alpha")
        {
            // The intermediate two-segment values at x = 1/2: w = [9/40, -73/160], psi = [81/100, -657/400].
            CoupledOutputField middle = result.EvaluateAt(0.5, FieldSide.Left);
            SolverExactNumber[] expected = [R(9, 40), R(-73, 160), R(81, 100), R(-657, 400)];
            for (int c = 0; c < 4; c++)
                CoupledResultChecks.Encloses(expected[c] / R(scale), middle[kinematics[c]], $"{name} {kinematics[c]}(1/2)");
        }
    }

    [Fact]
    public void PieceGateRejectsWhereEverySideIsAccepted()
    {
        // M16: one oblique fixed-fixed section, rho = 10^4, q = -1. Every event side and reaction passes (the kinematics at
        // the fixed ends are exact zeros); the uniform majorant of the open piece fails. Skipping the piece gate would
        // accept the model.
        InstalledTestCase test = InstalledTestCase.Uniform(1, 1, 1e4, 1, 0.6, 0.8).Fixed(0).Fixed(1).Line(0, 1, -1);
        CoupledSystem system = CoupledSetup.Build(test.Snapshot());
        VerifiedCoupledState state = CoupledStateSolver.Solve(system, out BendingSolveContext? context);
        CoupledFields fields = CoupledFields.From(state);
        CoupledQuality quality = CoupledOutputQuality.Assess(state, fields, CoupledReactions.Calculate(state, context));
        Assert.False(quality.GatePassed);
        CoupledGateCheck failure = Assert.NotNull(quality.FirstFailure);
        Assert.Equal(CoupledGatePhase.Piece, failure.Phase);
        Assert.All(quality.Ratios[(int)CoupledGatePhase.Side], r => Assert.True(r * 1e8 <= 1, $"side {r}"));
        Assert.All(quality.Ratios[(int)CoupledGatePhase.Reaction], r => Assert.True(r * 1e8 <= 1, $"reaction {r}"));
        Assert.False(failure.Check.BoundSI <= Binary64.ThresholdDown(failure.Check.DenominatorSI));
        Assert.Equal(KernelFailureCause.Gate,
            Assert.Throws<KernelFailureException>(() => CoupledKernel.Solve(test.Snapshot())).Cause);
        TestContext.Current.TestOutputHelper?.WriteLine(
            $"piece rejection at {(CoupledComponent)failure.Component}, B/(tau S) = {failure.Check.Ratio * 1e8:R}");
    }

    [Fact]
    public void C14InBoxWitnessesSeparateVyByMoreThanTheGate()
    {
        // C14 witness, independent of the proof phase (validation/investigations/coupled-solver-design/
        // spandraft_dev96_review.py): around the stored entries A of the 4 x 4 system, the box |A' - A| <= u |A| (zero
        // where A is exact) lies inside the one-rounding data bound. Two matrices of this box, chosen by the sign of the
        // sensitivity of Vy(0+), have exact solutions for the exact RHS whose Vy differ by more than 2 * 2.387 tau S_V,y
        // with S_V,y = 1, so no enclosure of the box can pass the gate for Vy.
        InstalledTestCase test = InstalledTestCase.Uniform(1, 1, 1e8, 1, 0.6, 0.8).Fixed(0).Fixed(1).Line(0, 1, -1);
        CoupledSystem system = CoupledSetup.Build(test.Snapshot());
        var reference = CoupledReducedTransferReference.Create(test.Reference());
        IReadOnlyList<int> exponents = system.Preparation.Scaling.StateExponents;
        int n = system.Dimension;
        Assert.Equal(4, n);
        Assert.Equal(CoupledComponent.Vy, system.FreeComponents[2].Component);
        SolverExactNumber u = SolverExactNumber.PowerOfTwo(-53);
        var a = new SolverExactNumber[n, n];
        var box = new SolverExactNumber[n, n];
        var b = new SolverExactNumber[n];
        for (int r = 0; r < n; r++)
        {
            b[r] = reference.NormalizedRhs(reference.Equations[r], exponents);
            for (int c = 0; c < n; c++)
            {
                a[r, c] = SolverExactNumber.From(system.A[r * n + c]);
                SolverExactNumber exact = reference.NormalizedCoefficient(reference.Equations[r], reference.Unknowns[c], exponents);
                box[r, c] = Same(exact, a[r, c]) ? Zero : Reduced(a[r, c].Abs() * u);
                Assert.True(box[r, c].CompareTo(SolverExactNumber.From(RoundCounted.ComputedBound(system.K[r * n + c],
                    system.A[r * n + c]))) <= 0, "the box lies inside the data bound");
            }
        }
        SolverExactNumber[] x = SolverExactLinearAlgebra.Solve(a, b);
        var transpose = new SolverExactNumber[n, n];
        for (int r = 0; r < n; r++)
            for (int c = 0; c < n; c++)
                transpose[r, c] = a[c, r];
        SolverExactNumber[] sensitivity = SolverExactLinearAlgebra.Solve(transpose,
            [.. Enumerable.Range(0, n).Select(i => i == 2 ? One : Zero)]);
        SolverExactNumber[] Witness(int sign)
        {
            var shifted = new SolverExactNumber[n, n];
            for (int r = 0; r < n; r++)
                for (int c = 0; c < n; c++)
                {
                    int direction = -(sensitivity[r] * x[c]).Numerator.Sign * sign;
                    shifted[r, c] = Reduced(a[r, c] + SolverExactNumber.Integer(direction) * box[r, c]);
                }
            return SolverExactLinearAlgebra.Solve(shifted, b);
        }
        SolverExactNumber half = (Witness(1)[2] - Witness(-1)[2]).Abs() / R(2) *
            SolverExactNumber.PowerOfTwo(exponents[3]);
        SolverExactNumber ratio = half * R(100_000_000);
        TestContext.Current.TestOutputHelper?.WriteLine($"C14 in-box Vy half-separation / (tau S_V,y) = {ToDouble(ratio):R}");
        Assert.True(ratio.CompareTo(R(2387, 1000)) > 0);
    }

    [Fact]
    public void C14IsRejectedByADirectlyCheckedGateDecision()
    {
        // C14: stable, in range, contraction proved (block 3); the output gate rejects. The failing decision is checked
        // directly: its SI bound exceeds ThresholdDown of its SI reference scale.
        InstalledTestCase test = InstalledTestCase.Uniform(1, 1, 1e8, 1, 0.6, 0.8).Fixed(0).Fixed(1).Line(0, 1, -1);
        var failure = Assert.Throws<KernelFailureException>(() => CoupledKernel.Solve(test.Snapshot()));
        Assert.Equal(KernelFailureCause.Gate, failure.Cause);

        CoupledSystem system = CoupledSetup.Build(test.Snapshot());
        VerifiedCoupledState state = CoupledStateSolver.Solve(system, out BendingSolveContext? context);
        CoupledFields fields = CoupledFields.From(state);
        CoupledQuality quality = CoupledOutputQuality.Assess(state, fields, CoupledReactions.Calculate(state, context));
        Assert.False(quality.GatePassed);
        CoupledGateCheck decision = Assert.NotNull(quality.FirstFailure);
        OutputGateCheck check = BendingOutputQuality.Check(decision.Bound, decision.Denominator,
            fields.Exponent(decision.Component));
        Assert.False(check.BoundSI <= Binary64.ThresholdDown(check.DenominatorSI));
        Assert.Equal(decision.Check, check);
        TestContext.Current.TestOutputHelper?.WriteLine(
            $"C14 rejected at {decision.Phase} {(CoupledComponent)decision.Component} x = {decision.Position:R}, " +
            $"B/(tau S) {check.Ratio * 1e8:R}; worst {quality.Worst}; {string.Join(" | ", quality.Ratios.Select(r => string.Join(" ",
                r.Select(v => v.ToString("0.0e0", System.Globalization.CultureInfo.InvariantCulture)))))}");
    }
}
