using SpanDraft.Solver.Kernel;
using SpanDraft.Tests.SolverReference;
using Xunit;
using static System.BitConverter;
using static SpanDraft.Tests.SolverReference.ExactRational;

namespace SpanDraft.Tests;

/// <summary>
/// The exact net loads of the global bending path (DEV-96 block 2A; docs/NUMERICS.md#exact-net-loads-and-zero-proofs). The
/// reference for the integrals is the direct convolution of the original loads, which shares neither a recurrence nor
/// event pieces with the kernel.
/// </summary>
public sealed class SolverNetLoadTests
{
    private static readonly double Large = Math.ScaleB(1, 55);

    private static InstalledTestCase Rotated(double length = 2) => InstalledTestCase.Uniform(length, 1, 100, 1, 0.6, 0.8);
    private static InstalledTestCase Principal(double length = 2) => InstalledTestCase.Uniform(length, 1, 4, 1, 1, 0);

    private static ManualCompatibleInput Manual(InstalledTestCase test) => new(test.Length,
        [new ManualSection(0, test.Length, 1, 4, 1, 1)], test.Primitives());

    [Fact]
    public void EffectiveExcitationUsesExactNetLoadsAndTheMatchingRigidDirection()
    {
        CandidateFraction Effective(InstalledTestCase test)
        {
            var input = test.Snapshot();
            var stations = input.Stations();
            return NetLoads.Create(stations, input.Primitives, input).EffectiveExcitation(input.Length, stations);
        }
        void Equal(CandidateFraction actual, long numerator, long denominator = 1) =>
            Assert.Equal(0, CandidateFraction.Compare(actual, CandidateFraction.Quotient(numerator, denominator, 0)));

        Equal(Effective(Principal().Fixed(0).Force(2, 1)), 1);
        Equal(Effective(Principal().Fixed(0).Force(2, 1).Force(0, Large).Moment(0, Large)), 1);
        Equal(Effective(Principal().Fixed(0).Force(0, Large).Moment(0, Large)), 0);
        Equal(Effective(Principal().Spring(0, 1, 1).Force(0, 3).Moment(0, 4)), 5);
        Equal(Effective(Principal().Spring(0, 0, 1, true).Force(0, 3).Moment(0, 4)), 2);
        Equal(Effective(Principal().Fixed(0).Force(2, Large).Force(2, -Large).Force(2, 1)), 1);
        Equal(Effective(Principal().Fixed(0).Line(0, 2, -1, 1)), 1);
        Equal(Effective(Principal().Fixed(0).Line(0, 2, 2).Line(1, 2, -2)), 2);
    }

    [Fact]
    public void ResultantScalesUseExactActiveMaximumStiffness()
    {
        var test = new InstalledTestCase(2, new InstalledSection(0, 1, 2, 2, 1, 1, 0),
            new InstalledSection(1, 2, 3, 5, 1, 1, 0)).Fixed(0).Force(2, 1);
        var geometric = InstalledSolver.Solve(test.Snapshot());
        var scales = ResultantAccuracyScales.Create(geometric);
        Assert.Equal(0, CandidateFraction.Compare(scales.Shear, CandidateFraction.Units(1, 0)));
        Assert.Equal(0, CandidateFraction.Compare(scales.Moment, CandidateFraction.Units(2, 0)));
        Assert.Equal(0, CandidateFraction.Compare(scales.Displacement, CandidateFraction.Quotient(8, 15, 0)));
        var manual = InstalledSolver.Solve(new ManualCompatibleInput(2,
            [new ManualSection(0, 1, 2, 2, 1, 1), new ManualSection(1, 2, 3, 5, 1, 1)], test.Primitives()));
        Assert.Equal(0, CandidateFraction.Compare(ResultantAccuracyScales.Create(manual).Displacement,
            CandidateFraction.Quotient(8, 15, 0)));
        // Principal axis 1 along z makes the much smaller I2 the active vertical moment.
        var verticalI2 = new InstalledTestCase(2, new InstalledSection(0, 2, 2, 1000, 1, 0, 1))
            .Fixed(0).Force(2, 1);
        var verticalResult = InstalledSolver.Solve(verticalI2.Snapshot());
        Assert.Equal(InstalledPath.ScalarFastPath, verticalResult.Path);
        Assert.Equal(0, CandidateFraction.Compare(ResultantAccuracyScales.Create(verticalResult).Displacement,
            CandidateFraction.Units(4, 0)));
        Assert.NotEqual(0, CandidateFraction.Compare(ResultantAccuracyScales.Create(verticalResult).Displacement,
            CandidateFraction.Quotient(1, 250, 0))); // The result for the inactive EI1.
        var coupled = new InstalledTestCase(2, new InstalledSection(0, 1, 2, 2, 1, .6, .8),
            new InstalledSection(1, 2, 3, 5, 1, .6, .8)).Fixed(0).Force(2, 1);
        Assert.Equal(0, CandidateFraction.Compare(ResultantAccuracyScales.Create(InstalledSolver.Solve(coupled.Snapshot())).Displacement,
            CandidateFraction.Quotient(8, 15, 0)));
        var scaled = new InstalledTestCase(2, new InstalledSection(0, 1, 2, 2, 1, 1, 0),
            new InstalledSection(1, 2, 3, 5, 1, 1, 0)).Fixed(0).Force(2, 8);
        Assert.Equal(0, CandidateFraction.Compare(ResultantAccuracyScales.Create(InstalledSolver.Solve(scaled.Snapshot())).Displacement,
            scales.Displacement * CandidateFraction.Units(8, 0)));
    }

