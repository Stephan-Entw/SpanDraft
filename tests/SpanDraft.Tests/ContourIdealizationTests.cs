using SpanDraft.Core.Beams;
using SpanDraft.Core.Loads;
using SpanDraft.Core.Materials;
using SpanDraft.Core.Sections;
using SpanDraft.Core.Sections.Geometry;
using SpanDraft.Core.Sections.Parametric;
using SpanDraft.Core.Supports;
using SpanDraft.Core.Units;
using SpanDraft.Desktop.Sections;
using SpanDraft.Engineering;
using SpanDraft.Solver;
using Xunit;
using static SpanDraft.Tests.ParametricSectionTestSupport;
using static SpanDraft.Tests.SectionGeometryTestSupport;

namespace SpanDraft.Tests;

/// <summary>
/// docs/DOMAIN.md#idealization-of-contour-sections: a contour is isotropic or decoupled when it misses that state by at
/// most 1e-8, judged in its installed position. Polygon sums are the independent reference for the unchanged geometry.
/// </summary>
public sealed class ContourIdealizationTests
{
    private const double Limit = 1e-8, Degree = Math.PI / 180, Modulus = 210e9;

    private static readonly Material Steel = new("Steel", Pressure.FromPascals(Modulus), Pressure.FromMegapascals(235),
        MaterialStrengthType.Re);

    private static (double Y, double Z)[] Box(double width, double height) => [(0, 0), (width, 0), (width, height), (0, height)];

    private static (double Y, double Z)[] Shape(string name) => name switch
    {
        "rectangle" => Box(.06, .04),
        "thin sheet" => Box(.06, .00005),
        "square" => Box(.05, .05),
        "isotropic within the limit" => Box(.05, .05 * (1 + .9e-8)),
        "nearly isotropic" => Box(.05, .05 * (1 + 1e-6)),
        "channel" => [(0, 0), (.05, 0), (.05, .005), (.005, .005), (.005, .075), (.05, .075), (.05, .08), (0, .08)],
        "tee" => [(0, .07), (.028, .07), (.028, 0), (.032, 0), (.032, .07), (.06, .07), (.06, .076), (0, .076)],
        "angle" => [(0, 0), (.08, 0), (.08, .006), (.006, .006), (.006, .05), (0, .05)],
        "equal angle" => [(0, 0), (.06, 0), (.06, .006), (.006, .006), (.006, .06), (0, .06)],
        "zed" => [(0, 0), (.04, 0), (.04, .045), (.075, .045), (.075, .05), (.035, .05), (.035, .005), (0, .005)],
        _ => throw new ArgumentOutOfRangeException(nameof(name)),
    };

    private static ContourSectionDefinition Drawn((double Y, double Z)[] points, double degrees)
    {
        int quarters = degrees % 90 == 0 ? (int)(degrees / 90) & 3 : -1;
        return new(new SectionGeometry(Polygon([.. points.Select(p => quarters switch
        {
            0 => P(p.Y, p.Z), 1 => P(-p.Z, p.Y), 2 => P(-p.Y, -p.Z), 3 => P(p.Z, -p.Y),
            _ => Rotate(P(p.Y, p.Z), degrees * Degree),
        })])));
    }

    private static SectionInstallation Turn(double degrees) => degrees % 90 == 0
        ? SectionInstallation.Zero.AddQuarterTurns((int)(degrees / 90) & 3) : SectionInstallation.FromRadians(degrees * Degree);

    /// <summary>Centroidal moments of a polygon by the shoelace sums, without any production geometry.</summary>
    private static (double Iy, double Iz, double Iyz) Sums((double Y, double Z)[] points)
    {
        double a = 0, qy = 0, qz = 0, jy = 0, jz = 0, jyz = 0;
        for (int i = 0; i < points.Length; i++)
        {
            var (y, z) = points[i];
            var (v, w) = points[(i + 1) % points.Length];
            double cross = y * w - v * z;
            a += cross / 2; qy += cross * (y + v) / 6; qz += cross * (z + w) / 6;
            jy += cross * (z * z + z * w + w * w) / 12; jz += cross * (y * y + y * v + v * v) / 12;
            jyz += cross * (2 * y * z + y * w + v * z + 2 * v * w) / 24;
        }
        return (jy - qz * qz / a, jz - qy * qy / a, jyz - qy * qz / a);
    }

