using SpanDraft.Core.Beams;
using SpanDraft.Core.Sections;
using SpanDraft.Core.Sections.Geometry;
using SpanDraft.Core.Units;
using Xunit;
using static SpanDraft.Tests.SectionGeometryTestSupport;

namespace SpanDraft.Tests;

/// <summary>
/// docs/DOMAIN.md#cross-section-geometry: the points that divide a circle do not change the section. Thin rings are the
/// sensitive case, because the difference of two discs enlarges every error of one disc by about half the ratio of radius
/// and wall thickness.
/// </summary>
public sealed class SectionGeometryCircleTests
{
    // 3-4-5 points of this radius and of the scaled one are exact, so that the drawing itself adds no rounding.
    private const double Radius = .3125, Inner = 511.0 / 512;

    private static SectionContour Divided(SectionPoint center, params SectionPoint[] points) => new(points.Select((point, i) =>
        (SectionSegment)new SectionArc(center, point, points[(i + 1) % points.Length], ArcDirection.Counterclockwise)));

    private static SectionContour Exact(string division, double scale)
    {
        const double a = .1875, b = .25;
        (double Y, double Z)[] points = division switch
        {
            "full" => [(Radius, 0)],
            "halves" => [(a, b), (-a, -b)],
            "opposite halves" => [(a, -b), (-a, b)],
            "quarters" => [(a, b), (-b, a), (-a, -b), (b, -a)],
            "unequal arcs" => [(Radius, 0), (b, a), (a, b), (-a, b), (-b, -a)],
            _ => throw new ArgumentOutOfRangeException(nameof(division))
        };
        return Divided(P(0, 0), points.Select(p => P(p.Y * scale, p.Z * scale)).ToArray());
    }

    private static readonly SectionDescription Manual = new(new ManualSectionDefinition(Area.FromSquareMeters(.003),
        new ManualSectionAxis(SectionAxisDesignation.Y, SecondMomentOfArea.FromMetersToTheFourth(1e-5),
            SectionModulus.FromCubicMeters(1e-4))), new SegmentBending.PlanarAxis(SectionAxisDesignation.Y));

    private static bool FitsManual(ContourSectionDefinition section, double installation) =>
        BendingCompatibility.Evaluate(BeamMechanics.GlobalBending, [Manual,
            new(section, new SegmentBending.InstalledGeometry(SectionInstallation.FromRadians(installation)))]).IsValid;

    private static void CheckUncoupled(ContourSectionDefinition section)
    {
        Assert.Equal([SectionAxisDesignation.Y, SectionAxisDesignation.Z], section.Axes.Select(axis => axis.AxisDesignation));
        UncoupledUpToRoundoff(section);
        Assert.True(InstalledSectionTensor.For(section, SectionInstallation.Zero).IsDecoupled);
        Assert.True(FitsManual(section, 0));
    }

    public static TheoryData<string, string> Divisions()
    {
        string[] names = ["full", "halves", "opposite halves", "quarters", "unequal arcs"];
        var data = new TheoryData<string, string>();
        foreach (string outer in names)
        foreach (string inner in names)
            data.Add(outer, inner);
        return data;
    }

    [Theory]
    [MemberData(nameof(Divisions))]
    public void DivisionOfAThinRingChangesNoProperty(string outer, string inner)
    {
        // "halves" outside and "opposite halves" inside is the reported false coupling next to a manual section.
        var section = new ContourSectionDefinition(new SectionGeometry(Exact(outer, 1), [Exact(inner, Inner)]));
        var actual = section.GeometryProperties;
        const double r = Radius * Inner;
        double area = Math.PI * (Radius - r) * (Radius + r), moment = area * (Radius * Radius + r * r) / 4;
        Close(area, actual.Area.SquareMeters, ulps: 4);
        Close(moment, actual.Iy.MetersToTheFourth, ulps: 4);
        Close(moment, actual.Iz.MetersToTheFourth, ulps: 4);
        Close(0, actual.Iyz.MetersToTheFourth, moment, 1);
        CheckUncoupled(section);
        UncoupledUpToRoundoff(section, .5);
        Assert.True(FitsManual(section, .5));
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(.5, 0)]
    [InlineData(0, .5)]
    public void RoundedDividingPointsDoNotCoupleARing(double eccentricityY, double eccentricityZ)
    {
        var random = new Random(20261224);
        double wall = Radius * (1 - Inner);
        for (int i = 0; i < 300; i++)
        {
            double offset = i % 3 == 0 ? 0 : i % 3 == 1 ? .5 : 5;
            SectionContour Circle(double y, double z, double radius)
            {
                int count = random.Next(1, 7);
                double angle = random.NextDouble() * Math.Tau;
                return Divided(P(offset + y, z - offset), Enumerable.Range(0, count).Select(k =>
                    P(offset + y + radius * Math.Cos(angle + Math.Tau * k / count),
                        z - offset + radius * Math.Sin(angle + Math.Tau * k / count))).ToArray());
            }
            var section = new ContourSectionDefinition(new SectionGeometry(Circle(0, 0, Radius),
                [Circle(eccentricityY * wall, eccentricityZ * wall, Radius * Inner)]));
            CheckUncoupled(section);
            if (eccentricityY == 0 && eccentricityZ == 0)
            {
                UncoupledUpToRoundoff(section, .5);
                Assert.True(FitsManual(section, .5));
            }
        }
    }

