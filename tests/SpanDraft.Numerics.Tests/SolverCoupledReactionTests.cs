using SpanDraft.Solver.Kernel;
using SpanDraft.Tests.SolverReference;
using Xunit;
using static SpanDraft.Tests.SolverReference.ExactRational;

namespace SpanDraft.Tests;

/// <summary>
/// Coupled reactions (DEV-96 block 4): spring reactions from the independently enclosed jump and spring law (D5, M13),
/// explicit presence per direction (D10, M20) and global force and moment equilibrium in y and z within the directed
/// reported bounds (A10).
/// </summary>
public sealed class SolverCoupledReactionTests
{
    public static TheoryData<string> Cases => new(SolverCoupledMechanicsTests.Positive.Keys);

    [Theory]
    [InlineData(true, -7, 24, -163, 72, 5, 3, 5, 1)]
    [InlineData(false, -5, 24, -17, 8, 1, 2, 3, 2)]
    public void GuidedCantileverEnclosesIndependentReference(bool translation, int wy, int wyDenominator,
        int wz, int wzDenominator, int lateral, int lateralDenominator, int vertical, int verticalDenominator)
    {
        const double halfSqrt2 = 0.7071067811865476;
        InstalledTestCase test = InstalledTestCase.Uniform(1, 1, 0.5, 0.25, halfSqrt2, halfSqrt2)
            .Fixed(0).Spring(0.5, translation ? 9 : 0, translation ? 0 : 0.75).Force(1, -4);
        CoupledResult result = CoupledKernel.Solve(test.Snapshot());
        var tip = result.EvaluateAt(1, FieldSide.Left);
        CoupledResultChecks.Encloses(R(wy, wyDenominator), tip[CoupledComponent.Wy], "tip wy");
        CoupledResultChecks.Encloses(R(wz, wzDenominator), tip[CoupledComponent.Wz], "tip wz");
        CoupledReaction[] spring = result.Reactions.Where(r => r.Position == 0.5 &&
            r.Kind != CoupledReactionKind.Axial).ToArray();
        Assert.Equal(translation ? [CoupledReactionKind.ForceY, CoupledReactionKind.ForceZ]
            : new[] { CoupledReactionKind.MomentZ, CoupledReactionKind.MomentY }, spring.Select(r => r.Kind));
        CoupledResultChecks.Encloses(R(lateral, lateralDenominator), spring[0].Output, "lateral spring reaction");
        CoupledResultChecks.Encloses(R(vertical, verticalDenominator), spring[1].Output, "vertical spring reaction");
        CoupledResultChecks.Check(test, result, "guided cantilever");
    }

    [Theory]
    [InlineData("F2 z spring at midspan", 1, true)]
    [InlineData("B6 fixed, release and both z springs", 2, true)]
    [InlineData("B6 fixed, release and both z springs", 2, false)]
    [InlineData("F3 rigid translation with rotational spring", 1, false)]
    public void SpringReactionComparesTwoIndependentEnclosures(string name, int station, bool force)
    {
        CoupledReactionKind kind = force ? CoupledReactionKind.ForceZ : CoupledReactionKind.MomentY;
        // D5, M13a/b: the jump and the spring law each enclose the exact spring reaction of the oracle (-k w or -k psi), their
        // difference fits the sum of the bounds, and the delivered value is the one with the smaller bound (jump on a tie).
        InstalledTestCase test = SolverCoupledMechanicsTests.Positive[name]();
        CoupledSystem system = CoupledSetup.Build(test.Snapshot());
        VerifiedCoupledState state = CoupledStateSolver.Solve(system, out BendingSolveContext? context);
        Assert.NotNull(context);
        MechanicalStation at = system.Stations[station];
        Assert.True(kind == CoupledReactionKind.ForceZ ? at.ElasticWz : at.ElasticPsiZ);
        int exponent = system.Preparation.Scaling.StateExponents[kind == CoupledReactionKind.ForceZ ? 3 : 2];
        var jump = CoupledReactions.Jump(state, context, station, kind);
        var law = kind == CoupledReactionKind.ForceZ ? CoupledReactions.TranslationalSpringLaw(state, station)
            : CoupledReactions.RotationalSpringLaw(state, station);

        CoupledReferenceModel model = test.Reference();
        CoupledBendingReferenceOracle oracle = model.Oracle();
        CoupledOracleSolution solution = oracle.Solve();
        int node = oracle.NodeAt(SolverExactNumber.From(at.Position));
        SolverExactNumber exact = solution.Reaction(CoupledBendingReferenceOracle.Index(node, CoupledResultChecks.Dof(kind)));
        Assert.False(IsZero(exact));
        CoupledResultChecks.Encloses(exact, BendingFields.ToSi(jump.Value, jump.Bound, exponent), $"{name} jump");
        CoupledResultChecks.Encloses(exact, BendingFields.ToSi(law.Value, law.Bound, exponent), $"{name} spring law");

        NormalizedCoupledReaction delivered = CoupledReactions.Calculate(state, context)
            .Single(r => r.Kind == kind && ExactOrder.Equal(r.Position, at.Position));
        var expected = law.Bound < jump.Bound ? law : jump;
        Assert.Equal((expected.Value, expected.Bound), (delivered.Value, delivered.Bound));
        Assert.Equal(expected, BendingReactions.Choose(jump, law));
    }

