using SpanDraft.Core.Beams;
using SpanDraft.Core.Units;
using SpanDraft.Solver.Kernel;
using SpanDraft.Tests.SolverReference;
using Xunit;
using static System.BitConverter;

namespace SpanDraft.Tests;

/// <summary>
/// The installed dispatch (DEV-96 block 5; verification E2-E4, E9; negative controls M17-M19): stability, the shared range
/// check and bit classification before any path, the scalar fast path for fully decoupled beams compared with the
/// test-only forced coupled path and the exact oracle, one global coupled solve for mixed beams, and no path entry for a
/// rejected model.
/// </summary>
public sealed class SolverInstalledDispatchTests
{
    private static readonly double Epsilon = double.Epsilon;

    private static InstalledSection Section(double start, double end, double e, double i1, double i2, double dy, double dz) =>
        new(start, end, e, i1, i2, dy, dz);

    /// <summary>
    /// Fully decoupled stable beams: both cardinal axes (with a signed-zero component), differing segments, z springs, a
    /// release, a rigid translation with a rotational spring, loaded and unloaded, and the P2 fixture with subnormal
    /// principal moments and a normal exact E I.
    /// </summary>
    internal static readonly Dictionary<string, Func<InstalledTestCase>> Decoupled = new()
    {
        ["axis 1 along y, cantilever"] = () => InstalledTestCase.Uniform(1, 1, 4, 1, 1, 0).Fixed(0).Force(1, -1),
        ["axis 1 along z with -0, cantilever"] = () => InstalledTestCase.Uniform(1, 1, 4, 1, -0.0, 1).Fixed(0)
            .Force(1, -1).Moment(0.5, 0.25),
        ["differing segments, release, roller and z spring"] = () => new InstalledTestCase(1.5,
                Section(0, 0.5, 2, 3, 1, 1, 0), Section(0.5, 1.5, 1, 5, 2, 0, -1))
            .Fixed(0).Release(0.75).Roller(1).Spring(1.5, 7).Line(0, 1.5, -1, 2).Force(0.3, -2).Moment(1.2, 0.5),
        ["pinned, roller and z spring"] = () => InstalledTestCase.Uniform(1, 1, 4, 1, 0, 1).Pinned(0).Roller(1)
            .Spring(0.5, 50).Force(0.5, -1),
        ["rigid translation with rotational spring"] = () => InstalledTestCase.Uniform(1, 1, 4, 1, 1, 0).Fixed(0)
            .Spring(1, 0, 5, rigidTranslation: true).Line(0, 1, -1),
        ["unloaded, differing segments"] = () => new InstalledTestCase(1.5,
                Section(0, 0.5, 2, 3, 1, 1, 0), Section(0.5, 1.5, 1, 5, 2, 0, -1))
            .Fixed(0).Release(0.75).Roller(1).Spring(1.5, 7).Force(0.3, 0).Line(0, 1.5, -0.0),
        ["P2 subnormal principal moments, normal E I"] = () => InstalledTestCase.Uniform(1, Math.ScaleB(1, 1000),
            2 * double.Epsilon, double.Epsilon, 1, 0).Fixed(0).Force(1, -1),
        ["sections starting at -0 and at a release"] = () => new InstalledTestCase(1.5,
                Section(-0.0, 0.5, 2, 3, 1, 1, 0), Section(0.5, 1.5, 1, 5, 2, 0, 1))
            .Fixed(-0.0).Release(0.5).Roller(1).Line(0, 1.5, -1, 2)
    };

    public static TheoryData<string> DecoupledCases => new(Decoupled.Keys);

    private static (int Scalar, int Coupled) Entries => InstalledSolverDiagnostics.PathEntries;

