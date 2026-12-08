using SpanDraft.Core.Beams;
using SpanDraft.Core.Loads;
using SpanDraft.Core.Materials;
using SpanDraft.Core.Releases;
using SpanDraft.Core.Sections;
using SpanDraft.Core.Sections.Parametric;
using SpanDraft.Core.Supports;
using SpanDraft.Core.Units;
using SpanDraft.Solver;
using SpanDraft.Solver.Kernel;
using Xunit;
using static System.BitConverter;

namespace SpanDraft.Tests;

/// <summary>
/// The public solver API of installed beams (DEV-96 block 5; verification A1-A3, C13a, E1, E3, E9 and the API checks of
/// section E): every public value is the output of the installed kernel for the adapted snapshot, whose certified bounds
/// enclose the exact oracle of the same stored bits; the historical members are the vertical aliases; a planar beam has no
/// directional members, a decoupled installed beam has exact +0 lateral fields. The oracle lives in this module, so these
/// public tests are here and the application tests in the product module.
/// </summary>
public sealed class SolverInstalledApiTests
{
    private static readonly Material Unit = new("Unit", Pressure.FromPascals(1), Pressure.FromPascals(1), MaterialStrengthType.Re);
    private static readonly Material Steel = new("Steel", Pressure.FromMegapascals(210000), Pressure.FromMegapascals(235),
        MaterialStrengthType.Re);
    private static readonly RectangleSectionGeometry Rectangle = new(Length.FromMeters(2), Length.FromMeters(1));
    private static readonly double Alpha = Math.Atan2(3, 4);

    private static Length M(double meters) => Length.FromMeters(meters);

    private static BeamSegment Installed(double start, double end, Material material, IGeometricSectionDefinition section,
        double radians) =>
        new(M(start), M(end), material, section, new SegmentBending.InstalledGeometry(SectionInstallation.FromRadians(radians)));

    private static BeamModel Cantilever(IGeometricSectionDefinition section, double radians, BeamLoad load) =>
        new(M(1), [Installed(0, 1, Unit, section, radians)], [new Support(default, SupportType.Fixed)], [load]);

    private static readonly PointForce TipForce = new(M(1), Force.FromNewtons(-1));

    /// <summary>The frozen cantilevers of docs/COUPLED_BENDING.md with E = L = 1 and the tip values [wy, wz, psiY, psiZ].</summary>
    internal static readonly Dictionary<string, (Func<BeamModel> Beam, double[] Tip)> Literals = new()
    {
        ["A rectangle 0"] = (() => Cantilever(Rectangle, 0, TipForce), [0, -2, 0, -3]),
        ["A rectangle +90"] = (() => Cantilever(Rectangle, Math.PI / 2, TipForce), [0, -0.5, 0, -0.75]),
        ["A1 rectangle +alpha"] = (() => Cantilever(Rectangle, Alpha, TipForce), [18.0 / 25, -73.0 / 50, 27.0 / 25, -219.0 / 100]),
        ["A1 rectangle -alpha"] = (() => Cantilever(Rectangle, -Alpha, TipForce), [-18.0 / 25, -73.0 / 50, -27.0 / 25, -219.0 / 100]),
        ["A2 sharp L"] = (() => Cantilever(new AngleSectionGeometry(M(2), M(2), M(1), M(0)), 0, TipForce),
            [-16.0 / 105, -44.0 / 105, -8.0 / 35, -22.0 / 35]),
        ["A3 rectangle +alpha, tip moment"] = (() => Cantilever(Rectangle, Alpha,
            new PointMoment(M(1), Moment.FromNewtonMeters(1))), [-27.0 / 25, 219.0 / 100, -54.0 / 25, 219.0 / 50])
    };

