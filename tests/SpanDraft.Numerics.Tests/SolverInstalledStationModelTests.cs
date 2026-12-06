using SpanDraft.Solver.Kernel;
using Xunit;
using static System.BitConverter;
using static SpanDraft.Solver.Kernel.RestrainedDirections;

namespace SpanDraft.Tests;

/// <summary>
/// The shared station model, primitive order and protected distances with exact order (DEV-96 plan, sections 4.4, R1 and
/// R3), in gradual mode: the legacy order and results are unchanged, and the section 4.4 witnesses already show the
/// decisions the managed-mode tests (E8b) repeat under DAZ/FTZ.
/// </summary>
public sealed class SolverInstalledStationModelTests
{
    private static readonly double Epsilon = double.Epsilon;
    private static readonly double Lambda = UInt64BitsToDouble(1UL << 52);

    [Fact]
    public void PrimitiveOrderIsTheLegacyPermutationInGradualMode()
    {
        // R1: the bit keys order exactly as the former native primary keys, for adversarial positions with both zeros,
        // subnormals and neighbouring bits.
        double[] positions = [0, -0d, Epsilon, 2 * Epsilon, Lambda, Math.BitIncrement(Lambda), 0.5, Math.BitDecrement(0.5),
            Math.BitIncrement(0.5), 1, -Epsilon, double.NaN];
        var random = new Random(9603);
        double Pick() => positions[random.Next(positions.Length)];
        for (int sample = 0; sample < 200; sample++)
        {
            RigidRestraint[] restraints = [.. Enumerable.Range(0, 6).Select(_ => new RigidRestraint(Pick(),
                (RestrainedDirections)random.Next(1, 8)))];
            ElasticRestraint[] springs = [.. Enumerable.Range(0, 4).Select(_ => new ElasticRestraint(Pick(), random.Next(3),
                random.Next(3), random.Next(2) == 0))];
            InternalMomentRelease[] releases = [.. Enumerable.Range(0, 4).Select(_ => new InternalMomentRelease(Pick()))];
            TransversePointForce[] forces = [.. Enumerable.Range(0, 5).Select(_ => new TransversePointForce(Pick(), random.Next(-2, 3)))];
            AppliedPointMoment[] moments = [.. Enumerable.Range(0, 5).Select(_ => new AppliedPointMoment(Pick(), random.Next(-2, 3)))];
            TransverseLineLoad[] lines = [.. Enumerable.Range(0, 6).Select(_ => new TransverseLineLoad(Pick(), Pick(),
                random.Next(-2, 3), random.Next(-2, 3)))];
            var primitives = new MechanicalPrimitives(restraints, forces, moments, lines, springs, releases);

            Same(restraints.OrderBy(r => (r.Position, r.Directions, DoubleToInt64Bits(r.Position))), primitives.Restraints);
            Same(springs.OrderBy(r => (r.Position, DoubleToInt64Bits(r.Position), DoubleToInt64Bits(r.TranslationalStiffness),
                DoubleToInt64Bits(r.RotationalStiffness), r.RigidTranslation)), primitives.ElasticRestraints);
            Same(releases.OrderBy(r => (r.Position, DoubleToInt64Bits(r.Position))), primitives.MomentReleases);
            Same(forces.OrderBy(f => (f.Position, DoubleToInt64Bits(f.Position), DoubleToInt64Bits(f.Newtons))), primitives.PointForces);
            Same(moments.OrderBy(m => (m.Position, DoubleToInt64Bits(m.Position), DoubleToInt64Bits(m.NewtonMeters))),
                primitives.PointMoments);
            Same(lines.OrderBy(q => (q.Start, q.End, DoubleToInt64Bits(q.Start), DoubleToInt64Bits(q.End),
                DoubleToInt64Bits(q.StartNewtonsPerMeter), DoubleToInt64Bits(q.EndNewtonsPerMeter))), primitives.LineLoads);
        }

        // Record equality compares doubles by Equals; the bits make -0 and NaN payloads visible.
        static void Same<T>(IEnumerable<T> expected, IEnumerable<T> actual) =>
            Assert.Equal(expected.Select(Bits), actual.Select(Bits));

        static string Bits<T>(T item) => string.Join(",", typeof(T).GetProperties()
            .Select(p => p.GetValue(item) is double d ? DoubleToInt64Bits(d).ToString() : p.GetValue(item)!.ToString()));
    }

