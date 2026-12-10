using Xunit;
using static SpanDraft.Tests.SolverReference.CoupledBendingFixtures;
using static SpanDraft.Tests.SolverReference.ExactRational;

namespace SpanDraft.Tests.SolverReference;

/// <summary>
/// Validates the Stage 2 oracle extensions (docs/COUPLED_BENDING.md#reference-oracle) before they serve as reference:
/// exact interior fields with the load bubble, linear loads with a sign change, the psi_z release, z-only springs,
/// rigid z translation with a rotational spring and reactions, against closed forms, statics literals and identities
/// that do not use the oracle's own consistent loads or field recovery.
/// </summary>
public sealed class CoupledBendingOracleExtensionTests
{
    private static readonly Symmetric2 Unit = Symmetric2.SectionTensor(One, Zero, One);

    private static CoupledBendingReferenceOracle Mesh(SolverExactNumber[] positions, Symmetric2 j) =>
        new(positions, Enumerable.Repeat(new CoupledElement(E, j), positions.Length - 1).ToArray());

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void UniformLoadCantileverFieldIsExactBetweenNodes(int elements)
    {
        // m = q (L - x)^2 / 2, v = -q (L - x), w = H q (x^4/24 - x^3/6 + x^2/4) for L = 1.
        CoupledVector q = CoupledVector.Of(R(1, 3), R(-2));
        var oracle = Mesh(Enumerable.Range(0, elements + 1).Select(i => R(i, elements)).ToArray(), RectangleAlpha);
        oracle.AddSupport(0, CoupledSupport.Fixed);
        for (int e = 0; e < elements; e++)
            oracle.AddUniformLoad(e, q);
        CoupledOracleSolution solution = oracle.Solve();
        Symmetric2 h = RectangleAlpha.Inverse();
        foreach (SolverExactNumber x in new[] { R(1, 7), R(1, 3), R(1, 2), R(5, 6), One })
        {
            CoupledField field = solution.FieldAt(x);
            SolverExactNumber r = One - x;
            Same((x * x * x * x / R(24) - x * x * x / R(6) + x * x / R(4)) * (h * q), field.W, "w");
            Same((x * x * x / R(6) - x * x / R(2) + x / R(2)) * (h * q), field.Psi, "psi");
            Same((r * r / R(2)) * q, field.M, "m");
            Same((Zero - r) * q, field.V, "v");
        }
    }

    [Fact]
    public void LinearLoadWithSignChangeMatchesTheIntegratedClosedForm()
    {
        // q(x) = q0 + q1 x, cantilever on [0, 1]: m(x) = q0 (1 - x)^2/2 + q1 (1/3 - x/2 + x^3/6), v = m', and
        // w = H times the double integral of m from the clamp. The z intensity changes sign at x = 1/3.
        CoupledVector q0 = CoupledVector.Of(R(1, 2), R(-1)), q1 = CoupledVector.Of(R(-1), R(3));
        SolverExactNumber[] nodes = [Zero, R(1, 3), One];
        var oracle = Mesh(nodes, SharpL);
        oracle.AddSupport(0, CoupledSupport.Fixed);
        for (int e = 0; e < 2; e++)
            oracle.AddLinearLoad(e, q0 + nodes[e] * q1, q0 + nodes[e + 1] * q1);
        CoupledOracleSolution solution = oracle.Solve();
        Symmetric2 h = SharpL.Inverse();
        for (int component = 0; component < 2; component++)
        {
            SolverExactNumber a = component == 0 ? q0.Y : q0.Z, b = component == 0 ? q1.Y : q1.Z;
            // m as a polynomial in x.
            var m = new ExactPolynomial([a / R(2) + b / R(3), Zero - a - b / R(2), a / R(2), b / R(6)]);
            components[component] = m;
        }
        ExactPolynomial[] curvature = Curvature(h, components);
        foreach (SolverExactNumber x in new[] { R(1, 6), R(1, 3), R(1, 2), R(2, 3), One })
        {
            CoupledField field = solution.FieldAt(x);
            Same(CoupledVector.Of(components[0].At(x), components[1].At(x)), field.M, $"m({Format(x)})");
            Same(CoupledVector.Of(components[0].Derivative().At(x), components[1].Derivative().At(x)), field.V, "v");
            Same(CoupledVector.Of(curvature[0].Integral().At(x), curvature[1].Integral().At(x)), field.Psi, "psi");
            Same(CoupledVector.Of(curvature[0].Integral().Integral().At(x), curvature[1].Integral().Integral().At(x)), field.W, "w");
        }
    }

