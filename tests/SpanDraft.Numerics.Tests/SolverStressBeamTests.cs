using System.Collections.Immutable;
using System.Diagnostics;
using SpanDraft.Core.Beams;
using SpanDraft.Core.Loads;
using SpanDraft.Core.Materials;
using SpanDraft.Core.Releases;
using SpanDraft.Core.Sections;
using SpanDraft.Core.Sections.Geometry;
using SpanDraft.Core.Sections.Parametric;
using SpanDraft.Core.Supports;
using SpanDraft.Core.Units;
using SpanDraft.Solver;
using SpanDraft.Solver.Kernel;
using Xunit;
using static SpanDraft.Tests.SolverResultantReference;
using static SpanDraft.Tests.SolverStressReference;
using Polynomial = SpanDraft.Tests.SolverExactRootOracle.Polynomial;
using Rational = SpanDraft.Tests.SolverExactRootOracle.Rational;

namespace SpanDraft.Tests;

/// <summary>
/// The combined bending stress of accepted installed solutions of actual section geometries against the exact Hermite
/// oracle of the same stored bits (docs/NUMERICS.md#continuous-stress-certificates). For straight-sided contours every vertex
/// gives a stress polynomial per element; for arc profiles a constant moment direction allows the closed-form support at
/// the clamp. Containment of the extreme, the gap at the actual witness and the error bound are checked separately. The
/// reference geometry is the stored contour about the retained computed centroid.
/// </summary>
public sealed class SolverStressBeamTests
{
    private static Length M(double meters) => Length.FromMeters(meters);

    private static readonly Material Steel = new("Steel", Pressure.FromMegapascals(210000),
        Pressure.FromMegapascals(235), MaterialStrengthType.Re);

    private static readonly Material Aluminium = new("Aluminium", Pressure.FromMegapascals(70000),
        Pressure.FromMegapascals(160), MaterialStrengthType.Re);

    private static BeamSegment Segment(double start, double end, IGeometricSectionDefinition section, double radians,
        Material? material = null) => new(M(start), M(end), material ?? Steel, section,
        new SegmentBending.InstalledGeometry(SectionInstallation.FromRadians(radians)));

    private static BeamModel Cantilever(IGeometricSectionDefinition section, double radians, params BeamLoad[] loads) =>
        new(M(2), [Segment(0, 2, section, radians)], [new Support(default, SupportType.Fixed)], loads);

    private static PointForce TipForce => new(M(2), Force.FromNewtons(-1000));

    internal sealed record Solved(InstalledResult Result, ImmutableArray<StressSectionGeometry?> Geometry,
        ImmutableArray<SegmentBendingStress> Stress);

    private static Solved Solve(BeamModel beam, bool forceGeneral = false)
    {
        InstalledResult result = InstalledSolver.Solve(InstalledBeamModelAdapter.Adapt(beam),
            new InstalledSolveOptions(forceGeneral));
        var geometry = InstalledBeamModelAdapter.AdaptStressGeometry(beam);
        return new(result, geometry, InstalledBendingStress.Find(result, geometry));
    }

    /// <summary>A beam with its mechanical and geometry snapshots, for a run under a changed floating-point mode.</summary>
    internal sealed record ModeCase(BeamModel Beam, InstalledMechanicalInput Input,
        ImmutableArray<StressSectionGeometry?> Geometry)
    {
        internal Solved Run()
        {
            InstalledResult result = InstalledSolver.Solve(Input);
            return new(result, Geometry, InstalledBendingStress.Find(result, Geometry));
        }
    }

    internal static ModeCase[] ModeCases() => [.. new[] { ReleaseAndSprings(), Decoupled() }.Select(beam =>
        new ModeCase(beam, InstalledBeamModelAdapter.Adapt(beam), InstalledBeamModelAdapter.AdaptStressGeometry(beam)))];

    // ---------------------------------------------------------------------------------------------------------------
    // Independent reference
    // ---------------------------------------------------------------------------------------------------------------

    private static (Rational Y, Rational Z) Centroid(StressCentroid c)
    {
        Rational scale = Rational.PowerOfTwo(c.Exponent);
        return (R(c.Origin.Y) + (R(c.YHigh) + R(c.YLow)) * scale, R(c.Origin.Z) + (R(c.ZHigh) + R(c.ZLow)) * scale);
    }

    /// <summary>g = -R^T J^-1 m, with J^-1 from the stored principal values and the own trigonometry.</summary>
    private sealed record Section(Rational Jyy, Rational Jyz, Rational Jzz, Rational Cos, Rational Sin, Rational Error)
    {
        internal static Section Of(InstalledSection s, int quarterTurns, double offsetRadians)
        {
            Rational y = R(s.DirectionY), z = R(s.DirectionZ), a = R(s.I1), b = R(s.I2);
            Rational scale = a * b * (y * y + z * z);
            var (c, d, error) = TrigDyadic(offsetRadians);
            var (cos, sin) = quarterTurns switch
            {
                0 => (c, d),
                1 => (-d, c),
                2 => (-c, -d),
                _ => (d, -c)
            };
            return new((a * y * y + b * z * z) / scale, (a - b) * y * z / scale, (a * z * z + b * y * y) / scale,
                cos, sin, error);
        }

