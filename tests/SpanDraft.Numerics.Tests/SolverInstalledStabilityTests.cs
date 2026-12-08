using SpanDraft.Solver.Kernel;
using SpanDraft.Tests.SolverReference;
using Xunit;
using static SpanDraft.Tests.SolverReference.ExactRational;

namespace SpanDraft.Tests;

/// <summary>
/// Exact installed stability (docs/COUPLED_SOLVER_VERIFICATION.md, B1-B12): axial, lateral rank 2 and vertical rank
/// 2 (h + 1), decided from exact stored coordinates before every range check, also for unloaded beams.
/// </summary>
public sealed class SolverInstalledStabilityTests
{
    private static readonly InstalledSection[] Orientations =
    [
        new(0, 1, 1, 100, 1, 1, 0), new(0, 1, 1, 100, 1, 0, 1), new(0, 1, 1, 100, 1, 0.6, 0.8),
        new(0, 1, 1, 4, 1, -3, 4), new(0, 1, 1, 1e8, 1, 0.6, 0.8), new(0, 1, 1, 1, 1, 0.6, 0.8)
    ];

    private static InstalledStability Stability(InstalledTestCase test) => InstalledStability.Check(test.Snapshot().Stations());

    private static void Unstable(InstalledTestCase test, int lateral, int vertical, int verticalModes, bool axial)
    {
        InstalledStability stability = Stability(test);
        Assert.False(stability.IsStable);
        Assert.Equal(axial, stability.AxiallyRestrained);
        Assert.Equal(lateral, stability.LateralRank);
        Assert.Equal(vertical, stability.Vertical.BendingRank);
        Assert.Equal(verticalModes, stability.Vertical.BendingModes);
        MechanicalMechanismException mechanism = Assert.Throws<MechanicalMechanismException>(() => CoupledSetup.Build(test.Snapshot()));
        Assert.Equal(stability.Combined, mechanism.Stability);
    }

    [Fact]
    public void B1PinnedWithZSpringIsStableInBothModels()
    {
        // The lateral guide at the spring restrains rotation about the pin.
        foreach (InstalledSection section in Orientations)
        {
            InstalledTestCase test = new InstalledTestCase(1, section).Pinned(0).Spring(1, 2).Force(1, -1);
            Assert.True(MechanicalStability.Check(test.Snapshot().Stations()).IsStable, "planar");
            Assert.True(Stability(test).IsStable);
        }
    }

    [Fact]
    public void B2PinnedWithRotationalSpringIsStableAlsoWithoutLoads()
    {
        foreach (bool loaded in new[] { true, false })
        {
            InstalledTestCase test = InstalledTestCase.Uniform(1, 1, 100, 1, 0.6, 0.8).Pinned(0).Spring(1, 0, 3);
            if (loaded)
                test.Force(1, -1);
            Assert.True(Stability(test).IsStable);
        }
    }

    [Fact]
    public void B3TwoDistinctRadialRestraintsStabilizeEveryOrientationAndRatio()
    {
        foreach (InstalledSection section in Orientations)
            foreach (Func<InstalledTestCase, InstalledTestCase> supports in new Func<InstalledTestCase, InstalledTestCase>[]
                     {
                         t => t.Pinned(0).Roller(1), t => t.Roller(0).Pinned(1), t => t.Pinned(0.3).Roller(0.7),
                         t => t.Roller(0.25).Pinned(0.5).Roller(1)
                     })
            {
                InstalledTestCase test = supports(new InstalledTestCase(1, section)).Force(0.6, -1);
                InstalledStability stability = Stability(test);
                Assert.True(stability.IsStable, test.ToString());
                Assert.Equal(2, stability.LateralRank);
                CoupledSetup.Build(test.Snapshot());
            }
    }

    [Fact]
    public void B4OnlyRollersLeaveTheAxialMechanism()
    {
        Unstable(InstalledTestCase.Uniform(1, 1, 100, 1, 0.6, 0.8).Roller(0).Roller(1).Force(0.5, -1),
            lateral: 2, vertical: 2, verticalModes: 2, axial: false);
    }

