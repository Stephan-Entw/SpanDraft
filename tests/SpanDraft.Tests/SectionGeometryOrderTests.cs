using SpanDraft.Core.Beams;
using SpanDraft.Core.Loads;
using SpanDraft.Core.Materials;
using SpanDraft.Core.Sections;
using SpanDraft.Core.Sections.Geometry;
using SpanDraft.Core.Supports;
using SpanDraft.Core.Units;
using SpanDraft.Engineering;
using SpanDraft.Solver;
using Xunit;
using static SpanDraft.Tests.SectionGeometryTestSupport;

namespace SpanDraft.Tests;

/// <summary>
/// docs/DOMAIN.md#cross-section-geometry: neither the first stored element nor the direction of a contour changes a
/// section. Agreement of radii within a budget is not transitive, so chains of arcs whose radii drift are the critical
/// case.
/// </summary>
public sealed class SectionGeometryOrderTests
{
    private const double Radius = .0625;

    // The radius budget of an arc around (1, 1): 64 units in the last place of its largest coordinate.
    private const double Budget = 64 * Epsilon * (1 + Radius);

    private static SectionPoint OnRing(double radius, double angle) => P(1 + radius * Math.Cos(angle), 1 + radius * Math.Sin(angle));

    private static IEnumerable<SectionSegment> Arcs(IReadOnlyList<SectionPoint> points) => points.Skip(1).Select((end, i) =>
        new SectionArc(P(1, 1), points[i], end, ArcDirection.Counterclockwise));

    /// <summary>A closed ring of unequal arcs whose radius grows by a number of budgets and returns.</summary>
    private static SectionSegment[] Ring(int count, double drift)
    {
        var points = Enumerable.Range(0, count).Select(i => OnRing(Radius + drift * Budget * (1 - Math.Abs(2.0 * i / count - 1)),
            .3 + Math.Tau * Math.Pow((double)i / count, 1.2))).ToList();
        return [.. Arcs([.. points, points[0]])];
    }

    /// <summary>A plate whose rounded corner is a chain of arcs with a steadily growing radius.</summary>
    private static SectionSegment[] Corner(int count, double drift)
    {
        var points = Enumerable.Range(0, count + 1).Select(i => OnRing(Radius + drift * Budget * i / count, Math.PI / 2 * i / count)).ToArray();
        SectionPoint a = P(.9, 1.06), b = P(.9, .9), c = P(1.06, .9);
        return [.. Arcs(points), new SectionLine(points[^1], a), new SectionLine(a, b), new SectionLine(b, c), new SectionLine(c, points[0])];
    }

    private static SectionSegment[] Named(string name)
    {
        // The reported ring: neighbours agree, but its first and third arc differ by 1.4 budgets.
        SectionPoint a = P(1.0625, 1), b = P(1.0441941738241667, 1.0441941738241667), c = P(1, 1.0625000000000213), d = P(.9374999999999893, 1);
        return name switch
        {
            "reported ring" => [.. Arcs([a, b, c, d, a])],
            "ring within the budget" => Ring(16, .9),
            "ring beyond the budget" => Ring(7, 1.4),
            "slowly drifting ring" => Ring(16, 3),
            "corner within the budget" => Corner(6, .9),
            "corner beyond the budget" => Corner(6, 1.4),
            "slowly drifting corner" => Corner(12, 5),
            _ => throw new ArgumentOutOfRangeException(nameof(name))
        };
    }

    private static IEnumerable<SectionContour> Orders(SectionSegment[] segments)
    {
        for (int i = 0; i < segments.Length; i++)
        {
            var contour = new SectionContour(segments.Skip(i).Concat(segments.Take(i)));
            yield return contour;
            yield return contour.Reversed();
        }
    }

    private static readonly SectionDescription Manual = new(new ManualSectionDefinition(Area.FromSquareMeters(.003),
        new ManualSectionAxis(SectionAxisDesignation.Y, SecondMomentOfArea.FromMetersToTheFourth(1e-5),
            SectionModulus.FromCubicMeters(1e-4))), new SegmentBending.PlanarAxis(SectionAxisDesignation.Y));