    private readonly ExactPolynomial[] components = new ExactPolynomial[2];

    private static ExactPolynomial[] Curvature(Symmetric2 h, ExactPolynomial[] m)
    {
        int n = Math.Max(m[0].Coefficients.Count, m[1].Coefficients.Count);
        SolverExactNumber C(ExactPolynomial p, int i) => i < p.Coefficients.Count ? p.Coefficients[i] : Zero;
        return
        [
            new(Enumerable.Range(0, n).Select(i => h.A11 * C(m[0], i) + h.A12 * C(m[1], i)).ToArray()),
            new(Enumerable.Range(0, n).Select(i => h.A12 * C(m[0], i) + h.A22 * C(m[1], i)).ToArray())
        ];
    }

    [Fact]
    public void ClampHingeRollerFollowsStatics()
    {
        // Fixed at 0, release at 1, roller at 2, Pz = -1000 at 1.5, E J = 1: the right body is a simple link,
        // so the clamp carries a 500 tip force: w_z(1) = -500/3, psi_z(1-) = -250, reactions 500, 500 and moment 500.
        SolverExactNumber[] nodes = [Zero, One, R(3, 2), R(2)];
        var oracle = Mesh(nodes, Unit);
        oracle.AddRelease(1);
        oracle.AddSupport(0, CoupledSupport.Fixed);
        oracle.AddSupport(3, CoupledSupport.Roller);
        oracle.AddForce(2, CoupledVector.Of(Zero, R(-1000)));
        CoupledOracleSolution solution = oracle.Solve();
        Same(R(-500, 3), solution[1, CoupledDof.Wz], "w_z(1)");
        Same(R(-250), solution[1, CoupledDof.PsiZ], "left psi_z(1)");
        Assert.False(AreSame(solution[1, CoupledDof.PsiZ], solution.RightPsiZ(1)), "psi_z must jump at the release");
        Same(R(500), solution.Reaction(CoupledBendingReferenceOracle.Index(0, CoupledDof.Wz)), "clamp force");
        Same(R(500), solution.Reaction(CoupledBendingReferenceOracle.Index(3, CoupledDof.Wz)), "roller force");
        Same(R(500), solution.Reaction(CoupledBendingReferenceOracle.Index(0, CoupledDof.PsiZ)), "clamp moment");
        Same(Zero, solution.FieldAt(One, leftLimit: true).M.Z, "My left of the release");
        Same(Zero, solution.FieldAt(One).M.Z, "My right of the release");
        foreach (SolverExactNumber x in nodes)
            Same(Zero, solution.FieldAt(x).W.Y, "decoupled lateral w");
    }

    [Fact]
    public void ReleaseFreesOnlyPsiZInACoupledBeam()
    {
        SolverExactNumber[] nodes = [Zero, R(2, 5), One];
        var oracle = Mesh(nodes, RectangleAlpha);
        oracle.AddRelease(1);
        oracle.AddSupport(0, CoupledSupport.Fixed);
        oracle.AddSupport(2, CoupledSupport.Roller);
        oracle.AddUniformLoad(0, CoupledVector.Of(Zero, R(-1)));
        oracle.AddUniformLoad(1, CoupledVector.Of(Zero, R(-1)));
        CoupledOracleSolution solution = oracle.Solve();
        CoupledField left = solution.FieldAt(R(2, 5), leftLimit: true), right = solution.FieldAt(R(2, 5));
        Same(Zero, left.M.Z, "My left");
        Same(Zero, right.M.Z, "My right");
        Same(left.M.Y, right.M.Y, "Mz continuous");
        Assert.False(IsZero(left.M.Y), "the release must not zero Mz");
        Same(left.W, right.W, "w continuous");
        Same(left.Psi.Y, right.Psi.Y, "psi_y continuous");
        Assert.False(AreSame(left.Psi.Z, right.Psi.Z), "psi_z jumps");
        AssertEquilibrium(oracle, solution,
            [(0, CoupledVector.Of(Zero, R(-1)), One), (1, CoupledVector.Of(Zero, R(-1)), One)], []);
    }

