using SpanDraft.Core.Beams;
using SpanDraft.Core.Sections;
using SpanDraft.Core.Sections.Parametric;
using SpanDraft.Core.Units;
using Xunit;

namespace SpanDraft.Tests;

/// <summary>
/// DEV-96: J(a) = R(a) J0 R(a)^T with the frozen Etappe-0 signs. Expected values are the frozen literals of
/// docs/COUPLED_BENDING.md, never values produced by the transform under test.
/// </summary>
public sealed class InstalledSectionTensorTests
{
    private static Length M(double meters) => Length.FromMeters(meters);
    private static long Bits(double value) => BitConverter.DoubleToInt64Bits(value);
    private static SecondMomentOfArea I(double value) => SecondMomentOfArea.FromMetersToTheFourth(value);
    private static ProductMomentOfArea P(double value) => ProductMomentOfArea.FromMetersToTheFourth(value);
    private static SectionInstallation A(double radians) => SectionInstallation.FromRadians(radians);

    // The rational rotation of the fixtures: cos = 4/5, sin = 3/5.
    private static readonly double Alpha = Math.Atan2(3, 4);

    // The 64 x 2^-52 rounding budget of the geometry contract.
    private static readonly double Roundoff = Math.ScaleB(1, -46);

    // Binary64 sine and cosine of a rounded angle and up to three products: a few ulps of the largest entry.
    private static void Near(double expected, double actual, double scale) =>
        Assert.True(Math.Abs(expected - actual) <= 1e-15 * scale, $"expected {expected}, actual {actual}");

    private static RectangleSectionGeometry Rectangle() => new(M(2), M(1));
    private static AngleSectionGeometry SharpL() => new(M(2), M(2), M(1), M(0));