    [Theory]
    [MemberData(nameof(DecoupledCases))]
    public void DecoupledBeamsCompareTheFastPathTheForcedCoupledPathAndTheOracle(string name)
    {
        // E2, E3: full stability first, then the scalar fast path; the forced coupled path is the internal test seam. Both
        // enclose the exact oracle in every component and reaction; the fast path's lateral fields are the exact +0, and
        // both paths report the same reactions at the same positions.
        InstalledTestCase test = Decoupled[name]();
        InstalledPlan fastPlan = InstalledSolver.Prepare(test.Snapshot());
        InstalledPlan generalPlan = InstalledSolver.Prepare(test.Snapshot(), new InstalledSolveOptions(ForceGeneral: true));
        Assert.Equal(InstalledPath.ScalarFastPath, fastPlan.Path);
        Assert.Equal(InstalledPath.Coupled, generalPlan.Path);
        if (name.StartsWith("sections starting at -0"))
            Assert.Equal(0x8000000000000000UL, DoubleToUInt64Bits(test.Sections[0].Start));
        var before = Entries;
        InstalledResult fast = InstalledSolver.Solve(fastPlan);
        Assert.Equal((before.Scalar + 1, before.Coupled), Entries);
        InstalledResult general = InstalledSolver.Solve(generalPlan);
        Assert.Equal((before.Scalar + 1, before.Coupled + 1), Entries);
        Assert.NotNull(fast.Scalar);
        Assert.NotNull(general.Coupled);

        int checks = CoupledResultChecks.Check(test, fast, $"{name} fast") +
            CoupledResultChecks.Check(test, general, $"{name} general");
        Assert.True(checks > 0);
        foreach (CoupledStation station in fast.Stations)
            foreach (CoupledOutputField? side in new[] { station.Left, station.Right })
                if (side is not null)
                    LateralIsExactZero(side, name);
        foreach (double x in CoupledResultChecks.InteriorSamples(fast))
            LateralIsExactZero(fast.EvaluateAt(x, FieldSide.Left), name);
        Assert.Equal(general.Reactions.Select(r => (r.Position, r.Kind)), fast.Reactions.Select(r => (r.Position, r.Kind)));
        foreach (CoupledReaction reaction in fast.Reactions.Where(r => r.Kind is CoupledReactionKind.ForceY
                     or CoupledReactionKind.MomentZ or CoupledReactionKind.Axial))
            Assert.Equal((0UL, 0UL), (DoubleToUInt64Bits(reaction.Output.Value),
                DoubleToUInt64Bits(reaction.Output.VerifiedOutputBound)));
        // Block 6 review R2: every lateral extremum of the fast path is the exact +0 at the right side of the first station
        // of its range, with the station's bits: a stored section start of -0 is the station +0, as on the coupled path.
        Assert.Equal(general.SectionExtrema.Length, fast.SectionExtrema.Length);
        var starts = new[] { 0d }.Concat(test.Sections.Select(section => section.Start)).ToArray();
        var ranges = new[] { fast.Extrema }.Concat(fast.SectionExtrema).ToArray();
        for (int r = 0; r < ranges.Length; r++)
        {
            double station = fast.Stations.First(s => ExactOrder.GreaterOrEqual(s.Position, starts[r])).Position;
            Assert.All(LateralExtremaBits(ranges[r].Lateral), e => Assert.Equal(
                (DoubleToUInt64Bits(station), FieldSide.Right, 0UL, 0UL), e));
        }
        // The certified vertical values of both algorithms agree within the sum of their bounds (no bit identity).
        foreach (var (a, b) in fast.Reactions.Zip(general.Reactions))
            Assert.True(Math.Abs(a.Output.Value - b.Output.Value) <=
                (a.Output.VerifiedOutputBound + b.Output.VerifiedOutputBound) * (1 + 1e-15), $"{name} {a.Kind} at {a.Position}");
        if (fastPlan.IsUnloaded)
        {
            Assert.All(fast.Stations.SelectMany(s => new[] { s.Left, s.Right }).OfType<CoupledOutputField>()
                .SelectMany(f => f.Components), c => Assert.Equal(0UL, DoubleToUInt64Bits(c.Value)));
            Assert.All(general.Reactions, r => Assert.Equal(0.0, r.Output.Value));
        }
        else
            Assert.Contains(CoupledResultChecks.InteriorSamples(fast),
                x => fast.EvaluateAt(x, FieldSide.Left)[CoupledComponent.Wz].Value != 0);
    }

    private static (ulong Position, FieldSide Side, ulong Value, ulong Bound)[] LateralExtremaBits(BendingExtrema extrema) =>
        [.. new[] { extrema.W, extrema.V, extrema.M }.SelectMany(r => new[] { r.Minimum, r.Maximum }).Select(e =>
            (DoubleToUInt64Bits(e.Position), e.Side, DoubleToUInt64Bits(e.Output.Value),
                DoubleToUInt64Bits(e.Output.VerifiedOutputBound)))];

