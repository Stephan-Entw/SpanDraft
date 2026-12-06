using SpanDraft.Solver.Kernel;
using SpanDraft.Tests.SolverReference;
using Xunit;
using static SpanDraft.Tests.SolverReference.ExactRational;

namespace SpanDraft.Tests;

/// <summary>
/// Mathematical invariants of docs/COUPLED_SOLVER_VERIFICATION.md, section 3, on certified outputs of the coupled kernel:
/// two solves of exactly related models must agree within the sum of their reported bounds (y reflection, half turn,
/// load and elastic scaling, subdivision, zero load event, equivalent load decomposition, reciprocity); the sorted inputs
/// make a permutation bit-identical; the external work encloses twice the exact elastic energy.
/// </summary>
public sealed class SolverCoupledInvariantTests
{
    private static readonly double[] Shares = [0, 0.1, 0.25, 0.3, 0.5, 0.75, 0.9, 1];
    private static readonly int[] Lateral = [(int)CoupledComponent.Wy, (int)CoupledComponent.PsiY, (int)CoupledComponent.Mz,
        (int)CoupledComponent.Vy];

    private static CoupledResult Solve(InstalledTestCase test) => CoupledKernel.Solve(test.Snapshot());

    /// <summary>|second - k first| &lt;= bound2 + |k| bound1 for every component at the sample positions and both sides.</summary>
    private static void Related(CoupledResult first, CoupledResult second, Func<int, SolverExactNumber> factor, string what)
    {
        double length = first.Fields.Length;
        foreach (double share in Shares)
            foreach (FieldSide side in new[] { FieldSide.Left, FieldSide.Right })
            {
                double x = length * share;
                CoupledOutputField a = first.EvaluateAt(x, side), b = second.EvaluateAt(x, side);
                for (int c = 0; c < 8; c++)
                    Close(a.Components[c], b.Components[c], factor(c), $"{what} {(CoupledComponent)c} at {x:R} {side}");
            }
    }

    private static void Close(VerifiedOutput a, VerifiedOutput b, SolverExactNumber k, string what)
    {
        SolverExactNumber difference = (SolverExactNumber.From(b.Value) - k * SolverExactNumber.From(a.Value)).Abs();
        SolverExactNumber slack = SolverExactNumber.From(b.VerifiedOutputBound) +
            k.Abs() * SolverExactNumber.From(a.VerifiedOutputBound);
        Assert.True(difference.CompareTo(slack) <= 0, $"{what}: {a.Value:R} and {b.Value:R}");
    }

    private static void RelatedReactions(CoupledResult first, CoupledResult second,
        Func<CoupledReactionKind, SolverExactNumber> factor, string what)
    {
        Assert.Equal(first.Reactions.Select(r => (r.Position, r.Kind)), second.Reactions.Select(r => (r.Position, r.Kind)));
        foreach (var (a, b) in first.Reactions.Zip(second.Reactions))
            Close(a.Output, b.Output, factor(a.Kind), $"{what} reaction {a.Kind} at {a.Position:R}");
    }

    private static InstalledTestCase Oblique(double dy, double dz, double loadFactor = 1, double e = 1) =>
        InstalledTestCase.Uniform(1, e, 100, 1, dy, dz).Fixed(0).Roller(0.75).Force(0.3, -2 * loadFactor)
            .Moment(0.5, 0.5 * loadFactor).Line(0.25, 1, 1 * loadFactor, -3 * loadFactor);

    [Fact]
    public void GlobalYReflectionFlipsTheLateralComponents()
    {
        CoupledResult a = Solve(Oblique(0.6, 0.8)), b = Solve(Oblique(-0.6, 0.8));
        Related(a, b, c => Lateral.Contains(c) ? R(-1) : One, "reflection");
        RelatedReactions(a, b, kind => kind is CoupledReactionKind.ForceY or CoupledReactionKind.MomentZ ? R(-1) : One,
            "reflection");
        Assert.Contains(a.Reactions, r => r.Kind == CoupledReactionKind.ForceY && r.Output.Value != 0);
    }