    /// <summary>Further public fixtures: the C13a geometry, both cardinal fast paths with springs and a release, a mixed beam.</summary>
    internal static readonly Dictionary<string, Func<BeamModel>> Models = new(Literals.ToDictionary(p => p.Key, p => p.Value.Beam))
    {
        ["C13a fixed-fixed, two oblique rectangles, rho 10^4"] = () => new BeamModel(M(1),
            [Installed(0, 0.5, Unit, new RectangleSectionGeometry(M(10), M(0.1)), Math.Atan2(0.8, 0.6) - Math.PI / 2),
                Installed(0.5, 1, Unit, new RectangleSectionGeometry(M(10), M(0.1)), Math.Atan2(-0.6, 0.8) - Math.PI / 2)],
            [new Support(default, SupportType.Fixed), new Support(M(1), SupportType.Fixed)],
            [new DistributedLoad(M(0), M(1), ForcePerLength.FromNewtonsPerMeter(-1))]),
        ["decoupled steel, release, roller and springs"] = () => SteelBeam(0),
        ["decoupled steel turned, release, roller and springs"] = () => SteelBeam(Math.PI / 2),
        ["mixed steel, release, roller and springs"] = () => SteelBeam(0.3, mixed: true)
    };

    private static BeamModel SteelBeam(double radians, bool mixed = false) => new(M(3),
        [Installed(0, 1.5, Steel, new RectangleSectionGeometry(M(0.1), M(0.2)), radians),
            Installed(1.5, 3, Steel, new RectangleSectionGeometry(M(0.1), M(0.2)), mixed ? 0 : radians)],
        [new Support(default, SupportType.Fixed), new Support(M(2), SupportType.Roller),
            Support.CreateSpring(M(3), TranslationalStiffness.FromNewtonsPerMeter(1e6),
                RotationalStiffness.FromNewtonMetersPerRadian(5e5))],
        [new PointForce(M(0.75), Force.FromNewtons(-1000)), new PointMoment(M(2.5), Moment.FromNewtonMeters(200)),
            new DistributedLoad(M(0.5), M(3), ForcePerLength.FromNewtonsPerMeter(-300), ForcePerLength.FromNewtonsPerMeter(100))],
        [new MomentRelease(M(1))]);

    public static TheoryData<string> ModelCases => new(Models.Keys);
    public static TheoryData<string> LiteralCases => new(Literals.Keys);

    private static readonly EulerBernoulliBeamSolver Solver = new();

    [Theory]
    [MemberData(nameof(ModelCases))]
    public void PublicOutputsAreTheInstalledKernelOutputsAndEncloseTheOracle(string name)
    {
        BeamModel beam = Models[name]();
        BeamSolution solution = Solver.Solve(beam);
        Assert.Same(beam, solution.Beam);
        Assert.Equal(BendingMode.InstalledGeometry, solution.BendingMode);
        InstalledMechanicalInput snapshot = InstalledBeamModelAdapter.Adapt(beam);
        InstalledTestCase test = InstalledTestCase.From(snapshot);
        InstalledResult result = InstalledSolver.Solve(snapshot);
        Assert.True(CoupledResultChecks.Check(test, result, name) > 0);

        var positions = result.Stations.Select(s => s.Position).Concat(CoupledResultChecks.InteriorSamples(result));
        foreach (double x in positions)
            foreach (EvaluationSide side in new[] { EvaluationSide.Left, EvaluationSide.Right })
                SameSection(result.EvaluateAt(x, side == EvaluationSide.Left ? FieldSide.Left : FieldSide.Right),
                    solution.EvaluateAt(M(x), side), $"{name} at {x:R} {side}");

        Assert.Equal(result.Stations.Length, solution.Nodes.Count);
        var reactions = result.Reactions.ToDictionary(r => (r.Position, r.Kind), r => r.Output.Value);
        for (int i = 0; i < solution.Nodes.Count; i++)
        {
            BeamNodeResult node = solution.Nodes[i];
            CoupledStation station = result.Stations[i];
            CoupledOutputField field = (ExactOrder.Equal(station.Position, beam.Length.Meters) ? station.Left : station.Right)!;
            Assert.Equal(i, node.NodeIndex);
            Assert.Equal(station.Position, node.Position.Meters);
            Assert.Equal(Bits(field[CoupledComponent.Wy]), DoubleToUInt64Bits(node.DisplacementY!.Value.Meters));
            Assert.Equal(Bits(field[CoupledComponent.Wz]), DoubleToUInt64Bits(node.DisplacementZ!.Value.Meters));
            Assert.Equal(Bits(field[CoupledComponent.PsiY]), DoubleToUInt64Bits(node.SlopeY!.Value));
            Assert.Equal(Bits(field[CoupledComponent.PsiZ]), DoubleToUInt64Bits(node.SlopeZ!.Value));
            Assert.Equal(Value(CoupledReactionKind.Axial), node.ReactionX?.Newtons);
            Assert.Equal(Value(CoupledReactionKind.ForceY), node.ReactionForceY?.Newtons);
            Assert.Equal(Value(CoupledReactionKind.ForceZ), node.ReactionForceZ?.Newtons);
            Assert.Equal(Value(CoupledReactionKind.MomentY), node.ReactionMomentY?.NewtonMeters);
            Assert.Equal(Value(CoupledReactionKind.MomentZ), node.ReactionMomentZ?.NewtonMeters);
            double? Value(CoupledReactionKind kind) => reactions.TryGetValue((station.Position, kind), out double v) ? v : null;
        }

        Assert.Equal(beam.Segments.Count, solution.SegmentExtrema.Count);
        Assert.Equal(beam.Segments.Count, solution.LateralSegmentExtrema!.Count);
        SameExtrema(result.Extrema.Vertical, solution.Extrema);
        SameExtrema(result.Extrema.Lateral, solution.LateralExtrema!);
        for (int i = 0; i < beam.Segments.Count; i++)
        {
            SameExtrema(result.SectionExtrema[i].Vertical, solution.SegmentExtrema[i]);
            SameExtrema(result.SectionExtrema[i].Lateral, solution.LateralSegmentExtrema[i]);
        }
    }

