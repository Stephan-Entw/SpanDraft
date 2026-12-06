using Xunit;
using static SpanDraft.Tests.SolverReference.CoupledBendingFixtures;
using static SpanDraft.Tests.SolverReference.ExactRational;

namespace SpanDraft.Tests.SolverReference;

/// <summary>
/// Full y/z kinematic stability cases of the DEV-96 contract (docs/COUPLED_BENDING.md#stability). Mechanisms are
/// shown exactly: the reduced stiffness maps a nonzero rigid-body mode to zero.
/// </summary>
public sealed class CoupledBendingStabilityTests
{
    private static readonly SolverExactNumber SpringStiffness = R(2);

    // Pinned at 0, z-only translational spring at L = 1, tip Pz = −1, two elements.
    private static CoupledBendingReferenceOracle PinnedWithZSpring(Symmetric2 j)
    {
        var oracle = new CoupledBendingReferenceOracle([Zero, Midspan, L], [new(E, j), new(E, j)]);
        oracle.AddSupport(0, CoupledSupport.Pinned);
        oracle.AddZSpring(2, SpringStiffness);
        oracle.AddForce(2, TipDown);
        return oracle;
    }

    public static TheoryData<string> Sections => new("rectangle", "rectangle +α", "sharp L");

    private static Symmetric2 Section(string name) => name switch
    {
        "rectangle" => Rectangle,
        "rectangle +α" => RectangleAlpha,
        "sharp L" => SharpL,
        _ => throw new ArgumentOutOfRangeException(nameof(name))
    };

    [Theory]
    [MemberData(nameof(Sections))]
    public void PinnedWithZOnlySpringLeavesTheYRigidRotation(string section)
    {
        // Coupling through Iyz is a stiffness property and cannot remove the mode wy = x, psi_y = 1.
        CoupledBendingReferenceOracle oracle = PinnedWithZSpring(Section(section));
        IReadOnlyList<int> free = oracle.FreeDofs;
        var mode = new SolverExactNumber[free.Count];
        for (int i = 0; i < free.Count; i++)
        {
            int node = free[i] / CoupledBendingReferenceOracle.DofsPerNode;
            var dof = (CoupledDof)(free[i] % CoupledBendingReferenceOracle.DofsPerNode);
            mode[i] = dof switch
            {
                CoupledDof.Wy => oracle.Position(node),
                CoupledDof.PsiY => One,
                _ => Zero
            };
        }
        Assert.Contains(mode, value => !IsZero(value));
        SolverExactNumber[,] k = oracle.ReducedStiffness();
        for (int i = 0; i < free.Count; i++)
        {
            SolverExactNumber row = SolverExactLinearAlgebra.Dot(Enumerable.Range(0, free.Count).Select(j => (k[i, j], mode[j])));
            Assert.True(IsZero(row), $"{section}: K·mode is {Format(row)} at free DOF {free[i]}.");
        }
        Assert.Throws<InvalidOperationException>(() => oracle.Solve());
    }

    [Fact]
    public void ThePlanarZSubsystemOfTheSameModelIsStable()
    {
        // Today's planar model sees only wz and psi_z: pinned + spring is a stable rigid rotation, w(L) = Pz/k.
        CoupledBendingReferenceOracle oracle = PinnedWithZSpring(Rectangle);
        int[] zOnly = oracle.FreeDofs.Where(d => (CoupledDof)(d % CoupledBendingReferenceOracle.DofsPerNode)
            is CoupledDof.Wz or CoupledDof.PsiZ).ToArray();
        CoupledOracleSolution solution = oracle.Solve(zOnly);
        Same(CoupledVector.Of(Zero, R(-1, 2)), solution.W(L), "planar w(L)");
        Same(CoupledVector.Of(Zero, R(-1, 4)), solution.W(Midspan), "planar w(1/2)");
        for (int node = 0; node < 3; node++)
            Same(CoupledVector.Of(Zero, R(-1, 2)), solution.Psi(node), $"planar psi at node {node}");
    }