    [Fact]
    public void RadialSupportsAtZeroAndEpsilonAreTwoStablyRestrainedStations()
    {
        // Section 4.4 witness of M27: the exact keys keep 0 and Epsilon apart, both fields have rank 2 and the model is
        // stable; only the station distance range rule rejects it. A merged station would leave rank 1 (UnstableModel).
        InstalledTestCase test = InstalledTestCase.Uniform(1, 1, 100, 1, 0.6, 0.8).Pinned(0).Roller(Epsilon).Force(1, -1);
        StationModel stations = test.Snapshot().Stations();
        Assert.Equal([0, Epsilon, 1], stations.MechanicalStations.Select(s => s.Position));
        InstalledStability stability = InstalledStability.Check(stations);
        Assert.Equal((2, 2, true), (stability.LateralRank, stability.Vertical.BendingRank, stability.IsStable));
        Assert.Throws<NumericalRangeException>(() => CoupledSetup.Build(test.Snapshot()));
        // The planar path shares the station model: stable as well, then the same range rejection.
        MechanicalInput planar = new(1, 1, [new(0, U | W), new(Epsilon, W)], [new(1, -1)], [], []);
        Assert.True(MechanicalStability.Check(StationModel.Create(planar)).IsStable);
        Assert.Throws<NumericalRangeException>(() => SolverKernel.BuildSystem(planar));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void PositiveSubnormalSpringIsPresentAndStable(bool loaded)
    {
        // Section 4.4 witness of M28: a z spring of stiffness Epsilon counts (its bits are nonzero), binds the part right of
        // the release and fails only the normalized spring range. Read as zero it would be an invalid spring support.
        InstalledTestCase test = InstalledTestCase.Uniform(1, 1, 100, 1, 0.6, 0.8).Fixed(0).Release(0.5).Spring(1, Epsilon);
        if (loaded)
            test.Force(0.75, -1);
        StationModel stations = test.Snapshot().Stations();
        MechanicalStation spring = stations.MechanicalStations[^1];
        Assert.True(spring.ElasticW && spring.ElasticWz && !spring.RigidWy);
        Assert.True(InstalledStability.Check(stations).IsStable);
        Assert.Throws<NumericalRangeException>(() => CoupledSetup.Build(test.Snapshot()));
    }

    [Fact]
    public void StationDistanceIsDecidedFromTheGradualDifference()
    {
        // R3: the station distance rule subtracts with gradual underflow. Every station position has already passed the
        // zero-or-normal input rule, so a subnormal station (the M30c case Epsilon, Lambda + Epsilon: exactly Lambda apart)
        // is rejected before the distance rule; the gradual difference itself is pinned here.
        double right = Math.BitIncrement(Lambda);
        Assert.Equal(Lambda, GradualArithmetic.Subtract(right, Epsilon));
        // Normal stations closer than Lambda: Lambda and its successor are Epsilon apart and rejected in both paths.
        MechanicalInput planar = new(1, 1, [new(0, U | W), new(Lambda, W), new(right, W), new(1, W)], [new(0.5, -1)], [], []);
        Assert.Throws<NumericalRangeException>(() => BendingPreparation.Create(planar, StationModel.Create(planar)));
        InstalledTestCase installed = InstalledTestCase.Uniform(1, 1, 100, 1, 0.6, 0.8).Pinned(0).Roller(Lambda)
            .Roller(right).Roller(1).Force(0.5, -1);
        Assert.Throws<NumericalRangeException>(() => InstalledRange.Check(installed.Snapshot(), installed.Snapshot().Stations()));
        // A subnormal station position fails the input rule first, in both paths.
        MechanicalInput subnormal = new(1, 1, [new(0, U | W), new(Epsilon, W), new(1, W)], [new(0.5, -1)], [], []);
        Assert.Throws<NumericalRangeException>(() => BendingPreparation.Create(subnormal, StationModel.Create(subnormal)));
    }

    [Fact]
    public void SubnormalLoadWidthIsNormalizedFromItsExactDifference()
    {
        // R3 witness of M30a: L = 2^-968 and a load from Lambda to its successor: the exact width 2^-1074 normalizes to
        // 2^-106, inside the range. Under FTZ the native difference would flush to zero and reject.
        double length = Math.ScaleB(1.0, -968), end = Math.BitIncrement(Lambda);
        Assert.Equal(Epsilon, GradualArithmetic.Subtract(end, Lambda));
        Assert.Equal(Math.ScaleB(1.0, -106), Binary64.ScaleByPowerOfTwo(GradualArithmetic.Subtract(end, Lambda), 968));
        MechanicalInput planar = new(length, 1, [new(0, U | W | Theta)], [], [], [new(Lambda, end, -1)]);
        BendingPreparation preparation = BendingPreparation.Create(planar, StationModel.Create(planar));
        Assert.Equal(-968, preparation.EL);
        InstalledTestCase installed = InstalledTestCase.Uniform(length, 1, 100, 1, 0.6, 0.8).Fixed(0).Line(Lambda, end, -1);
        InstalledScaling scaling = InstalledRange.Check(installed.Snapshot(), installed.Snapshot().Stations());
        Assert.Equal(-968, scaling.EL);
    }

    [Fact]
    public void TransferDistanceFromASubnormalOriginIsTheGradualDifference()
    {
        // R3 witness of M30b on the unit level: the count-1 distance needs the correctly rounded difference; under DAZ the
        // native subtraction would read a subnormal origin as zero. The solver passes only zero or normal stations.
        double x = Math.BitIncrement(Math.BitIncrement(Lambda));
        RoundCounted distance = RoundCounted.Distance(x, Epsilon, 0);
        Assert.Equal(Math.BitIncrement(Lambda), distance.Value);
        Assert.Equal(1, distance.Count);
        Assert.False(distance.Underflow);
    }

    [Fact]
    public void ExactOrderedLoadsAssignSubnormalPositionsToTheirOwnStations()
    {
        // Load assignment and inclusion with exact order: a force at Epsilon on a station at Epsilon is a station load,
        // not a segment load of [0, Epsilon]; a line load on [Epsilon, 1] starts at that station.
        MechanicalInput planar = new(1, 1, [new(0, U | W), new(Epsilon, W), new(1, W)], [new(Epsilon, -1), new(0.5, -1)], [],
            [new(Epsilon, 1, -2)]);
        StationModel stations = StationModel.Create(planar);
        PreparedBendingLoads loads = PreparedBendingLoads.Create(planar.Primitives, stations, 0, 0, 0, 0);
        Assert.Empty(loads.Segments[0].Forces);
        Assert.Empty(loads.Segments[0].Lines);
        Assert.Equal(-1, loads.Stations[1].Force.Value);
        Assert.Single(loads.Segments[1].Forces);
        Assert.Equal(Epsilon, Assert.Single(loads.Segments[1].Lines).Start);
    }
}