    [Theory]
    [InlineData(1e-6, false)]
    [InlineData(1.35e-4, false)]
    [InlineData(1.5e-4, true)]
    public void AThinRingWithADisplacedHoleIsCoupledBeyondTheIdealizationOnly(double share, bool coupled)
    {
        // The same thin ring with its hole displaced diagonally by a share s of the wall: |Iyz| / I is s^2 / 2 for a thin
        // wall, so the limit 1e-8 lies at 1.41e-4 of the wall.
        double shift = Radius * (1 - Inner) * share;
        var section = new ContourSectionDefinition(new SectionGeometry(Exact("halves", 1),
            [Divided(P(shift, shift), P(shift + Radius * Inner, shift))]));
        // The kernel resolves the smallest displacement either way; 1e-13 of the moment is its rounding.
        var actual = section.GeometryProperties;
        Assert.Equal(-share * share / 2, actual.Iyz.MetersToTheFourth / actual.I2.MetersToTheFourth, share * share * .01 + 1e-14);
        Assert.Equal(Math.PI / 4, actual.PrincipalAxisAngleRadians, .01);
        Assert.Equal(coupled ? SectionAxisDesignation.U : SectionAxisDesignation.Y, section.Axes[0].AxisDesignation);
        Assert.Equal(!coupled, FitsManual(section, 0));
        Assert.Equal(!coupled, FitsManual(section, Math.PI / 2));
    }

    [Fact]
    public void ThinHalfRingKeepsTheAccuracyOfItsArcs()
    {
        // Its arcs do not close a circle, so their angles and trigonometric functions carry the result.
        const double a = .1875, b = .25, r = Radius * Inner;
        var section = new SectionGeometry(new SectionContour([
            new SectionArc(P(0, 0), P(a, b), P(-a, -b), ArcDirection.Counterclockwise), new SectionLine(P(-a, -b), P(-a * Inner, -b * Inner)),
            new SectionArc(P(0, 0), P(-a * Inner, -b * Inner), P(a * Inner, b * Inner), ArcDirection.Clockwise),
            new SectionLine(P(a * Inner, b * Inner), P(a, b))])).CalculateProperties();
        double area = Math.PI / 2 * (Radius - r) * (Radius + r), diameter = area * (Radius * Radius + r * r) / 4;
        double centroid = 4 / (3 * Math.PI) * (Radius * Radius + Radius * r + r * r) / (Radius + r);
        Close(area, section.Area.SquareMeters, ulps: 4);
        Close(diameter, section.I1.MetersToTheFourth, ulps: 4);
        Close(diameter - area * centroid * centroid, section.I2.MetersToTheFourth, ulps: 16);
        Close(-centroid * .8, section.Centroid.Y.Meters, ulps: 4);
        Close(centroid * .6, section.Centroid.Z.Meters, ulps: 4);
    }

    [Fact]
    public void ArcsAroundDifferentCentresAreNotOneCircle()
    {
        // Two tangent quarter arcs of the radii 1 and 2 continue each other without lying on one circle.
        var contour = new SectionContour([new SectionArc(P(0, 0), P(1, 0), P(0, 1), ArcDirection.Counterclockwise),
            new SectionArc(P(0, -1), P(0, 1), P(-2, -1), ArcDirection.Counterclockwise), new SectionLine(P(-2, -1), P(1, -1)),
            new SectionLine(P(1, -1), P(1, 0))]);
        Close(Math.PI / 4 + 1 + Math.PI, new SectionGeometry(contour).CalculateProperties().Area.SquareMeters, ulps: 4);
    }

    [Theory]
    [InlineData(.1866, .2528, .0049, .0076)]
    [InlineData(.1837, .2459, .0049, .0086)]
    [InlineData(.1048, .1259, .0014, .0068)]
    public void CoordinateRoundoffKeepsTheSidesOfAVerticalAxis(double height, double width, double web, double flange)
    {
        // Rounding the web position leaves a product moment of a few units, whose sign must not select the direction.
        foreach (double radius in new[] { 0, .003, .0061 })
        {
            var properties = new SpanDraft.Core.Sections.Parametric.TSectionGeometry(Length.FromMeters(height),
                Length.FromMeters(width), Length.FromMeters(web), Length.FromMeters(flange), Length.FromMeters(radius)).GeometryProperties;
            Assert.True(properties.Iz.MetersToTheFourth > properties.Iy.MetersToTheFourth);
            Assert.Equal(-Math.PI / 2, properties.PrincipalAxisAngleRadians);
            // Axis 1 points towards -z, so its positive side is the far end of the web.
            Assert.True(properties.W2Positive.CubicMeters < properties.W2Negative.CubicMeters);
        }
    }

    [Fact]
    public void ChannelsKeepTheSidesOfAVerticalAxis()
    {
        for (int i = 0; i < 200; i++)
        {
            double height = (70 + .7 * i) / 1000, width = 1.6 * height, web = (1 + .03 * i) / 1000;
            var properties = new SpanDraft.Core.Sections.Parametric.USectionGeometry(Length.FromMeters(height), Length.FromMeters(width),
                Length.FromMeters(web), Length.FromMeters(.0047), Length.FromMeters(.003)).GeometryProperties;
            Assert.True(properties.Iz.MetersToTheFourth > properties.Iy.MetersToTheFourth);
            Assert.Equal(-Math.PI / 2, properties.PrincipalAxisAngleRadians);
            // The positive side of axis 1 is +y, the open side of the channel.
            Assert.True(properties.W1Positive.CubicMeters < properties.W1Negative.CubicMeters);
        }
    }
}
