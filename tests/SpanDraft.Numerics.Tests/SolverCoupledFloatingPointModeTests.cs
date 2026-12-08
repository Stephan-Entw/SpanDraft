using System.Numerics;
using SpanDraft.Core.Beams;
using SpanDraft.Core.Sections;
using SpanDraft.Core.Units;
using SpanDraft.Solver;
using SpanDraft.Solver.Kernel;
using Xunit;
using static System.BitConverter;

namespace SpanDraft.Tests;

[CollectionDefinition(nameof(FloatingPointModeCollection), DisableParallelization = true)]
public sealed class FloatingPointModeCollection;

/// <summary>
/// Managed floating-point modes (E8, block 1 part "E8a" and block 2 part "E8b"): x86-64 runs gradual, DAZ, FTZ and DAZ+FTZ;
/// AArch64 runs gradual and FPCR.FZ. Every input is created in gradual mode before the scope, every operation is warmed up in gradual mode,
/// and the assertions run after the scope. Stored-bit decisions, exact coefficients and the Error/Magnitude bounds of the
/// directed arithmetic must not depend on the mode (DEV-96 plan, sections 5.1, 5.4 and L1(e)).
/// </summary>
[Collection(nameof(FloatingPointModeCollection))]
public sealed class SolverCoupledFloatingPointModeTests
{
    private static readonly double Epsilon = double.Epsilon;
    private static readonly double Lambda = UInt64BitsToDouble(1UL << 52);
    private static readonly double Tiny = Math.ScaleB(1.0, -1023);

    public static TheoryData<FloatingPointMode> Modes => new(FloatingPointControl.Modes);