    [Fact]
    public void ZSpringMatchesTheClosedFormOfASpringSupportedSpan()
    {
        // Simply supported span 2 with a z spring k = 50 and Pz = -1 at midspan, E J = 1: w = P / (k + 48 E J / L^3).
        var oracle = Mesh([Zero, One, R(2)], Unit);
        oracle.AddSupport(0, CoupledSupport.Pinned);
        oracle.AddSupport(2, CoupledSupport.Roller);
        oracle.AddZSpring(1, R(50));
        oracle.AddForce(1, CoupledVector.Of(Zero, R(-1)));
        CoupledOracleSolution solution = oracle.Solve();
        Same(R(-1, 56), solution[1, CoupledDof.Wz], "w_z(1)");
        Same(R(50, 56), solution.Reaction(CoupledBendingReferenceOracle.Index(1, CoupledDof.Wz)), "spring reaction");
        Same(R(3, 56), solution.Reaction(CoupledBendingReferenceOracle.Index(0, CoupledDof.Wz)), "support reaction");
    }

    [Fact]
    public void RigidZTranslationWithRotationalSpringLeavesWyFree()
    {
        // Fixed at 0; at 1 a rigid z translation with a rotational spring on psi_z only. Laterally the beam is a cantilever:
        // no y reaction at 1, so Mz = 0 and w_y = (H_yz / H_zz) w_z everywhere, nonzero inside the span.
        var oracle = Mesh([Zero, R(1, 2), One], RectangleAlpha);
        oracle.AddSupport(0, CoupledSupport.Fixed);
        oracle.Restrain(2, CoupledDof.Wz);
        oracle.AddRotationalZSpring(2, R(5));
        oracle.AddUniformLoad(0, CoupledVector.Of(Zero, R(-1)));
        oracle.AddUniformLoad(1, CoupledVector.Of(Zero, R(-1)));
        CoupledOracleSolution solution = oracle.Solve();
        Assert.False(oracle.IsRestrained(CoupledBendingReferenceOracle.Index(2, CoupledDof.Wy)));
        Symmetric2 h = RectangleAlpha.Inverse();
        foreach (SolverExactNumber x in new[] { R(1, 4), R(1, 2), One })
        {
            CoupledField field = solution.FieldAt(x);
            Same(Zero, field.M.Y, "Mz of the lateral cantilever");
            Same(h.A12 / h.A22 * field.W.Z, field.W.Y, "w_y proportional to w_z");
        }
        Assert.False(IsZero(solution[1, CoupledDof.Wy]), "w_y must not vanish inside the span");
        int spring = CoupledBendingReferenceOracle.Index(2, CoupledDof.PsiZ);
        Same(Zero - R(5) * solution[2, CoupledDof.PsiZ], solution.Reaction(spring), "spring law");
        AssertEquilibrium(oracle, solution,
            [(0, CoupledVector.Of(Zero, R(-1)), One), (1, CoupledVector.Of(Zero, R(-1)), One)], []);
    }

    [Fact]
    public void LoadWorkIsTwiceTheElasticEnergyAndLoadCasesAreReciprocal()
    {
        SolverExactNumber[] nodes = [Zero, R(1, 4), R(1, 2), R(3, 4), One];
        CoupledBendingReferenceOracle Build(bool first)
        {
            var oracle = new CoupledBendingReferenceOracle(nodes,
                [new(E, RectangleAlpha), new(E, RectangleAlpha), new(R(2), SharpL), new(R(2), SharpL)]);
            oracle.AddRelease(2);
            oracle.AddSupport(0, CoupledSupport.Fixed);
            oracle.AddSupport(4, CoupledSupport.Roller);
            oracle.AddZSpring(3, R(7));
            if (first)
                oracle.AddForce(1, CoupledVector.Of(R(1, 2), R(-1)));
            else
            {
                oracle.AddMoment(3, CoupledVector.Of(R(1), R(-2)));
                oracle.AddLinearLoad(1, CoupledVector.Of(Zero, R(-1)), CoupledVector.Of(R(1, 3), R(2)));
            }
            return oracle;
        }
        CoupledBendingReferenceOracle a = Build(true), b = Build(false);
        CoupledOracleSolution ua = a.Solve(), ub = b.Solve();
        Same(Work(a, ub), Work(b, ua), "Maxwell-Betti");
        SolverExactNumber[,] k = a.GlobalStiffness();
        SolverExactNumber energy = Zero;
        for (int i = 0; i < a.DofCount; i++)
            for (int j = 0; j < a.DofCount; j++)
                energy = Reduced(energy + ua.Displacements[i] * k[i, j] * ua.Displacements[j]);
        Same(energy, Work(a, ua), "load work equals twice the elastic energy");
        Assert.True(energy.CompareTo(Zero) > 0);
    }