    [Fact]
    public void ActiveSpringRangeRejectsBeforeEnteringScalarPath()
    {
        InstalledTestCase test = R1Witness().Force(0.25, -1);
        var before = Entries;
        Assert.Throws<NumericalRangeException>(() => InstalledSolver.Solve(test.Snapshot()));
        Assert.Equal(before, Entries);
        KernelFailureException general = Assert.Throws<KernelFailureException>(() =>
            InstalledSolver.Solve(test.Snapshot(), new InstalledSolveOptions(ForceGeneral: true)));
        Assert.Equal(KernelFailureCause.NotVerified, general.Cause);
    }

    internal static InstalledTestCase R1Witness() =>
        InstalledTestCase.Uniform(1, 1, Math.ScaleB(1, 500), Math.ScaleB(1, -500), 0, 1)
            .Pinned(0).Pinned(1).Spring(0.5, Math.ScaleB(1, 1000));

    [Fact]
    public void FastPathAndCoupledPathHaveDifferentNumericalRanges()
    {
        // The scalar preflight rejects the spring normalized using the active EI, even for zero loads.
        InstalledTestCase test = R1Witness();
        var before = Entries;
        Assert.Throws<NumericalRangeException>(() => InstalledSolver.Solve(test.Snapshot()));
        Assert.Equal(before, Entries);

        InstalledPlan generalPlan = InstalledSolver.Prepare(test.Snapshot(), new InstalledSolveOptions(ForceGeneral: true));
        Assert.Equal(InstalledPath.Coupled, generalPlan.Path);
        InstalledResult general = InstalledSolver.Solve(generalPlan);
        Assert.Equal((before.Scalar, before.Coupled + 1), Entries);
        Assert.NotNull(general.Coupled);
        Assert.True(CoupledResultChecks.Check(test, general, "R1 witness unloaded, forced coupled") > 0);
        CoupledOutputField[] fields = [.. general.Stations.SelectMany(s => new[] { s.Left, s.Right }).OfType<CoupledOutputField>()
            .Concat(CoupledResultChecks.InteriorSamples(general).Select(x => general.EvaluateAt(x, FieldSide.Left)))];
        Assert.NotEmpty(fields);
        Assert.All(fields.SelectMany(f => f.Components), c =>
            Assert.Equal((0UL, 0UL), (DoubleToUInt64Bits(c.Value), DoubleToUInt64Bits(c.VerifiedOutputBound))));
        Assert.NotEmpty(general.Reactions);
        Assert.All(general.Reactions, r => Assert.Equal((0UL, 0UL),
            (DoubleToUInt64Bits(r.Output.Value), DoubleToUInt64Bits(r.Output.VerifiedOutputBound))));
    }

    private static void LateralIsExactZero(CoupledOutputField field, string name)
    {
        foreach (CoupledComponent c in new[] { CoupledComponent.Wy, CoupledComponent.PsiY, CoupledComponent.Mz, CoupledComponent.Vy })
            Assert.True(DoubleToUInt64Bits(field[c].Value) == 0 && DoubleToUInt64Bits(field[c].VerifiedOutputBound) == 0,
                $"{name}: {c} at {field.Position:R} {field.Side} is not the exact +0");
    }

    [Fact]
    public void LateralReactionsOfTheFastPathExistExactlyForBoundDirections()
    {
        // E3, E9 (kernel): fixed: axial, Fy, Fz, Mz, My; pinned: axial, Fy, Fz; roller: Fy, Fz; z spring: axial, Fz; rigid
        // translation with rotational spring: axial, Fz, My. Lateral and axial reactions are +0, never absent where bound.
        InstalledTestCase test = InstalledTestCase.Uniform(4, 1, 4, 1, 1, 0).Fixed(0).Pinned(1).Roller(2)
            .Spring(3, 7).Spring(4, 0, 5, rigidTranslation: true).Line(0, 4, -1);
        InstalledResult result = InstalledSolver.Solve(test.Snapshot());
        Assert.Equal(InstalledPath.ScalarFastPath, result.Path);
        var kinds = result.Reactions.GroupBy(r => r.Position).ToDictionary(g => g.Key, g => g.Select(r => r.Kind).ToArray());
        Assert.Equal([CoupledReactionKind.Axial, CoupledReactionKind.ForceY, CoupledReactionKind.ForceZ,
            CoupledReactionKind.MomentZ, CoupledReactionKind.MomentY], kinds[0]);
        Assert.Equal([CoupledReactionKind.Axial, CoupledReactionKind.ForceY, CoupledReactionKind.ForceZ], kinds[1]);
        Assert.Equal([CoupledReactionKind.ForceY, CoupledReactionKind.ForceZ], kinds[2]);
        Assert.Equal([CoupledReactionKind.Axial, CoupledReactionKind.ForceY, CoupledReactionKind.ForceZ], kinds[3]);
        Assert.Equal([CoupledReactionKind.Axial, CoupledReactionKind.ForceY, CoupledReactionKind.ForceZ,
            CoupledReactionKind.MomentZ, CoupledReactionKind.MomentY], kinds[4]);
        CoupledResultChecks.Check(test, result, "fast path presence");
        InstalledResult general = InstalledSolver.Solve(test.Snapshot(), new InstalledSolveOptions(ForceGeneral: true));
        Assert.Equal(general.Reactions.Select(r => (r.Position, r.Kind)), result.Reactions.Select(r => (r.Position, r.Kind)));
    }