    [Fact]
    public void InconsistentSpringEnclosuresAreAnInternalInconsistency()
    {
        // D5: two enclosures that cannot contain one exact value are rejected, not averaged or chosen.
        var failure = Assert.Throws<KernelFailureException>(() => BendingReactions.Choose((1, 0.25), (2, 0.25)));
        Assert.Equal(KernelFailureCause.InternalInconsistency, failure.Cause);
        Assert.Equal((1.0, 0.25), BendingReactions.Choose((1, 0.25), (1.25, 0.25)));
    }

    [Fact]
    public void ReactionsExistExactlyForBoundDirections()
    {
        // D10, M20, E9 (kernel): fixed: axial, Fy, Fz, Mz, My; pinned: axial, Fy, Fz; roller: Fy, Fz; a spring support binds
        // U as today: a z spring gives axial and Fz, a rigid translation with rotational spring axial, Fz and My, never a
        // lateral force. The axial reaction is exactly +0.
        InstalledTestCase test = InstalledTestCase.Uniform(4, 1, 100, 1, 0.6, 0.8).Fixed(0).Pinned(1).Roller(2)
            .Spring(3, 7).Spring(4, 0, 5, rigidTranslation: true).Line(0, 4, -1);
        CoupledResult result = CoupledKernel.Solve(test.Snapshot());
        var kinds = result.Reactions.GroupBy(r => r.Position).ToDictionary(g => g.Key, g => g.Select(r => r.Kind).ToArray());
        Assert.Equal([CoupledReactionKind.Axial, CoupledReactionKind.ForceY, CoupledReactionKind.ForceZ,
            CoupledReactionKind.MomentZ, CoupledReactionKind.MomentY], kinds[0]);
        Assert.Equal([CoupledReactionKind.Axial, CoupledReactionKind.ForceY, CoupledReactionKind.ForceZ], kinds[1]);
        Assert.Equal([CoupledReactionKind.ForceY, CoupledReactionKind.ForceZ], kinds[2]);
        Assert.Equal([CoupledReactionKind.Axial, CoupledReactionKind.ForceY, CoupledReactionKind.ForceZ], kinds[3]);
        Assert.Equal([CoupledReactionKind.Axial, CoupledReactionKind.ForceY, CoupledReactionKind.ForceZ,
            CoupledReactionKind.MomentZ, CoupledReactionKind.MomentY], kinds[4]);
        foreach (CoupledReaction axial in result.Reactions.Where(r => r.Kind == CoupledReactionKind.Axial))
            Assert.Equal((0UL, 0UL), (BitConverter.DoubleToUInt64Bits(axial.Output.Value),
                BitConverter.DoubleToUInt64Bits(axial.Output.VerifiedOutputBound)));
        CoupledResultChecks.Check(test, result, "presence");
        // The lateral reactions are nonzero here (oblique section, two lateral supports and a lateral fixed end).
        Assert.Contains(result.Reactions, r => r.Kind == CoupledReactionKind.ForceY && r.Output.Value != 0);
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void ReactionsSatisfyGlobalEquilibriumInBothDirections(string name)
    {
        // A10: the global equilibrium check of CoupledResultChecks.Equilibrium.
        InstalledTestCase test = SolverCoupledMechanicsTests.Positive[name]();
        CoupledResult result = CoupledKernel.Solve(test.Snapshot());
        CoupledResultChecks.Equilibrium(test, result.Reactions, name);
    }
}
