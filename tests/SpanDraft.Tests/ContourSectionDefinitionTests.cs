using SpanDraft.Core.Beams;
using SpanDraft.Core.Loads;
using SpanDraft.Core.Materials;
using SpanDraft.Core.Sections;
using SpanDraft.Core.Sections.Geometry;
using SpanDraft.Core.Sections.Parametric;
using SpanDraft.Core.Supports;
using SpanDraft.Core.Units;
using SpanDraft.Engineering;
using SpanDraft.Solver;
using Xunit;
using static SpanDraft.Tests.ParametricSectionTestSupport;
using static SpanDraft.Tests.SectionGeometryTestSupport;

namespace SpanDraft.Tests;

/// <summary>
/// docs/DOMAIN.md#cross-section-definitions-and-axis-selection: a contour gives the results of the equal parametric
/// section, drawn or installed at any angle. Elementary area integrals and the cantilever formulas are the reference,
/// because both definitions share the geometry kernel.
/// </summary>
public sealed class ContourSectionDefinitionTests
{
    private const double FreeAngle = 0.3;
    private const double Length = 1.5, Force = -1000, Modulus = 210e9;

    private static readonly Material Steel = new("Steel", Pressure.FromPascals(Modulus), Pressure.FromMegapascals(235),
        MaterialStrengthType.Re);

    // A shape with its elementary integrals and the arcs or points that can carry an extreme fibre.
    private sealed record Shape(IGeometricSectionDefinition Parametric, Integrals Integrals, (double Y, double Z)[] Points,
        double Radius = 0);

    private static Shape Named(string name)
    {
        switch (name)
        {
            case "rectangle":
                return new(new RectangleSectionGeometry(M(.06), M(.04)), Reference(0, .06, .04),
                    [(0, 0), (.06, 0), (.06, .04), (0, .04)]);
            case "angle":
                return new(new AngleSectionGeometry(M(.08), M(.05), M(.006), M(.008)), Reference(7, .08, .05, .006, r: .008),
                    [(0, 0), (.08, 0), (.08, .006), (.006, .05), (0, .05)]);
            case "rounded tube":
                const double b = .1, h = .06, r = .006;
                return new(new RectangularHollowSectionGeometry(M(b), M(h), M(.004), M(r)), Reference(1, b, h, .004, r: r),
                    [(r, r), (b - r, r), (b - r, h - r), (r, h - r)], r);
            default:
                throw new ArgumentOutOfRangeException(nameof(name));
        }
    }

    private static SectionPoint Turned(SectionPoint point, double angle) =>
        angle == Math.PI / 2 ? P(-point.Z.Meters, point.Y.Meters) : angle == 0 ? point : Rotate(point, angle);

    /// <summary>The independent centroidal tensor and support of a shape turned by an angle.</summary>
    private sealed class Expected
    {
        private readonly Shape shape;
        private readonly double cy, cz, sine, cosine;

        internal Expected(Shape shape, double angle)
        {
            this.shape = shape;
            var i = shape.Integrals;
            (cy, cz) = (i.Qy / i.A, i.Qz / i.A);
            (sine, cosine) = angle == Math.PI / 2 ? (1, 0) : Math.SinCos(angle);
            double y = i.Jy - i.A * cz * cz, z = i.Jz - i.A * cy * cy, yz = i.Jyz - i.A * cy * cz;
            Iy = sine * sine * z + 2 * sine * cosine * yz + cosine * cosine * y;
            Iz = cosine * cosine * z - 2 * sine * cosine * yz + sine * sine * y;
            Iyz = sine * cosine * (z - y) + (cosine * cosine - sine * sine) * yz;
        }

        internal double Iy { get; }
        internal double Iz { get; }
        internal double Iyz { get; }
        internal (double Y, double Z) Centroid => (cosine * cy - sine * cz, sine * cy + cosine * cz);

        /// <summary>The largest value of a Y + b Z over the material.</summary>
        internal double Support(double a, double b) => shape.Points.Max(p =>
        {
            double y = cosine * (p.Y - cy) - sine * (p.Z - cz), z = sine * (p.Y - cy) + cosine * (p.Z - cz);
            return a * y + b * z;
        }) + shape.Radius * Math.Sqrt(a * a + b * b);
    }

    public static TheoryData<string, double> ShapesAndAngles()
    {
        var data = new TheoryData<string, double>();
        foreach (string shape in new[] { "rectangle", "angle", "rounded tube" })
        foreach (double angle in new[] { 0, Math.PI / 2, FreeAngle })
            data.Add(shape, angle);
        return data;
    }