    [Fact]
    public void B5FreeInteriorReleaseIsAVerticalMechanismOnly()
    {
        // The release cuts only the vertical field: lateral rank 2 of 2, vertical 3 of 4.
        Unstable(InstalledTestCase.Uniform(1, 1, 100, 1, 0.6, 0.8).Fixed(0).Release(0.5).Force(1, -1),
            lateral: 2, vertical: 3, verticalModes: 4, axial: true);
    }

    [Fact]
    public void B6ZSpringBeyondTheReleaseBindsTheRemainingVerticalMode()
    {
        foreach (double stiffness in new[] { 1e-300, 1, 1e300 })
        {
            InstalledStability stability = Stability(InstalledTestCase.Uniform(1, 1, 100, 1, 0.6, 0.8).Fixed(0)
                .Release(0.5).Spring(1, stiffness).Force(1, -1));
            Assert.True(stability.IsStable);
            Assert.Equal(4, stability.Vertical.BendingRank);
        }
        CoupledSetup.Build(InstalledTestCase.Uniform(1, 1, 100, 1, 0.6, 0.8).Fixed(0).Release(0.5).Spring(1, 2)
            .Force(1, -1).Snapshot());
    }

    [Fact]
    public void B7ExactRankEqualsTheEnergyNullityOfTheOracle()
    {
        // Random legal topologies on five positions: the rigid-body modes the exact ranks leave equal the nullity of the
        // exact reduced Hermite stiffness (springs count whatever their stiffness; the oracle has no axial field).
        double[] positions = [0, 0.25, 0.5, 0.75, 1];
        string[] kinds = ["none", "fixed", "pinned", "roller", "spring w", "spring psi", "springs", "rigid w spring"];
        var random = new Random(9602);
        int stable = 0, unstable = 0;
        for (int sample = 0; sample < 160; sample++)
        {
            InstalledTestCase test = InstalledTestCase.Uniform(1, 1, 4, 1, -3, 4);
            for (int p = 0; p < positions.Length; p++)
            {
                string kind = kinds[random.Next(kinds.Length)];
                bool interior = p > 0 && p < positions.Length - 1;
                bool release = interior && random.Next(3) == 0 && kind is "none" or "pinned" or "roller" or "spring w";
                if (release)
                    test.Release(positions[p]);
                _ = kind switch
                {
                    "fixed" => test.Fixed(positions[p]),
                    "pinned" => test.Pinned(positions[p]),
                    "roller" => test.Roller(positions[p]),
                    "spring w" => test.Spring(positions[p], 3),
                    "spring psi" => test.Spring(positions[p], 0, 2),
                    "springs" => test.Spring(positions[p], 3, 2),
                    "rigid w spring" => test.Spring(positions[p], 0, 2, rigidTranslation: true),
                    _ => test
                };
            }
            InstalledStability stability = Stability(test);
            int modes = InstalledStability.LateralModes - stability.LateralRank +
                stability.Vertical.BendingModes - stability.Vertical.BendingRank;
            SolverExactNumber[,] k = test.Reference().Oracle().ReducedStiffness();
            Assert.Equal(k.GetLength(0) - ExactRank(k), modes);
            if (modes == 0) stable++; else unstable++;
        }
        // The generated set contains fewer mechanisms under the guided support contract.
        Assert.Equal((155, 5), (stable, unstable));
        Unstable(InstalledTestCase.Uniform(1, 1, 100, 1, 0.6, 0.8).Spring(0, 0, 3).Spring(1, 0, 3),
            lateral: 1, vertical: 1, verticalModes: 2, axial: true);
    }

    [Fact]
    public void B8BitAdjacentSupportsAreDistinctStationsAndNeverAMechanism()
    {
        double next = Math.BitIncrement(1.0);
        InstalledTestCase adjacent = InstalledTestCase.Uniform(2, 1, 100, 1, 0.6, 0.8).Pinned(1).Roller(next).Force(2, -1);
        InstalledStability stability = Stability(adjacent);
        Assert.True(stability.IsStable);
        Assert.Equal(4, adjacent.Snapshot().Stations().MechanicalStations.Length);
        // Whatever the range and proof decide later, the setup never reports a mechanism.
        try { CoupledSetup.Build(adjacent.Snapshot()); }
        catch (NumericalRangeException) { }

        // Section 4.4 witness: radial supports at 0 and Epsilon are two stations, stable, and fail the range check.
        InstalledTestCase subnormal = InstalledTestCase.Uniform(1, 1, 100, 1, 0.6, 0.8).Pinned(0).Roller(double.Epsilon).Force(1, -1);
        Assert.Equal(3, subnormal.Snapshot().Stations().MechanicalStations.Length);
        Assert.True(Stability(subnormal).IsStable);
        Assert.Throws<NumericalRangeException>(() => CoupledSetup.Build(subnormal.Snapshot()));
    }

