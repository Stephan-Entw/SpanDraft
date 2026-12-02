using SpanDraft.Analysis;
using SpanDraft.Core.Sections;
using SpanDraft.Core.Sections.Geometry;
using SpanDraft.Core.Sections.Parametric;
using SpanDraft.Core.Units;
using Xunit;
using static SpanDraft.Tests.SectionAxisTestSupport;
using static SpanDraft.Tests.SectionGeometryTestSupport;
using static SpanDraft.Tests.SolverTestSupport;

namespace SpanDraft.Tests;

public sealed class ContourSectionDefinitionTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MultipleCircularHolesMatchIndependentCentroidTensorAndModuli(bool mirroredPair)
    {
        const double width = 10;
        const double height = 6;
        (double Y, double Z, double R)[] holes = mirroredPair
            ? [(-2, 1, 0.75), (2, 1, 0.75)]
            : [(-2, 1, 0.75), (1, -0.5, 0.5)];
        var section = new ContourSectionDefinition(new SectionGeometry(
            Rectangle(width, height, -width / 2, -height / 2),
            holes.Select((h, i) => Circle(h.R, h.Y, h.Z, fullTurn: i == 0).Reversed())));

        double DiskArea(double r) => Math.PI * r * r;
        double DiskInertia(double r) => Math.PI * Math.Pow(r, 4) / 4;

        var area = width * height - holes.Sum(h => DiskArea(h.R));
        var cy = -holes.Sum(h => DiskArea(h.R) * h.Y) / area;
        var cz = -holes.Sum(h => DiskArea(h.R) * h.Z) / area;
        var iy = width * Math.Pow(height, 3) / 12 -
            holes.Sum(h => DiskInertia(h.R) + DiskArea(h.R) * h.Z * h.Z) - area * cz * cz;
        var iz = height * Math.Pow(width, 3) / 12 -
            holes.Sum(h => DiskInertia(h.R) + DiskArea(h.R) * h.Y * h.Y) - area * cy * cy;
        var iyz = -holes.Sum(h => DiskArea(h.R) * h.Y * h.Z) - area * cy * cz;

        var properties = section.GeometryProperties;
        Close(area, section.Area.SquareMeters);
        Close(cy, properties.Centroid.Y.Meters, width);
        Close(cz, properties.Centroid.Z.Meters, height);
        Close(iy, properties.Iy.MetersToTheFourth);
        Close(iz, properties.Iz.MetersToTheFourth);
        Close(iyz, properties.Iyz.MetersToTheFourth, iz);

        if (mirroredPair)
        {
            AssertAxes(section, SectionAxisDesignation.Y, SectionAxisDesignation.Z);
            CheckAxis(section, SectionAxisDesignation.Y, iy, 0, 1);
            CheckAxis(section, SectionAxisDesignation.Z, iz, 1, 0);
        }
        else
        {
            AssertAxes(section, SectionAxisDesignation.U, SectionAxisDesignation.V);
            var mean = (iy + iz) / 2;
            var spread = Math.Sqrt(Math.Pow((iy - iz) / 2, 2) + iyz * iyz);
            var angle = Math.Atan2(-2 * iyz, iy - iz) / 2;
            Close(angle, properties.PrincipalAxisAngleRadians);
            CheckAxis(section, SectionAxisDesignation.U, mean + spread, -Math.Sin(angle), Math.Cos(angle));
            CheckAxis(section, SectionAxisDesignation.V, mean - spread, Math.Cos(angle), Math.Sin(angle));
        }

        void CheckAxis(ContourSectionDefinition definition, SectionAxisDesignation axis, double inertia, double y, double z)
        {
            var halfSpan = (Math.Abs(y) * width + Math.Abs(z) * height) / 2;
            var offset = cy * y + cz * z;
            var values = definition.GetAxis(axis);
            Close(inertia, values.SecondMomentOfArea.MetersToTheFourth);
            Close(inertia / (halfSpan - offset), values.PositiveSectionModulus.CubicMeters);
            Close(inertia / (halfSpan + offset), values.NegativeSectionModulus.CubicMeters);
        }
    }

    [Theory]
    [InlineData("rectangle")]
    [InlineData("circle")]
    [InlineData("T")]
    [InlineData("angle")]
    public void EquivalentParametricProfilesRetainTheirAxisConventions(string shape)
    {
        var parametric = Assert.IsAssignableFrom<IParametricSectionDefinition>(Profile(shape));
        var section = new ContourSectionDefinition(parametric.Geometry);
        Assert.Equal(parametric.Area, section.Area);
        Assert.Equal(parametric.Axes.ToArray(), section.Axes.ToArray());
    }

    [Theory]
    [InlineData(2, 1)]
    [InlineData(2, 1e70)]
    [InlineData(1048576, 1)]
    [InlineData(1048576, 1e-70)]
    [InlineData(1048576, 1e70)]
    public void CouplingBoundaryIsIndependentOfSizeAndAnisotropy(double aspect, double scale)
    {
        var section = new ContourSectionDefinition(new SectionGeometry(
            Rectangle(2 * aspect * scale, 2 * scale, -aspect * scale, -scale)));
        AssertAxes(section, SectionAxisDesignation.Y, SectionAxisDesignation.Z);

        // At these tiny angles the analytic rectangle gives rho = (aspect - 1/aspect) * angle
        // to double precision. The fixtures land well on both sides of 64 machine epsilons.
        var degreesPerEpsilon = (180 / Math.PI) * SectionGeometryTestSupport.Epsilon / (aspect - 1 / aspect);
        var below = section.Rotated(48 * degreesPerEpsilon);
        var above = section.Rotated(-80 * degreesPerEpsilon);
        AssertAxes(below, SectionAxisDesignation.Y, SectionAxisDesignation.Z);
        AssertAxes(above, SectionAxisDesignation.U, SectionAxisDesignation.V);
        Assert.InRange(Coupling(below.GeometryProperties) / SectionGeometryTestSupport.Epsilon, 46, 50);
        Assert.InRange(Coupling(above.GeometryProperties) / SectionGeometryTestSupport.Epsilon, 78, 82);
        Assert.Throws<KeyNotFoundException>(() => above.GetAxis(SectionAxisDesignation.Y));
        Assert.Throws<ArgumentOutOfRangeException>(() => above.GetAxis((SectionAxisDesignation)99));
    }

    [Fact]
    public void AxisSelectionSurvivesProductMomentUnderflowInSiUnits()
    {
        var scale = Math.ScaleB(1, -260);
        var section = new ContourSectionDefinition(new SectionGeometry(Rectangle(4 * scale, 2 * scale, -2 * scale, -scale)));
        var degreesPerEpsilon = (180 / Math.PI) * SectionGeometryTestSupport.Epsilon / 1.5;
        var below = section.Rotated(48 * degreesPerEpsilon);
        var above = section.Rotated(80 * degreesPerEpsilon);
        Assert.Equal(0d, above.GeometryProperties.Iyz.MetersToTheFourth);
        Assert.InRange(above.GeometryProperties.Iy.MetersToTheFourth, double.Epsilon, Math.ScaleB(1, -1022));
        AssertAxes(below, SectionAxisDesignation.Y, SectionAxisDesignation.Z);
        AssertAxes(above, SectionAxisDesignation.U, SectionAxisDesignation.V);
    }

    [Theory]
    [InlineData(1e-50)]
    [InlineData(1)]
    [InlineData(1e60)]
    public void NearIsotropyDoesNotHideResolvableCoupling(double scale)
    {
        var square = Rectangle(2 * scale, 2 * scale, -scale, -scale);
        AssertAxes(new ContourSectionDefinition(new SectionGeometry(square)).Rotated(37),
            SectionAxisDesignation.Y, SectionAxisDesignation.Z);

        foreach (var factor in new[] { 16, 128 })
        {
            var halfWidth = (1 + factor * SectionGeometryTestSupport.Epsilon) * scale;
            var section = new ContourSectionDefinition(new SectionGeometry(
                Rectangle(2 * halfWidth, 2 * scale, -halfWidth, -scale))).Rotated(45);
            var properties = section.GeometryProperties;
            var normalized = Coupling(properties) / SectionGeometryTestSupport.Epsilon;
            Assert.InRange(normalized, factor - 3, factor + 3);
            if (factor == 16)
                AssertAxes(section, SectionAxisDesignation.Y, SectionAxisDesignation.Z);
            else
                AssertAxes(section, SectionAxisDesignation.U, SectionAxisDesignation.V);
        }
    }

    [Theory]
    [InlineData(26, -100)]
    [InlineData(40, 0)]
    [InlineData(50, 100)]
    public void AlignedThinRoundedTubesUseCoordinateAxesAndMatchIndependentIntegrals(int wallExponent, int scaleExponent)
    {
        var scale = Math.ScaleB(1, scaleExponent);
        var wall = Math.ScaleB(1, -wallExponent);
        var parametric = new RectangularHollowSectionGeometry(M(5 * scale), M(3 * scale), M(wall * scale), M(.75 * scale));
        var section = new ContourSectionDefinition(parametric.Geometry);
        var properties = section.GeometryProperties;
        AssertAxes(section, SectionAxisDesignation.Y, SectionAxisDesignation.Z);
        Assert.InRange(Coupling(properties) / SectionGeometryTestSupport.Epsilon, 0, 1);

        // Independent shell formulas factor out the small wall thickness before evaluating.
        var expectedArea = RoundedWallArea(5, 3, .75, wall);
        var expectedIy = RoundedWallInertia(5, 3, .75, wall);
        var expectedIz = RoundedWallInertia(3, 5, .75, wall);
        Close(Math.ScaleB(expectedArea, 2 * scaleExponent), section.Area.SquareMeters);
        Close(Math.ScaleB(expectedIy, 4 * scaleExponent), properties.Iy.MetersToTheFourth);
        Close(Math.ScaleB(expectedIz, 4 * scaleExponent), properties.Iz.MetersToTheFourth);
        Close(Math.ScaleB(expectedIy / 1.5, 3 * scaleExponent),
            section.GetAxis(SectionAxisDesignation.Y).PositiveSectionModulus.CubicMeters);
        Close(Math.ScaleB(expectedIz / 2.5, 3 * scaleExponent),
            section.GetAxis(SectionAxisDesignation.Z).NegativeSectionModulus.CubicMeters);
    }

    [Theory]
    [InlineData(10, false)]
    [InlineData(26, true)]
    [InlineData(40, false)]
    public void SubdividingOneCornerOfAThinRoundedTubeDoesNotChangeTheSection(int wallExponent, bool crossSeam)
    {
        var wall = Math.ScaleB(1, -wallExponent);
        var geometry = new RectangularHollowSectionGeometry(M(16), M(14), M(wall), M(5)).Geometry;
        var segments = geometry.OuterContour.Segments.ToList();
        var index = segments.FindIndex(segment => segment is SectionArc);
        var arc = Assert.IsType<SectionArc>(segments[index]);
        var y = arc.Center.Y.Meters;
        var z = arc.Center.Z.Meters;
        var middle = P(y + (3 * (arc.Start.Y.Meters - y) + 4 * (arc.End.Y.Meters - y)) / 5,
            z + (3 * (arc.Start.Z.Meters - z) + 4 * (arc.End.Z.Meters - z)) / 5);
        segments[index] = new SectionArc(arc.Center, arc.Start, middle, arc.Direction, arc.Radius);
        segments.Insert(index + 1, new SectionArc(arc.Center, middle, arc.End, arc.Direction, arc.Radius));
        if (crossSeam)
            segments = segments.Skip(index + 1).Concat(segments.Take(index + 1)).ToList();

        var section = new ContourSectionDefinition(new SectionGeometry(new SectionContour(segments), geometry.Holes));
        AssertAxes(section, SectionAxisDesignation.Y, SectionAxisDesignation.Z);
        Close(RoundedWallArea(16, 14, 5, wall), section.Area.SquareMeters);
        Close(RoundedWallInertia(16, 14, 5, wall), section.GeometryProperties.Iy.MetersToTheFourth);
        Close(RoundedWallInertia(14, 16, 5, wall), section.GeometryProperties.Iz.MetersToTheFourth);
        Assert.InRange(Coupling(section.GeometryProperties) / SectionGeometryTestSupport.Epsilon, 0, 1);
    }

    [Theory]
    [InlineData(-40)]
    [InlineData(0)]
    [InlineData(50)]
    public void MirroredHolesWithDifferentPartialArcPartitionsRemainUncoupled(int scaleExponent)
    {
        var s = Math.ScaleB(1, scaleExponent);
        var left = P(-5 * s, s);
        var right = P(5 * s, s);
        var center = P(0, s);
        var a = new SectionArc(center, right, left, ArcDirection.Counterclockwise);
        var half = new SectionContour([a, new SectionLine(left, right)]);
        var middle = P(3 * s, 5 * s);
        var split = new SectionContour([
            new SectionArc(center, right, middle, ArcDirection.Counterclockwise, a.Radius),
            new SectionArc(center, middle, left, ArcDirection.Counterclockwise, a.Radius),
            new SectionLine(left, right)]);
        var section = new ContourSectionDefinition(new SectionGeometry(Rectangle(36 * s, 16 * s, -18 * s, -8 * s),
            [Transform(half, p => P(p.Y.Meters - 10 * s, p.Z.Meters)),
             Transform(split, p => P(p.Y.Meters + 10 * s, p.Z.Meters))]));
        AssertAxes(section, SectionAxisDesignation.Y, SectionAxisDesignation.Z);
        Assert.InRange(Coupling(section.GeometryProperties) / SectionGeometryTestSupport.Epsilon, 0, 1);
        Close(0, section.GeometryProperties.Centroid.Y.Meters, 18 * s);
        Close((36 * 16 - 25 * Math.PI) * s * s, section.Area.SquareMeters);
    }

    [Theory]
    [InlineData(SectionAxisDesignation.Y, 0)]
    [InlineData(SectionAxisDesignation.U, 31)]
    public void CantileverUsesContourInertiaAndModulus(SectionAxisDesignation axis, double angle)
    {
        const double width = .04;
        const double height = .08;
        const double force = 1000;
        const double length = SolverTestSupport.L;
        var section = new ContourSectionDefinition(new SectionGeometry(Rectangle(width, height))).Rotated(angle);
        var inertia = width * Math.Pow(height, 3) / 12;
        var model = AxisBeam(section, axis, [Point(length, -force)]);
        var outcome = BeamAnalysis.Analyze(model);
        Assert.True(outcome.IsSuccess);
        var result = Assert.IsType<BeamAnalysisResult>(outcome.Result);
        Assert.Same(section, result.Beam.Section);
        var extrema = result.Solution.Extrema;
        NumericAssert.Close(force * length * length * length / (3 * E * inertia), Math.Max(
            Math.Abs(extrema.MinimumTransverseDisplacement.Value.Meters),
            Math.Abs(extrema.MaximumTransverseDisplacement.Value.Meters)));
        NumericAssert.Close(force * length * (height / 2) / inertia, result.Engineering.MaximumBendingStress.Pascals);

        if (angle != 0)
            Assert.Throws<ArgumentException>("bendingAxis", () => AxisBeam(section, SectionAxisDesignation.Y));
    }

    internal static void AssertAxes(ISectionDefinition section, SectionAxisDesignation first, SectionAxisDesignation second) =>
        Assert.Equal(new[] { first, second }, section.Axes.Select(axis => axis.AxisDesignation));

    private static double Coupling(SectionGeometryProperties p) =>
        Math.Abs(p.Iyz.MetersToTheFourth) / Math.Sqrt(p.Iy.MetersToTheFourth) / Math.Sqrt(p.Iz.MetersToTheFourth);

    private static double RoundedWallArea(double w, double h, double r, double t) =>
        t * (2 * (w + h) - 4 * t - (4 - Math.PI) * (2 * r - t));

    private static double RoundedWallInertia(double w, double h, double r, double t)
    {
        // Decompose a rounded rectangle into a middle rectangle, two strips and four quarter disks.
        // The middle height and the distances of the disk centers from the axes are constant under inset.
        var middleHeight = h - 2 * r;
        var cornerZ = middleHeight / 2;
        var twiceStripZ = h - r;
        var inner = r - t;
        var squared = t * (r + inner);
        var cubed = t * (r * r + r * inner + inner * inner);
        var fourth = squared * (r * r + inner * inner);
        var stripOffset = t * (twiceStripZ * twiceStripZ + inner * (2 * twiceStripZ - t));

        return 2 * t * Math.Pow(middleHeight, 3) / 12 +
            2 * (w - 2 * r) * (cubed / 12 + stripOffset / 4) +
            4 * (Math.PI * fourth / 16 + 2 * cornerZ * cubed / 3 + Math.PI * squared * cornerZ * cornerZ / 4);
    }
}