    [Theory]
    [MemberData(nameof(ShapesAndAngles))]
    public void DrawnContourHasTheElementaryPropertiesAndDirectedModuli(string name, double angle)
    {
        var shape = Named(name);
        var expected = new Expected(shape, angle);
        var section = new ContourSectionDefinition(Transform(shape.Parametric.Geometry, p => Turned(p, angle)));
        var actual = section.GeometryProperties;
        double scale = Math.Max(expected.Iy, expected.Iz);
        Close(shape.Integrals.A, section.Area.SquareMeters);
        Close(expected.Centroid.Y, actual.Centroid.Y.Meters, .1);
        Close(expected.Centroid.Z, actual.Centroid.Z.Meters, .1);
        Close(expected.Iy, actual.Iy.MetersToTheFourth, scale);
        Close(expected.Iz, actual.Iz.MetersToTheFourth, scale);
        Close(expected.Iyz, actual.Iyz.MetersToTheFourth, scale);

        bool coupled = name == "angle" || angle == FreeAngle;
        Assert.Equal(coupled ? [SectionAxisDesignation.U, SectionAxisDesignation.V]
            : new[] { SectionAxisDesignation.Y, SectionAxisDesignation.Z }, section.Axes.Select(a => a.AxisDesignation));
        double axis = coupled ? Math.Atan2(-2 * expected.Iyz, expected.Iy - expected.Iz) / 2 : 0;
        if (coupled)
            Close(axis, actual.PrincipalAxisAngleRadians, 1);
        var (s, c) = Math.SinCos(axis);
        Check(section.Axes[0], -s, c);
        Check(section.Axes[1], c, s);

        // The second moment about an axis is that of the distances along its normal.
        void Check(SectionAxisProperties axisProperties, double y, double z)
        {
            double moment = y * y * expected.Iz + 2 * y * z * expected.Iyz + z * z * expected.Iy;
            Close(moment, axisProperties.SecondMomentOfArea.MetersToTheFourth, scale);
            Close(moment / expected.Support(y, z), axisProperties.PositiveSectionModulus.CubicMeters, scale / .01);
            Close(moment / expected.Support(-y, -z), axisProperties.NegativeSectionModulus.CubicMeters, scale / .01);
        }
    }

    private static BeamSegment Segment(double start, double end, IGeometricSectionDefinition section, double installation) =>
        new(M(start), M(end), Steel, section, new SegmentBending.InstalledGeometry(SectionInstallation.FromRadians(installation)));

    private static void CheckCantilever(Expected expected, IGeometricSectionDefinition section, double installation,
        double tolerance = 1e-12)
    {
        var solution = new EulerBernoulliBeamSolver().Solve(new BeamModel(M(Length), [Segment(0, Length, section, installation)],
            [new Support(M(0), SupportType.Fixed)], [new PointForce(M(Length), Core.Units.Force.FromNewtons(Force))]));
        double determinant = expected.Iy * expected.Iz - expected.Iyz * expected.Iyz;
        double deflection = Force * Length * Length * Length / (3 * Modulus * determinant);
        double y = -deflection * expected.Iyz, z = deflection * expected.Iz, size = Math.Sqrt(y * y + z * z);
        Assert.Equal(y, solution.Nodes[^1].DisplacementY!.Value.Meters, size * tolerance);
        Assert.Equal(z, solution.Nodes[^1].DisplacementZ!.Value.Meters, size * tolerance);

        // sigma = -[Y Z] J^-1 [0 M] at the fixed end.
        double moment = Force * Length / determinant;
        double a = moment * expected.Iyz, b = -moment * expected.Iz;
        var stress = BeamEngineeringAnalysis.Analyze(solution).GoverningSegment.InstalledStress!;
        double tension = expected.Support(a, b), compression = -expected.Support(-a, -b);
        Assert.Equal(tension, stress.MaximumTensileStress.Value.Pascals, tension * tolerance);
        Assert.Equal(compression, stress.MinimumCompressiveStress.Value.Pascals, -compression * tolerance);
    }

    [Theory]
    [MemberData(nameof(ShapesAndAngles))]
    public void DrawnAndInstalledAnglesGiveTheAnalyticalCantilever(string name, double angle)
    {
        var shape = Named(name);
        var expected = new Expected(shape, angle);
        CheckCantilever(expected, shape.Parametric, angle);
        CheckCantilever(expected, new ContourSectionDefinition(shape.Parametric.Geometry), angle);
        CheckCantilever(expected, new ContourSectionDefinition(Transform(shape.Parametric.Geometry, p => Turned(p, angle))), 0);
    }

    [Fact]
    public void ReversedArcsAndFarDrawingOriginsKeepTheStresses()
    {
        var shape = Named("rounded tube");
        var expected = new Expected(shape, FreeAngle);
        var drawn = Transform(shape.Parametric.Geometry, p => Turned(p, FreeAngle));
        CheckCantilever(expected, new ContourSectionDefinition(new SectionGeometry(
            drawn.OuterContour.Reversed(), drawn.Holes.Select(hole => hole.Reversed()))), 0);
        // Half a metre from the origin the coordinates still resolve the section to about 1e-15 of its size.
        CheckCantilever(expected, new ContourSectionDefinition(Transform(drawn, p => P(p.Y.Meters + .5, p.Z.Meters - .25))), 0);
    }