    private static bool FitsManual(ContourSectionDefinition section, double installation) =>
        BendingCompatibility.Evaluate(BeamMechanics.GlobalBending, [Manual,
            new(section, new SegmentBending.InstalledGeometry(SectionInstallation.FromRadians(installation)))]).IsValid;

    // One path stands for a chain on one circle; otherwise every arc keeps its own circle. The corner adds four lines.
    [Theory]
    [InlineData("reported ring", 4)]
    [InlineData("ring within the budget", 1)]
    [InlineData("ring beyond the budget", 7)]
    [InlineData("slowly drifting ring", 16)]
    [InlineData("corner within the budget", 5)]
    [InlineData("corner beyond the budget", 10)]
    [InlineData("slowly drifting corner", 16)]
    public void FirstElementAndDirectionChangeNoResult(string name, int paths)
    {
        var segments = Named(name);
        var reference = new ContourSectionDefinition(new SectionGeometry(new SectionContour(segments)));
        var expected = reference.GeometryProperties;
        double moment = expected.I1.MetersToTheFourth;
        foreach (var contour in Orders(segments))
        {
            Assert.Equal(paths, BoundaryPath.Resolve(contour, GeometryFrame.Create([contour])).Length);
            var section = new ContourSectionDefinition(new SectionGeometry(contour));
            var actual = section.GeometryProperties;
            Close(expected.Area.SquareMeters, actual.Area.SquareMeters, ulps: 1);
            Close(expected.Centroid.Y.Meters, actual.Centroid.Y.Meters, ulps: 1);
            Close(expected.Centroid.Z.Meters, actual.Centroid.Z.Meters, ulps: 1);
            Close(expected.Iy.MetersToTheFourth, actual.Iy.MetersToTheFourth, ulps: 1);
            Close(expected.Iz.MetersToTheFourth, actual.Iz.MetersToTheFourth, ulps: 1);
            Close(expected.Iyz.MetersToTheFourth, actual.Iyz.MetersToTheFourth, moment, 1);
            Close(expected.I1.MetersToTheFourth, actual.I1.MetersToTheFourth, ulps: 1);
            Close(expected.I2.MetersToTheFourth, actual.I2.MetersToTheFourth, ulps: 1);
            Assert.Equal(expected.PrincipalAxisAngleRadians, actual.PrincipalAxisAngleRadians, 1e-12);
            Close(expected.Axis1PositiveDistance.Meters, actual.Axis1PositiveDistance.Meters, ulps: 16);
            Close(expected.Axis1NegativeDistance.Meters, actual.Axis1NegativeDistance.Meters, ulps: 16);
            Close(expected.Axis2PositiveDistance.Meters, actual.Axis2PositiveDistance.Meters, ulps: 16);
            Close(expected.Axis2NegativeDistance.Meters, actual.Axis2NegativeDistance.Meters, ulps: 16);

            Assert.Equal(reference.Axes.Select(axis => axis.AxisDesignation), section.Axes.Select(axis => axis.AxisDesignation));
            foreach (double installation in new[] { 0, .5 })
            {
                Assert.Equal(InstalledSectionTensor.For(reference, SectionInstallation.FromRadians(installation)).IsDecoupled,
                    InstalledSectionTensor.For(section, SectionInstallation.FromRadians(installation)).IsDecoupled);
                Assert.Equal(FitsManual(reference, installation), FitsManual(section, installation));
            }
        }
    }