    [Fact]
    public void ExactHalfTurnOfTheDirectionIsTheSameMechanics()
    {
        CoupledResult a = Solve(Oblique(0.6, 0.8)), b = Solve(Oblique(-0.6, -0.8));
        Related(a, b, _ => One, "half turn");
        RelatedReactions(a, b, _ => One, "half turn");
    }

    [Fact]
    public void FieldsAndReactionsAreLinearInTheLoads()
    {
        CoupledResult a = Solve(Oblique(0.6, 0.8)), b = Solve(Oblique(0.6, 0.8, loadFactor: 3));
        Related(a, b, _ => R(3), "load scaling");
        RelatedReactions(a, b, _ => R(3), "load scaling");
    }

    [Fact]
    public void ElasticScalingScalesOnlyTheKinematics()
    {
        // E and every spring stiffness times 3: displacements and slopes divide by 3, resultants and reactions stay.
        InstalledTestCase Model(double factor) => InstalledTestCase.Uniform(1, factor, 100, 1, 0.6, 0.8).Fixed(0)
            .Release(0.5).Spring(1, 7 * factor, 3 * factor).Force(0.75, -1).Moment(0.25, 1);
        CoupledResult a = Solve(Model(1)), b = Solve(Model(3));
        Related(a, b, c => c < 4 ? R(1, 3) : One, "elastic scaling");
        RelatedReactions(a, b, _ => One, "elastic scaling");
    }

    [Fact]
    public void SubdivisionAtAnExactPositionKeepsTheFields()
    {
        InstalledSection Part(double start, double end) => new(start, end, 1, 100, 1, 0.6, 0.8);
        CoupledResult a = Solve(Oblique(0.6, 0.8));
        CoupledResult b = Solve(new InstalledTestCase(1, Part(0, 0.5), Part(0.5, 1)).Fixed(0).Roller(0.75).Force(0.3, -2)
            .Moment(0.5, 0.5).Line(0.25, 1, 1, -3));
        Related(a, b, _ => One, "subdivision");
        RelatedReactions(a, b, _ => One, "subdivision");
    }

    [Fact]
    public void PermutedInputsGiveBitIdenticalOutputs()
    {
        InstalledTestCase forward = Oblique(0.6, 0.8);
        InstalledTestCase backward = InstalledTestCase.Uniform(1, 1, 100, 1, 0.6, 0.8).Line(0.25, 1, 1, -3).Moment(0.5, 0.5)
            .Force(0.3, -2).Roller(0.75).Fixed(0);
        CoupledResult a = Solve(forward), b = Solve(backward);
        foreach (double share in Shares)
            foreach (FieldSide side in new[] { FieldSide.Left, FieldSide.Right })
                Assert.Equal(a.EvaluateAt(share, side), b.EvaluateAt(share, side), new FieldComparer());
        Assert.Equal(a.Reactions, b.Reactions);
    }

    private sealed class FieldComparer : IEqualityComparer<CoupledOutputField>
    {
        public bool Equals(CoupledOutputField? x, CoupledOutputField? y) => x is not null && y is not null &&
            BitConverter.DoubleToUInt64Bits(x.Position) == BitConverter.DoubleToUInt64Bits(y.Position) && x.Side == y.Side &&
            x.Components.SequenceEqual(y.Components);

        public int GetHashCode(CoupledOutputField obj) => obj.Position.GetHashCode();
    }

    [Fact]
    public void ZeroLoadEventChangesNeitherTheSystemNorTheFields()
    {
        InstalledTestCase plain = Oblique(0.6, 0.8), extended = Oblique(0.6, 0.8).Force(0.6, 0);
        CoupledSystem a = CoupledSetup.Build(plain.Snapshot()), b = CoupledSetup.Build(extended.Snapshot());
        Assert.Equal(a.Dimension, b.Dimension);
        Assert.Equal(a.A.Select(BitConverter.DoubleToUInt64Bits), b.A.Select(BitConverter.DoubleToUInt64Bits));
        Assert.Equal(a.K, b.K);
        Assert.Equal(a.EventStations.Length + 1, b.EventStations.Length);
        Related(Solve(plain), Solve(extended), _ => One, "zero load event");
    }