    [Fact]
    public void RectangleAtExactQuarterAndHalfTurnsPermutesItsCoordinateMomentsBitForBit()
    {
        var section = Rectangle();
        double iy = section.GetAxis(SectionAxisDesignation.Y).SecondMomentOfArea.MetersToTheFourth;
        double iz = section.GetAxis(SectionAxisDesignation.Z).SecondMomentOfArea.MetersToTheFourth;
        // The geometry kernel reproduces J0 = [[2/3, 0], [0, 1/6]] to its rounding budget.
        Near(2.0 / 3, iz, 1); Near(1.0 / 6, iy, 1);

        foreach (var turn in new[] { SectionInstallation.Zero, SectionInstallation.HalfTurn })
        {
            var j = InstalledSectionTensor.For(section, turn);
            Assert.Equal((Bits(iz), Bits(0.0), Bits(iy)), (Bits(j.Iz.MetersToTheFourth), Bits(j.Iyz.MetersToTheFourth), Bits(j.Iy.MetersToTheFourth)));
        }
        foreach (var turn in new[] { SectionInstallation.QuarterTurn, A(-Math.PI / 2) })
        {
            var j = InstalledSectionTensor.For(section, turn);
            Assert.Equal((Bits(iy), Bits(0.0), Bits(iz)), (Bits(j.Iz.MetersToTheFourth), Bits(j.Iyz.MetersToTheFourth), Bits(j.Iy.MetersToTheFourth)));
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(-1)]
    public void RationalRotationOfTheRectangleMatchesTheFrozenTensorAndItsMirror(int sign)
    {
        var j = InstalledSectionTensor.Install(I(2.0 / 3), I(1.0 / 6), default, A(sign * Alpha));
        Near(73.0 / 150, j.Iz.MetersToTheFourth, 1);
        Near(sign * 6.0 / 25, j.Iyz.MetersToTheFourth, 1);
        Near(26.0 / 75, j.Iy.MetersToTheFourth, 1);
    }

    [Fact]
    public void SharpLKeepsItsGeometricProductMomentAndMirrorsItAtAQuarterTurn()
    {
        var section = SharpL();
        var j0 = InstalledSectionTensor.For(section, SectionInstallation.Zero);
        // U/V sections pass the geometric product moment through unchanged.
        Assert.Equal(section.GeometryProperties.Iyz, j0.Iyz);
        Assert.Equal(section.GeometryProperties.Iz, j0.Iz);
        Assert.Equal(section.GeometryProperties.Iy, j0.Iy);
        Near(11.0 / 12, j0.Iz.MetersToTheFourth, 4); Near(11.0 / 12, j0.Iy.MetersToTheFourth, 4);
        Near(-1.0 / 3, j0.Iyz.MetersToTheFourth, 4);

        var quarter = InstalledSectionTensor.For(section, SectionInstallation.QuarterTurn);
        Assert.Equal(Bits(-j0.Iyz.MetersToTheFourth), Bits(quarter.Iyz.MetersToTheFourth));
        Near(1.0 / 3, quarter.Iyz.MetersToTheFourth, 4);
        Assert.Equal(j0.Iy, quarter.Iz);
        Assert.Equal(j0.Iz, quarter.Iy);
    }

    [Fact]
    public void CoordinateAxisSectionsNeverResurrectAProductMoment()
    {
        ISectionDefinition[] sections =
        [
            Rectangle(),
            new USectionGeometry(M(0.2), M(0.075), M(0.0085), M(0.0115), M(0.0115)),
            new TSectionGeometry(M(0.1), M(0.1), M(0.011), M(0.011), M(0.011)),
            new ISectionGeometry(M(0.3), M(0.15), M(0.0071), M(0.0107), M(0.015)),
            new RectangularHollowSectionGeometry(M(0.1), M(0.05), M(0.004), M(0.008))
        ];
        foreach (IGeometricSectionDefinition section in sections)
        {
            var j = InstalledSectionTensor.For(section, SectionInstallation.Zero);
            Assert.Equal(Bits(0.0), Bits(j.Iyz.MetersToTheFourth));
            Assert.Equal(section.GetAxis(SectionAxisDesignation.Z).SecondMomentOfArea, j.Iz);
            Assert.Equal(section.GetAxis(SectionAxisDesignation.Y).SecondMomentOfArea, j.Iy);
        }
    }

    [Theory]
    [InlineData(1.0)]
    [InlineData(1e-12)]
    [InlineData(1e12)]
    public void CouplingAtOrBelowTheDimensionlessRoundoffBecomesExactlyZeroAtEveryScale(double scale)
    {
        // With Iy = Iz = scale the geometric mean is the scale itself.
        double limit = Roundoff * scale;
        Assert.Equal(Bits(0.0), Bits(InstalledSectionTensor.Install(I(scale), I(scale), P(limit), default).Iyz.MetersToTheFourth));
        Assert.Equal(Bits(0.0), Bits(InstalledSectionTensor.Install(I(scale), I(scale), P(-limit / 2), default).Iyz.MetersToTheFourth));
        double above = Math.BitIncrement(limit);
        Assert.Equal(above, InstalledSectionTensor.Install(I(scale), I(scale), P(above), default).Iyz.MetersToTheFourth);
        Assert.Equal(-2 * limit, InstalledSectionTensor.Install(I(scale), I(scale), P(-2 * limit), default).Iyz.MetersToTheFourth);
    }

    [Fact]
    public void StronglyAnisotropicCouplingIsKeptWhereAMaximumBasedRuleWouldDeleteIt()
    {
        // Iy / Iz = 1e12; the coupling is 1e-10 of the geometric mean 1e6, far above the roundoff budget, but only
        // 1e-16 of max(Iy, Iz), which a maximum-based rule would have set to zero.
        var j = InstalledSectionTensor.Install(I(1), I(1e12), P(1e-4), default);
        Assert.Equal(1e-4, j.Iyz.MetersToTheFourth);
        Assert.True(1e-4 <= Roundoff * 1e12);
    }

    [Theory]
    [InlineData(0.3)]
    [InlineData(-0.3)]
    [InlineData(2.9)]
    [InlineData(-2.9)]
    public void AnExactlyIsotropicTensorHasExactlyNoCouplingAtAnyAngle(double radians)
    {
        var j = InstalledSectionTensor.Install(I(2), I(2), default, A(radians));
        Assert.Equal(Bits(0.0), Bits(j.Iyz.MetersToTheFourth));
    }

    [Fact]
    public void NonPositiveDiagonalInputsAreRejected()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => InstalledSectionTensor.Install(default, I(1), default, default));
        Assert.Throws<ArgumentOutOfRangeException>(() => InstalledSectionTensor.Install(I(1), default, default, default));
        Assert.Throws<ArgumentNullException>(() => InstalledSectionTensor.For(null!, default));
    }
}