    [Fact]
    public void MixedBeamsAreOneGlobalCoupledSolve()
    {
        // E4: a decoupled section next to a coupled one takes the coupled path for the whole beam, and its lateral
        // displacement is nonzero inside the decoupled section.
        InstalledTestCase test = new InstalledTestCase(1, Section(0, 0.5, 1, 100, 1, 0.6, 0.8), Section(0.5, 1, 1, 100, 1, 1, 0))
            .Fixed(0).Fixed(1).Line(0, 1, -1);
        Assert.True(InstalledClassification.IsDecoupled(test.Sections[1]));
        InstalledPlan plan = InstalledSolver.Prepare(test.Snapshot());
        Assert.Equal(InstalledPath.Coupled, plan.Path);
        InstalledResult result = InstalledSolver.Solve(plan);
        CoupledResultChecks.Check(test, result, "mixed");
        Assert.NotEqual(0.0, result.EvaluateAt(0.75, FieldSide.Left)[CoupledComponent.Wy].Value);
        CoupledOracleSolution exact = test.Reference().Oracle().Solve();
        Assert.False(ExactRational.IsZero(exact.FieldAt(SolverExactNumber.From(0.75), leftLimit: true).W.Y));
    }

    [Fact]
    public void M17ZeroRoundedProjectionWithNormalDirectionIsCoupled()
    {
        // M17, C5-4 at the model level: subnormal principal moments 2 Epsilon and Epsilon at beta = 0.3 have a zero rounded
        // projected product moment, but a normal direction, so the beam is coupled; with E = 2^1000 the exact products are
        // normal, the solve is accepted, and wy is nonzero and enclosed. A dispatch on the projection would take the fast path.
        InstalledSectionTensor tensor = InstalledSectionTensor.FromPrincipal(SecondMomentOfArea.FromMetersToTheFourth(2 * Epsilon),
            SecondMomentOfArea.FromMetersToTheFourth(Epsilon), 0.3, SectionInstallation.FromRadians(0));
        Assert.Equal(0.0, tensor.Projection.Iyz.MetersToTheFourth);
        Assert.False(tensor.IsDecoupled);
        InstalledTestCase test = new InstalledTestCase(1, new InstalledSection(0, 1, Math.ScaleB(1, 1000),
            tensor.I1.MetersToTheFourth, tensor.I2.MetersToTheFourth, tensor.Axis1Y, tensor.Axis1Z)).Fixed(0).Force(1, -1);
        InstalledPlan plan = InstalledSolver.Prepare(test.Snapshot());
        Assert.Equal(InstalledPath.Coupled, plan.Path);
        InstalledResult result = InstalledSolver.Solve(plan);
        CoupledResultChecks.Check(test, result, "C5-4 model level");
        Assert.NotEqual(0.0, result.EvaluateAt(1, FieldSide.Left)[CoupledComponent.Wy].Value);
    }

    /// <summary>The N2 witness: both SI principal stiffnesses are normal, K2 / K* rounds to zero.</summary>
    internal static InstalledTestCase N2(double load) => InstalledTestCase.Uniform(1, 1, Math.ScaleB(1, 1023),
        Math.ScaleB(1, -1000), 1, Math.ScaleB(1, -1023)).Fixed(0).Force(1, load);