    [Fact]
    public void HelperIsAvailableOnEveryRequiredPlatform()
    {
        if (!FloatingPointControl.IsRequiredPlatform)
            Assert.Skip($"Not a required E8 platform: {FloatingPointControl.Environment}.");
        Assert.True(FloatingPointControl.IsAvailable,
            $"The native helper {FloatingPointControl.HelperName} is missing on {FloatingPointControl.Environment}.");
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void ModeIsActiveDuringManagedWorkAndTheRegisterIsRestored(FloatingPointMode mode)
    {
        RequireHelper();
        ulong before = FloatingPointControl.Read();
        List<string> log;
        using (var scope = new FloatingPointModeScope(mode))
        {
            // Managed work between the checks: the mode must still be active afterwards.
            double sum = 0;
            for (int i = 1; i < 1000; i++)
                sum += 1.0 / i;
            scope.VerifyActive($"after managed work ({sum:R})");
            log = scope.Log;
        }
        Assert.Equal(before, FloatingPointControl.Read());
        Assert.All(log, entry => Assert.Contains("register", entry));
        TestContext.Current.TestOutputHelper?.WriteLine($"{FloatingPointControl.Environment}, {mode}: {string.Join("; ", log)}");
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void DirectionClassificationReadsStoredBitsInEveryMode(FloatingPointMode mode)
    {
        RequireHelper();
        InstalledSection[] coupled = [Section(1, Tiny), Section(1, Epsilon), Section(Epsilon, 1), Section(0.6, 0.8)];
        InstalledSection[] decoupled = [Section(1, 0), Section(1, -0d), Section(-0d, 1), Section(0, -1)];
        InstalledSectionTensor tensor = InstalledSectionTensor.FromPrincipal(SecondMomentOfArea.FromMetersToTheFourth(Math.ScaleB(1.0, 1023)),
            SecondMomentOfArea.FromMetersToTheFourth(Math.ScaleB(1.0, -1000)), Tiny, SectionInstallation.Zero);
        Warm();

        bool[] coupledDecoupled, decoupledDecoupled;
        bool core, nativeZero;
        using (var scope = new FloatingPointModeScope(mode))
        {
            coupledDecoupled = coupled.Select(InstalledClassification.IsDecoupled).ToArray();
            decoupledDecoupled = decoupled.Select(InstalledClassification.IsDecoupled).ToArray();
            core = tensor.IsDecoupled;
            nativeZero = FloatingPointProbe.NativeEqualsZero(Tiny);
            scope.VerifyActive("after classification");
        }
        Assert.All(coupledDecoupled, Assert.False);
        Assert.All(decoupledDecoupled, Assert.True);
        Assert.False(core, "Core must classify the subnormal direction as coupled");
        // M18: where the mode flushes inputs, a floating comparison misreads the stored subnormal component as zero.
        Assert.Equal(FloatingPointControl.Effect(mode).InputsFlushed, nativeZero);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void RangeDecisionsAndExactCoefficientsAreModeIndependent(FloatingPointMode mode)
    {
        RequireHelper();
        InstalledSection n2 = new(0, 1, 1, Math.ScaleB(1.0, 1023), Math.ScaleB(1.0, -1000), 1, Tiny);
        InstalledSection c52 = new(0, 1, 1, double.MaxValue, Epsilon, 1, Epsilon);
        InstalledSection subnormalMoments = new(0, 1, Math.ScaleB(1.0, 1000), 2 * Epsilon, Epsilon, Math.Cos(0.3), Math.Sin(0.3));
        BigInteger length = Binary64.ExactUnits(0.6);
        var expected = Coefficients(subnormalMoments, length);
        Assert.Throws<NumericalRangeException>(() => InstalledRange.CheckSections([n2]));

        bool n2Rejected = false, c52Rejected = false;
        ulong[] actual;
        using (var scope = new FloatingPointModeScope(mode))
        {
            try { InstalledRange.CheckSections([n2]); } catch (NumericalRangeException) { n2Rejected = true; }
            try { InstalledRange.CheckSections([c52]); } catch (NumericalRangeException) { c52Rejected = true; }
            actual = Coefficients(subnormalMoments, length);
            scope.VerifyActive("after coefficients");
        }
        Assert.True(n2Rejected, "N2: the normalized weak stiffness must be rejected before dispatch");
        Assert.True(c52Rejected, "C5: K2 = Epsilon must be rejected");
        Assert.Equal(expected, actual);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void DirectedBoundsAreModeIndependent(FloatingPointMode mode)
    {
        // L1(e): Error and Magnitude of every Bounded result and every directed operation are the same bits in every mode;
        // only the Value of a Bounded result may differ where the hardware flushes it.
        RequireHelper();
        var expected = BoundBits();
        ulong[] actual;
        using (var scope = new FloatingPointModeScope(mode))
        {
            actual = BoundBits();
            scope.VerifyActive("after directed arithmetic");
        }
        Assert.Equal(expected.Length, actual.Length);
        for (int i = 0; i < expected.Length; i++)
            Assert.True(expected[i] == actual[i], $"bound {i}: 0x{expected[i]:X} in gradual mode, 0x{actual[i]:X} in {mode}");
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void CancelledSumStaysEnclosedWhenTheModeFlushesItsSubnormalOperand(FloatingPointMode mode)
    {
        // Regression for B1-F1, managed: the exact sum lambda + (-(lambda - Epsilon)) is Epsilon. Gradual mode gives Epsilon,
        // a flushed subnormal operand gives lambda (DAZ, DAZ+FTZ, AArch64 FZ), and a flushed subnormal result alone gives
        // zero (FTZ). Magnitude and Error keep their bits in every mode and enclose each of the three values.
        RequireHelper();
        Bounded left = new(Lambda), right = new(-CancellingOperand);
        Bounded expected = left + right;
        Bounded actual;
        using (var scope = new FloatingPointModeScope(mode))
        {
            actual = left + right;
            scope.VerifyActive("after the cancelling sum");
        }
        var (inputsFlushed, resultsFlushed) = FloatingPointControl.Effect(mode);
        double value = inputsFlushed ? Lambda : resultsFlushed ? 0 : double.Epsilon;
        Assert.Equal(DoubleToUInt64Bits(value), DoubleToUInt64Bits(actual.Value));
        Assert.Equal(DoubleToUInt64Bits(expected.Magnitude), DoubleToUInt64Bits(actual.Magnitude));
        Assert.Equal(DoubleToUInt64Bits(expected.Error), DoubleToUInt64Bits(actual.Error));
        SolverExactNumber exact = SolverExactNumber.From(double.Epsilon);
        foreach (double possible in new[] { 0, double.Epsilon, Lambda })
        {
            SolverExactNumber candidate = SolverExactNumber.From(possible);
            Assert.True(candidate.Abs().CompareTo(SolverExactNumber.From(actual.Magnitude)) <= 0,
                $"{possible:R} exceeds the magnitude {actual.Magnitude:R}");
            Assert.True((candidate - exact).Abs().CompareTo(SolverExactNumber.From(actual.Error)) <= 0,
                $"{possible:R} is not enclosed by the error {actual.Error:R}");
        }
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void GradualArithmeticAndExactOrderReproduceGradualResults(FloatingPointMode mode)
    {
        RequireHelper();
        double[] values = Values();
        var expected = ArithmeticBits(values, native: true);
        double[] sorted = values.OrderBy(v => v, ExactPositionComparer.Instance).ToArray();
        Warm();
        ulong[] actual;
        double[] sortedInMode;
        using (var scope = new FloatingPointModeScope(mode))
        {
            actual = ArithmeticBits(values, native: false);
            sortedInMode = values.OrderBy(v => v, ExactPositionComparer.Instance).ToArray();
            scope.VerifyActive("after arithmetic");
        }
        Assert.Equal(expected, actual);
        Assert.Equal(sorted.Select(DoubleToUInt64Bits), sortedInMode.Select(DoubleToUInt64Bits));
    }

    // E8b inputs (block 2), formed once in gradual mode. Section 4.4 witnesses: radial supports at 0 and Epsilon (M27) and
    // a z spring of stiffness Epsilon right of a release (M28); R1 order witnesses (M31); R3 width witness (M30a).
    private static readonly InstalledTestCase TwoRadialSupports = InstalledTestCase.Uniform(1, 1, 100, 1, 0.6, 0.8)
        .Pinned(0).Roller(Epsilon).Force(1, -1);
    private static readonly InstalledTestCase SubnormalSpringLoaded = InstalledTestCase.Uniform(1, 1, 100, 1, 0.6, 0.8)
        .Fixed(0).Release(0.5).Spring(1, Epsilon).Force(0.75, -1);
    private static readonly InstalledTestCase SubnormalSpringUnloaded = InstalledTestCase.Uniform(1, 1, 100, 1, 0.6, 0.8)
        .Fixed(0).Release(0.5).Spring(1, Epsilon);
    private static readonly InstalledTestCase[] StationWitnesses = [TwoRadialSupports, SubnormalSpringLoaded, SubnormalSpringUnloaded];
    private static readonly RigidRestraint[] OrderRestraints = [new(Epsilon, RestrainedDirections.W),
        new(0, RestrainedDirections.U | RestrainedDirections.W)];
    private static readonly TransverseLineLoad[] OrderLines = [new(Epsilon, 1, -1), new(0, 2, -1)];
    private static readonly TransversePointForce[] OrderForces = [new(Epsilon, -1), new(0, 2)];
    private static readonly double WidthLength = Math.ScaleB(1.0, -968), WidthEnd = Math.BitIncrement(Lambda);
    private static readonly InstalledTestCase WidthWitness = InstalledTestCase.Uniform(WidthLength, 1, 100, 1, 0.6, 0.8)
        .Fixed(0).Line(Lambda, WidthEnd, -1);
    private static readonly MechanicalInput PlanarWidthWitness = new(WidthLength, 1,
        [new(0, RestrainedDirections.U | RestrainedDirections.W | RestrainedDirections.Theta)], [], [], [new(Lambda, WidthEnd, -1)]);
    private static readonly double DistanceX = Math.BitIncrement(Math.BitIncrement(Lambda));
    // Normal stations lambda and its successor: their difference Epsilon is subnormal, so FTZ flushes the native one.
    private static readonly MechanicalInput PlanarStationWitness = new(1, 1, [new(0, RestrainedDirections.U |
        RestrainedDirections.W), new(Lambda, RestrainedDirections.W), new(WidthEnd, RestrainedDirections.W),
        new(1, RestrainedDirections.W)], [new(0.5, -1)], [], []);
    private static readonly InstalledTestCase StationWitness = InstalledTestCase.Uniform(1, 1, 100, 1, 0.6, 0.8).Pinned(0)
        .Roller(Lambda).Roller(WidthEnd).Roller(1).Force(0.5, -1);

    [Theory]
    [MemberData(nameof(Modes))]
    public void StationModelStabilityAndRangeReadStoredBitsInEveryMode(FloatingPointMode mode)
    {
        // E8b, M27 and M28: stations, spring presence, exact ranks and the outcome of the setup are the gradual ones. A
        // floating comparison would merge 0 and Epsilon (rank 1, UnstableModel) or drop the Epsilon spring (InvalidModel).
        RequireHelper();
        InstalledMechanicalInput[] snapshots = [.. StationWitnesses.Select(w => w.Snapshot())];
        MechanicalInput planar = new(1, 1, OrderRestraints, [new(1, -1)], [], []);
        string[] expected = StationOutcomes(snapshots, planar);
        Assert.Equal(["0,Epsilon,1|2,2,True|NumericalRangeException", "0,0.5,1|2,4,True|NumericalRangeException",
            "0,0.5,1|2,4,True|NumericalRangeException", "planar 2,True|NumericalRangeException"], expected);

        string[] actual;
        using (var scope = new FloatingPointModeScope(mode))
        {
            actual = StationOutcomes(snapshots, planar);
            scope.VerifyActive("after the station model");
        }
        Assert.Equal(expected, actual);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void ResultantDisplacementIsCertifiedInEveryMode(FloatingPointMode mode)
    {
        // DEV-96 stage 4: one coupled and one scalar fast path beam, solved and certified inside the scope from a fixed
        // snapshot, still satisfies the exact oracle. The witness need not equal the gradual one.
        RequireHelper();
        InstalledTestCase[] tests = [SolverCoupledStateProofTests.Fixtures["K4 oblique cantilever, rho 10^4"](),
            InstalledTestCase.Uniform(2, 1, 5, 2, 0, 1).Fixed(0).Roller(2).Force(0.7, -1).Line(0.2, 1.8, -2, 1)];
        InstalledMechanicalInput[] snapshots = [.. tests.Select(t => t.Snapshot())];
        foreach (InstalledMechanicalInput snapshot in snapshots)
            ResultantDisplacement.Find(InstalledSolver.Solve(snapshot));
        var results = new InstalledResult[tests.Length];
        var maxima = new ResultantMaximum[tests.Length];
        using (var scope = new FloatingPointModeScope(mode))
        {
            for (int i = 0; i < tests.Length; i++)
            {
                results[i] = InstalledSolver.Solve(snapshots[i]);
                maxima[i] = ResultantDisplacement.Find(results[i]);
            }
            scope.VerifyActive("after the resultant displacement");
        }
        Assert.Equal([InstalledPath.Coupled, InstalledPath.ScalarFastPath], results.Select(r => r.Path));
        for (int i = 0; i < tests.Length; i++)
            SolverResultantBeamTests.Check(tests[i], results[i], maxima[i], $"{mode} {i}");
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void CombinedBendingStressIsCertifiedInEveryMode(FloatingPointMode mode)
    {
        // DEV-96 stage 4, block 2: one coupled and one scalar fast path beam with actual section geometry, solved and
        // certified inside the scope from snapshots taken before it, satisfies the exact reference afterwards.
        RequireHelper();
        SolverStressBeamTests.ModeCase[] cases = SolverStressBeamTests.ModeCases();
        foreach (var test in cases)
            test.Run();
        var solved = new SolverStressBeamTests.Solved[cases.Length];
        using (var scope = new FloatingPointModeScope(mode))
        {
            for (int i = 0; i < cases.Length; i++)
                solved[i] = cases[i].Run();
            scope.VerifyActive("after the combined bending stress");
        }
        Assert.Equal([InstalledPath.Coupled, InstalledPath.ScalarFastPath], solved.Select(s => s.Result.Path));
        for (int i = 0; i < cases.Length; i++)
            SolverStressBeamTests.CheckStraight($"{mode} {i}", cases[i].Beam, solved[i]);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void CoupledKernelIsCertifiedInEveryMode(FloatingPointMode mode)
    {
        // E8c: the complete coupled kernel for K4, C13a and the spring model B6 (fixed end, release, z translational and
        // rotational spring) inside the scope is accepted, every station side, interior query and reaction encloses the
        // exact oracle (B4-F3), and the uniform piece majorants (L2) have the gradual bits (L1(e)). Each spring reaction is
        // also formed inside the scope from the jump and from the spring law: both enclose the exact reaction
        // independently, and the delivered value is their choice. M29: -Epsilon is rejected and the query at Epsilon (left)
        // stays an interior query of the first piece in every mode.
        RequireHelper();
        InstalledTestCase[] tests = [SolverCoupledStateProofTests.Fixtures["K4 oblique cantilever, rho 10^4"](),
            SolverCoupledStateProofTests.Fixtures["C13a fixed-fixed, two oblique sections, rho 10^4"](),
            SolverCoupledMechanicsTests.Positive["B6 fixed, release and both z springs"]()];
        InstalledMechanicalInput[] snapshots = [.. tests.Select(t => t.Snapshot())];
        CoupledResult[] expected = [.. snapshots.Select(CoupledKernel.Solve)];
        string[] expectedWitnesses = [.. expected.Select(QueryWitness)];
        var actual = new CoupledResult[tests.Length];
        var interior = new List<CoupledOutputField>[tests.Length];
        var witnesses = new string[tests.Length];
        var nearFields = new CoupledOutputField[tests.Length];
        var springs = new List<(int Test, int Station, CoupledReactionKind Kind, (double Value, double Bound) Jump,
            (double Value, double Bound) Law)>();
        SpringReactions(snapshots, springs);
        int expectedSprings = springs.Count;
        springs.Clear();
        using (var scope = new FloatingPointModeScope(mode))
        {
            SpringReactions(snapshots, springs);
            for (int i = 0; i < tests.Length; i++)
            {
                actual[i] = CoupledKernel.Solve(snapshots[i]);
                interior[i] = [.. CoupledResultChecks.InteriorSamples(actual[i]).Select(x => actual[i].EvaluateAt(x,
                    FieldSide.Interior))];
                witnesses[i] = QueryWitness(actual[i]);
                nearFields[i] = actual[i].EvaluateAt(Epsilon, FieldSide.Left);
            }
            scope.VerifyActive("after the coupled kernel");
        }
        for (int i = 0; i < tests.Length; i++)
        {
            Assert.True(actual[i].Quality.GatePassed);
            SolverReference.CoupledBendingReferenceOracle oracle = tests[i].Reference().Oracle();
            SolverReference.CoupledOracleSolution solution = oracle.Solve();
            Assert.Equal(actual[i].Reactions.Count(r => r.Kind != CoupledReactionKind.Axial),
                CoupledResultChecks.Reactions(oracle, solution, actual[i].Reactions, $"{mode}"));
            foreach (CoupledStation station in actual[i].Stations)
                foreach (CoupledOutputField? side in new[] { station.Left, station.Right })
                    if (side is not null)
                        CoupledResultChecks.Field(solution, side, $"{mode} station");
            foreach (CoupledOutputField field in interior[i])
                CoupledResultChecks.Field(solution, field, $"{mode} interior");
            CoupledResultChecks.Field(solution, nearFields[i], $"{mode} at Epsilon");
            Assert.Equal(expected[i].Quality.Pieces.SelectMany(p => p.Bounds.Concat(p.Magnitudes)).Select(DoubleToUInt64Bits),
                actual[i].Quality.Pieces.SelectMany(p => p.Bounds.Concat(p.Magnitudes)).Select(DoubleToUInt64Bits));
            Assert.Equal(expectedWitnesses[i], witnesses[i]);
        }
        // The spring model has a translational and a rotational spring; each enclosure is checked on its own.
        Assert.Equal(2, expectedSprings);
        Assert.Equal(expectedSprings, springs.Count);
        foreach (var (test, station, kind, jump, law) in springs)
        {
            CoupledSystem system = CoupledSetup.Build(snapshots[test]);
            SolverReference.CoupledBendingReferenceOracle oracle = tests[test].Reference().Oracle();
            int node = oracle.NodeAt(SolverExactNumber.From(system.Stations[station].Position));
            SolverExactNumber exact = oracle.Solve().Reaction(SolverReference.CoupledBendingReferenceOracle.Index(node,
                CoupledResultChecks.Dof(kind)));
            int exponent = system.Preparation.Scaling.StateExponents[kind == CoupledReactionKind.ForceZ ? 3 : 2];
            CoupledResultChecks.Encloses(exact, BendingFields.ToSi(jump.Value, jump.Bound, exponent), $"{mode} {kind} jump");
            CoupledResultChecks.Encloses(exact, BendingFields.ToSi(law.Value, law.Bound, exponent), $"{mode} {kind} law");
            NormalizedCoupledReaction delivered = actual[test].NormalizedReactions.Single(r => r.Kind == kind &&
                ExactOrder.Equal(r.Position, system.Stations[station].Position));
            Assert.Equal(BendingReactions.Choose(jump, law), (delivered.Value, delivered.Bound));
        }
    }

    /// <summary>The jump and the spring law of every z spring reaction of the snapshots, each formed on its own.</summary>
    private static void SpringReactions(InstalledMechanicalInput[] snapshots,
        List<(int Test, int Station, CoupledReactionKind Kind, (double Value, double Bound) Jump,
            (double Value, double Bound) Law)> springs)
    {
        for (int test = 0; test < snapshots.Length; test++)
        {
            CoupledSystem system = CoupledSetup.Build(snapshots[test]);
            VerifiedCoupledState state = CoupledStateSolver.Solve(system, out BendingSolveContext? context);
            for (int station = 0; station < system.Stations.Length; station++)
            {
                if (system.Stations[station].ElasticWz)
                    springs.Add((test, station, CoupledReactionKind.ForceZ,
                        CoupledReactions.Jump(state, context!, station, CoupledReactionKind.ForceZ),
                        CoupledReactions.TranslationalSpringLaw(state, station)));
                if (system.Stations[station].ElasticPsiZ)
                    springs.Add((test, station, CoupledReactionKind.MomentY,
                        CoupledReactions.Jump(state, context!, station, CoupledReactionKind.MomentY),
                        CoupledReactions.RotationalSpringLaw(state, station)));
            }
        }
    }

    /// <summary>
    /// Load integrals for the reaction load term: both signs, signed zeros, subnormals (Epsilon, the largest subnormal),
    /// the normal boundary (Lambda and its upper neighbor) and ordinary and extreme normal values.
    /// </summary>
    private static readonly double[] LoadIntegrals =
    [
        0.0, -0.0, Epsilon, -Epsilon, 3 * Epsilon, -3 * Epsilon, Math.BitDecrement(Lambda), -Math.BitDecrement(Lambda),
        Lambda, -Lambda, Math.BitIncrement(Lambda), -Math.BitIncrement(Lambda), 1.5, -1.5, double.MaxValue, -double.MaxValue
    ];

    private static readonly double[] LoadErrors = [0, Lambda, 0.25];

    private static IEnumerable<(double Value, double Error, int Quantity)> LoadTermCases() =>
        from value in LoadIntegrals from error in LoadErrors from quantity in new[] { 3, 2 } select (value, error, quantity);

    /// <summary>The former jump load term new Bounded(-sign * P, Error), its product computed natively.</summary>
    private static Bounded FormerLoadTerm(Bounded load, int quantity) =>
        new(UInt64BitsToDouble(FloatingPointProbe.NativeProduct(quantity == 3 ? -1 : 1, load.Value)), load.Error);

    private static (ulong Value, ulong Error, ulong Magnitude) Bits(Bounded value) =>
        (DoubleToUInt64Bits(value.Value), DoubleToUInt64Bits(value.Error), DoubleToUInt64Bits(value.Magnitude));

    /// <summary>The stored bits of the signed load integral: the sign bit flipped for a force, unchanged for a moment.</summary>
    private static ulong SignedBits(double load, int quantity) =>
        DoubleToUInt64Bits(load) ^ (quantity == 3 ? 1UL << 63 : 0);

    [Fact]
    public void ReactionLoadTermIsBitIdenticalToTheFormerProductInGradualMode()
    {
        // B4-F2 follow-up: the shared load term of the scalar and the coupled jump keeps the former construction
        // new Bounded(-sign * P, Error), magnitude semantics included, bit for bit in gradual mode.
        foreach (var (value, error, quantity) in LoadTermCases())
        {
            Bounded load = new(value, error);
            Bounded term = BendingReactions.LoadTerm(load, quantity);
            Assert.Equal(Bits(FormerLoadTerm(load, quantity)), Bits(term));
            Assert.Equal(SignedBits(value, quantity), DoubleToUInt64Bits(term.Value));
            Assert.Equal(DoubleToUInt64Bits(load.Error), DoubleToUInt64Bits(term.Error));
        }
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void ReactionLoadTermKeepsTheStoredBitsInEveryMode(FloatingPointMode mode)
    {
        // B4-F2: the load term of a force (-P1) and of a moment (+P2) reaction applies its sign to the stored bits, so value,
        // error and magnitude are those of gradual mode for both signs, signed zeros, subnormals and the normal boundary.
        // Negative control: the former native product -sign * P is a signed zero for every subnormal integral whenever the
        // mode flushes a subnormal operand (DAZ, FZ) or result (FTZ), while the bound stayed that of the integral.
        RequireHelper();
        var cases = LoadTermCases().Select(c => (Load: new Bounded(c.Value, c.Error), c.Quantity)).ToArray();
        var gradual = cases.Select(c => Bits(BendingReactions.LoadTerm(c.Load, c.Quantity))).ToArray();
        _ = cases.Select(c => FormerLoadTerm(c.Load, c.Quantity)).ToArray();
        var terms = new (ulong Value, ulong Error, ulong Magnitude)[cases.Length];
        var products = new ulong[cases.Length];
        using (var scope = new FloatingPointModeScope(mode))
        {
            for (int k = 0; k < cases.Length; k++)
            {
                terms[k] = Bits(BendingReactions.LoadTerm(cases[k].Load, cases[k].Quantity));
                products[k] = FloatingPointProbe.NativeProduct(cases[k].Quantity == 3 ? -1 : 1, cases[k].Load.Value);
            }
            scope.VerifyActive("after the reaction load terms");
        }
        var (inputsFlushed, resultsFlushed) = FloatingPointControl.Effect(mode);
        bool flushes = inputsFlushed || resultsFlushed;
        int lost = 0;
        for (int k = 0; k < cases.Length; k++)
        {
            var (load, quantity) = cases[k];
            string what = $"{mode} quantity {quantity}, P = {load.Value:R}, error {load.Error:R}";
            Assert.True(gradual[k] == terms[k], what);
            Assert.Equal(SignedBits(load.Value, quantity), terms[k].Value);
            ulong expected = SignedBits(load.Value, quantity);
            bool flushed = flushes && Binary64.IsSubnormal(load.Value);
            Assert.True((flushed ? expected & (1UL << 63) : expected) == products[k], $"native control: {what}");
            if (flushed && products[k] != terms[k].Value)
                lost++;
        }
        Assert.Equal(flushes ? cases.Count(c => Binary64.IsSubnormal(c.Load.Value)) : 0, lost);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void ReactionLoadTermKeepsAnIntegratedSubnormalLoad(FloatingPointMode mode)
    {
        // A load integral that is Epsilon in gradual mode: the normal intensity 2^-600 over the normalized width 2^-474,
        // P1 at the load end. Its load term is -Epsilon (force) and +Epsilon (moment) with the bound of the integral in every
        // mode. The integral formed inside a flushing mode loses its value (DAZ reads the product as zero in the division,
        // FTZ and FZ flush the product), its bound is the gradual bound and still encloses Epsilon; the load term applies
        // the sign to those stored bits. Negative control: the former product -sign * P1 of the gradual integral is a signed
        // zero in every flushing mode.
        RequireHelper();
        double intensity = Math.ScaleB(1.0, -600), width = Math.ScaleB(1.0, -474);
        var segment = new SegmentBendingLoads([], [], [new ScaledLineLoad(0, width, intensity)], 0);
        Bounded witness = segment.Integral(width, 1);
        Assert.Equal(DoubleToUInt64Bits(Epsilon), DoubleToUInt64Bits(witness.Value));
        Assert.True(Binary64.IsNormal(witness.Error) && Binary64.IsNormal(witness.Magnitude));
        var gradual = new[] { 3, 2 }.Select(q => Bits(BendingReactions.LoadTerm(witness, q))).ToArray();
        _ = FormerLoadTerm(witness, 3);
        Bounded integral;
        var terms = new (ulong Value, ulong Error, ulong Magnitude)[2];
        var integrated = new (ulong Value, ulong Error, ulong Magnitude)[2];
        var products = new ulong[2];
        using (var scope = new FloatingPointModeScope(mode))
        {
            integral = segment.Integral(width, 1);
            for (int k = 0; k < 2; k++)
            {
                int quantity = 3 - k;
                terms[k] = Bits(BendingReactions.LoadTerm(witness, quantity));
                integrated[k] = Bits(BendingReactions.LoadTerm(integral, quantity));
                products[k] = FloatingPointProbe.NativeProduct(quantity == 3 ? -1 : 1, witness.Value);
            }
            scope.VerifyActive("after the integrated load term");
        }
        var (inputsFlushed, resultsFlushed) = FloatingPointControl.Effect(mode);
        bool flushes = inputsFlushed || resultsFlushed;
        Assert.Equal(DoubleToUInt64Bits(flushes ? 0.0 : Epsilon), DoubleToUInt64Bits(integral.Value));
        Assert.Equal((DoubleToUInt64Bits(witness.Error), DoubleToUInt64Bits(witness.Magnitude)),
            (DoubleToUInt64Bits(integral.Error), DoubleToUInt64Bits(integral.Magnitude)));
        for (int k = 0; k < 2; k++)
        {
            int quantity = 3 - k;
            double exact = quantity == 3 ? -Epsilon : Epsilon;
            Assert.Equal(gradual[k], terms[k]);
            Assert.Equal(DoubleToUInt64Bits(exact), terms[k].Value);
            Assert.Equal(DoubleToUInt64Bits(witness.Error), terms[k].Error);
            Assert.Equal(SignedBits(integral.Value, quantity), integrated[k].Value);
            Assert.Equal(DoubleToUInt64Bits(integral.Error), integrated[k].Error);
            // The exact load term is enclosed by the term of the integral formed in the mode (the difference is exact).
            Assert.True(Math.Abs(UInt64BitsToDouble(integrated[k].Value) - exact) <= UInt64BitsToDouble(integrated[k].Error));
            Assert.Equal(flushes ? DoubleToUInt64Bits(exact) & (1UL << 63) : DoubleToUInt64Bits(exact), products[k]);
        }
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void InstalledDispatchIsCertifiedInEveryMode(FloatingPointMode mode)
    {
        // E8d: inside the scope the installed dispatch rejects the N2 witness and its decoupled variant (B5-F1) in the shared
        // range check without entering a path, classifies the subnormal direction component as coupled (bits) and rejects it in the coupled setup, never on
        // the fast path, and takes the scalar fast path for the P2 fixture (subnormal principal moments, exact E I = 2^-73):
        // accepted, every station side, interior query and reaction formed in the mode encloses the exact oracle, and every
        // lateral component is the exact +0.
        RequireHelper();
        InstalledTestCase p2 = SolverInstalledDispatchTests.Decoupled["P2 subnormal principal moments, normal E I"]();
        InstalledMechanicalInput fast = p2.Snapshot();
        InstalledMechanicalInput n2 = SolverInstalledDispatchTests.N2(-Math.ScaleB(1, 100)).Snapshot();
        InstalledMechanicalInput decoupledN2 = SolverInstalledDispatchTests.DecoupledN2().Snapshot();
        InstalledMechanicalInput subnormal = SolverInstalledDispatchTests.Rejections["M18 subnormal direction component, loaded"]
            .Test().Snapshot();
        Assert.Equal(InstalledPath.ScalarFastPath, InstalledSolver.Solve(fast).Path);
        Assert.Throws<NumericalRangeException>(() => InstalledSolver.Prepare(n2));
        Assert.Throws<NumericalRangeException>(() => InstalledSolver.Prepare(decoupledN2));
        Assert.Throws<NumericalRangeException>(() => InstalledSolver.Solve(subnormal));
        InstalledResult result;
        CoupledOutputField[] interior;
        Exception? n2Failure = null, subnormalFailure = null, decoupledN2Failure = null;
        bool subnormalDecoupled, decoupledN2Decoupled;
        (int Scalar, int Coupled) beforeN2, afterN2, beforeSubnormal, afterSubnormal, beforeDecoupledN2, afterDecoupledN2;
        using (var scope = new FloatingPointModeScope(mode))
        {
            InstalledPlan plan = InstalledSolver.Prepare(fast);
            result = InstalledSolver.Solve(plan);
            interior = [.. CoupledResultChecks.InteriorSamples(result).Select(x => result.EvaluateAt(x, FieldSide.Left))];
            beforeN2 = InstalledSolverDiagnostics.PathEntries;
            try { InstalledSolver.Solve(n2); } catch (Exception e) { n2Failure = e; }
            afterN2 = InstalledSolverDiagnostics.PathEntries;
            decoupledN2Decoupled = decoupledN2.Sections.All(InstalledClassification.IsDecoupled);
            beforeDecoupledN2 = InstalledSolverDiagnostics.PathEntries;
            try { InstalledSolver.Solve(decoupledN2); } catch (Exception e) { decoupledN2Failure = e; }
            afterDecoupledN2 = InstalledSolverDiagnostics.PathEntries;
            subnormalDecoupled = subnormal.Sections.All(InstalledClassification.IsDecoupled);
            beforeSubnormal = InstalledSolverDiagnostics.PathEntries;
            try { InstalledSolver.Solve(subnormal); } catch (Exception e) { subnormalFailure = e; }
            afterSubnormal = InstalledSolverDiagnostics.PathEntries;
            scope.VerifyActive("after the installed dispatch");
        }
        Assert.Equal(InstalledPath.ScalarFastPath, result.Path);
        Assert.IsType<NumericalRangeException>(n2Failure);
        Assert.Equal(beforeN2, afterN2);
        Assert.True(decoupledN2Decoupled);
        Assert.IsType<NumericalRangeException>(decoupledN2Failure);
        Assert.Equal(beforeDecoupledN2, afterDecoupledN2);
        Assert.False(subnormalDecoupled);
        Assert.IsType<NumericalRangeException>(subnormalFailure);
        Assert.Equal((beforeSubnormal.Scalar, beforeSubnormal.Coupled + 1), afterSubnormal);
        SolverReference.CoupledBendingReferenceOracle oracle = p2.Reference().Oracle();
        SolverReference.CoupledOracleSolution solution = oracle.Solve();
        Assert.Equal(result.Reactions.Count(r => r.Kind != CoupledReactionKind.Axial),
            CoupledResultChecks.Reactions(oracle, solution, result.Reactions, $"{mode} P2"));
        CoupledOutputField[] sides = [.. result.Stations.SelectMany(s => new[] { s.Left, s.Right }).OfType<CoupledOutputField>()];
        Assert.NotEmpty(interior);
        foreach (CoupledOutputField field in sides.Concat(interior))
        {
            CoupledResultChecks.Field(solution, field, $"{mode} P2");
            foreach (CoupledComponent c in new[] { CoupledComponent.Wy, CoupledComponent.PsiY, CoupledComponent.Mz, CoupledComponent.Vy })
                Assert.Equal((0UL, 0UL), (DoubleToUInt64Bits(field[c].Value), DoubleToUInt64Bits(field[c].VerifiedOutputBound)));
        }
        Assert.Contains(sides, f => f[CoupledComponent.Wz].Value != 0);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void InstalledDispatchSolvesCoupledBeamsInEveryMode(FloatingPointMode mode)
    {
        // E8d, B5-F2: the complete installed dispatch (station model, stability, shared range check, classification, coupled
        // kernel) for K4 and C13a inside the scope takes the coupled path once, passes the gate, and every station side,
        // interior query, reaction and extremum formed in the mode encloses the exact oracle; the uniform piece majorants
        // have the gradual bits (L1(e)).
        RequireHelper();
        InstalledTestCase[] tests = [SolverCoupledStateProofTests.Fixtures["K4 oblique cantilever, rho 10^4"](),
            SolverCoupledStateProofTests.Fixtures["C13a fixed-fixed, two oblique sections, rho 10^4"]()];
        InstalledMechanicalInput[] snapshots = [.. tests.Select(t => t.Snapshot())];
        InstalledResult[] expected = [.. snapshots.Select(s => InstalledSolver.Solve(s))];
        var actual = new InstalledResult[tests.Length];
        var interior = new CoupledOutputField[tests.Length][];
        var entries = new (int Scalar, int Coupled)[tests.Length + 1];
        using (var scope = new FloatingPointModeScope(mode))
        {
            entries[0] = InstalledSolverDiagnostics.PathEntries;
            for (int i = 0; i < tests.Length; i++)
            {
                actual[i] = InstalledSolver.Solve(snapshots[i]);
                entries[i + 1] = InstalledSolverDiagnostics.PathEntries;
                interior[i] = [.. CoupledResultChecks.InteriorSamples(actual[i]).Select(x => actual[i].EvaluateAt(x,
                    FieldSide.Left))];
            }
            scope.VerifyActive("after the installed dispatch of coupled beams");
        }
        for (int i = 0; i < tests.Length; i++)
        {
            string name = $"{mode} {(i == 0 ? "K4" : "C13a")}";
            Assert.Equal(InstalledPath.Coupled, actual[i].Path);
            Assert.Equal((entries[i].Scalar, entries[i].Coupled + 1), entries[i + 1]);
            CoupledResult coupled = Assert.IsType<CoupledResult>(actual[i].Coupled);
            Assert.True(coupled.Quality.GatePassed);
            SolverReference.CoupledBendingReferenceOracle oracle = tests[i].Reference().Oracle();
            SolverReference.CoupledOracleSolution solution = oracle.Solve();
            Assert.Equal(actual[i].Reactions.Count(r => r.Kind != CoupledReactionKind.Axial),
                CoupledResultChecks.Reactions(oracle, solution, actual[i].Reactions, name));
            CoupledOutputField[] sides = [.. actual[i].Stations.SelectMany(s => new[] { s.Left, s.Right })
                .OfType<CoupledOutputField>()];
            Assert.NotEmpty(interior[i]);
            foreach (CoupledOutputField field in sides.Concat(interior[i]))
                CoupledResultChecks.Field(solution, field, name);
            Assert.Contains(interior[i], f => f[CoupledComponent.Wy].Value != 0);
            foreach (var (extrema, components) in new[]
                     {
                         (actual[i].Extrema.Lateral, new[] { CoupledComponent.Wy, CoupledComponent.Vy, CoupledComponent.Mz }),
                         (actual[i].Extrema.Vertical, new[] { CoupledComponent.Wz, CoupledComponent.Vz, CoupledComponent.My })
                     })
                foreach (var (range, component) in new[] { extrema.W, extrema.V, extrema.M }.Zip(components))
                    foreach (BendingExtremum extremum in new[] { range.Minimum, range.Maximum })
                    {
                        SolverReference.CoupledField exact = solution.FieldAt(SolverExactNumber.From(extremum.Position),
                            leftLimit: extremum.Side == FieldSide.Left);
                        CoupledResultChecks.Encloses(CoupledResultChecks.Exact(exact, component), extremum.Output,
                            $"{name} extremum {component} at {extremum.Position:R} {extremum.Side}");
                    }
            Assert.Equal(expected[i].Coupled!.Quality.Pieces.SelectMany(p => p.Bounds.Concat(p.Magnitudes))
                    .Select(DoubleToUInt64Bits),
                coupled.Quality.Pieces.SelectMany(p => p.Bounds.Concat(p.Magnitudes)).Select(DoubleToUInt64Bits));
        }
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void ManualAndMixedBeamsAreCertifiedInEveryMode(FloatingPointMode mode)
    {
        // A manual and a mixed investigation case with springs and a release: the same typed path, field and certificate
        // enclosures against the exact oracle of the stored operands, formed completely inside the mode.
        RequireHelper();
        BeamModel[] beams = [SolverManualCompatibleTests.Build(3, mixed: false),
            SolverManualCompatibleTests.Build(4, mixed: true)];
        ManualCompatibleInput[] snapshots = [.. beams.Select(InstalledBeamModelAdapter.AdaptManualCompatible)];
        var geometry = beams.Select(InstalledBeamModelAdapter.AdaptStressGeometry).ToArray();
        foreach (var (snapshot, shapes) in snapshots.Zip(geometry))
        {
            InstalledResult warm = InstalledSolver.Solve(snapshot);
            ResultantDisplacement.Find(warm);
            InstalledBendingStress.Find(warm, shapes);
        }
        var results = new InstalledResult[beams.Length];
        var interior = new CoupledOutputField[beams.Length][];
        var maxima = new ResultantMaximum[beams.Length];
        var stresses = new System.Collections.Immutable.ImmutableArray<SegmentBendingStress>[beams.Length];
        using (var scope = new FloatingPointModeScope(mode))
        {
            for (int i = 0; i < beams.Length; i++)
            {
                results[i] = InstalledSolver.Solve(snapshots[i]);
                interior[i] = [.. CoupledResultChecks.InteriorSamples(results[i]).Select(x =>
                    results[i].EvaluateAt(x, FieldSide.Left))];
                maxima[i] = ResultantDisplacement.Find(results[i]);
                stresses[i] = InstalledBendingStress.Find(results[i], geometry[i]);
            }
            scope.VerifyActive("after the manual-compatible solves");
        }
        for (int i = 0; i < beams.Length; i++)
        {
            string name = $"{mode} manual-compatible {i}";
            SolverReference.CoupledOracleSolution solution =
                SolverManualCompatibleTests.Reference(beams[i]).Reference().Oracle().Solve();
            foreach (CoupledOutputField field in results[i].Stations.SelectMany(s => new[] { s.Left, s.Right })
                         .OfType<CoupledOutputField>().Concat(interior[i]))
                CoupledResultChecks.Field(solution, field, name);
            SolverManualCompatibleTests.CheckCertificates(beams[i], maxima[i], stresses[i], name);
        }
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void ManualProductRangeAndFailurePriorityAreModeIndependent(FloatingPointMode mode)
    {
        // Exact product ties and subnormal operands are decided from stored bits: an exact E I just below lambda is
        // refused although it rounds to lambda, a subnormal I with a normal product is accepted, a mechanism precedes
        // the range, a rejection enters no path, and an underflowing stress stays nonzero.
        RequireHelper();
        static ManualCompatibleInput Cantilever(double e, double i, double w, double load, bool stable = true) => new(1,
            [new ManualSection(0, 1, e, i, w, w)], new MechanicalPrimitives(
                [new(0, stable ? RestrainedDirections.U | RestrainedDirections.W | RestrainedDirections.Theta
                    : RestrainedDirections.U | RestrainedDirections.W)],
                [new(1, load)], [], []));
        ManualCompatibleInput below = Cantilever(Math.ScaleB(Math.BitDecrement(1.0), -511), Math.ScaleB(1, -511), 1, -1);
        ManualCompatibleInput mechanism = Cantilever(1e200, 1e200, 1, -1, stable: false);
        ManualCompatibleInput subnormal = Cantilever(Math.ScaleB(1, 1000), Math.ScaleB(1, -1060), 1, -Math.ScaleB(1, -60));
        ManualCompatibleInput underflow = Cantilever(1, 1, double.MaxValue, -1e-30);
        InstalledResult warm = InstalledSolver.Solve(subnormal);
        InstalledBendingStress.Find(warm, [null]);

        Exception? belowFailure = null, mechanismFailure = null;
        (int Scalar, int Coupled) before, after;
        InstalledResult accepted;
        SegmentBendingStress tiny;
        using (var scope = new FloatingPointModeScope(mode))
        {
            before = InstalledSolverDiagnostics.PathEntries;
            try { InstalledSolver.Solve(below); } catch (Exception e) { belowFailure = e; }
            try { InstalledSolver.Solve(mechanism); } catch (Exception e) { mechanismFailure = e; }
            after = InstalledSolverDiagnostics.PathEntries;
            accepted = InstalledSolver.Solve(subnormal);
            tiny = InstalledBendingStress.Find(InstalledSolver.Solve(underflow), [null])[0];
            scope.VerifyActive("after the manual product range");
        }
        Assert.IsType<NumericalRangeException>(belowFailure);
        Assert.IsType<MechanicalMechanismException>(mechanismFailure);
        Assert.Equal(before, after);
        SolverReference.CoupledOracleSolution solution =
            SolverManualCompatibleTests.SyntheticReference(accepted).Reference().Oracle().Solve();
        foreach (CoupledOutputField field in accepted.Stations.SelectMany(s => new[] { s.Left, s.Right })
                     .OfType<CoupledOutputField>())
            CoupledResultChecks.Field(solution, field, $"{mode} subnormal I");
        Assert.NotEqual(0UL, DoubleToUInt64Bits(tiny.MaximumTensileStress.UpperBound));
        Assert.NotEqual(0UL, DoubleToUInt64Bits(tiny.MinimumCompressiveStress.LowerBound));
    }

    private static string QueryWitness(CoupledResult result)
    {
        string outside;
        try
        {
            result.EvaluateAt(-Epsilon, FieldSide.Left);
            outside = "accepted";
        }
        catch (ArgumentOutOfRangeException)
        {
            outside = "outside";
        }
        // The normalized bounds are the Bounded errors of the interior expression, mode-independent by L1(e); the SI bound
        // may differ, since ToSi adds lambda depending on whether the value is subnormal or flushed (L4 covers both).
        CoupledOutputField near = result.EvaluateAt(Epsilon, FieldSide.Left);
        NormalizedCoupledField normalized = result.Fields.EvaluateNormalized(Epsilon, FieldSide.Left);
        return $"{outside}|{DoubleToUInt64Bits(near.Position)}|{near.Side}|" +
            string.Join(",", normalized.Bounds.Select(DoubleToUInt64Bits));
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void PrimitiveOrderIsTheGradualOrderInEveryMode(FloatingPointMode mode)
    {
        // E8b, R1 and M31: the primitives are sorted inside the scope. The native primary keys would order Epsilon like 0
        // where the mode flushes inputs, so the directions or the end would decide first.
        RequireHelper();
        string expected = PrimitiveOrder(), expectedNative = NativeOrder();
        Assert.Equal(expected, expectedNative);
        string actual, native;
        using (var scope = new FloatingPointModeScope(mode))
        {
            actual = PrimitiveOrder();
            native = NativeOrder();
            scope.VerifyActive("after sorting");
        }
        Assert.Equal(expected, actual);
        Assert.Equal(FloatingPointControl.Effect(mode).InputsFlushed, native != expected);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void ProtectedDistancesAreTheGradualOnesInEveryMode(FloatingPointMode mode)
    {
        // E8b, R3 and M30a/b/c: the subnormal load width normalizes to 2^-106 and passes in both paths; the distance from a
        // subnormal origin is the gradual difference. A native width flushes to zero where the mode flushes results. The
        // station distance rule rejects normal stations lambda and nextUp(lambda) in every mode: their native difference
        // flushes to zero under FTZ, but 0 and Epsilon lie on the same side of the threshold lambda (design 11.5).
        RequireHelper();
        string expected = DistanceOutcomes();
        const string stationRejection = "The mechanical station distance is outside its range.";
        Assert.Equal($"{DoubleToUInt64Bits(Epsilon)}|planar -968|installed -968|" +
            $"{DoubleToUInt64Bits(Math.BitIncrement(Lambda))},1,False|{stationRejection}|{stationRejection}", expected);
        string actual;
        ulong nativeWidth;
        using (var scope = new FloatingPointModeScope(mode))
        {
            actual = DistanceOutcomes();
            nativeWidth = FloatingPointProbe.NativeDifference(WidthEnd, Lambda);
            scope.VerifyActive("after the distances");
        }
        Assert.Equal(expected, actual);
        Assert.Equal(FloatingPointControl.Effect(mode).ResultsFlushed, nativeWidth == 0);
    }

    private static string[] StationOutcomes(InstalledMechanicalInput[] snapshots, MechanicalInput planar)
    {
        var outcomes = new List<string>();
        foreach (InstalledMechanicalInput snapshot in snapshots)
        {
            StationModel stations = snapshot.Stations();
            InstalledStability stability = InstalledStability.Check(stations);
            string positions = string.Join(",", stations.MechanicalStations.Select(s =>
                DoubleToUInt64Bits(s.Position) == DoubleToUInt64Bits(Epsilon) ? "Epsilon"
                    : s.Position.ToString("R", System.Globalization.CultureInfo.InvariantCulture)));
            outcomes.Add($"{positions}|{stability.LateralRank},{stability.Vertical.BendingRank},{stability.IsStable}|" +
                Outcome(() => CoupledSetup.Build(snapshot)));
        }
        MechanicalStability legacy = MechanicalStability.Check(StationModel.Create(planar));
        outcomes.Add($"planar {legacy.BendingRank},{legacy.IsStable}|{Outcome(() => SolverKernel.BuildSystem(planar))}");
        return [.. outcomes];
    }

    private static string PrimitiveOrder()
    {
        var primitives = new MechanicalPrimitives(OrderRestraints, OrderForces, [], OrderLines);
        return string.Join(";", primitives.Restraints.Select(r => DoubleToUInt64Bits(r.Position)).Concat(
            primitives.LineLoads.Select(q => DoubleToUInt64Bits(q.Start))).Concat(
            primitives.PointForces.Select(f => DoubleToUInt64Bits(f.Position))));
    }

    // The former native primary keys, as mutant M31 would sort.
    private static string NativeOrder() => string.Join(";",
        OrderRestraints.OrderBy(r => (r.Position, r.Directions, DoubleToInt64Bits(r.Position))).Select(r => DoubleToUInt64Bits(r.Position))
            .Concat(OrderLines.OrderBy(q => (q.Start, q.End, DoubleToInt64Bits(q.Start))).Select(q => DoubleToUInt64Bits(q.Start)))
            .Concat(OrderForces.OrderBy(f => (f.Position, f.Newtons)).Select(f => DoubleToUInt64Bits(f.Position))));

    private static string DistanceOutcomes()
    {
        string width = DoubleToUInt64Bits(GradualArithmetic.Subtract(WidthEnd, Lambda)).ToString();
        string planar = Outcome(() => $"planar {BendingPreparation.Create(PlanarWidthWitness, StationModel.Create(PlanarWidthWitness)).EL}");
        InstalledMechanicalInput snapshot = WidthWitness.Snapshot();
        string installed = Outcome(() => $"installed {InstalledRange.Check(snapshot, snapshot.Stations()).EL}");
        RoundCounted distance = RoundCounted.Distance(DistanceX, Epsilon, 0);
        InstalledMechanicalInput stations = StationWitness.Snapshot();
        string planarStations = RangeMessage(() =>
            BendingPreparation.Create(PlanarStationWitness, StationModel.Create(PlanarStationWitness)));
        string installedStations = RangeMessage(() => InstalledRange.Check(stations, stations.Stations()));
        return $"{width}|{planar}|{installed}|{DoubleToUInt64Bits(distance.Value)},{distance.Count},{distance.Underflow}|" +
            $"{planarStations}|{installedStations}";
    }

    private static string RangeMessage(Func<object> action)
    {
        try
        {
            action();
            return "accepted";
        }
        catch (NumericalRangeException exception)
        {
            return exception.Message;
        }
    }

    private static string Outcome(Func<object> action)
    {
        try
        {
            object result = action();
            return result as string ?? "built";
        }
        catch (Exception exception) when (exception is NumericalRangeException or MechanicalMechanismException or
            InvalidMechanicalModelException or KernelFailureException)
        {
            return exception.GetType().Name;
        }
    }

    private static InstalledSection Section(double dy, double dz) => new(0, 1, 1, 4, 1, dy, dz);

    private static void RequireHelper()
    {
        if (FloatingPointControl.IsAvailable)
            return;
        if (!FloatingPointControl.IsRequiredPlatform)
            Assert.Skip($"Not a required E8 platform: {FloatingPointControl.Environment}.");
        Assert.Fail($"The native helper {FloatingPointControl.HelperName} is missing on {FloatingPointControl.Environment}.");
    }

    // JIT and static initialization of everything used inside a scope happen in gradual mode.
    private static void Warm()
    {
        _ = BoundBits();
        _ = ArithmeticBits(Values(), native: false);
        _ = Coefficients(new(0, 1, 1, 4, 1, 0.6, 0.8), Binary64.ExactUnits(1));
        _ = InstalledClassification.IsDecoupled(Section(1, 0));
        _ = FloatingPointProbe.NativeEqualsZero(1);
        _ = FloatingPointProbe.NativeDifference(1, 0.5);
        _ = StationOutcomes([.. StationWitnesses.Select(w => w.Snapshot())], new(1, 1, OrderRestraints, [new(1, -1)], [], []));
        _ = PrimitiveOrder();
        _ = NativeOrder();
        _ = DistanceOutcomes();
    }

    private static ulong[] Coefficients(InstalledSection section, BigInteger length)
    {
        int k = InstalledRange.CheckSections([section]);
        SectionCompliance compliance = CoupledCompliance.Exact(section);
        IntervalCoefficients c = CoupledCompliance.Interval(compliance, length, 0, k);
        var bits = new List<ulong> { (ulong)k, DoubleToUInt64Bits(c.T.Value) };
        for (int j = 0; j < 2; j++)
            for (int m = 0; m < 2; m++)
                bits.AddRange([DoubleToUInt64Bits(CoupledCompliance.Compliance(compliance, j, m, k).Value),
                    DoubleToUInt64Bits(c.C1[j, m].Value), DoubleToUInt64Bits(c.C2[j, m].Value), DoubleToUInt64Bits(c.C3[j, m].Value)]);
        return [.. bits];
    }

    // All inputs are formed once in gradual mode by the static initializer, never inside a scope: under FZ even 3 * Epsilon
    // evaluates to zero.
    private static readonly double[] ValueSet =
    [
        0, -0d, Epsilon, 3 * Epsilon, -Epsilon, Tiny, Math.BitDecrement(Lambda), Lambda, Math.BitIncrement(Lambda),
        3 * Lambda, 0.6, 0.8, 1, 1.5, Math.ScaleB(1.0, -1000), Math.ScaleB(1.0, 1000), -2
    ];

    private static readonly Bounded[] ExtraOperands =
        [new Bounded(0, 0, 2), new Bounded(Epsilon), new Bounded(Tiny, 1e-300), new Bounded(0.75, 1e-17, 1)];

    private static readonly Bounded[] Divisors = [new(2), new(6), new(4 * Lambda), new(0.375, 1e-17)];

    private static readonly (double X, double Origin)[] DistancePairs =
        [(Math.BitIncrement(Lambda), Lambda), (3 * Epsilon, Epsilon), (1.0, Tiny), (0.6, 0.0)];

    private static readonly double[] SiBounds = [0, Lambda, 1e-300, 1];

    private static readonly double CancellingOperand = Math.BitDecrement(Lambda);

    private static readonly double[] GateDenominators = [Math.ScaleB(1.0, 1022), Math.ScaleB(1.0, 100), 1];

    private static double[] Values() => ValueSet;

    private static ulong[] ArithmeticBits(double[] values, bool native)
    {
        var bits = new List<ulong>();
        foreach (double a in values)
            foreach (double b in values)
            {
                bits.Add(DoubleToUInt64Bits(native ? a + b : GradualArithmetic.Add(a, b)));
                bits.Add(DoubleToUInt64Bits(native ? a - b : GradualArithmetic.Subtract(a, b)));
                bits.Add(DoubleToUInt64Bits(native ? a * b : GradualArithmetic.Multiply(a, b)));
                bits.Add((ulong)(long)ExactOrder.Compare(a, b));
                bits.Add(DoubleToUInt64Bits(native ? Math.Max(a, b) : ExactOrder.Max(a, b)));
                bits.Add(DoubleToUInt64Bits(native ? Math.Min(a, b) : ExactOrder.Min(a, b)));
                bool[] relations = native ? [a == b, a < b, a <= b, a > b, a >= b]
                    : [ExactOrder.Equal(a, b), ExactOrder.Less(a, b), ExactOrder.LessOrEqual(a, b), ExactOrder.Greater(a, b),
                        ExactOrder.GreaterOrEqual(a, b)];
                bits.Add((ulong)relations.Select((r, i) => r ? 1 << i : 0).Sum());
            }
        return [.. bits];
    }

    // Error and Magnitude of Bounded results and the results of directed operations, including subnormal operands and
    // results, operations whose exact result lies near lambda, protected distances and the SI conversion and gate.
    private static ulong[] BoundBits()
    {
        var bits = new List<ulong>();
        double[] values = Values();
        Bounded[] operands = values.Where(double.IsFinite)
            .Select(v => new Bounded(v, Binary64.IsZero(v) ? 0 : Lambda))
            .Concat(ExtraOperands)
            .ToArray();
        Bounded[] divisors = Divisors;
        // A range exception (a value overflow) is recorded as a result of its own and must not depend on the mode either.
        void Record(Func<Bounded> operation)
        {
            try
            {
                Bounded r = operation();
                bits.AddRange([DoubleToUInt64Bits(r.Magnitude), DoubleToUInt64Bits(r.Error)]);
            }
            catch (NumericalRangeException)
            {
                bits.AddRange([ulong.MaxValue, ulong.MaxValue]);
            }
        }
        foreach (Bounded a in operands)
        {
            foreach (Bounded b in operands)
            {
                Record(() => a + b);
                Record(() => a - b);
                Record(() => a * b);
            }
            foreach (Bounded d in divisors)
                Record(() => a / d);
        }
        double[] nonnegative = values.Where(v => !Binary64.IsNegative(v)).ToArray();
        foreach (double a in nonnegative)
            foreach (double b in nonnegative)
                foreach (bool upper in new[] { true, false })
                {
                    bits.Add(DoubleToUInt64Bits(Directed.Add(a, b, upper)));
                    bits.Add(DoubleToUInt64Bits(Directed.Multiply(a, b, upper)));
                    if (!Binary64.IsZero(b))
                        bits.Add(DoubleToUInt64Bits(Directed.Divide(a, b, upper)));
                }
        foreach (double v in nonnegative)
            foreach (int e in new[] { -1100, -1022, -60, 0, 60 })
            {
                bits.Add(DoubleToUInt64Bits(Directed.DirectedScale(v, e, true)));
                bits.Add(DoubleToUInt64Bits(Directed.DirectedScale(v, e, false)));
            }
        foreach (var (x, origin) in DistancePairs)
            foreach (int l in new[] { -968, 0, 3 })
            {
                Bounded d = RoundCounted.BoundedDistance(x, origin, l);
                bits.AddRange([DoubleToUInt64Bits(d.Value), DoubleToUInt64Bits(d.Magnitude), DoubleToUInt64Bits(d.Error)]);
            }
        int[] exponents = [-1022, -100, 0];
        foreach (double bound in SiBounds)
            for (int i = 0; i < exponents.Length; i++)
            {
                VerifiedOutput output = BendingFields.ToSi(Epsilon, bound, exponents[i]);
                bits.Add(DoubleToUInt64Bits(output.VerifiedOutputBound));
                bits.Add(DoubleToUInt64Bits(BendingOutputQuality.Check(bound, GateDenominators[i], exponents[i]).BoundSI));
            }
        return [.. bits];
    }
}
