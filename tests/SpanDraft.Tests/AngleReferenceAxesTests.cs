using SpanDraft.Core.Sections;
using SpanDraft.Core.Sections.Parametric;
using SpanDraft.Core.Units;
using Xunit;

namespace SpanDraft.Tests;

/// <summary>The display-only y/z values of an angle section against a hand-composed two-rectangle reference.</summary>
public class AngleReferenceAxesTests
{
    private static (double Iy, double Iz, double Iyz, double Cy, double Cz) Composed(double b, double h, double t)
    {
        // Horizontal leg y 0..b, z 0..t; vertical leg y 0..t, z t..h (parallel-axis theorem, no radius).
        var a1 = b * t; var y1 = b / 2; var z1 = t / 2;
        var a2 = t * (h - t); var y2 = t / 2; var z2 = t + (h - t) / 2;
        var a = a1 + a2;
        var cy = (a1 * y1 + a2 * y2) / a;
        var cz = (a1 * z1 + a2 * z2) / a;
        double Iy(double w, double d, double zc) => w * d * d * d / 12 + w * d * Math.Pow(zc - cz, 2);
        double Iz(double w, double d, double yc) => d * w * w * w / 12 + w * d * Math.Pow(yc - cy, 2);
        var iy = Iy(b, t, z1) + Iy(t, h - t, z2);
        var iz = Iz(b, t, y1) + Iz(t, h - t, y2);
        var iyz = a1 * (y1 - cy) * (z1 - cz) + a2 * (y2 - cy) * (z2 - cz);
        return (iy, iz, iyz, cy, cz);
    }

    [Theory]
    [InlineData(0.060, 0.040, 0.006)]
    [InlineData(0.100, 0.100, 0.010)]
    [InlineData(0.040, 0.090, 0.005)]
    public void SharpAngleMatchesComposedRectangles(double b, double h, double t)
    {
        var angle = new AngleSectionGeometry(Length.FromMeters(b), Length.FromMeters(h), Length.FromMeters(t), Length.FromMeters(0));
        var (iy, iz, iyz, cy, cz) = Composed(b, h, t);
        var axes = angle.ReferenceAxes;
        Assert.Equal(iy, axes.Iy.MetersToTheFourth, 12);
        Assert.Equal(iz, axes.Iz.MetersToTheFourth, 12);
        Assert.Equal(iyz, axes.Iyz.MetersToTheFourth, 12);
        // Positive side is +z for y-y and +y for z-z.
        Assert.Equal(iy / (h - cz), axes.WyPositive.CubicMeters, 9);
        Assert.Equal(iy / cz, axes.WyNegative.CubicMeters, 9);
        Assert.Equal(iz / (b - cy), axes.WzPositive.CubicMeters, 9);
        Assert.Equal(iz / cy, axes.WzNegative.CubicMeters, 9);
    }

    [Fact]
    public void SolverAxesStayThePrincipalAxesAndRadiusKeepsTheTensorInvariants()
    {
        var angle = new AngleSectionGeometry(Length.FromMeters(0.06), Length.FromMeters(0.04), Length.FromMeters(0.006), Length.FromMeters(0.006));
        Assert.Equal([SectionAxisDesignation.U, SectionAxisDesignation.V], angle.Axes.Select(a => a.AxisDesignation));
        var p = angle.GeometryProperties;
        var axes = angle.ReferenceAxes;
        // Independent invariants of the second-moment tensor: trace and determinant.
        Assert.Equal(p.I1.MetersToTheFourth + p.I2.MetersToTheFourth, axes.Iy.MetersToTheFourth + axes.Iz.MetersToTheFourth, 12);
        var det = axes.Iy.MetersToTheFourth * axes.Iz.MetersToTheFourth - Math.Pow(axes.Iyz.MetersToTheFourth, 2);
        var expectedDet = p.I1.MetersToTheFourth * p.I2.MetersToTheFourth;
        Assert.True(Math.Abs(det - expectedDet) <= 1e-9 * expectedDet);
        Assert.Same(axes, angle.ReferenceAxes);
    }
}