    // ----- exact integrals, uniform bounds and normalization -------------------------------------------------------

    private static SolverExactNumber Power(SolverExactNumber value, int exponent)
    {
        SolverExactNumber result = SolverExactNumber.Integer(1);
        for (int i = 0; i < exponent; i++)
            result *= value;
        return Reduced(result);
    }

    private static SolverExactNumber Convolution(CoupledReferenceModel model, double a, double b, double x, int p, bool right)
    {
        SolverExactNumber from = SolverExactNumber.From(a), to = SolverExactNumber.From(b), at = SolverExactNumber.From(x);
        SolverExactNumber sum = Zero;
        int[] factorial = [1, 1, 2, 6, 24, 120];
        bool Included(SolverExactNumber t) => t.CompareTo(from) > 0 && t.CompareTo(to) < 0 &&
            (t.CompareTo(at) < 0 || t.CompareTo(at) == 0 && right);
        foreach (var (t, f) in model.Forces)
            if (Included(t) && (p == 1 || t.CompareTo(at) < 0))
                sum = Reduced(sum + f * Power(at - t, p - 1) / R(factorial[p - 1]));
        if (p >= 2)
            foreach (var (t, c) in model.Moments)
                if (Included(t) && (p == 2 || t.CompareTo(at) < 0))
                    sum = Reduced(sum - c * Power(at - t, p - 2) / R(factorial[p - 2]));
        foreach (ReferenceLineLoad load in model.LineLoads)
        {
            SolverExactNumber low = load.Start.CompareTo(from) > 0 ? load.Start : from;
            SolverExactNumber high = load.End.CompareTo(to) < 0 ? load.End : to;
            if (high.CompareTo(at) > 0)
                high = at;
            if (high.CompareTo(low) <= 0)
                continue;
            SolverExactNumber slope = (load.EndIntensity - load.StartIntensity) / (load.End - load.Start);
            SolverExactNumber atX = load.StartIntensity + slope * (at - load.Start);
            // integral over [low, high] of (x - s)^(p-1) q(s) / (p-1)! with q(s) = q(x) - slope (x - s).
            sum = Reduced(sum + (atX * (Power(at - low, p) - Power(at - high, p)) / R(p) -
                slope * (Power(at - low, p + 1) - Power(at - high, p + 1)) / R(p + 1)) / R(factorial[p - 1]));
        }
        return sum;
    }