    /// <summary>
    /// B5-F1, the decoupled N2 witness: L = E = 1, I1 = 2^1023, I2 = 2^-1000, d = (0, 1), tip force -2^-900. The vertical
    /// principal moment is I2, so the scalar E I = 2^-1000 is normal and the isolated scalar problem is well posed; the
    /// normalized K2 / K* = 2^-2023 is below lambda in the forced coupled path.
    /// </summary>
    internal static InstalledTestCase DecoupledN2() => InstalledTestCase.Uniform(1, 1, Math.ScaleB(1, 1023),
        Math.ScaleB(1, -1000), 0, 1).Fixed(0).Force(1, -Math.ScaleB(1, -900));

    [Fact]
    public void DecoupledN2UsesItsActiveStiffnessAndEnclosesTheExactOracle()
    {
        InstalledTestCase test = DecoupledN2();
        InstalledMechanicalInput input = test.Snapshot();
        Assert.True(InstalledClassification.IsDecoupled(test.Sections[0]));
        Assert.Equal(Math.ScaleB(1, -1000), InstalledSolver.VerticalStiffness(test.Sections[0]));

        var before = Entries;
        var plan = InstalledSolver.Prepare(input);
        Assert.Equal(-1000, plan.Scaling.EK);
        InstalledResult result = InstalledSolver.Solve(plan);
        Assert.Equal(InstalledPath.ScalarFastPath, result.Path);
        BendingResult scalar = Assert.IsType<BendingResult>(result.Scalar);
        CoupledOracleSolution exact = test.Reference().Oracle().Solve();
        var fields = scalar.Stations.SelectMany(s => new[] { s.Left, s.Right }).OfType<BendingField>()
            .Concat(new[] { 0.25, 0.5, 0.9 }.Select(x => scalar.EvaluateAt(x, FieldSide.Left))).ToArray();
        Assert.Contains(fields, f => f.Bending[0].Value != 0);
        foreach (BendingField field in fields)
        {
            CoupledField reference = exact.FieldAt(SolverExactNumber.From(field.Position), leftLimit: field.Side == FieldSide.Left);
            Assert.True(ExactRational.IsZero(reference.W.Y) && ExactRational.IsZero(reference.M.Y));
            CoupledComponent[] vertical = [CoupledComponent.Wz, CoupledComponent.PsiZ, CoupledComponent.My, CoupledComponent.Vz];
            for (int q = 0; q < 4; q++)
                CoupledResultChecks.Encloses(CoupledResultChecks.Exact(reference, vertical[q]), field.Bending[q],
                    $"B5-F1 scalar {vertical[q]} at {field.Position:R} {field.Side}");
        }

        Assert.Throws<NumericalRangeException>(() => InstalledRange.Check(input, input.Stations()));
        Assert.Throws<NumericalRangeException>(() => InstalledSolver.Solve(input, new InstalledSolveOptions(ForceGeneral: true)));
        Assert.Equal((before.Scalar + 1, before.Coupled), Entries);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void InactiveStiffnessDoesNotAffectVerticalNormalizationOrResults(bool overflow, bool mixed)
    {
        double high = Math.ScaleB(1, 550), low = Math.ScaleB(1, -550);
        double e = overflow ? high : low;
        var geometry = new InstalledSection(0, mixed ? 0.5 : 1, e, high, low,
            overflow ? 0 : 1, overflow ? 1 : 0);
        var reference = geometry with { E = 1, I1 = 1, I2 = 1 };
        MechanicalPrimitives primitives = InstalledTestCase.Uniform(1, 1, 1, 1, 1, 0)
            .Fixed(0).Spring(0.75, 4).Force(1, -1).Snapshot().Primitives;

        (InstalledScaling Scaling, InstalledResult Result) Solve(InstalledSection section)
        {
            if (mixed)
            {
                var plan = InstalledSolver.Prepare(new ManualCompatibleInput(1,
                    [new DecoupledGeometrySection(section), new ManualSection(0.5, 1, 1, 1, 1, 1)], primitives));
                return (plan.Scaling, InstalledSolver.Solve(plan));
            }
            var geometricPlan = InstalledSolver.Prepare(new InstalledMechanicalInput(1, [section], primitives));
            return (geometricPlan.Scaling, InstalledSolver.Solve(geometricPlan));
        }

        var (scaling, actual) = Solve(geometry);
        var (referenceScaling, expected) = Solve(reference);
        Assert.Equal(0, scaling.EK);
        Assert.Equal(referenceScaling.StateExponents.ToArray(), scaling.StateExponents.ToArray());
        Assert.Equal(InstalledPath.ScalarFastPath, actual.Path);
        foreach (double x in new[] { 0.25, 0.625, 0.875 })
        {
            var a = actual.EvaluateAt(x, FieldSide.Right);
            var b = expected.EvaluateAt(x, FieldSide.Right);
            foreach (var component in Enum.GetValues<CoupledComponent>())
                Assert.Equal(b[component], a[component]);
        }
        Assert.Equal(expected.Reactions.ToArray(), actual.Reactions.ToArray());

        var input = new InstalledMechanicalInput(1, [geometry with { End = 1 }], primitives);
        Assert.Throws<NumericalRangeException>(() => InstalledSolver.Prepare(input, new(ForceGeneral: true)));
        var invalidActive = geometry with { DirectionY = geometry.DirectionZ, DirectionZ = geometry.DirectionY };
        var before = Entries;
        Assert.Throws<NumericalRangeException>(() => Solve(invalidActive));
        Assert.Equal(before, Entries);
    }

    [Theory]
    [InlineData(double.NaN, 1)]
    [InlineData(double.PositiveInfinity, 1)]
    [InlineData(0, 1)]
    [InlineData(4, 0)]
    public void ScalarRangeStillRejectsInvalidGeometricMomentsOrDirection(double inactiveMoment, double directionZ)
    {
        var input = InstalledTestCase.Uniform(1, 1, inactiveMoment, 1, 0, directionZ).Fixed(0).Snapshot();
        var before = Entries;
        Assert.Throws<NumericalRangeException>(() => InstalledSolver.Prepare(input));
        Assert.Equal(before, Entries);
    }

    public static TheoryData<string> RejectionCases => new(Rejections.Keys);

    /// <summary>
    /// Rejected models with the expected kernel exception and the paths they may enter: none for a mechanism or a failure
    /// of the shared range check (M19); the coupled path, never the fast path, for a subnormal direction component, whose
    /// normalized compliance fails the coefficient range rule of the coupled setup (design section 3.1).
    /// </summary>
    internal static readonly Dictionary<string, (Func<InstalledTestCase> Test, Type Failure, int CoupledEntries)> Rejections = new()
    {
        ["N2 loaded"] = (() => N2(-Math.ScaleB(1, 100)), typeof(NumericalRangeException), 0),
        ["M19b N2 unloaded"] = (() => N2(0), typeof(NumericalRangeException), 0),
        ["M19a B10 unloaded mechanism"] = (() => InstalledTestCase.Uniform(1, 1, 100, 1, 0.6, 0.8).Pinned(0),
            typeof(MechanicalMechanismException), 0),
        ["M19a decoupled unloaded rotation-only mechanism"] = (() => InstalledTestCase.Uniform(1, 1, 4, 1, 1, 0)
            .Spring(0, 0, 7).Spring(1, 0, 7), typeof(MechanicalMechanismException), 0),
        ["M19c two radial supports at 0 and Epsilon, unloaded"] = (() => InstalledTestCase.Uniform(1, 1, 100, 1, 0.6, 0.8)
            .Pinned(0).Roller(double.Epsilon), typeof(NumericalRangeException), 0),
        ["M18 subnormal direction component, loaded"] = (() => InstalledTestCase.Uniform(1, 1, 4, 1, 1,
            Math.ScaleB(1, -1023)).Fixed(0).Force(1, -1), typeof(NumericalRangeException), 1)
    };

    [Theory]
    [MemberData(nameof(RejectionCases))]
    public void RejectedModelsEnterNoSolvePath(string name)
    {
        // N2, M18, M19: stability and the shared range check precede the classification and every path, an unloaded model
        // included; the subnormal direction is classified coupled (bits), never decoupled, and fails in the coupled setup.
        var (create, failure, coupledEntries) = Rejections[name];
        InstalledTestCase test = create();
        if (name.StartsWith("N2") || name.StartsWith("M19b") || name.StartsWith("M18"))
            Assert.False(InstalledClassification.IsDecoupled(test.Sections[0]));
        var before = Entries;
        Exception exception = Assert.ThrowsAny<Exception>(() => InstalledSolver.Solve(test.Snapshot()));
        Assert.IsType(failure, exception);
        Assert.Equal((before.Scalar, before.Coupled + coupledEntries), Entries);
    }
}