    [Fact]
    public void SmallDrawnRotationStaysCoupledWithoutAnyImportMetadata()
    {
        // Inverts the former rule that a stated import deviation of 0.01 mm hides this coupling. No deviation can reach
        // the definition: the geometry is its only input.
        double angle = .2 * Math.PI / 180;
        var section = new ContourSectionDefinition(Transform(Named("rectangle").Parametric.Geometry, p => Rotate(p, angle)));
        Assert.Equal([SectionAxisDesignation.U, SectionAxisDesignation.V], section.Axes.Select(a => a.AxisDesignation));
        Assert.False(InstalledSectionTensor.For(section, SectionInstallation.Zero).IsDecoupled);
        CheckCantilever(new Expected(Named("rectangle"), angle), section, 0);
        var constructor = Assert.Single(typeof(ContourSectionDefinition).GetConstructors());
        Assert.Equal(typeof(SectionGeometry), Assert.Single(constructor.GetParameters()).ParameterType);
    }

    [Theory]
    [InlineData(0, 1e-12)]
    [InlineData(1e-13, 1e-12)]
    [InlineData(1e-10, 1e-10)] // idealized as isotropic, which moves the results by about half the excess
    [InlineData(1e-6, 1e-12)] // coupled
    public void NearlyEqualPrincipalMomentsAreComparedByTensorAndResults(double excess, double tolerance)
    {
        double height = .05 * (1 + excess);
        var shape = new Shape(new RectangleSectionGeometry(M(.05), M(height)), Reference(0, .05, height),
            [(0, 0), (.05, 0), (.05, height), (0, height)]);
        // No principal direction is asserted: rounding alone may turn it here.
        var section = new ContourSectionDefinition(Transform(shape.Parametric.Geometry, p => Rotate(p, FreeAngle)));
        var expected = new Expected(shape, FreeAngle);
        Close(expected.Iy, section.GeometryProperties.Iy.MetersToTheFourth);
        Close(expected.Iz, section.GeometryProperties.Iz.MetersToTheFourth);
        Close(expected.Iyz, section.GeometryProperties.Iyz.MetersToTheFourth, expected.Iy);
        CheckCantilever(expected, section, 0, tolerance);
        CheckCantilever(expected, shape.Parametric, FreeAngle);
    }

    public static TheoryData<string, double> SpecialContours()
    {
        var data = new TheoryData<string, double>();
        foreach (string name in new[] { "eccentric hole", "thin wall", "almost symmetric" })
        foreach (double offset in new[] { 0, 1024.0 })
            data.Add(name, offset);
        return data;
    }

    [Theory]
    [MemberData(nameof(SpecialContours))]
    public void SpecialContoursMatchTheElementaryIntegralsAtAnyOrigin(string name, double offset)
    {
        // Dyadic dimensions, so that the offset adds no rounding and the budget covers the kernel alone.
        const double u = 1.0 / 1024;
        Integrals integrals;
        SectionGeometry geometry;
        switch (name)
        {
            case "eccentric hole":
                double r = 9 * u, area = Math.PI * r * r;
                integrals = Rect(60 * u, 40 * u) - new Integrals(area, 0, 0, area * r * r / 4, area * r * r / 4, 0).Place(41 * u, 13 * u);
                geometry = new(Rectangle(60 * u, 40 * u, offset, -offset), [Circle(r, offset + 41 * u, 13 * u - offset)]);
                break;
            case "thin wall":
                double t = u / 8;
                integrals = Rect(80 * u, 50 * u) - Rect(80 * u - 2 * t, 50 * u - 2 * t, t, t);
                geometry = new(Rectangle(80 * u, 50 * u, offset, -offset),
                    [Rectangle(80 * u - 2 * t, 50 * u - 2 * t, offset + t, t - offset)]);
                break;
            default:
                // A channel whose flanges differ by one micrometre-sized step.
                double step = u / 1024;
                integrals = Rect(5 * u, 80 * u) + Rect(35 * u, 5 * u, 5 * u) + Rect(35 * u + step, 5 * u, 5 * u, 75 * u);
                geometry = new(Transform(Polygon(P(0, 0), P(40 * u, 0), P(40 * u, 5 * u), P(5 * u, 5 * u), P(5 * u, 75 * u),
                    P(40 * u + step, 75 * u), P(40 * u + step, 80 * u), P(0, 80 * u)), p => P(p.Y.Meters + offset, p.Z.Meters - offset)));
                break;
        }
        var section = new ContourSectionDefinition(geometry);
        var actual = section.GeometryProperties;
        double cy = integrals.Qy / integrals.A, cz = integrals.Qz / integrals.A;
        double scale = Math.Max(integrals.Jy, integrals.Jz);
        Close(integrals.A, actual.Area.SquareMeters);
        Close(cy + offset, actual.Centroid.Y.Meters);
        Close(cz - offset, actual.Centroid.Z.Meters);
        Close(integrals.Jy - integrals.A * cz * cz, actual.Iy.MetersToTheFourth, scale);
        Close(integrals.Jz - integrals.A * cy * cy, actual.Iz.MetersToTheFourth, scale);
        Close(integrals.Jyz - integrals.A * cy * cz, actual.Iyz.MetersToTheFourth, scale);
        // Only the symmetric thin tube is uncoupled; a one-micrometre step already is not.
        if (name == "thin wall")
            UncoupledUpToRoundoff(section);
        Assert.Equal(name == "thin wall" ? SectionAxisDesignation.Y : SectionAxisDesignation.U, section.Axes[0].AxisDesignation);
    }