        internal (Rational Y, Rational Z) Gradient(Rational mz, Rational my)
        {
            Rational by = -(Jyy * mz + Jyz * my), bz = -(Jyz * mz + Jzz * my);
            return (Cos * by + Sin * bz, -Sin * by + Cos * bz);
        }

        /// <summary>A bound of the effect of the trigonometric error on p . g.</summary>
        internal Rational Slack(Rational moments, Rational reach) => Error * R(4) *
            (Abs(Jyy) + R(2) * Abs(Jyz) + Abs(Jzz)) * moments * reach;
    }

    private static Rational Scale(InstalledResult result, CoupledComponent component) => result.Coupled is { } coupled
        ? R(coupled.Quality.ScalesLowSI[(int)component])
        : component == CoupledComponent.My ? R(result.Scalar!.Quality.ScalesLowSI[2]) : Rational.Zero;

    /// <summary>The published extremum against the bracket [low, high] of max sign * sigma.</summary>
    private static void CheckExtremum(BendingStressExtremum published, int sign, Rational low, Rational high,
        Rational witness, Rational tolerance, Rational slack, string what)
    {
        Rational s = R(sign), value = s * R(published.Value), bound = R(published.AbsoluteErrorBound);
        Rational lower = sign > 0 ? R(published.LowerBound) : -R(published.UpperBound);
        Rational upper = sign > 0 ? R(published.UpperBound) : -R(published.LowerBound);
        // (a) The published interval contains the extreme.
        Assert.True(AtMost(lower, low + slack), $"{what}: lower bound above the extreme");
        Assert.True(AtMost(high, upper + slack), $"{what}: upper bound below the extreme");
        // (b) The exact stress at the actual witness is within the tolerance of the extreme.
        Assert.True(AtMost(witness, high + slack), $"{what}: witness above the extreme");
        Assert.True(AtMost(high - witness, tolerance + slack), $"{what}: witness gap above the tolerance");
        // (c) The error bound about Value covers the extreme and the witness stress.
        Assert.True(AtMost(value - bound, low + slack) && AtMost(high, value + bound + slack), $"{what}: error bound");
        Assert.True(AtMost(Abs(value - witness), bound + slack), $"{what}: error bound at the witness");
    }

    private static void CheckTolerance(CandidateFraction product, Rational expected, string what) =>
        Assert.True(AtMost(Abs(R(product) - expected), expected * Rational.PowerOfTwo(-80)), $"{what}: tolerance");