    private static InstalledTestCase Random(int seed)
    {
        var random = new Random(seed);
        InstalledTestCase test = Rotated(3).Pinned(0).Roller(1.25).Roller(3);
        double At() => random.Next(0, 13) / 4.0;
        for (int i = 0; i < 5; i++)
        {
            double a = At(), b = At();
            if (a != b)
                // Unequal widths give interpolated intensities that no Binary64 value represents.
                test.Line(Math.Min(a, b), Math.Max(a, b), random.Next(-10, 11) / 3.0, random.Next(-10, 11) / 7.0);
        }
        for (int i = 0; i < 4; i++)
        {
            double x = At();
            test.Force(x, random.Next(-9, 10) / 3.0).Force(x, Large).Force(x, -Large);
            test.Moment(At(), random.Next(-9, 10) / 7.0);
        }
        return test;
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    public void IntegralsAreTheRoundedConvolutionOfTheOriginalLoadsUnderUniformBounds(int seed)
    {
        InstalledTestCase test = Random(seed);
        InstalledPlan plan = InstalledSolver.Prepare(test.Snapshot());
        InstalledScaling scaling = plan.Scaling;
        CoupledReferenceModel model = test.Reference();
        var loads = PreparedBendingLoads.Create(scaling.Loads, plan.Stations, scaling.EL, scaling.ForceExponent,
            scaling.MomentExponent, scaling.LineLoadExponent);
        var events = plan.Stations.EventStations.Select(e => e.Position).ToArray();
        int checks = 0;
        for (int j = 0; j < loads.Segments.Length; j++)
        {
            double a = plan.Stations.MechanicalStations[j].Position, b = plan.Stations.MechanicalStations[j + 1].Position;
            double[] inside = [.. events.Where(x => x >= a && x <= b)];
            for (int piece = 0; piece + 1 < inside.Length; piece++)
            {
                double u = inside[piece], v = inside[piece + 1];
                for (int p = 1; p <= 4; p++)
                {
                    // The bounds of the left limit at the piece end serve every query of the piece (the L2 majorant).
                    Bounded majorant = loads.Segments[j].Integral(v, p, FieldSide.Left);
                    foreach (var (x, side) in new[]
                    {
                        (u, FieldSide.Right), (u + (v - u) / 3, FieldSide.Interior), (u + (v - u) / 2, FieldSide.Interior),
                        (u + (v - u) * 0.9, FieldSide.Interior), (v, FieldSide.Left)
                    })
                    {
                        Bounded actual = loads.Segments[j].Integral(x, p, side);
                        SolverExactNumber exact = Reduced(Convolution(model, a, b, x, p, side == FieldSide.Right) *
                            SolverExactNumber.PowerOfTwo(scaling.ForceExponent - (p - 1) * scaling.EL));
                        string what = $"seed {seed}, interval {j}, P{p} at {x:R} {side}";
                        // The very first position of the interval is the exact zero start.
                        if (x == a)
                        {
                            Assert.Equal((0.0, 0.0), (actual.Value, actual.Error));
                            continue;
                        }
                        Assert.True((exact - SolverExactNumber.From(actual.Value)).Abs()
                            .CompareTo(SolverExactNumber.From(actual.Error)) <= 0, $"{what}: not enclosed");
                        Assert.Equal(ToDouble(exact), actual.Value, Math.Abs(actual.Value) * 1e-15);
                        Assert.True(exact.Abs().CompareTo(SolverExactNumber.From(majorant.Magnitude)) <= 0,
                            $"{what}: above the majorant");
                        Assert.Equal((majorant.Error, majorant.Magnitude), (actual.Error, actual.Magnitude));
                        checks++;
                    }
                }
            }
        }
        Assert.True(checks > 100);
    }

    [Fact]
    public void TheUniformBoundIsNotTheValueAtThePieceEnd()
    {
        // verify_block2: P1 of q = x - 1 vanishes at x = 2 but is -1/2 at x = 1.
        InstalledPlan plan = InstalledSolver.Prepare(Rotated().Fixed(0).Line(0, 2, -1, 1).Snapshot());
        InstalledScaling s = plan.Scaling;
        SegmentBendingLoads loads = PreparedBendingLoads.Create(s.Loads, plan.Stations, s.EL, s.ForceExponent,
            s.MomentExponent, s.LineLoadExponent).Segments[0];
        double half = Math.ScaleB(0.5, s.ForceExponent);
        Bounded end = loads.Integral(2, 1), middle = loads.Integral(1, 1);
        Assert.Equal(0, end.Value);
        Assert.Equal(-half, middle.Value);
        Assert.True(end.Magnitude >= half);
        Assert.True(BendingOutputQuality.QSum(loads, 0, 2, s.EL) >= Math.ScaleB(1, s.LineLoadExponent));
    }

    [Fact]
    public void ExcitationIsTheNetNormAndDoesNotDependOnTheSplitting()
    {
        // L1 norm of q = x - 1 on [0, 2] is 1; the 2^55 pair does not enter.
        ExcitationBounds whole = InstalledSolver.Prepare(Rotated().Fixed(0).Line(0, 2, -Large).Line(0, 2, Large)
            .Line(0, 2, -1, 1).Snapshot()).Scaling.Excitation;
        Assert.Equal(new ExcitationBounds(0, 1, 1), whole);
        ExcitationBounds split = InstalledSolver.Prepare(Rotated().Fixed(0).Line(0, 0.75, -1, -0.25)
            .Line(0.75, 2, -0.25, 1).Force(1.5, 0).Snapshot()).Scaling.Excitation;
        Assert.Equal(whole, split);
        // |F| + |C| / L + integral |q|: 3 + 5 / 2 + 1 = 13/2 = 1.625 * 2^2.
        ExcitationBounds all = InstalledSolver.Prepare(Rotated().Fixed(0).Force(1, -3).Moment(2, 5).Line(0, 2, -1, 1)
            .Snapshot()).Scaling.Excitation;
        Assert.Equal(new ExcitationBounds(2, 1.625, 1.625), all);
    }

    // ----- cancellation equals the net load ------------------------------------------------------------------------

    private static (ulong, ulong) Bits(VerifiedOutput o) => (DoubleToUInt64Bits(o.Value), DoubleToUInt64Bits(o.VerifiedOutputBound));

    private static List<(ulong, ulong)> Everything(InstalledResult result)
    {
        var all = new List<(ulong, ulong)>();
        foreach (CoupledStation station in result.Stations)
            foreach (CoupledOutputField? side in new[] { station.Left, station.Right })
                if (side is not null)
                    all.AddRange(side.Components.Select(Bits));
        foreach (double x in CoupledResultChecks.InteriorSamples(result))
            all.AddRange(result.EvaluateAt(x, FieldSide.Left).Components.Select(Bits));
        all.AddRange(result.Reactions.Select(r => Bits(r.Output)));
        foreach (BendingExtrema extrema in new[] { result.Extrema.Lateral, result.Extrema.Vertical })
            foreach (BendingExtremumRange range in new[] { extrema.W, extrema.V, extrema.M })
                foreach (BendingExtremum e in new[] { range.Minimum, range.Maximum })
                {
                    all.Add((DoubleToUInt64Bits(e.Position), (ulong)e.Side));
                    all.Add(Bits(e.Output));
                }
        ResultantMaximum w = ResultantDisplacement.Find(result);
        all.Add((DoubleToUInt64Bits(w.Value), DoubleToUInt64Bits(w.UpperBound)));
        return all;
    }

    private static InstalledResult[] AllPaths(Func<InstalledTestCase> coupled, Func<InstalledTestCase> principal) =>
    [
        InstalledSolver.Solve(coupled().Snapshot()),
        InstalledSolver.Solve(principal().Snapshot()),
        InstalledSolver.Solve(Manual(principal()))
    ];

    public static TheoryData<string> CancellationCases => new(Cancellations.Keys);

    /// <summary>A loading and its exact net loading, on the same event positions.</summary>
    private static readonly Dictionary<string, (Func<InstalledTestCase, InstalledTestCase> Loads,
        Func<InstalledTestCase, InstalledTestCase> Net)> Cancellations = new()
    {
        ["2^55 uniform pair and a ramp"] = (
            t => t.Fixed(0).Line(0, 2, -Large).Line(0, 2, Large).Line(0, 2, -1, 1),
            t => t.Fixed(0).Line(0, 2, -1, 1)),
        ["the same loads in another order"] = (
            t => t.Fixed(0).Line(0, 2, -1, 1).Line(0, 2, Large).Line(0, 2, -Large),
            t => t.Fixed(0).Line(0, 2, -1, 1)),
        ["pair of unequal widths"] = (
            t => t.Fixed(0).Line(0, 2, -Large).Line(0, 1, Large).Line(1, 2, Large).Line(0, 2, -1, 1),
            t => t.Fixed(0).Line(0, 2, -1, 1).Force(1, 0)),
        ["coincident forces and couples at events and a support"] = (
            t => t.Pinned(0).Roller(2).Force(0.75, Large).Force(0.75, -3).Force(0.75, -Large).Moment(1.25, Large)
                .Moment(1.25, -Large).Moment(1.25, 0.5).Force(2, Large).Force(2, -Large).Moment(0, 2).Moment(0, -1),
            t => t.Pinned(0).Roller(2).Force(0.75, -3).Moment(1.25, 0.5).Moment(0, 1).Force(2, 0))
    };

    [Theory]
    [MemberData(nameof(CancellationCases))]
    public void CancellingLoadsSolveBitForBitLikeTheirNetLoads(string name)
    {
        var (loads, net) = Cancellations[name];
        InstalledResult[] full = AllPaths(() => loads(Rotated()), () => loads(Principal()));
        InstalledResult[] reduced = AllPaths(() => net(Rotated()), () => net(Principal()));
        for (int i = 0; i < full.Length; i++)
        {
            Assert.False(full[i].IsUnloaded);
            Assert.Equal(Everything(reduced[i]), Everything(full[i]));
        }
        CoupledResultChecks.Check(loads(Rotated()), full[0], name);
        CoupledResultChecks.Check(loads(Principal()), full[1], name);
        CoupledResultChecks.Equilibrium(loads(Rotated()), full[0].Reactions, name);
    }

    [Fact]
    public void TheCancellationFixtureHasItsAnalyticalValues()
    {
        // dev96-block2/reference-results.json: L = 2, q = x - 1: |V| = 1/2 at x = 1, |M| = 2/3 at x = 0 and the tip
        // displacement is 14/15 times the z column of the compliance.
        InstalledTestCase test = Rotated().Fixed(0).Line(0, 2, -Large).Line(0, 2, Large).Line(0, 2, -1, 1);
        InstalledResult result = InstalledSolver.Solve(test.Snapshot());
        CoupledResultChecks.Check(test, result, "fixture");
        void Near(double expected, VerifiedOutput actual)
        {
            Assert.Equal(expected, actual.Value, 1e-13);
            Assert.True(actual.VerifiedOutputBound < 1e-12);
        }
        Near(0.5, new(Math.Abs(result.EvaluateAt(1, FieldSide.Left)[CoupledComponent.Vz].Value),
            result.EvaluateAt(1, FieldSide.Left)[CoupledComponent.Vz].VerifiedOutputBound));
        Near(2.0 / 3, new(Math.Abs(result.EvaluateAt(0, FieldSide.Right)[CoupledComponent.My].Value),
            result.EvaluateAt(0, FieldSide.Right)[CoupledComponent.My].VerifiedOutputBound));
        // Principal axis 1 along d = (0.6, 0.8) with K1 = 100, K2 = 1: a moment about axis 1 bends across d, so
        // H = d d^T / K2 + n n^T / K1 with n perpendicular to d.
        double hyz = 0.6 * 0.8 * (1 - 1.0 / 100), hzz = 0.8 * 0.8 + 0.6 * 0.6 / 100;
        CoupledOutputField tip = result.EvaluateAt(2, FieldSide.Left);
        Assert.Equal(14.0 / 15, Math.Abs(tip[CoupledComponent.Wz].Value) / Math.Abs(hzz), 1e-12);
        Assert.Equal(14.0 / 15, Math.Abs(tip[CoupledComponent.Wy].Value) / Math.Abs(hyz), 1e-12);
    }

    [Fact]
    public void ThePlanarReferencePathKeepsItsRawLoads()
    {
        var input = new MechanicalInput(2, 1, [new(0, RestrainedDirections.U | RestrainedDirections.W | RestrainedDirections.Theta)], [], [],
            [new(0, 2, -Large), new(0, 2, Large), new(0, 2, -1, 1)]);
        BendingSystem system = SolverKernel.BuildSystem(input);
        Assert.Null(system.Net);
        Assert.Null(system.Loads.Segments[0].Net);
        Assert.Equal(3, system.Loads.Segments[0].Lines.Length);
        // The gross norm of the individual loads still scales this path.
        Assert.True(system.Excitation.Exponent >= 56);
    }

    // ----- proved zeros --------------------------------------------------------------------------------------------

    private static void ExactZero(VerifiedOutput output) => Assert.Equal((0UL, 0UL), Bits(output));

    private static IEnumerable<CoupledOutputField> Queries(InstalledResult result) => result.Stations
        .SelectMany(s => new[] { s.Left, s.Right }).OfType<CoupledOutputField>()
        .Concat(CoupledResultChecks.InteriorSamples(result).Select(x => result.EvaluateAt(x, FieldSide.Left)));

    [Fact]
    public void NetZeroLoadsAreUnloaded()
    {
        foreach (InstalledResult result in AllPaths(Load(Rotated), Load(Principal)))
        {
            Assert.True(result.IsUnloaded);
            Assert.All(Queries(result).SelectMany(f => f.Components), ExactZero);
            Assert.All(result.Reactions, r => ExactZero(r.Output));
        }

        static Func<InstalledTestCase> Load(Func<double, InstalledTestCase> beam) => () => beam(2).Pinned(0).Roller(2)
            .Force(1, 7).Force(1, -7).Moment(0.5, 2).Moment(0.5, -2).Line(0, 2, -1, 3).Line(0, 2, 1, -3);
    }

    [Fact]
    public void LoadsOnRigidRestraintsGiveAZeroStateWithOpposingReactions()
    {
        Func<InstalledTestCase> Load(Func<double, InstalledTestCase> beam) => () => beam(2).Fixed(0).Roller(2)
            .Force(0, -5).Force(2, -1000).Moment(0, 3);
        InstalledResult forced = InstalledSolver.Solve(Load(Rotated)().Snapshot(), new InstalledSolveOptions(ForceGeneral: true));
        foreach (InstalledResult result in AllPaths(Load(Rotated), Load(Principal)).Append(forced))
        {
            Assert.False(result.IsUnloaded);
            Assert.True(result.Loads.IsZeroBending);
            Assert.All(Queries(result).SelectMany(f => f.Components), ExactZero);
            Assert.Equal(0, ResultantDisplacement.Find(result).UpperBound);
            foreach (CoupledReaction reaction in result.Reactions)
            {
                double expected = (reaction.Kind, reaction.Position) switch
                {
                    (CoupledReactionKind.ForceZ, 0) => 5,
                    (CoupledReactionKind.ForceZ, 2) => 1000,
                    (CoupledReactionKind.MomentY, 0) => -3,
                    _ => 0
                };
                Assert.Equal(expected, reaction.Output.Value);
                if (expected == 0)
                    ExactZero(reaction.Output);
            }
            Assert.Contains(result.Reactions, r => r.Output.Value == 1000);
        }
    }

    public static TheoryData<string> PureBendingCases => new(PureBending.Keys);

    private static readonly Dictionary<string, Func<InstalledTestCase, InstalledTestCase>> PureBending = new()
    {
        ["cantilever with an end couple"] = t => t.Fixed(0).Moment(2, 5),
        ["cantilever with couples and a force on its support"] = t => t.Fixed(0).Moment(0.7, -2).Moment(2, 5).Force(0, -9),
        ["simply supported with opposite end couples"] = t => t.Pinned(0).Roller(2).Moment(0, 5).Moment(2, -5),
        ["simply supported with interior couples and forces on the supports"] = t => t.Pinned(0.25).Roller(1.5)
            .Moment(0.5, 0.1).Moment(1, 0.2).Moment(1.75, -0.1).Moment(0, -0.2).Force(0.25, -4).Force(1.5, 1),
        ["spring supports with opposite couples"] = t => t.Spring(0, 7).Spring(2, 3).Pinned(1).Moment(0, 5).Moment(2, -5)
    };

    [Theory]
    [MemberData(nameof(PureBendingCases))]
    public void StaticallyProvedZeroShearIsTheExactZero(string name)
    {
        var load = PureBending[name];
        InstalledResult[] results = AllPaths(() => load(Rotated()), () => load(Principal()));
        // Three transverse supports are not proved by statics; only the other cases are claimed.
        bool proved = !name.StartsWith("spring supports");
        for (int i = 0; i < results.Length; i++)
        {
            InstalledResult result = results[i];
            Assert.Equal(proved, result.Loads.IsZeroShear);
            Assert.False(result.Loads.IsZeroBending);
            if (i < 2)
                CoupledResultChecks.Check(load(i == 0 ? Rotated() : Principal()), result, name);
            if (!proved)
                continue;
            Assert.All(Queries(result), field =>
            {
                ExactZero(field[CoupledComponent.Vy]);
                ExactZero(field[CoupledComponent.Vz]);
            });
            Assert.Contains(Queries(result), field => field[CoupledComponent.My].Value != 0);
            foreach (ResultantPiece piece in ResultantPieces.Of(result))
                Assert.True(piece.Moment[1].Y.High.IsZero && piece.Moment[1].Z.High.IsZero &&
                    piece.Moment[1].Y.Low.IsZero && piece.Moment[1].Z.Low.IsZero);
            foreach (CoupledReaction reaction in result.Reactions.Where(r => r.Kind is CoupledReactionKind.ForceY
                         or CoupledReactionKind.ForceZ))
            {
                double applied = load(Rotated()).Primitives().PointForces
                    .Where(f => f.Position == reaction.Position).Sum(f => f.Newtons);
                Assert.Equal(reaction.Kind == CoupledReactionKind.ForceZ ? -applied : 0, reaction.Output.Value);
            }
        }
    }

    [Fact]
    public void SymmetricEndSpringsProveZeroShearAcrossSolverPaths()
    {
        InstalledTestCase Setup(InstalledTestCase t) => t.Spring(0, 0, 1, true).Spring(2, 0, 1, true)
            .Moment(0, -2).Moment(2, 2);
        var scalar = Setup(InstalledTestCase.Uniform(2, 1, 1, 1, 1, 0));
        var coupled = Setup(InstalledTestCase.Uniform(2, 1, 2, 1, 0.6, 0.8));
        var manual = new ManualCompatibleInput(2, [new ManualSection(0, 2, 1, 1, 1, 1)], scalar.Primitives());
        var results = new[] { InstalledSolver.Solve(scalar.Snapshot()), InstalledSolver.Solve(coupled.Snapshot()),
            InstalledSolver.Solve(manual) };
        foreach (var result in results)
        {
            Assert.True(result.Loads.IsZeroShear);
            Assert.All(Queries(result), f => { ExactZero(f[CoupledComponent.Vy]); ExactZero(f[CoupledComponent.Vz]); });
            Assert.All(result.Reactions.Where(r => r.Kind is CoupledReactionKind.ForceY or CoupledReactionKind.ForceZ),
                r => ExactZero(r.Output));
            var pieces = ResultantPieces.Of(result);
            Assert.All(pieces, p => Assert.All(p.Shear, c =>
                Assert.True(c.Y.Low.IsZero && c.Y.High.IsZero && c.Z.Low.IsZero && c.Z.High.IsZero)));
            var maxima = ResultantDisplacement.FindAll(result, pieces, engineeringAccuracy: true);
            Assert.Equal(0, maxima.ShearForce.UpperBound);
            if (ReferenceEquals(result, results[2]))
            {
                Assert.Equal(1, maxima.BendingMoment.Value, 1e-12);
                Assert.Equal(0.5, maxima.Displacement.Value, 1e-12);
            }
        }

        var asymmetric = InstalledTestCase.Uniform(2, 1, 1, 1, 1, 0).Spring(0, 0, 1, true).Spring(2, 0, 2, true)
            .Moment(0, -2).Moment(2, 2);
        var other = InstalledSolver.Solve(asymmetric.Snapshot());
        Assert.False(other.Loads.IsZeroShear);
        var otherMax = ResultantDisplacement.FindAll(other, ResultantPieces.Of(other), engineeringAccuracy: true);
        Assert.Equal(3d / 11, otherMax.ShearForce.Value, 1e-12);
        Assert.Equal(12d / 11, otherMax.BendingMoment.Value, 1e-12);
    }

    [Fact]
    public void SymmetryProofUsesExactLoadsAndCommonStiffnessPartition()
    {
        var t = new InstalledTestCase(2, new InstalledSection(0, 0.5, 1, 2, 1, 0.6, 0.8),
            new InstalledSection(0.5, 2, 1, 2, 1, 0.6, 0.8)).Spring(0, 0, 1, true)
            .Spring(2, 0, 1, true).Moment(0.5, -2).Moment(1.5, 2);
        bool Proved(RegularInput input) => NetLoads.Create(input.Stations(), input.Primitives, input).IsZeroShear;
        Assert.True(Proved(t.Snapshot()));
        var unequal = new InstalledMechanicalInput(2, [t.Sections[0], t.Sections[1] with { E = 2 }], t.Primitives());
        Assert.False(Proved(unequal));
        var wrongMoments = new InstalledTestCase(2, [.. t.Sections]).Spring(0, 0, 1, true).Spring(2, 0, 1, true)
            .Moment(0.5, -2).Moment(1.5, 3).Snapshot();
        Assert.False(Proved(wrongMoments));
        var manual = new ManualCompatibleInput(2, [new ManualSection(0, 0.5, 2, 1, 1, 1),
            new ManualSection(0.5, 2, 1, 2, 1, 1)], t.Primitives());
        Assert.True(Proved(manual));
        var different = new ManualCompatibleInput(2, [new ManualSection(0, 0.5, 2, 1, 1, 1),
            new ManualSection(0.5, 2, 1, 1, 1, 1)], t.Primitives());
        Assert.False(Proved(different));
    }

    [Theory]
    [InlineData("unbalanced couples on two supports")]
    [InlineData("opposite couples on a propped cantilever")]
    [InlineData("a force off the supports")]
    [InlineData("a line load")]
    public void ShearIsNotClaimedZeroWithoutAProof(string name)
    {
        InstalledTestCase test = name switch
        {
            "unbalanced couples on two supports" => Rotated().Pinned(0).Roller(2).Moment(0, 5).Moment(2, -4),
            "opposite couples on a propped cantilever" => Rotated().Fixed(0).Roller(2).Moment(1, 5).Moment(2, -5),
            "a force off the supports" => Rotated().Fixed(0).Moment(2, 5).Force(1, Math.ScaleB(1, -60)),
            _ => Rotated().Fixed(0).Moment(2, 5).Line(0, 2, -1, 1)
        };
        InstalledResult result = InstalledSolver.Solve(test.Snapshot());
        Assert.False(result.Loads.IsZeroShear);
        Assert.False(result.Loads.IsZeroBending);
        CoupledResultChecks.Check(test, result, name);
        Assert.All(Queries(result), field => Assert.True(field[CoupledComponent.Vz].VerifiedOutputBound > 0));
    }
}

/// <summary>The net load path under DAZ and FTZ: identical bits as in gradual mode, including subnormal intermediates.</summary>
[Collection(nameof(FloatingPointModeCollection))]
public sealed class SolverNetLoadFloatingPointModeTests
{
    public static TheoryData<FloatingPointMode> Modes => new(FloatingPointControl.Modes);