    [Fact]
    public void ManualSegmentsAcceptAContourOnlyInAnUncoupledPosition()
    {
        const double manualMoment = 4e-7;
        var manual = new BeamSegment(M(0), M(1), Steel, new ManualSectionDefinition(Area.FromSquareMeters(.003),
                new ManualSectionAxis(SectionAxisDesignation.Y, SecondMomentOfArea.FromMetersToTheFourth(manualMoment),
                    SectionModulus.FromCubicMeters(1e-5))), new SegmentBending.PlanarAxis(SectionAxisDesignation.Y));
        BeamModel Mixed(IGeometricSectionDefinition section, SectionInstallation installation) => new(BeamMechanics.GlobalBending,
            M(2), [manual, new BeamSegment(M(1), M(2), Steel, section, new SegmentBending.InstalledGeometry(installation))],
            [new Support(M(0), SupportType.Fixed)], [new PointForce(M(2), Core.Units.Force.FromNewtons(Force))]);
        void Solves(IGeometricSectionDefinition section, SectionInstallation installation, double moment)
        {
            // Unit-force integral of (2 - x)^2 over both segments.
            double tip = Force / Modulus * (7 / (3 * manualMoment) + 1 / (3 * moment));
            var node = new EulerBernoulliBeamSolver().Solve(Mixed(section, installation)).Nodes[^1];
            Assert.Equal(tip, node.TransverseDisplacement.Meters, -tip * 1e-12);
        }
        void Refused(IGeometricSectionDefinition section, SectionInstallation installation)
        {
            Assert.Throws<ArgumentException>(() => Mixed(section, installation));
            var issue = Assert.Single(BendingCompatibility.Evaluate(BeamMechanics.GlobalBending,
                [new(manual.Section, manual.Bending), new(section, new SegmentBending.InstalledGeometry(installation))]).Issues);
            Assert.Equal(new BendingIssue(BendingIncompatibility.CoupledWithManual, 1), issue);
        }

        var rectangle = new ContourSectionDefinition(Named("rectangle").Parametric.Geometry);
        Solves(rectangle, SectionInstallation.Zero, .06 * .04 * .04 * .04 / 12);
        Solves(rectangle, SectionInstallation.FromRadians(Math.PI / 2), .04 * .06 * .06 * .06 / 12);
        Refused(rectangle, SectionInstallation.FromRadians(FreeAngle));
        Refused(new ContourSectionDefinition(Transform(rectangle.Geometry, p => Rotate(p, .2 * Math.PI / 180))), SectionInstallation.Zero);

        var angle = new ContourSectionDefinition(Named("angle").Parametric.Geometry);
        Refused(angle, SectionInstallation.Zero);
        var expected = new Expected(Named("angle"), 0);
        double largest = (expected.Iy + expected.Iz) / 2 +
            Math.Sqrt(Math.Pow((expected.Iy - expected.Iz) / 2, 2) + expected.Iyz * expected.Iyz);
        Solves(angle, SectionInstallation.FromPlanarAxis(angle, SectionAxisDesignation.U), largest);
    }

    [Fact]
    public void AxesAreExactlyTheOfferedOnes()
    {
        Assert.Throws<ArgumentNullException>(() => new ContourSectionDefinition(null!));
        var section = new ContourSectionDefinition(new SectionGeometry(L()));
        Assert.Same(section.Axes[0], section.GetAxis(SectionAxisDesignation.U));
        Assert.Throws<KeyNotFoundException>(() => section.GetAxis(SectionAxisDesignation.Y));
        Assert.Throws<ArgumentOutOfRangeException>(() => section.GetAxis((SectionAxisDesignation)9));
    }
}