    private static void Record(string name, Solved solved)
    {
        foreach (SegmentBendingStress segment in solved.Stress)
            foreach (var (label, e, splits) in new[] { ("max", segment.MaximumTensileStress, segment.MaximumSplits),
                         ("min", segment.MinimumCompressiveStress, segment.MinimumSplits) })
                TestContext.Current.TestOutputHelper?.WriteLine(
                    $"{name} segment {segment.Segment} {label}: [{e.LowerBound:R}, {e.UpperBound:R}] Pa, value {e.Value:R}, " +
                    $"x {e.Position:R} {e.Side}, element {e.Fiber.Element}{(e.Fiber.IsRadial ? " radial" : "")}, " +
                    $"splits {splits}, T {segment.Tolerance.Round():G3}, gap/T " +
                    $"{(segment.Tolerance.IsZero ? 0 : (e.UpperBound - e.LowerBound) / segment.Tolerance.Round()):G3}");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    public void AsymmetricPrincipalVStressEnclosesIndependentFibres(int turns)
    {
        var section = new AngleSectionGeometry(M(0.06), M(0.1), M(0.008), M(0));
        var orientation = SectionInstallation.FromPlanarAxis(section, SectionAxisDesignation.V).AddQuarterTurns(turns);
        var beam = new BeamModel(M(2),
            [new BeamSegment(default, M(2), Steel, section, new SegmentBending.InstalledGeometry(orientation))],
            [new Support(default, SupportType.Fixed)], [TipForce]);
        Solved solved = Solve(beam);
        Assert.Equal(orientation.QuarterTurns, solved.Geometry[0]!.InstallationQuarterTurns);
        Assert.Equal(orientation.OffsetRadians, solved.Geometry[0]!.InstallationOffsetRadians);
        CheckStraight("exact principal V", beam, solved);
    }

    /// <summary>Straight-sided contours: one stress polynomial per element and vertex.</summary>
    internal static void CheckStraight(string name, BeamModel beam, Solved solved)
    {
        InstalledResult result = solved.Result;
        InstalledMechanicalInput input = result.Input;
        CoupledOracleSolutionView view = CoupledOracleSolutionView.Of(InstalledTestCase.From(input));
        Assert.Equal(beam.Segments.Count, solved.Stress.Length);
        for (int i = 0; i < input.Sections.Length; i++)
        {
            InstalledSection stored = input.Sections[i];
            StressSectionGeometry geometry = solved.Geometry[i]!;
            Section section = Section.Of(stored, geometry.InstallationQuarterTurns, geometry.InstallationOffsetRadians);
            var (cy, cz) = Centroid(geometry.Centroid);
            var vertices = geometry.Outer.Select(e => Assert.IsType<StressLine>(e))
                .SelectMany(l => new[] { l.Start, l.End }).Distinct().Select(p => (Y: R(p.Y) - cy, Z: R(p.Z) - cz)).ToArray();
            Rational reach = vertices.Select(p => Abs(p.Y) + Abs(p.Z)).Aggregate(Max);
            Rational Largest(Rational mz, Rational my)
            {
                var g = section.Gradient(mz, my);
                return vertices.Select(p => Abs(p.Y * g.Y + p.Z * g.Z)).Aggregate(Max);
            }
            Rational tolerance = (Scale(result, CoupledComponent.Mz) * Largest(Rational.One, Rational.Zero) +
                Scale(result, CoupledComponent.My) * Largest(Rational.Zero, Rational.One)) / R(100_000_000);
            SegmentBendingStress stress = solved.Stress[i];
            Assert.Equal(i, stress.Segment);
            CheckTolerance(stress.Tolerance, tolerance, $"{name} segment {i}");

            var extremes = new Dictionary<int, (Rational Low, Rational High)>();
            Rational moments = Rational.Zero;
            for (int e = 0; e < view.Oracle.ElementCount; e++)
            {
                double from = Rational.From(view.Oracle.Position(e)).ToDouble();
                double length = Rational.From(view.Oracle.Length(e)).ToDouble();
                if (from < stored.Start || from + length / 2 > stored.End)
                    continue;
                var us = new Rational[4];
                var mz = new Rational[4];
                var my = new Rational[4];
                for (int k = 0; k < 4; k++)
                {
                    us[k] = R(k, 3);
                    var field = view.Solution.FieldAt(e, SolverReference.ExactRational.Reduced(
                        view.Oracle.Length(e) * SolverReference.ExactRational.R(k, 3)));
                    mz[k] = Rational.From(field.M.Y);
                    my[k] = Rational.From(field.M.Z);
                }
                var g = Enumerable.Range(0, 4).Select(k => section.Gradient(mz[k], my[k])).ToArray();
                moments = Max(moments, mz.Concat(my).Select(Abs).Aggregate((a, b) => a + b));
                foreach (var p in vertices)
                {
                    Polynomial sigma = Polynomial.Interpolate(us, [.. g.Select(v => p.Y * v.Y + p.Z * v.Z)]);
                    foreach (int sign in new[] { 1, -1 })
                    {
                        var (low, high) = SolverResultantReference.Maximum(sign > 0 ? sigma : -sigma);
                        extremes[sign] = extremes.TryGetValue(sign, out var best)
                            ? (Max(best.Low, low), Max(best.High, high)) : (low, high);
                    }
                }
            }
            Rational slack = section.Slack(moments * R(4), reach);
            foreach (var (sign, published) in new[] { (1, stress.MaximumTensileStress), (-1, stress.MinimumCompressiveStress) })
            {
                Assert.InRange(published.Position, stored.Start, stored.End);
                Assert.Equal(result.Stations.Any(s => s.Position == published.Position),
                    published.Side != FieldSide.Interior);
                Assert.False(published.Fiber.IsRadial);
                var fibre = (Y: R(published.Fiber.Point.Y), Z: R(published.Fiber.Point.Z));
                Assert.Contains(vertices, p => p.Y.CompareTo(fibre.Y) == 0 && p.Z.CompareTo(fibre.Z) == 0);
                var field = view.Solution.FieldAt(SolverExactNumber.From(published.Position),
                    leftLimit: published.Side == FieldSide.Left);
                var gradient = section.Gradient(Rational.From(field.M.Y), Rational.From(field.M.Z));
                Rational witness = R(sign) * (fibre.Y * gradient.Y + fibre.Z * gradient.Z);
                CheckExtremum(published, sign, extremes[sign].Low, extremes[sign].High, witness, tolerance, slack,
                    $"{name} segment {i} sign {sign}");
                CheckValue(result, section, published, fibre.Y, fibre.Z, slack);
            }
        }
        Record(name, solved);
    }

    /// <summary>Value is the stress of the stored moments at the witness, rounded once.</summary>
    private static void CheckValue(InstalledResult result, Section section, BendingStressExtremum published, Rational y,
        Rational z, Rational slack)
    {
        CoupledOutputField field = result.EvaluateAt(published.Position,
            published.Side == FieldSide.Interior ? FieldSide.Left : published.Side);
        var g = section.Gradient(R(field[CoupledComponent.Mz].Value), R(field[CoupledComponent.My].Value));
        Rational nominal = y * g.Y + z * g.Z;
        Assert.True(AtMost(Abs(R(published.Value) - nominal),
            Abs(nominal) * Rational.PowerOfTwo(-52) + slack + Rational.PowerOfTwo(-60)), "nominal value");
    }

    // ---------------------------------------------------------------------------------------------------------------
    // Straight-sided actual cases
    // ---------------------------------------------------------------------------------------------------------------

    public static TheoryData<string> PrincipalCases => new(SolverCoupledAcceptanceTests.Principal.Keys);

    [Theory]
    [MemberData(nameof(PrincipalCases))]
    public void PrincipalAxisGeometryIsCertified(string name)
    {
        BeamModel beam = SolverCoupledAcceptanceTests.Principal[name].Beam();
        CheckStraight(name, beam, Solve(beam));
    }

    [Fact]
    public void RotatedRectangleHasItsCornerStress()
    {
        // Width 2, height 1, E = L = 1, Pz = -1, sin 3/5 and cos 4/5 up to the rounded angle: +-33/10 at (+-1, +-1/2).
        var material = new Material("Unit", Pressure.FromPascals(1), Pressure.FromPascals(1), MaterialStrengthType.Re);
        var beam = new BeamModel(M(1), [Segment(0, 1, new RectangleSectionGeometry(M(2), M(1)), Math.Atan2(3, 4), material)],
            [new Support(default, SupportType.Fixed)], [new PointForce(M(1), Force.FromNewtons(-1))]);
        Solved solved = Solve(beam);
        CheckStraight("frozen rectangle", beam, solved);
        SegmentBendingStress stress = solved.Stress[0];
        Assert.Equal(3.3, stress.MaximumTensileStress.Value, 1e-12);
        Assert.Equal(-3.3, stress.MinimumCompressiveStress.Value, 1e-12);
        Assert.Equal(0d, stress.MaximumTensileStress.Position);
    }

    /// <summary>A section given by its own contour, for geometry the parametric families do not offer.</summary>
    private sealed class Contoured(SectionContour outer) : IGeometricSectionDefinition
    {
        public SectionGeometry Geometry { get; } = new(outer);
        public SectionGeometryProperties GeometryProperties => Geometry.CalculateProperties();
        public Area Area => GeometryProperties.Area;
        public IReadOnlyList<SectionAxisProperties> Axes => [];
        public SectionAxisProperties GetAxis(SectionAxisDesignation axisDesignation) => throw new KeyNotFoundException();
    }

    private static Contoured Polygon(params (double Y, double Z)[] points) => new(new(points.Select((p, i) =>
    {
        var next = points[(i + 1) % points.Length];
        return (SectionSegment)new SectionLine(SectionPoint.FromMeters(p.Y, p.Z), SectionPoint.FromMeters(next.Y, next.Z));
    })));

    private static AngleSectionGeometry SharpAngle => new(M(2), M(2), M(1), M(0));

    [Theory]
    [InlineData("upright", 0d, false)]
    [InlineData("half turn", Math.PI, false)]
    [InlineData("mirrored", 0d, true)]
    public void SharpAngleHasUnequalTensionAndCompression(string name, double radians, bool mirrored)
    {
        IGeometricSectionDefinition section = mirrored
            ? Polygon((0, 2), (-1, 2), (-1, 1), (-2, 1), (-2, 0), (0, 0))
            : SharpAngle;
        // My = -1 N m along the whole cantilever.
        var beam = new BeamModel(M(1), [Segment(0, 1, section, radians)], [new Support(default, SupportType.Fixed)],
            [new PointMoment(M(1), Moment.FromNewtonMeters(-1))]);
        Solved solved = Solve(beam);
        CheckStraight($"sharp angle {name}", beam, solved);
        double tension = solved.Stress[0].MaximumTensileStress.Value;
        double compression = solved.Stress[0].MinimumCompressiveStress.Value;
        var (larger, smaller) = (54d / 35, 10d / 7);
        Assert.Equal(radians == 0 ? larger : smaller, tension, 1e-12);
        Assert.Equal(radians == 0 ? -smaller : -larger, compression, 1e-12);
        // The half turn keeps the compliance (its stored axis only changes sign), so the displacement is the same; only
        // the contour turns.
        if (radians != 0)
            Assert.Equal(CoupledCompliance.Exact(Solve(Cantilever(SharpAngle, 0, TipForce)).Result.Input.Sections[0]),
                CoupledCompliance.Exact(solved.Result.Input.Sections[0] with { End = 1 }));
    }

    private static ISectionGeometry IProfile => new(M(0.1), M(0.05), M(0.008), M(0.01), M(0));
    private static TSectionGeometry TProfile => new(M(0.08), M(0.06), M(0.01), M(0.012), M(0));
    private static RectangleSectionGeometry Bar => new(M(0.04), M(0.08));

    private static BeamModel FixedFixed() => new(M(3),
        [Segment(0, 1, Bar, 0.6), Segment(1, 2, IProfile, 0, Aluminium), Segment(2, 3, TProfile, -0.9)],
        [new Support(default, SupportType.Fixed), new Support(M(3), SupportType.Fixed)],
        [
            new DistributedLoad(M(0.25), M(2.75), ForcePerLength.FromNewtonsPerMeter(-900),
                ForcePerLength.FromNewtonsPerMeter(-300)),
            new PointMoment(M(1), Moment.FromNewtonMeters(400))
        ]);

    private static BeamModel ReleaseAndSprings() => new(M(3),
        [Segment(0, 1.25, TProfile, 0.4, Aluminium), Segment(1.25, 3, Bar, Math.PI / 2)],
        [
            new Support(default, SupportType.Fixed), new Support(M(2), SupportType.Roller),
            Support.CreateSpring(M(3), TranslationalStiffness.FromNewtonsPerMeter(50000),
                RotationalStiffness.FromNewtonMetersPerRadian(2000))
        ],
        [new PointForce(M(0.75), Force.FromNewtons(-1500)), new PointMoment(M(1.25), Moment.FromNewtonMeters(-200)),
            new DistributedLoad(M(0), M(3), ForcePerLength.FromNewtonsPerMeter(-250))],
        [new MomentRelease(M(1.5))]);

    private static BeamModel Decoupled() => new(M(3),
        [Segment(0, 1.5, IProfile, 0), Segment(1.5, 3, Bar, Math.PI / 2, Aluminium)],
        [new Support(default, SupportType.Fixed), new Support(M(3), SupportType.Roller)],
        [new PointForce(M(1), Force.FromNewtons(-2000)),
            new DistributedLoad(M(0), M(3), ForcePerLength.FromNewtonsPerMeter(-300))]);

    // Self-weight as the product forms it: one uniform line load per segment.
    private static BeamModel SelfWeight(double radians) => new(M(2),
        [Segment(0, 1, Bar, radians), Segment(1, 2, new RectangleSectionGeometry(M(0.03), M(0.06)), radians)],
        [new Support(default, SupportType.Fixed), new Support(M(2), SupportType.Roller)],
        [.. new[] { 0.04 * 0.08, 0.03 * 0.06 }.Select((area, i) => (BeamLoad)new DistributedLoad(M(i), M(i + 1),
            ForcePerLength.FromNewtonsPerMeter(-7850 * area * 9.80665)))]);

    private static readonly Dictionary<string, Func<BeamModel>> MultiSegment = new()
    {
        ["fixed-fixed, three sections, ramp and boundary moment"] = FixedFixed,
        ["release with vertical and rotational spring"] = ReleaseAndSprings,
        ["decoupled sections"] = Decoupled,
        ["self-weight, oblique"] = () => SelfWeight(0.7),
        ["self-weight, upright"] = () => SelfWeight(0),
        ["force on a rigid support"] = () => new BeamModel(M(1), [Segment(0, 1, Bar, 0.6)],
            [new Support(default, SupportType.Pinned), new Support(M(1), SupportType.Pinned)],
            [new PointForce(M(1), Force.FromNewtons(-1000))])
    };

    public static TheoryData<string> MultiSegmentCases => new(MultiSegment.Keys);

    [Theory]
    [MemberData(nameof(MultiSegmentCases))]
    public void MultiSegmentStressIsCertifiedPerSegment(string name)
    {
        BeamModel beam = MultiSegment[name]();
        Solved solved = Solve(beam);
        Assert.False(solved.Result.IsUnloaded);
        CheckStraight(name, beam, solved);
    }

    [Fact]
    public void FastPathAndForcedCoupledPathSatisfyTheSameReference()
    {
        BeamModel beam = Decoupled();
        Solved scalar = Solve(beam), coupled = Solve(beam, forceGeneral: true);
        Assert.Equal((InstalledPath.ScalarFastPath, InstalledPath.Coupled), (scalar.Result.Path, coupled.Result.Path));
        CheckStraight("fast path", beam, scalar);
        CheckStraight("forced coupled", beam, coupled);
    }

    [Fact]
    public void PointMomentReversalSwapsTensionAndCompression()
    {
        static Solved With(double moment) => Solve(Cantilever(new AngleSectionGeometry(M(0.06), M(0.1), M(0.008), M(0)),
            0, new PointMoment(M(2), Moment.FromNewtonMeters(moment))));
        SegmentBendingStress plus = With(250).Stress[0], minus = With(-250).Stress[0];
        double scale = plus.MaximumTensileStress.Value;
        Assert.Equal(plus.MaximumTensileStress.Value, -minus.MinimumCompressiveStress.Value, scale * 1e-12);
        Assert.Equal(plus.MinimumCompressiveStress.Value, -minus.MaximumTensileStress.Value, scale * 1e-12);
    }

    [Fact]
    public void UnloadedBeamIsExactZeroOnEverySegment()
    {
        var beam = new BeamModel(M(3), FixedFixed().Segments, [new Support(default, SupportType.Fixed)], []);
        Solved solved = Solve(beam);
        Assert.True(solved.Result.IsUnloaded);
        for (int i = 0; i < solved.Stress.Length; i++)
        {
            SegmentBendingStress segment = solved.Stress[i];
            foreach (BendingStressExtremum e in new[] { segment.MaximumTensileStress, segment.MinimumCompressiveStress })
            {
                Assert.Equal((beam.Segments[i].Start.Meters, FieldSide.Right, 0), (e.Position, e.Side, e.Fiber.Element));
                Assert.Equal((0d, 0d, 0d, 0d), (e.Value, e.LowerBound, e.UpperBound, e.AbsoluteErrorBound));
            }
        }
        // No stress arithmetic that could refuse: an ambiguous arc is not even examined.
        var ambiguous = solved.Geometry.SetItem(0, solved.Geometry[0]! with
        {
            Outer = [new StressArc(new(1, 0), new(Math.BitIncrement(1d), 0), new(0, 0), new(1, 0), true)],
            InstallationOffsetRadians = 100
        });
        Assert.Equal(solved.Stress.Length, InstalledBendingStress.Find(solved.Result, ambiguous).Length);
    }

    [Fact]
    public void CancellingLineLoadsGiveACertificateOrAGateRefusal()
    {
        double large = Math.ScaleB(1, 55);
        BeamModel beam = Cantilever(Bar, 0.6,
            new DistributedLoad(M(0), M(2), ForcePerLength.FromNewtonsPerMeter(-large)),
            new DistributedLoad(M(0), M(2), ForcePerLength.FromNewtonsPerMeter(large)),
            new DistributedLoad(M(0), M(2), ForcePerLength.FromNewtonsPerMeter(-1), ForcePerLength.FromNewtonsPerMeter(1)));
        InstalledResult result = InstalledSolver.Solve(InstalledBeamModelAdapter.Adapt(beam));
        var geometry = InstalledBeamModelAdapter.AdaptStressGeometry(beam);
        try
        {
            var solved = new Solved(result, geometry, InstalledBendingStress.Find(result, geometry));
            CheckStraight("cancelling line loads", beam, solved);
        }
        catch (KernelFailureException failure)
        {
            Assert.Equal(KernelFailureCause.Gate, failure.Cause);
            TestContext.Current.TestOutputHelper?.WriteLine($"cancelling line loads: {failure.Message}");
        }
    }

    [Fact]
    public void TranslatedContourKeepsItsStress()
    {
        static Solved At(double y, double z) => Solve(Cantilever(
            Polygon((y, z), (y + 0.125, z), (y + 0.125, z + 0.25), (y, z + 0.25)), 0.37, TipForce));
        Solved near = At(0, 0), far = At(Math.ScaleB(1, 30), -Math.ScaleB(1, 31));
        double scale = near.Stress[0].MaximumTensileStress.Value;
        Assert.Equal(scale, far.Stress[0].MaximumTensileStress.Value, scale * 1e-12);
        Assert.Equal(near.Stress[0].MinimumCompressiveStress.Value, far.Stress[0].MinimumCompressiveStress.Value,
            scale * 1e-12);
    }

    // ---------------------------------------------------------------------------------------------------------------
    // The eight parametric families and slotted profiles, constant moment direction
    // ---------------------------------------------------------------------------------------------------------------

    private const double W = 0.125, H = 0.25, Web = 0.015625, Flange = 0.03125, Fillet = 0.0078125;

    /// <summary>A closed-form support in the stored coordinates of a family: its corners and an optional round part.</summary>
    private sealed record Hull((double Y, double Z)[] Corners, double Radius = 0);

    private static readonly Dictionary<string, (Func<IGeometricSectionDefinition> Section, Hull Hull)> Families = new()
    {
        ["rectangle"] = (() => new RectangleSectionGeometry(M(W), M(H)), new([(0, 0), (W, 0), (W, H), (0, H)])),
        ["solid circle"] = (() => new CircleSectionGeometry(M(W)), new([(W / 2, W / 2)], W / 2)),
        ["circular tube"] = (() => new CircularHollowSectionGeometry(M(W), M(Web)), new([(W / 2, W / 2)], W / 2)),
        ["rounded rectangular tube"] = (() => new RectangularHollowSectionGeometry(M(W), M(H), M(Web), M(Fillet)),
            new([(Fillet, Fillet), (W - Fillet, Fillet), (W - Fillet, H - Fillet), (Fillet, H - Fillet)], Fillet)),
        ["I"] = (() => new ISectionGeometry(M(H), M(W), M(Web), M(Flange), M(Fillet)),
            new([(0, 0), (W, 0), (W, H), (0, H)])),
        ["U"] = (() => new USectionGeometry(M(H), M(W), M(Web), M(Flange), M(Fillet)),
            new([(0, 0), (W, 0), (W, H), (0, H)])),
        ["T"] = (() => new TSectionGeometry(M(H), M(W), M(Web), M(Flange), M(Fillet)),
            new([((W - Web) / 2, 0), ((W + Web) / 2, 0), (W, H - Flange), (W, H), (0, H), (0, H - Flange)])),
        ["angle"] = (() => new AngleSectionGeometry(M(W), M(H), M(Web), M(Fillet)),
            new([(0, 0), (W, 0), (W, Web), (Web, H), (0, H)])),
        ["slotted profile 2 x 2"] = (() => new SlottedProfile(2, 2), SlottedHull(2, 2)),
        ["slotted profile 3 x 2"] = (() => new SlottedProfile(3, 2), SlottedHull(3, 2))
    };

    /// <summary>The slots lie inside the hull, so a slotted profile has the support of its rounded outer rectangle.</summary>
    private static Hull SlottedHull(int columns, int rows)
    {
        double r = SlottedProfile.CornerRadius, y = columns * SlottedProfile.Pitch - r, z = rows * SlottedProfile.Pitch - r;
        return new([(r, r), (y, r), (y, z), (r, z)], r);
    }

    public static TheoryData<string, double> FamilyCases
    {
        get
        {
            var data = new TheoryData<string, double>();
            foreach (string family in Families.Keys)
                foreach (double radians in new[] { 0, Math.PI / 2, 0.37 })
                    data.Add(family, radians);
            return data;
        }
    }

    [Theory]
    [MemberData(nameof(FamilyCases))]
    public void ParametricFamilyHasItsClosedFormStress(string family, double radians)
    {
        var (create, hull) = Families[family];
        BeamModel beam = Cantilever(create(), radians, TipForce);
        Solved solved = Solve(beam);
        InstalledResult result = solved.Result;
        InstalledSection stored = result.Input.Sections[0];
        var geometry = solved.Geometry[0]!;
        Section section = Section.Of(stored, geometry.InstallationQuarterTurns, geometry.InstallationOffsetRadians);
        var (cy, cz) = Centroid(solved.Geometry[0]!.Centroid);
        var corners = hull.Corners.Select(p => (Y: R(p.Y) - cy, Z: R(p.Z) - cz)).ToArray();
        Rational radius = R(hull.Radius);
        (Rational Low, Rational High) Support((Rational Y, Rational Z) g)
        {
            Rational corner = corners.Select(p => p.Y * g.Y + p.Z * g.Z).Aggregate(Max);
            var (low, high) = Root(g.Y * g.Y + g.Z * g.Z);
            return (corner + radius * low, corner + radius * high);
        }

        Rational Unit(Rational mz, Rational my)
        {
            var g = section.Gradient(mz, my);
            return Max(Support(g).Low, Support((-g.Y, -g.Z)).Low);
        }
        Rational tolerance = (Scale(result, CoupledComponent.Mz) * Unit(Rational.One, Rational.Zero) +
            Scale(result, CoupledComponent.My) * Unit(Rational.Zero, Rational.One)) / R(100_000_000);
        SegmentBendingStress stress = solved.Stress[0];
        CheckTolerance(stress.Tolerance, tolerance, family);

        CoupledOracleSolutionView view = CoupledOracleSolutionView.Of(InstalledTestCase.From(result.Input));
        var field = view.Solution.FieldAt(SolverExactNumber.From(0), leftLimit: false);
        Rational mz = Rational.From(field.M.Y), my = Rational.From(field.M.Z);
        var clamp = section.Gradient(mz, my);
        // The trigonometric error and the root brackets of this reference.
        Rational slack = section.Slack(Abs(mz) + Abs(my), R(1)) + Rational.PowerOfTwo(-200);
        foreach (var (sign, published) in new[] { (1, stress.MaximumTensileStress), (-1, stress.MinimumCompressiveStress) })
        {
            Assert.Equal((0d, FieldSide.Right), (published.Position, published.Side));
            var g = sign > 0 ? clamp : (-clamp.Y, -clamp.Z);
            var (low, high) = Support(g);
            StressFiber fibre = published.Fiber;
            Rational y = R(fibre.Point.Y), z = R(fibre.Point.Z);
            Rational witness = y * g.Item1 + z * g.Item2;
            if (fibre.IsRadial)
            {
                Rational dy = R(fibre.Direction.Y), dz = R(fibre.Direction.Z), v = dy * g.Item1 + dz * g.Item2;
                var root = Root(R(fibre.RadiusSquared) * v * v / (dy * dy + dz * dz));
                witness += v.Sign < 0 ? -root.High : root.Low;
            }
            CheckExtremum(published, sign, low, high, witness, tolerance, slack, $"{family} sign {sign}");
        }

        if (family is "rounded rectangular tube" or "solid circle" or "circular tube" && radians == 0.37)
            Assert.True(stress.MaximumTensileStress.Fiber.IsRadial, "an interior arc point is extreme");
        if (family == "angle")
            Assert.NotEqual(stress.MaximumTensileStress.Value, -stress.MinimumCompressiveStress.Value, 1e3);
        Record($"{family} {radians:R}", solved);
    }

    [Fact]
    public void HoleDoesNotChangeTheSupportOfTheOuterContour()
    {
        StressSectionGeometry Of(IGeometricSectionDefinition section) =>
            InstalledBeamModelAdapter.AdaptStressGeometry(Cantilever(section, 0, TipForce))[0]!;
        StressSectionGeometry circle = Of(new CircleSectionGeometry(M(W)));
        StressSectionGeometry hollow = Of(new CircularHollowSectionGeometry(M(W), M(Web)));
        Assert.Equal(circle.Outer, hollow.Outer);
        // About one centroid: the computed centroids of both sections may differ in their last bits.
        ContourSupport solid = new(circle), tube = new(hollow with { Centroid = circle.Centroid });
        foreach (ExactPoint g in new[] { new ExactPoint(CandidateFraction.From(3), CandidateFraction.From(4)),
                     new ExactPoint(CandidateFraction.From(-1), CandidateFraction.From(0.25)) })
            Assert.Equal(0, CandidateFraction.Compare(solid.Upper(g), tube.Upper(g)));
    }

    [Fact]
    public void ReversedRoundedContourKeepsItsStress()
    {
        var tube = new RectangularHollowSectionGeometry(M(W), M(H), M(Web), M(Fillet));
        Solved forwards = Solve(Cantilever(tube, 0.37, TipForce));
        Solved backwards = Solve(Cantilever(new Contoured(tube.Geometry.OuterContour.Reversed()), 0.37, TipForce));
        Solved solid = Solve(Cantilever(new Contoured(tube.Geometry.OuterContour), 0.37, TipForce));
        double scale = solid.Stress[0].MaximumTensileStress.Value;
        Assert.Equal(scale, backwards.Stress[0].MaximumTensileStress.Value, scale * 1e-12);
        Assert.True(forwards.Stress[0].MaximumTensileStress.Value > scale);
    }

    [Fact]
    public void ShallowArcCapOfAnAcceptedSectionCarriesTheExtreme()
    {
        // A strip closed on the right by the arc about (-1, 0) through (0, +-2^-6); a quarter turn bends it about the cap.
        double half = Math.ScaleB(1, -6);
        var section = new Contoured(new(
        [
            new SectionLine(SectionPoint.FromMeters(-0.015625, -half), SectionPoint.FromMeters(0, -half)),
            new SectionArc(SectionPoint.FromMeters(-1, 0), SectionPoint.FromMeters(0, -half),
                SectionPoint.FromMeters(0, half), ArcDirection.Counterclockwise),
            new SectionLine(SectionPoint.FromMeters(0, half), SectionPoint.FromMeters(-0.015625, half)),
            new SectionLine(SectionPoint.FromMeters(-0.015625, half), SectionPoint.FromMeters(-0.015625, -half))
        ]));
        Solved solved = Solve(Cantilever(section, Math.PI / 2, TipForce));
        BendingStressExtremum extreme = solved.Stress[0].MaximumTensileStress.Fiber.IsRadial
            ? solved.Stress[0].MaximumTensileStress : solved.Stress[0].MinimumCompressiveStress;
        Assert.True(extreme.Fiber.IsRadial);
        // The apex lies sqrt(1 + 2^-12) - 1 right of the end points; the lever arm refers to the computed centroid.
        var (cy, _) = Centroid(solved.Geometry[0]!.Centroid);
        var root = Root(R(1) + Rational.PowerOfTwo(-12));
        double lever = (root.Low - R(1) - cy).ToDouble();
        InstalledSection stored = solved.Result.Input.Sections[0];
        Section reference = Section.Of(stored, 1, 0);
        var field = solved.Result.EvaluateAt(0, FieldSide.Right);
        var g = reference.Gradient(R(field[CoupledComponent.Mz].Value), R(field[CoupledComponent.My].Value));
        double expected = lever * g.Y.ToDouble();
        Assert.Equal(expected, extreme.Value, Math.Abs(expected) * 1e-9);
    }

    [Theory]
    [InlineData("rectangle")]
    [InlineData("rounded tube")]
    [InlineData("multi-segment")]
    public void SearchCostIsRecorded(string id)
    {
        BeamModel beam = id switch
        {
            "rectangle" => SolverCoupledAcceptanceTests.Principal.First().Value.Beam(),
            "rounded tube" => Cantilever(new RectangularHollowSectionGeometry(M(W), M(H), M(Web), M(Fillet)), 0.37, TipForce),
            _ => FixedFixed()
        };
        Solved solved = Solve(beam);
        long allocated = GC.GetAllocatedBytesForCurrentThread();
        var watch = Stopwatch.StartNew();
        var again = InstalledBendingStress.Find(solved.Result, solved.Geometry);
        watch.Stop();
        allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;
        Assert.Equal(solved.Stress.Select(s => (s.MaximumTensileStress.Value, s.MaximumTensileStress.Position)),
            again.Select(s => (s.MaximumTensileStress.Value, s.MaximumTensileStress.Position)));
        TestContext.Current.TestOutputHelper?.WriteLine(
            $"{id}: splits {again.Sum(s => s.MaximumSplits + s.MinimumSplits)}, {watch.Elapsed.TotalMilliseconds:F1} ms, " +
            $"{allocated / 1024.0 / 1024.0:F2} MiB");
    }

    [Fact]
    public void ExhaustedBudgetOnAnActualBeamIsARefusal()
    {
        // The interior maximum of the uniformly loaded span needs subdivision.
        Solved solved = Solve(SolverCoupledAcceptanceTests.Principal.Last().Value.Beam());
        Assert.Contains(solved.Stress, s => s.MaximumSplits + s.MinimumSplits > 0);
        var failure = Assert.Throws<KernelFailureException>(() =>
            InstalledBendingStress.Find(solved.Result, solved.Geometry, 0));
        Assert.Equal(KernelFailureCause.Gate, failure.Cause);
        Assert.StartsWith("Segment ", failure.Message);
    }
}