    [Theory]
    [MemberData(nameof(Modes))]
    public void NetLoadSolvesAreModeIndependent(FloatingPointMode mode)
    {
        if (!FloatingPointControl.IsRequiredPlatform)
            Assert.Skip($"Not a required E8 platform: {FloatingPointControl.Environment}.");
        double large = Math.ScaleB(1, 55);
        var rigidMotion = InstalledTestCase.Uniform(2, 1, 2, 1, 0.6, 0.8)
            .Spring(0, 1, 1).Force(0, -1).Moment(0, 2).Snapshot();
        var asymmetric = InstalledTestCase.Uniform(2, 1, 1, 1, 1, 0)
            .Spring(0, 0, 1, true).Spring(2, 0, 2, true).Moment(0, -2).Moment(2, 3).Snapshot();
        InstalledMechanicalInput[] inputs =
        [
            InstalledTestCase.Uniform(2, 1, 100, 1, 0.6, 0.8).Fixed(0).Line(0, 2, -large).Line(0, 2, large)
                .Line(0, 2, -1, 1).Snapshot(),
            InstalledTestCase.Uniform(2, 1, 4, 1, 1, 0).Fixed(0).Moment(2, 5).Force(0, -9).Snapshot(),
            rigidMotion,
            // The integrals near the piece start are subnormal.
            InstalledTestCase.Uniform(1, 1, 100, 1, 0.6, 0.8).Fixed(0).Line(0, 1, -1, 1)
                .Force(Math.ScaleB(1, -300), 0).Snapshot()
        ];
        List<ulong> Solve()
        {
            var proof = NetLoads.Create(asymmetric.Stations(), asymmetric.Primitives, asymmetric);
            Assert.False(proof.IsZeroMoment);
            Assert.True(proof.IsZeroShear);
            return [.. inputs.SelectMany(input =>
            {
            InstalledResult result = InstalledSolver.Solve(input);
            ResultantMaxima maxima = ResultantDisplacement.FindAll(result, ResultantPieces.Of(result), engineeringAccuracy: true);
            if (ReferenceEquals(input, rigidMotion))
            {
                Assert.True(result.Loads.IsZeroMoment && result.Loads.IsZeroShear && !result.Loads.IsZeroBending);
                Assert.Equal(0UL, DoubleToUInt64Bits(maxima.BendingMoment.UpperBound));
                Assert.Equal(0UL, DoubleToUInt64Bits(maxima.ShearForce.UpperBound));
                foreach (var reaction in result.Reactions)
                {
                    double expected = reaction.Kind switch { CoupledReactionKind.ForceZ => 1d,
                        CoupledReactionKind.MomentY => -2d, _ => 0d };
                    Assert.Equal(DoubleToUInt64Bits(expected), DoubleToUInt64Bits(reaction.Output.Value));
                    if (expected == 0) Assert.Equal(0UL, DoubleToUInt64Bits(reaction.Output.VerifiedOutputBound));
                }
            }
            ulong[] Certificate(ResultantMaximum m) => [DoubleToUInt64Bits(m.Position), (ulong)m.Side,
                DoubleToUInt64Bits(m.Value), DoubleToUInt64Bits(m.LowerBound), DoubleToUInt64Bits(m.UpperBound),
                DoubleToUInt64Bits(m.AbsoluteErrorBound)];
            return result.Stations.SelectMany(s => new[] { s.Left, s.Right }).OfType<CoupledOutputField>()
                .SelectMany(f => f.Components).Concat(result.Reactions.Select(r => r.Output))
                .SelectMany(o => new[] { DoubleToUInt64Bits(o.Value), DoubleToUInt64Bits(o.VerifiedOutputBound) })
                .Concat(Certificate(maxima.Displacement)).Concat(Certificate(maxima.ShearForce))
                .Concat(Certificate(maxima.BendingMoment));
            })];
        }
        List<ulong> gradual = Solve(), flushed;
        using (var scope = new FloatingPointModeScope(mode))
        {
            flushed = Solve();
            scope.VerifyActive("after zero proofs and net-load analysis");
        }
        Assert.Equal(gradual, flushed);
    }
}