    /// <summary>Tip displacement and stress extremes of a cantilever.</summary>
    private static (double Y, double Z, double Tension, double Compression) Cantilever(IGeometricSectionDefinition section, SectionInstallation installation)
    {
        var solution = new EulerBernoulliBeamSolver().Solve(new BeamModel(M(1), [Segment(0, 1, section, installation)],
            [new Support(M(0), SupportType.Fixed)], [new PointForce(M(1), Force.FromNewtons(-1000))]));
        var stress = BeamEngineeringAnalysis.Analyze(solution).GoverningSegment.InstalledStress!;
        return (solution.Nodes[^1].DisplacementY?.Meters ?? 0, solution.Nodes[^1].DisplacementZ!.Value.Meters,
            stress.MaximumTensileStress.Value.Pascals, stress.MinimumCompressiveStress.Value.Pascals);
    }

    private static BeamSegment Segment(double start, double end, IGeometricSectionDefinition section, SectionInstallation installation) =>
        new(M(start), M(end), Steel, section, new SegmentBending.InstalledGeometry(installation));

    private static readonly SectionDescription Manual = new(new ManualSectionDefinition(Area.FromSquareMeters(.003),
        new ManualSectionAxis(SectionAxisDesignation.Y, SecondMomentOfArea.FromMetersToTheFourth(4e-7),
            SectionModulus.FromCubicMeters(1e-5))), new SegmentBending.PlanarAxis(SectionAxisDesignation.Y));

    private static bool FitsManual(IGeometricSectionDefinition section, SectionInstallation installation) =>
        BendingCompatibility.Evaluate(BeamMechanics.GlobalBending,
            [Manual, new(section, new SegmentBending.InstalledGeometry(installation))]).IsValid;

    private static void Near(double expected, double actual, double tolerance, string context) =>
        Assert.True(Math.Abs(expected - actual) <= tolerance, $"{context}: expected {expected:R}, actual {actual:R}, tolerance {tolerance:R}");

    [Theory]
    [InlineData("rectangle")]
    [InlineData("thin sheet")]
    [InlineData("square")]
    [InlineData("isotropic within the limit")]
    [InlineData("nearly isotropic")]
    [InlineData("channel")]
    [InlineData("tee")]
    [InlineData("angle")]
    [InlineData("equal angle")]
    [InlineData("zed")]
    public void APositionHasOneResultHoweverDrawingAndInstallationShareItsAngle(string name)
    {
        var points = Shape(name);
        foreach (double total in new[] { 0, 1e-7, -1e-7, 1e-6, .2, 45, 90, 180 })
        {
            var upright = Drawn(points, 0);
            var expected = InstalledSectionTensor.For(upright, Turn(total));
            var reference = Cantilever(upright, Turn(total));
            double size = Math.Sqrt(reference.Y * reference.Y + reference.Z * reference.Z), scale = expected.I1.MetersToTheFourth;
            foreach (double drawn in new[] { 2e-7, -2e-7, 1e-5, .2, 30, -45, 90, 180 })
            {
                string context = $"{name} at {total} degrees, {drawn} of them drawn";
                var section = Drawn(points, drawn);
                var actual = InstalledSectionTensor.For(section, Turn(total - drawn));
                Assert.True(expected.IsDecoupled == actual.IsDecoupled, context);
                Near(expected.Projection.Iy.MetersToTheFourth, actual.Projection.Iy.MetersToTheFourth, scale * 1e-12, context);
                Near(expected.Projection.Iz.MetersToTheFourth, actual.Projection.Iz.MetersToTheFourth, scale * 1e-12, context);
                Near(expected.Projection.Iyz.MetersToTheFourth, actual.Projection.Iyz.MetersToTheFourth, scale * 1e-12, context);
                // The thin sheet amplifies the rounding of the drawn coordinates by its ratio of moments, 1.4e6.
                double tolerance = name == "thin sheet" ? 1e-8 : 1e-11;
                var result = Cantilever(section, Turn(total - drawn));
                Near(reference.Y, result.Y, size * tolerance, context);
                Near(reference.Z, result.Z, size * tolerance, context);
                Near(reference.Tension, result.Tension, reference.Tension * tolerance, context);
                Near(reference.Compression, result.Compression, reference.Tension * tolerance * 2, context);
            }
        }
    }