    [Fact]
    public void B9MechanismTakesPrecedenceOverOutOfRangeStiffnessAndLoads()
    {
        InstalledSection[] outOfRange = [new(0, 1, 1e300, 1e300, 1, 0.6, 0.8), new(0, 1, 1e-300, 1e-300, 1e-300, 0.6, 0.8),
            new(0, 1, 1, 100, 1, double.Epsilon, 1)];
        foreach (InstalledSection section in outOfRange)
        {
            Assert.Throws<MechanicalMechanismException>(() => CoupledSetup.Build(new InstalledTestCase(1, section)
                .Pinned(0).Force(1, -1e308).Snapshot()));
            // Negative control: with a roller the same model is stable and the range check rejects it.
            Assert.Throws<NumericalRangeException>(() => CoupledSetup.Build(new InstalledTestCase(1, section)
                .Pinned(0).Roller(1).Force(0.5, -1e308).Snapshot()));
        }
    }

    [Fact]
    public void B10StabilityIsNeverBypassedAndOnlyExactZeroNetLoadsAreUnloaded()
    {
        Unstable(InstalledTestCase.Uniform(1, 1, 100, 1, 0.6, 0.8).Pinned(0), lateral: 1, vertical: 1, verticalModes: 2, axial: true);
        Unstable(InstalledTestCase.Uniform(1, 1, 100, 1, 0.6, 0.8).Pinned(0).Force(0.5, 0).Line(0, 1, -0d),
            lateral: 1, vertical: 1, verticalModes: 2, axial: true);
        CoupledSystem zeros = CoupledSetup.Build(InstalledTestCase.Uniform(1, 1, 100, 1, 0.6, 0.8).Pinned(0).Roller(1)
            .Force(0.5, 0).Moment(0.25, -0d).Line(0, 1, 0).Snapshot());
        Assert.True(zeros.Preparation.IsUnloaded);
        CoupledSystem cancelling = CoupledSetup.Build(InstalledTestCase.Uniform(1, 1, 100, 1, 0.6, 0.8).Pinned(0).Roller(1)
            .Force(0.5, 1).Force(0.5, -1).Snapshot());
        // DEV-96 block 2A: exactly cancelling loads are a zero net load. The original identities remain, and a net load
        // that is merely tiny is not unloaded.
        Assert.True(cancelling.Preparation.IsUnloaded);
        Assert.Contains(cancelling.EventStations, e => e.PointForces.Length == 2);
        CoupledSystem remainder = CoupledSetup.Build(InstalledTestCase.Uniform(1, 1, 100, 1, 0.6, 0.8).Pinned(0).Roller(1)
            .Force(0.5, 1).Force(0.5, -Math.BitIncrement(1)).Snapshot());
        Assert.False(remainder.Preparation.IsUnloaded);
        Unstable(InstalledTestCase.Uniform(1, 1, 100, 1, 0.6, 0.8).Pinned(0).Force(0.5, 1).Force(0.5, -1),
            lateral: 1, vertical: 1, verticalModes: 2, axial: true);
    }

    [Fact]
    public void B11RigidTranslationWithRotationalSpringGuidesBothLateralDofs()
    {
        InstalledTestCase test = InstalledTestCase.Uniform(1, 1, 100, 1, 0.6, 0.8).Pinned(0).Spring(1, 0, 5, rigidTranslation: true);
        MechanicalStation station = test.Snapshot().Stations().MechanicalStations[^1];
        Assert.True(station.RigidWz);
        Assert.True(station.RigidWy);
        Assert.True(station.RigidPsiY);
        Assert.True(station.ElasticPsiZ);
        Assert.False(station.ElasticWz);
        Assert.True(Stability(test).IsStable);
        Assert.True(Stability(InstalledTestCase.Uniform(1, 1, 100, 1, 0.6, 0.8).Fixed(0)
            .Spring(1, 0, 5, rigidTranslation: true)).IsStable);
    }

