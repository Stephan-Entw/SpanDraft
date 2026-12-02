using SpanDraft.Core.Sections;
using SpanDraft.Core.Sections.Geometry;
using Xunit;
using static SpanDraft.Tests.GeometryArithmeticTests;
using Rational = SpanDraft.Tests.SolverExactNumber;

namespace SpanDraft.Tests;

public sealed class GeometryTransformedAxesTests
{
    [Theory]
    [InlineData(-45, 1, SectionAxisDesignation.Y, SectionAxisDesignation.Z)]
    [InlineData(-45, 45, SectionAxisDesignation.U, SectionAxisDesignation.V)]
    [InlineData(-48, 37, SectionAxisDesignation.Y, SectionAxisDesignation.Z)]
    public void RotationPreservesMappedSupportAndRecomputesOfferedAxes(
        int gapExponent, double degrees, SectionAxisDesignation first, SectionAxisDesignation second)
    {
        var h = 5 * (1 + Math.ScaleB(1, gapExponent));
        var original = Rectangle(h);
        Assert.Equal(SectionAxisDesignation.Y, original.Axes[0].AxisDesignation);
        var rotated = original.Rotated(degrees);
        Assert.Equal([first, second], rotated.Axes.Select(a => a.AxisDesignation));
        var (s, c) = Math.SinCos(degrees * (Math.PI / 180));
        var center = rotated.GeometryProperties.Centroid;
        var support = rotated.Geometry.OuterContour.Segments.Max(edge =>
            -s * (edge.Start.Y.Meters - center.Y.Meters) + c * (edge.Start.Z.Meters - center.Z.Meters));
        AssertNear(h / 2, support);
        AssertNear(original.GeometryProperties.I1.MetersToTheFourth, rotated.GeometryProperties.I1.MetersToTheFourth);
        if (gapExponent == -48)
        {
            Assert.Equal(0, rotated.GeometryProperties.PrincipalAxisAngleRadians);
            // The chosen global Y axis sees the diagonal of the rotated profile.
            Assert.InRange(rotated.GetAxis(first).PositiveSectionModulus.CubicMeters /
                original.GetAxis(first).PositiveSectionModulus.CubicMeters, 0.70, 0.73);
        }
    }

    [Fact]
    public void DyadicRectangleImageHasItsOwnPrincipalDirectionAndModuli()
    {
        // Recorded binary64 vertices of the 45-degree transformation.
        // Reference values use direct Green integrals of these exact vertices.
        var represented = Definition([(0, 0), (3.5355339059327378, 3.5355339059327373),
            (-9.993080584344902e-14, 7.071067811865576), (-3.5355339059328377, 3.5355339059328386)]);
        var angle = represented.GeometryProperties.PrincipalAxisAngleRadians;
        AssertNear(0.784294471318654, angle);
        Assert.InRange((Math.PI / 4 - angle) * (180 / Math.PI), 0.0632, 0.0633);
        var w = represented.GetAxis(SectionAxisDesignation.U).PositiveSectionModulus.CubicMeters;
        AssertNear(20.810377763838936, w);
        var ideal = Rectangle(5 * (1 + Math.ScaleB(1, -45))).GetAxis(SectionAxisDesignation.Y);
        Assert.InRange(w / ideal.PositiveSectionModulus.CubicMeters - 1, -0.001103, -0.001101);
    }

    [Fact]
    public void MappedDirectionUsesItsTensorMomentEvenUnderTheIsotropyConvention()
    {
        var h = 5 * (1 + Math.ScaleB(1, -48));
        var original = Rectangle(h);
        GeometryIntegration.CalculateForContour(original.Geometry, out _, out _, out var measure);
        var one = GeometryBounds.Exact(1, 128);
        var five = GeometryBounds.Exact(5, 128);
        var axis = new GeometryVector(one * GeometryBounds.Exact(3, 128) / five, one.ScaleB(2) / five);
        var result = GeometryTransformCheck.MomentAbout(measure, axis).ScaleB(4 * measure.Exponent);

        var b = Rational.Integer(5);
        var height = Rational.From(h);
        var iy = b * height * height * height / Rational.Integer(12);
        var iz = height * b * b * b / Rational.Integer(12);
        Contains(result, (Rational.Integer(9) * iy + Rational.Integer(16) * iz) / Rational.Integer(25));
        Assert.Equal(0, original.GeometryProperties.PrincipalAxisAngleRadians);
    }

    private static ContourSectionDefinition Rectangle(double h) => Definition([(0, 0), (5, 0), (5, h), (0, h)]);

    private static ContourSectionDefinition Definition((double Y, double Z)[] vertices)
    {
        var points = vertices.Select(point => SectionPoint.FromMeters(point.Y, point.Z)).ToArray();
        return new(new(new SectionContour(points.Select((point, i) => new SectionLine(point, points[(i + 1) % points.Length])))));
    }

    private static void AssertNear(double expected, double actual) =>
        Assert.True(Math.Abs(actual - expected) <= Math.Abs(expected) * Math.ScaleB(1, -44),
            $"Expected {expected:R}, got {actual:R}.");
}