    [Theory]
    [InlineData(.999, true)]
    [InlineData(1.001, false)]
    public void IsotropyIsDecidedFromThePrincipalMomentsInAnyDrawnPosition(double share, bool isotropic)
    {
        // (h^2 - b^2) / (h^2 + b^2) is the anisotropy of a rectangle.
        double anisotropy = share * Limit, height = .05 * Math.Sqrt((1 + anisotropy) / (1 - anisotropy));
        var (iy, iz, _) = Sums(Box(.05, height));
        foreach (double drawn in new[] { 0, 10, 45, -60.0, 90 })
        {
            var section = Drawn(Box(.05, height), drawn);
            var tensor = InstalledSectionTensor.For(section, Turn(17));
            Assert.Equal(isotropic, tensor.I1 == tensor.I2);
            Assert.Equal(!isotropic, InstallationSelection.RequiresDiscrete(true, section));
            // The larger moment lies along the diagonal here, where the coupling is largest.
            Assert.Equal(isotropic, FitsManual(section, Turn(45 - drawn)));
            if (!isotropic) continue;
            Near((iy + iz) / 2, tensor.I1.MetersToTheFourth, iy * 1e-14, "mean moment");
            Assert.Equal([SectionAxisDesignation.Y, SectionAxisDesignation.Z], section.Axes.Select(a => a.AxisDesignation));
            Assert.Equal(section.Axes[0].SecondMomentOfArea, section.Axes[1].SecondMomentOfArea);
            foreach (double angle in new[] { 0, 12.5, 45, 79.57, 90, -133 })
            {
                Assert.True(FitsManual(section, Turn(angle)));
                Assert.Equal(Turn(angle), InstallationSelection.Initial(section, hasManual: true, Turn(angle)));
            }
        }
    }

    [Theory]
    [InlineData("rectangle", .999, true)]
    [InlineData("rectangle", 1.001, false)]
    [InlineData("channel", .999, true)]
    [InlineData("channel", 1.001, false)]
    public void CouplingIsDecidedInTheInstalledPosition(string name, double share, bool decoupled)
    {
        var points = Shape(name);
        var (iy, iz, _) = Sums(points);
        double angle = share * Limit * Math.Min(iy, iz) / Math.Abs(iy - iz) / Degree;
        foreach (double sign in new[] { 1, -1 })
        foreach (double quarter in new[] { 0, 90, 180, 270 })
        {
            Assert.Equal(decoupled, InstalledSectionTensor.For(Drawn(points, 0), Turn(quarter).Plus(sign * angle)).IsDecoupled);
            // Drawn at that angle, the offered axes state the same decision.
            var drawn = Drawn(points, sign * angle);
            Assert.Equal(decoupled, InstalledSectionTensor.For(drawn, Turn(quarter)).IsDecoupled);
            Assert.Equal(decoupled ? SectionAxisDesignation.Y : SectionAxisDesignation.U, drawn.Axes[0].AxisDesignation);
        }
    }

    [Fact]
    public void ANeglectedCouplingKeepsTheDrawnOrientationForLaterTurns()
    {
        const double residue = 2e-7;
        var section = Drawn(Shape("rectangle"), residue);
        Assert.True(InstalledSectionTensor.For(section, SectionInstallation.Zero).IsDecoupled);
        Assert.Equal([SectionAxisDesignation.Y, SectionAxisDesignation.Z], section.Axes.Select(a => a.AxisDesignation));
        // The contour, its product moment and its principal axes are not straightened.
        var (iy, iz, _) = Sums(Shape("rectangle"));
        double product = (iz - iy) * residue * Degree;
        Assert.Equal(product, section.GeometryProperties.Iyz.MetersToTheFourth, product * 1e-6);
        Assert.Equal(residue * Degree, Math.IEEERemainder(section.GeometryProperties.PrincipalAxisAngleRadians, Math.PI / 2), 1e-14);

        // Turned back exactly, turned back twice, and turned on to a real coupling.
        Assert.True(FitsManual(section, Turn(-residue)));
        Assert.False(FitsManual(section, Turn(-4 * residue)));
        var turned = InstalledSectionTensor.For(section, Turn(.2)).Projection.Iyz.MetersToTheFourth;
        Assert.Equal((iz - iy) / 2 * Math.Sin(2 * (.2 + residue) * Degree), turned, iz * 1e-14);
    }