    [Fact]
    public void B12ReleaseAtACoincidentForceSupportAndSectionBoundaryIsStable()
    {
        InstalledTestCase test = new InstalledTestCase(1, SolverCoupledSystemTests.Alpha(0, 0.5),
            SolverCoupledSystemTests.MinusAlpha(0.5, 1)).Fixed(0).Pinned(0.5).Release(0.5).Force(0.5, -1).Roller(1);
        InstalledStability stability = Stability(test);
        Assert.True(stability.IsStable);
        Assert.Equal(2, stability.LateralRank);
        Assert.Equal(4, stability.Vertical.BendingModes);
        MechanicalStation release = test.Snapshot().Stations().MechanicalStations.Single(s => s.Release);
        Assert.True(release.RigidWy && release.RigidWz && !release.RigidPsiY && !release.RigidPsiZ);
    }

    [Fact]
    public void IllegalCoincidencesKeepTheirInvalidModelPrecedence()
    {
        InstalledTestCase[] invalid =
        [
            InstalledTestCase.Uniform(1, 1, 100, 1, 0.6, 0.8).Fixed(0).Fixed(0.5).Release(0.5),
            InstalledTestCase.Uniform(1, 1, 100, 1, 0.6, 0.8).Fixed(0).Release(0.5).Moment(0.5, 1),
            InstalledTestCase.Uniform(1, 1, 100, 1, 0.6, 0.8).Fixed(0).Release(0.5).Spring(0.5, 0, 2),
            InstalledTestCase.Uniform(1, 1, 100, 1, 0.6, 0.8).Fixed(0).Pinned(1).Spring(1, 2),
            InstalledTestCase.Uniform(1, 1, 100, 1, 0.6, 0.8).Fixed(0).Release(0),
            InstalledTestCase.Uniform(1, 1, 100, 1, 0.6, 0.8).Fixed(0).Spring(1, 0, 0)
        ];
        foreach (InstalledTestCase test in invalid)
            Assert.Throws<InvalidMechanicalModelException>(() => CoupledSetup.Build(test.Snapshot()));
    }

    [Fact]
    public void CoincidentRigidRestraintsUniteAndAxialPresenceIsSeparate()
    {
        // Pinned and roller at one position: one station with the union; a fixed support alone binds both fields.
        InstalledTestCase union = InstalledTestCase.Uniform(1, 1, 100, 1, 0.6, 0.8).Roller(0).Pinned(-0d).Roller(1);
        StationModel stations = union.Snapshot().Stations();
        Assert.Equal(2, stations.MechanicalStations.Length);
        Assert.True(stations.MechanicalStations[0].Directions.HasFlag(RestrainedDirections.U));
        Assert.True(Stability(union).IsStable);
        Assert.True(Stability(InstalledTestCase.Uniform(1, 1, 100, 1, 0.6, 0.8).Fixed(1)).IsStable);
        Assert.False(Stability(InstalledTestCase.Uniform(1, 1, 100, 1, 0.6, 0.8).Roller(0).Roller(0.5).Roller(1))
            .AxiallyRestrained);
    }

    private static int ExactRank(SolverExactNumber[,] matrix)
    {
        int rows = matrix.GetLength(0), columns = matrix.GetLength(1);
        var m = (SolverExactNumber[,])matrix.Clone();
        int rank = 0;
        for (int column = 0; column < columns && rank < rows; column++)
        {
            int pivot = Enumerable.Range(rank, rows - rank).FirstOrDefault(r => !IsZero(m[r, column]), -1);
            if (pivot < 0)
                continue;
            for (int j = 0; j < columns; j++)
                (m[rank, j], m[pivot, j]) = (m[pivot, j], m[rank, j]);
            for (int r = rank + 1; r < rows; r++)
            {
                if (IsZero(m[r, column]))
                    continue;
                SolverExactNumber factor = Reduced(m[r, column] / m[rank, column]);
                for (int j = column; j < columns; j++)
                    m[r, j] = Reduced(m[r, j] - factor * m[rank, j]);
            }
            rank++;
        }
        return rank;
    }
}