    [Fact]
    public void SubdivisionKeepsTheExactFields()
    {
        CoupledOracleSolution Solve(SolverExactNumber[] nodes)
        {
            var oracle = Mesh(nodes, RectangleMinusAlpha);
            oracle.AddRelease(Array.FindIndex(nodes, n => AreSame(n, R(1, 2))));
            oracle.AddSupport(0, CoupledSupport.Fixed);
            oracle.AddSupport(nodes.Length - 1, CoupledSupport.Pinned);
            for (int e = 0; e < nodes.Length - 1; e++)
                oracle.AddLinearLoad(e, CoupledVector.Of(Zero, R(-1) + nodes[e]), CoupledVector.Of(Zero, R(-1) + nodes[e + 1]));
            return oracle.Solve();
        }
        CoupledOracleSolution coarse = Solve([Zero, R(1, 2), One]), fine = Solve([Zero, R(1, 5), R(1, 2), R(3, 4), One]);
        foreach (SolverExactNumber x in new[] { R(1, 10), R(1, 5), R(1, 2), R(2, 3), R(3, 4), R(9, 10) })
            foreach (bool left in new[] { false, true })
            {
                CoupledField c = coarse.FieldAt(x, left), f = fine.FieldAt(x, left);
                Same(c.W, f.W, "w");
                Same(c.Psi, f.Psi, "psi");
                Same(c.M, f.M, "m");
                Same(c.V, f.V, "v");
            }
    }

    // Sum f^T u over the applied loads of one oracle, i.e. the work of its loads on another displacement field.
    private static SolverExactNumber Work(CoupledBendingReferenceOracle loads, CoupledOracleSolution displacement)
    {
        SolverExactNumber sum = Zero;
        for (int i = 0; i < loads.DofCount; i++)
            sum = Reduced(sum + loads.Load(i) * displacement.Displacements[i]);
        return sum;
    }

    // Global force and generalized moment equilibrium from the physical loads (not the consistent nodal loads): for a rigid
    // motion w = a + theta x, psi = theta, reactions and loads do no net work.
    private static void AssertEquilibrium(CoupledBendingReferenceOracle oracle, CoupledOracleSolution solution,
        (int Element, CoupledVector Intensity, SolverExactNumber Unused)[] uniform, (int Node, CoupledVector Force)[] forces)
    {
        for (int component = 0; component < 2; component++)
        {
            SolverExactNumber force = Zero, moment = Zero;
            foreach (var (element, intensity, _) in uniform)
            {
                SolverExactNumber q = component == 0 ? intensity.Y : intensity.Z;
                SolverExactNumber a = oracle.Position(element), b = oracle.Position(element + 1);
                force = force + q * (b - a);
                moment = moment + q * (b * b - a * a) / R(2);
            }
            foreach (var (node, f) in forces)
            {
                SolverExactNumber p = component == 0 ? f.Y : f.Z;
                force = force + p;
                moment = moment + p * oracle.Position(node);
            }
            CoupledDof w = component == 0 ? CoupledDof.Wy : CoupledDof.Wz, psi = component == 0 ? CoupledDof.PsiY : CoupledDof.PsiZ;
            for (int node = 0; node < oracle.NodeCount; node++)
            {
                int wDof = CoupledBendingReferenceOracle.Index(node, w), psiDof = CoupledBendingReferenceOracle.Index(node, psi);
                if (oracle.IsRestrained(wDof) || !IsZero(oracle.SpringStiffness(wDof)))
                {
                    SolverExactNumber r = solution.Reaction(wDof);
                    force = force + r;
                    moment = moment + r * oracle.Position(node);
                }
                if (oracle.IsRestrained(psiDof) || !IsZero(oracle.SpringStiffness(psiDof)))
                    moment = moment + solution.Reaction(psiDof);
            }
            Same(Zero, force, $"force equilibrium {component}");
            Same(Zero, moment, $"moment equilibrium {component}");
        }
    }

    private static bool AreSame(SolverExactNumber a, SolverExactNumber b) => ExactRational.Same(a, b);
}
