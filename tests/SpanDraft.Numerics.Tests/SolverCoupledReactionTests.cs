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
        Assert.Equal([CoupledReactionKind.Axial, CoupledReactionKind.ForceZ], kinds[3]);
        Assert.Equal([CoupledReactionKind.Axial, CoupledReactionKind.ForceZ, CoupledReactionKind.MomentY], kinds[4]);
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
        // A10: with all loads in z and every reaction R_F, R_M at x_i, exactly
        // z: sum R_Fz + sum P + int q = 0,  sum (R_Fz + P)(L - x) + int q (L - s) ds - sum (R_My + C) = 0,
        // y: sum R_Fy = 0,                  sum R_Fy (L - x) - sum R_Mz = 0,
        // so each residual of the reported values is at most the correspondingly weighted sum of the reported bounds.
        InstalledTestCase test = SolverCoupledMechanicsTests.Positive[name]();
        CoupledResult result = CoupledKernel.Solve(test.Snapshot());
        CoupledReferenceModel model = test.Reference();
        SolverExactNumber length = model.Length;
        SolverExactNumber forceY = Zero, momentY = Zero, forceZ = Zero, momentZ = Zero;
        SolverExactNumber slackForceY = Zero, slackMomentY = Zero, slackForceZ = Zero, slackMomentZ = Zero;
        foreach (CoupledReaction reaction in result.Reactions)
        {
            SolverExactNumber x = SolverExactNumber.From(reaction.Position);
            SolverExactNumber value = SolverExactNumber.From(reaction.Output.Value);
            SolverExactNumber bound = SolverExactNumber.From(reaction.Output.VerifiedOutputBound);
            SolverExactNumber lever = length - x;
            switch (reaction.Kind)
            {
                case CoupledReactionKind.ForceY:
                    forceY = Reduced(forceY + value);
                    slackForceY = Reduced(slackForceY + bound);
                    momentY = Reduced(momentY + value * lever);
                    slackMomentY = Reduced(slackMomentY + bound * lever);
                    break;
                case CoupledReactionKind.MomentZ:
                    momentY = Reduced(momentY - value);
                    slackMomentY = Reduced(slackMomentY + bound);
                    break;
                case CoupledReactionKind.ForceZ:
                    forceZ = Reduced(forceZ + value);
                    slackForceZ = Reduced(slackForceZ + bound);
                    momentZ = Reduced(momentZ + value * lever);
                    slackMomentZ = Reduced(slackMomentZ + bound * lever);
                    break;
                case CoupledReactionKind.MomentY:
                    momentZ = Reduced(momentZ - value);
                    slackMomentZ = Reduced(slackMomentZ + bound);
                    break;
            }
        }
        foreach (var (x, pz) in model.Forces)
        {
            forceZ = Reduced(forceZ + pz);
            momentZ = Reduced(momentZ + pz * (length - x));
        }
        foreach (var (_, cy) in model.Moments)
            momentZ = Reduced(momentZ - cy);
        foreach (ReferenceLineLoad load in model.LineLoads)
        {
            // Exact integrals of the linear intensity q(s) and of q(s) (L - s) over [a, b].
            SolverExactNumber a = load.Start, b = load.End, qa = load.StartIntensity, qb = load.EndIntensity;
            SolverExactNumber width = b - a;
            forceZ = Reduced(forceZ + (qa + qb) * width / R(2));
            // int (L - s) q ds = width/6 [(L - a)(2 qa + qb) + (L - b)(qa + 2 qb)] for linear q.
            momentZ = Reduced(momentZ + width / R(6) * ((length - a) * (R(2) * qa + qb) + (length - b) * (qa + R(2) * qb)));
        }
        Assert.True(forceY.Abs().CompareTo(slackForceY) <= 0, $"{name}: y force equilibrium");
        Assert.True(momentY.Abs().CompareTo(slackMomentY) <= 0, $"{name}: y moment equilibrium");
        Assert.True(forceZ.Abs().CompareTo(slackForceZ) <= 0, $"{name}: z force equilibrium");
        Assert.True(momentZ.Abs().CompareTo(slackMomentZ) <= 0, $"{name}: z moment equilibrium");
    }
}