    private static ulong Bits(VerifiedOutput output) => DoubleToUInt64Bits(output.Value);

    private static void SameSection(CoupledOutputField field, BeamSectionResult section, string what)
    {
        (CoupledComponent Component, double? Value)[] members =
        [
            (CoupledComponent.Wy, section.DisplacementY?.Meters), (CoupledComponent.Wz, section.DisplacementZ?.Meters),
            (CoupledComponent.PsiY, section.SlopeY), (CoupledComponent.PsiZ, section.SlopeZ),
            (CoupledComponent.Mz, section.BendingMomentZ?.NewtonMeters), (CoupledComponent.My, section.BendingMomentY?.NewtonMeters),
            (CoupledComponent.Vy, section.ShearForceY?.Newtons), (CoupledComponent.Vz, section.ShearForceZ?.Newtons),
            (CoupledComponent.Wz, section.TransverseDisplacement.Meters), (CoupledComponent.PsiZ, section.RotationRadians),
            (CoupledComponent.My, section.BendingMoment.NewtonMeters), (CoupledComponent.Vz, section.ShearForce.Newtons)
        ];
        foreach (var (component, value) in members)
            Assert.True(value is { } v && DoubleToUInt64Bits(v) == Bits(field[component]), $"{what}: {component}");
        Assert.Equal(0UL, DoubleToUInt64Bits(section.AxialDisplacement.Meters));
        Assert.Equal(0UL, DoubleToUInt64Bits(section.AxialForce.Newtons));
    }

    private static void SameExtrema(BendingExtrema kernel, BeamExtrema extrema)
    {
        void Same<T>(BendingExtremum expected, BeamExtremum<T> actual, Func<T, double> value)
        {
            Assert.Equal(DoubleToUInt64Bits(expected.Output.Value), DoubleToUInt64Bits(value(actual.Value)));
            Assert.Equal(expected.Position, actual.Position.Meters);
            Assert.Equal(expected.Side switch
            {
                FieldSide.Left => EvaluationSide.Left,
                FieldSide.Right => EvaluationSide.Right,
                _ => (EvaluationSide?)null
            }, actual.Side);
        }
        Same(kernel.W.Minimum, extrema.MinimumTransverseDisplacement, d => d.Meters);
        Same(kernel.W.Maximum, extrema.MaximumTransverseDisplacement, d => d.Meters);
        Same(kernel.V.Minimum, extrema.MinimumShearForce, f => f.Newtons);
        Same(kernel.V.Maximum, extrema.MaximumShearForce, f => f.Newtons);
        Same(kernel.M.Minimum, extrema.MinimumBendingMoment, m => m.NewtonMeters);
        Same(kernel.M.Maximum, extrema.MaximumBendingMoment, m => m.NewtonMeters);
    }