    [Theory]
    [InlineData("rectangle", 90)] // about the stiff axis, where the neglected lateral share is largest
    [InlineData("nearly square", 45)]
    public void TheIdealizationMovesResultsByNoMoreThanItsLimit(string name, double position)
    {
        // The parametric rectangle is never idealized, so it is the unchanged model of the same shape.
        bool rectangle = name == "rectangle";
        double width = rectangle ? .06 : .05, height = rectangle ? .04 : .05 * (1 + .999e-8);
        var (iy, iz, _) = Sums(Box(width, height));
        double offset = rectangle ? .999 * Limit * iy / (iz - iy) / Degree : 0;
        var exact = new RectangleSectionGeometry(M(width), M(height));
        var section = new ContourSectionDefinition(exact.Geometry);
        var installation = Turn(position).Plus(offset);
        Assert.False(InstalledSectionTensor.For(exact, installation).IsDecoupled);
        Assert.True(InstalledSectionTensor.For(section, installation).IsDecoupled);

        var expected = Cantilever(exact, installation);
        var actual = Cantilever(section, installation);
        double size = Math.Sqrt(expected.Y * expected.Y + expected.Z * expected.Z);
        double moved = Math.Sqrt(Math.Pow(actual.Y - expected.Y, 2) + Math.Pow(actual.Z - expected.Z, 2)) / size;
        // Proven for the curvature, sqrt(2) times the limit; the lower end shows that the case reaches the limit.
        Assert.InRange(moved, .5 * Limit, Math.Sqrt(2) * Limit * 1.001);
        Assert.InRange(Math.Abs(actual.Tension / expected.Tension - 1), 0, 2 * Limit);
        Assert.InRange(Math.Abs(actual.Compression / expected.Compression - 1), 0, 2 * Limit);

        // Statically indeterminate next to a coupled angle.
        var angle = new AngleSectionGeometry(M(.08), M(.05), M(.006), M(.008));
        double Middle(IGeometricSectionDefinition first)
        {
            var solution = new EulerBernoulliBeamSolver().Solve(new BeamModel(M(4),
                [Segment(0, 1.3, first, installation), Segment(1.3, 4, angle, Turn(20))],
                [new Support(M(0), SupportType.Fixed), new Support(M(4), SupportType.Fixed)], [new PointForce(M(2.2), Force.FromNewtons(-1000))]));
            return solution.Extrema.MinimumTransverseDisplacement.Value.Meters;
        }
        Assert.InRange(Math.Abs(Middle(section) / Middle(exact) - 1), 0, Math.Sqrt(2) * Limit);
    }

    [Fact]
    public void AnIsotropicSectionIsAsStiffInEveryPositionAndStressedAtItsActualFibres()
    {
        const double side = .05, height = side * (1 + 1e-9);
        double moment = side * side * side * side / 12;
        foreach (double drawn in new[] { 0, 30.0 })
        foreach (double installed in new[] { 0, 12.5, 45, 90 })
        {
            var result = Cantilever(Drawn(Box(side, height), drawn), Turn(installed));
            var (sine, cosine) = Math.SinCos((drawn + installed) * Degree);
            double fibre = side / 2 * (Math.Abs(sine) + Math.Abs(cosine)), stress = 1000 * fibre / moment;
            Assert.Equal(0, result.Y);
            Assert.Equal(-1000 / (3 * Modulus * moment), result.Z, 1000 / (3 * Modulus * moment) * 1e-8);
            Assert.Equal(stress, result.Tension, stress * 1e-8);
            Assert.Equal(-stress, result.Compression, stress * 1e-8);
        }
    }

    [Fact]
    public void ParametricSectionsAreNeverIdealized()
    {
        // Their dimensions are exact, so the smallest installed angle is meant.
        var rectangle = new RectangleSectionGeometry(M(.06), M(.04));
        Assert.False(FitsManual(rectangle, Turn(2e-7)));
        Assert.True(FitsManual(new ContourSectionDefinition(rectangle.Geometry), Turn(2e-7)));
        var nearlySquare = new RectangleSectionGeometry(M(.05), M(.05 * (1 + 1e-9)));
        Assert.False(FitsManual(nearlySquare, Turn(45)));
        Assert.NotEqual(nearlySquare.Axes[0].SecondMomentOfArea, nearlySquare.Axes[1].SecondMomentOfArea);
    }
}

file static class InstallationExtensions
{
    /// <summary>A small angle on top of an exact quarter turn or of another angle.</summary>
    internal static SectionInstallation Plus(this SectionInstallation installation, double degrees) =>
        SectionInstallation.FromParts(installation.QuarterTurns, installation.OffsetRadians + degrees * Math.PI / 180);
}