    [Theory]
    [MemberData(nameof(Sections))]
    public void AYRestraintAtTheSpringRemovesTheMechanism(string section)
    {
        // Negative control: the same coupled model with wy restrained at L solves. The load still produces a
        // pure rigid z rotation, so the elastic fields are zero.
        CoupledBendingReferenceOracle oracle = PinnedWithZSpring(Section(section));
        oracle.Restrain(2, CoupledDof.Wy);
        CoupledOracleSolution solution = oracle.Solve();
        Same(CoupledVector.Of(Zero, R(-1, 2)), solution.W(L), "restrained w(L)");
        Same(CoupledVector.Of(Zero, R(-1, 4)), solution.W(Midspan), "restrained w(1/2)");
        for (int node = 0; node < 3; node++)
            Same(CoupledVector.Of(Zero, R(-1, 2)), solution.Psi(node), $"restrained psi at node {node}");
    }

    [Theory]
    [MemberData(nameof(Sections))]
    public void PinnedWithRollerIsStableInBothDirections(string section)
    {
        Symmetric2 j = Section(section);
        var oracle = new CoupledBendingReferenceOracle([Zero, Midspan, L], [new(E, j), new(E, j)]);
        oracle.AddSupport(0, CoupledSupport.Pinned);
        oracle.AddSupport(2, CoupledSupport.Roller);
        oracle.AddForce(1, TipDown);
        CoupledOracleSolution solution = oracle.Solve();
        Same(CoupledVector.Zero, solution.W(L), "roller w(L)");
        Same(CoupledVector.Zero, solution.W(Zero), "pin w(0)");
    }

    [Fact]
    public void RotationalZSpringAloneDoesNotRestrainY()
    {
        // A psi_z spring plus a pin: z is stable, y keeps the rigid rotation about the pin.
        var oracle = new CoupledBendingReferenceOracle([Zero, L], [new(E, RectangleAlpha)]);
        oracle.AddSupport(0, CoupledSupport.Pinned);
        oracle.AddRotationalZSpring(0, SpringStiffness);
        oracle.AddForce(1, TipDown);
        Assert.Throws<InvalidOperationException>(() => oracle.Solve());
        // Negative control: a y restraint at the free end removes the mechanism. The exact solve of the reduced
        // coupled system succeeds (a remaining rigid-body mode would make it singular).
        oracle.Restrain(1, CoupledDof.Wy);
        CoupledOracleSolution solution = oracle.Solve();

        // Independent closed form. The model is statically determinate:
        // - y: wy = 0 at both ends and no moment at either end, so Mz ≡ 0 and there are no y reactions.
        // - z: m(x) = [0, −(1 − x)], as for the cantilever. The moment jump at x = 0 gives
        //   My(0+) = k psi_z(0), so psi_z(0) = −1/k = −1/2 and the spring reaction −k psi_z(0) = +1.
        // - w(1) = psi(0) + J⁻¹p/3 and psi(1) = psi(0) + J⁻¹p/2, where the frozen +α fixture gives
        //   J⁻¹p/3 = [18/25, −73/50] and J⁻¹p/2 = [27/25, −219/100].
        //   wy(1) = 0 gives psi_y(0) = −18/25, so wz(1) = −1/2 − 73/50 = −49/25 and psi(1) = [9/25, −269/100].
        Same(CoupledVector.Of(R(-18, 25), R(-1, 2)), solution.Psi(0), "psi(0)");
        Same(CoupledVector.Of(Zero, R(-49, 25)), solution.W(L), "w(1)");
        Same(CoupledVector.Of(R(9, 25), R(-269, 100)), solution.Psi(L), "psi(1)");
        Same(One, Negate(SpringStiffness * solution.Psi(0).Z), "rotational spring reaction −k psi_z(0)");
        Same(ClampMoment, solution.ElementEndMoment(0, rightEnd: false), "m(0+)");
        Same(CoupledVector.Zero, solution.ElementEndMoment(0, rightEnd: true), "m(1−)");
    }
}