    [Theory]
    [MemberData(nameof(LiteralCases))]
    public void FrozenTipValuesKeepTheirSignsAndDirectionsThroughThePublicApi(string name)
    {
        // A1-A3 through the public API: the signs and the y/z assignment of the frozen literals. The public geometry stores
        // its moments and its installed direction within a few ulps of the exact rationals (upstream geometry and angle
        // errors are outside the solver budget, design section 3), so the literal comparison allows 1e-12 relative; the
        // certification against the exact oracle of the stored bits is PublicOutputsAreTheInstalledKernelOutputs....
        var (create, tip) = Literals[name];
        BeamSolution solution = Solver.Solve(create());
        BeamSectionResult end = solution.EvaluateAt(M(1), EvaluationSide.Left);
        double[] actual = [end.DisplacementY!.Value.Meters, end.DisplacementZ!.Value.Meters, end.SlopeY!.Value, end.SlopeZ!.Value];
        for (int c = 0; c < 4; c++)
            Assert.True(Math.Abs(actual[c] - tip[c]) <= 1e-12 * Math.Max(1, Math.Abs(tip[c])),
                $"{name} component {c}: {actual[c]:R}, literal {tip[c]:R}");
    }

    [Fact]
    public void HistoricalMembersAreTheVerticalAliases()
    {
        // The historical scalar members of an installed beam are wz, psiZ, Vz, My; ReactionY is the vertical force reaction,
        // ReactionMoment the moment about y; the left slope exists only in the released (z) direction, only at the release.
        BeamSolution solution = Solver.Solve(SteelBeam(0.3, mixed: true));
        foreach (BeamNodeResult node in solution.Nodes)
        {
            Assert.Equal(node.DisplacementZ, node.TransverseDisplacement);
            Assert.Equal(node.SlopeZ, node.RotationRadians);
            Assert.Equal(node.SlopeLeftZ, node.RotationLeftRadians);
            Assert.Equal(node.ReactionForceZ, node.ReactionY);
            Assert.Equal(node.ReactionMomentY, node.ReactionMoment);
            Assert.Equal(node.Position == M(1), node.SlopeLeftZ is not null);
        }
        BeamNodeResult release = solution.Nodes.Single(n => n.Position == M(1));
        Assert.NotEqual(release.SlopeLeftZ, release.SlopeZ);
        foreach (double x in new[] { 0, 0.5, 1, 2, 2.5, 3 })
            foreach (EvaluationSide side in new[] { EvaluationSide.Left, EvaluationSide.Right })
            {
                BeamSectionResult section = solution.EvaluateAt(M(x), side);
                Assert.Equal(section.DisplacementZ, section.TransverseDisplacement);
                Assert.Equal(section.SlopeZ, section.RotationRadians);
                Assert.Equal(section.ShearForceZ, section.ShearForce);
                Assert.Equal(section.BendingMomentY, section.BendingMoment);
            }
    }