    [Fact]
    public void EquivalentLoadDecompositionKeepsTheFields()
    {
        CoupledResult whole = Solve(InstalledTestCase.Uniform(1, 1, 100, 1, 0.6, 0.8).Fixed(0).Roller(1).Line(0, 1, -1));
        CoupledResult split = Solve(InstalledTestCase.Uniform(1, 1, 100, 1, 0.6, 0.8).Fixed(0).Roller(1).Line(0, 0.5, -1)
            .Line(0.5, 1, -1));
        Related(whole, split, _ => One, "decomposition");
        RelatedReactions(whole, split, _ => One, "decomposition");
    }

    [Fact]
    public void MaxwellBettiReciprocityHolds()
    {
        // A unit z force at a gives the z deflection at b that a unit force at b gives at a.
        InstalledTestCase At(double x) => InstalledTestCase.Uniform(1, 1, 100, 1, 0.6, 0.8).Fixed(0).Roller(1).Force(x, -1);
        CoupledResult first = Solve(At(0.3)), second = Solve(At(0.8));
        Close(first.EvaluateAt(0.8, FieldSide.Left)[CoupledComponent.Wz],
            second.EvaluateAt(0.3, FieldSide.Left)[CoupledComponent.Wz], One, "reciprocity");
    }

    [Theory]
    [InlineData("A8 point loads at support, boundary and end")]
    [InlineData("Tip moment and interior moment")]
    [InlineData("K8 oblique cantilever, rho 10^8")]
    public void ExternalWorkEnclosesTwiceTheExactElasticEnergy(string name)
    {
        // Clapeyron with zero prescribed supports: sum P wz(x_P) + sum C psiZ(x_C) = int m^T H m dx. The left side uses the
        // certified outputs (value ± bound); the right side is exact: m is linear between point loads, so the integrand is
        // a quadratic and Simpson's rule on every oracle element is exact.
        InstalledTestCase test = SolverCoupledMechanicsTests.Positive[name]();
        CoupledReferenceModel model = test.Reference();
        Assert.Empty(model.LineLoads);
        Assert.Empty(model.Springs);
        CoupledResult result = Solve(test);
        CoupledOracleSolution solution = model.Oracle().Solve();
        SolverExactNumber work = Zero, slack = Zero;
        foreach (var (x, pz) in model.Forces)
        {
            VerifiedOutput w = result.EvaluateAt(ToDouble(x), FieldSide.Left)[CoupledComponent.Wz];
            work = Reduced(work + pz * SolverExactNumber.From(w.Value));
            slack = Reduced(slack + pz.Abs() * SolverExactNumber.From(w.VerifiedOutputBound));
        }
        foreach (var (x, cy) in model.Moments)
        {
            VerifiedOutput psi = result.EvaluateAt(ToDouble(x), FieldSide.Left)[CoupledComponent.PsiZ];
            work = Reduced(work + cy * SolverExactNumber.From(psi.Value));
            slack = Reduced(slack + cy.Abs() * SolverExactNumber.From(psi.VerifiedOutputBound));
        }
        CoupledBendingReferenceOracle oracle = model.Oracle();
        SolverExactNumber energy = Zero;
        for (int e = 0; e < oracle.ElementCount; e++)
        {
            SolverExactNumber a = oracle.Position(e), b = oracle.Position(e + 1), h = b - a;
            Symmetric2 compliance = model.SectionOf(a, b).Compliance;
            SolverExactNumber Density(SolverExactNumber s)
            {
                CoupledVector m = solution.FieldAt(e, s).M;
                return Reduced(m.Y * m.Y * compliance.A11 + R(2) * m.Y * m.Z * compliance.A12 + m.Z * m.Z * compliance.A22);
            }
            energy = Reduced(energy + h / R(6) * (Density(Zero) + R(4) * Density(h / R(2)) + Density(h)));
        }
        Assert.True((work - energy).Abs().CompareTo(slack) <= 0,
            $"{name}: work {ToDouble(work):R} ± {ToDouble(slack):R}, 2U {ToDouble(energy):R}");
        Assert.True(energy.CompareTo(Zero) > 0);
    }
}