    [Theory]
    [InlineData("reported ring")]
    [InlineData("ring within the budget")]
    [InlineData("slowly drifting ring")]
    public void PathRadiusFitsTheExtremeFibresAndStresses(string name)
    {
        // The integration of a path uses the mean radius of its arcs, the extreme fibres and the stresses use the circle of
        // every arc. Both stay within the spread of the radii, which only the rounding of the coordinates explains.
        var segments = Named(name);
        double spread = segments.Max(arc => ((SectionArc)arc).Radius.Meters) - segments.Min(arc => ((SectionArc)arc).Radius.Meters);
        double tolerance = 4 * (spread / Radius + 64 * Epsilon);
        const double force = 1000, span = 1.5;
        double reference = 4 * force * span / (Math.PI * Radius * Radius * Radius);
        foreach (var contour in Orders(segments))
        {
            var section = new ContourSectionDefinition(new SectionGeometry(contour));
            var properties = section.GeometryProperties;
            foreach (var distance in new[] { properties.Axis1PositiveDistance, properties.Axis1NegativeDistance,
                properties.Axis2PositiveDistance, properties.Axis2NegativeDistance })
                Assert.Equal(Radius, distance.Meters, Radius * tolerance);
            Assert.Equal(Math.PI * Radius * Radius, properties.Area.SquareMeters, Math.PI * Radius * Radius * tolerance);

            var steel = new Material("Steel", Pressure.FromPascals(210e9), Pressure.FromMegapascals(235), MaterialStrengthType.Re);
            var stress = BeamEngineeringAnalysis.Analyze(new EulerBernoulliBeamSolver().Solve(new BeamModel(M(span),
                [new BeamSegment(M(0), M(span), steel, section, new SegmentBending.InstalledGeometry(SectionInstallation.Zero))],
                [new Support(M(0), SupportType.Fixed)], [new PointForce(M(span), Force.FromNewtons(-force))]))).GoverningSegment.InstalledStress!;
            Assert.Equal(reference, stress.MaximumTensileStress.Value.Pascals, reference * tolerance);
            Assert.Equal(-reference, stress.MinimumCompressiveStress.Value.Pascals, reference * tolerance);
        }
    }

    [Fact]
    public void ReversedArcKeepsItsCircleForTheExtremeFibre()
    {
        // The endpoint radii differ by 0.6 budgets. The top of the arc lies on the circle of its defining point, which is the
        // end of the reversed arc.
        double other = Radius * (1 + 700 * Epsilon);
        SectionPoint a = P(1 + Radius * .8, 1 + Radius * .6), b = P(1 - other * .8, 1 + other * .6);
        var contour = new SectionContour([new SectionArc(P(1, 1), a, b, ArcDirection.Counterclockwise), new SectionLine(b, a)]);
        var expected = new SectionGeometry(contour).CalculateProperties();
        var actual = new SectionGeometry(contour.Reversed()).CalculateProperties();
        Close(expected.Axis2PositiveDistance.Meters, actual.Axis2PositiveDistance.Meters, ulps: 16);
        Close(expected.Axis2NegativeDistance.Meters, actual.Axis2NegativeDistance.Meters, ulps: 16);
        // The centroid of a circular segment and its top, from the elementary formulas.
        double half = Math.Atan2(.8, .6), area = half - .8 * .6, centroid = 2 * .8 * .8 * .8 / (3 * area);
        Assert.Equal(Radius * (1 - centroid), actual.Axis2PositiveDistance.Meters, Radius * 1e-12);
    }

    [Theory]
    [InlineData(1.5, false)]
    [InlineData(3, true)]
    public void FirstElementDoesNotChangeTheContactDistance(double gap, bool valid)
    {
        // A slot around the contact distance. Its walls start near the centre of the contour, where the extent seen from the
        // first point is half of that seen from a corner.
        const double h = .0626;
        double slot = gap * 64 * Epsilon * h;
        SectionPoint[] points = [P(-h, -h), P(h - .01, -h), P(h, .01 - h), P(h, h), P(slot, h), P(slot, 0), P(0, 0), P(0, h), P(-h, h)];
        for (int i = 0; i < points.Length; i++)
        {
            SectionPoint[] shifted = [.. points.Skip(i), .. points.Take(i)];
            if (valid)
                _ = Polygon(shifted).Reversed();
            else
                Assert.Throws<ArgumentException>(() => Polygon(shifted));
        }
    }

    private static Length M(double meters) => Length.FromMeters(meters);
}
