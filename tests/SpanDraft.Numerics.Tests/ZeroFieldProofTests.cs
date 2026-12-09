using SpanDraft.Solver.Kernel;
using Xunit;

namespace SpanDraft.Tests;

// Cheap proof tests: no assembly, numerical solve or extrema search.
public sealed class ZeroFieldProofTests
{
    private static InstalledTestCase Uniform() => InstalledTestCase.Uniform(2, 1, 1, 1, 1, 0);
    private static NetLoads Proof(RegularInput input, int budget = ZeroProofBudget.DefaultOperations)
    {
        StationModel stations = input.Stations();
        InstalledStability.Require(stations);
        return NetLoads.Create(stations, input.Primitives, input, budget);
    }
    private static void Check(RegularInput input, bool moment, bool shear)
    {
        NetLoads net = Proof(input);
        Assert.False(net.IsZeroBending);
        Assert.False(net.IsZero);
        Assert.Equal(moment, net.IsZeroMoment);
        Assert.Equal(shear, net.IsZeroShear);
    }

    [Fact]
    public void MomentProofIncludesSpringTranslationRotationAndHinge()
    {
        Check(Uniform().Spring(0, 1).Spring(2, 1).Force(0, -1).Force(2, -1).Snapshot(), true, true);
        Check(Uniform().Spring(0, 1, 1).Force(0, -1).Moment(0, 2).Snapshot(), true, true);
        Check(Uniform().Spring(0, 1).Spring(1, 1).Spring(2, 1).Release(1)
            .Force(0, -1).Force(1, -2).Force(2, -4).Snapshot(), true, true);
        // Same spring displacements without the hinge are not affine.
        Check(Uniform().Spring(0, 1).Spring(1, 1).Spring(2, 1)
            .Force(0, -1).Force(1, -2).Force(2, -4).Snapshot(), false, false);
        Check(Uniform().Spring(0, 1).Spring(1, 1).Spring(2, 1)
            .Force(0, -1).Force(1, -2).Force(2, Math.BitDecrement(-3d)).Snapshot(), false, false);
    }

    [Fact]
    public void GeneralShearProofAcceptsAsymmetricBalancedCouplesButNotANearZero()
    {
        var balanced = Uniform().Spring(0, 0, 1, true).Spring(2, 0, 2, true).Moment(0, -2).Moment(2, 3);
        Check(balanced.Snapshot(), false, true);
        Check(new ManualCompatibleInput(2, [new ManualSection(0, 2, 1, 1, 1, 1)], balanced.Primitives()), false, true);
        Check(Uniform().Spring(0, 0, 1, true).Spring(2, 0, Math.BitIncrement(1d), true)
            .Moment(0, -2).Moment(2, 2).Snapshot(), false, false);
        Check(Uniform().Fixed(0).Line(0, 2, 1).Snapshot(), false, false);
    }

    [Fact]
    public void BudgetExhaustionIsNotAZeroProofAndEarlierProofsRemainAvailable()
    {
        var balanced = Uniform().Spring(0, 0, 1, true).Spring(2, 0, 2, true).Moment(0, -2).Moment(2, 3).Snapshot();
        Assert.False(Proof(balanced, 0).IsZeroShear); // Neither cheap statics nor symmetry applies.
        var symmetric = Uniform().Spring(0, 0, 1, true).Spring(2, 0, 1, true).Moment(0, -2).Moment(2, 2).Snapshot();
        Assert.True(Proof(symmetric, 0).IsZeroShear); // Preserve already accepted symmetry on budget refusal.
        var split = new InstalledTestCase(2, new InstalledSection(0, 0.5, 1, 2, 1, 0.6, 0.8),
            new InstalledSection(0.5, 2, 1, 2, 1, 0.6, 0.8)).Spring(0, 0, 1, true)
            .Spring(2, 0, 1, true).Moment(0.5, -2).Moment(1.5, 2);
        Assert.True(Proof(split.Snapshot(), 0).IsZeroShear); // Common reflected partition, not mirrored segment count.
        Assert.False(Proof(new InstalledMechanicalInput(2,
            [split.Sections[0], split.Sections[1] with { E = 2 }], split.Primitives()), 0).IsZeroShear);
        var shift = Uniform().Spring(0, 1).Spring(2, 1).Force(0, -1).Force(2, -1).Snapshot();
        Assert.False(Proof(shift, 0).IsZeroMoment);
        Assert.True(Proof(shift, 0).IsZeroShear); // Independent cheap statics still applies.
        var net = Proof(shift);
        Assert.True(net.IsZeroMoment);
        var stations = shift.Stations();
        var forces = new Dictionary<double, CandidateFraction>(ExactPositionComparer.Instance)
            { [0] = CandidateFraction.Units(-1, 0), [2] = CandidateFraction.Units(-1, 0) };
        Assert.Equal(ZeroProofResult.BudgetExceeded, ZeroFieldProof.Moment(stations, forces,
            new Dictionary<double, CandidateFraction>(ExactPositionComparer.Instance), false, 0));
    }
}