    [Fact]
    public void DecoupledLateralFieldsAreExactZerosAndPlanarOnesAreNotModeled()
    {
        // E3 and the planar distinction: an unrotated installed beam has exact +0 lateral fields and +0 lateral reactions
        // where wy or psiY is bound. The planar beam has no directional members.
        BeamSolution installed = Solver.Solve(SteelBeam(0));
        Assert.All(installed.Nodes, n =>
        {
            Assert.Equal(0UL, DoubleToUInt64Bits(n.DisplacementY!.Value.Meters));
            Assert.Equal(0UL, DoubleToUInt64Bits(n.SlopeY!.Value));
        });
        BeamNodeResult fixedEnd = installed.Nodes[0], roller = installed.Nodes.Single(n => n.Position == M(2)),
            spring = installed.Nodes[^1];
        Assert.Equal(0UL, DoubleToUInt64Bits(fixedEnd.ReactionForceY!.Value.Newtons));
        Assert.Equal(0UL, DoubleToUInt64Bits(fixedEnd.ReactionMomentZ!.Value.NewtonMeters));
        Assert.Equal(0UL, DoubleToUInt64Bits(roller.ReactionForceY!.Value.Newtons));
        Assert.Null(roller.ReactionMomentZ);
        Assert.Equal(0UL, DoubleToUInt64Bits(spring.ReactionForceY!.Value.Newtons));
        Assert.Equal(0UL, DoubleToUInt64Bits(spring.ReactionMomentZ!.Value.NewtonMeters));
        Assert.NotNull(spring.ReactionForceZ);
        Assert.NotNull(spring.ReactionMomentY);
        BeamSectionResult inside = installed.EvaluateAt(M(0.4), EvaluationSide.Left);
        foreach (double value in new[] { inside.DisplacementY!.Value.Meters, inside.SlopeY!.Value,
                     inside.BendingMomentZ!.Value.NewtonMeters, inside.ShearForceY!.Value.Newtons })
            Assert.Equal(0UL, DoubleToUInt64Bits(value));
        Assert.Equal(0UL, DoubleToUInt64Bits(installed.LateralExtrema!.MaximumTransverseDisplacement.Value.Meters));

        BeamSolution planar = Solver.Solve(new BeamModel(M(3),
            [new BeamSegment(M(0), M(3), Steel, new RectangleSectionGeometry(M(0.1), M(0.2)), SectionAxisDesignation.Y)],
            [new Support(default, SupportType.Fixed)], [new PointForce(M(3), Force.FromNewtons(-1))]));
        Assert.Equal(BendingMode.PlanarAxis, planar.BendingMode);
        Assert.Null(planar.LateralExtrema);
        Assert.Null(planar.LateralSegmentExtrema);
        Assert.All(planar.Nodes, n => Assert.True(n.DisplacementY is null && n.DisplacementZ is null && n.SlopeY is null &&
            n.SlopeZ is null && n.SlopeLeftZ is null && n.ReactionForceY is null && n.ReactionForceZ is null &&
            n.ReactionMomentY is null && n.ReactionMomentZ is null));
        BeamSectionResult section = planar.EvaluateAt(M(1), EvaluationSide.Left);
        Assert.True(section.DisplacementY is null && section.DisplacementZ is null && section.SlopeY is null &&
            section.SlopeZ is null && section.ShearForceY is null && section.ShearForceZ is null &&
            section.BendingMomentZ is null && section.BendingMomentY is null);
    }

    [Fact]
    public void AxialFieldsAreExactZerosAndAxialReactionsFollowTheRestraints()
    {
        // E9: u and N are exact +0 everywhere; the axial reaction is +0 at the axially bound fixed end and the spring
        // support, and absent at the roller.
        foreach (BeamModel beam in new[] { SteelBeam(0), SteelBeam(0.3, mixed: true) })
        {
            BeamSolution solution = Solver.Solve(beam);
            Assert.All(solution.Nodes, n => Assert.Equal(0UL, DoubleToUInt64Bits(n.AxialDisplacement.Meters)));
            Assert.Equal(0UL, DoubleToUInt64Bits(solution.Nodes[0].ReactionX!.Value.Newtons));
            Assert.Equal(0UL, DoubleToUInt64Bits(solution.Nodes[^1].ReactionX!.Value.Newtons));
            Assert.Null(solution.Nodes.Single(n => n.Position == M(2)).ReactionX);
            BeamSectionResult section = solution.EvaluateAt(M(1.7), EvaluationSide.Right);
            Assert.Equal(0UL, DoubleToUInt64Bits(section.AxialDisplacement.Meters));
            Assert.Equal(0UL, DoubleToUInt64Bits(section.AxialForce.Newtons));
        }
    }

    [Fact]
    public void InvalidSideAndPositionAreRejected()
    {
        BeamSolution solution = Solver.Solve(SteelBeam(0.3, mixed: true));
        Assert.Throws<ArgumentOutOfRangeException>(() => solution.EvaluateAt(M(3.0000001), EvaluationSide.Left));
        Assert.Throws<ArgumentOutOfRangeException>(() => solution.EvaluateAt(M(-double.Epsilon), EvaluationSide.Right));
        Assert.Throws<ArgumentOutOfRangeException>(() => solution.EvaluateAt(M(1), (EvaluationSide)7));
    }
}
