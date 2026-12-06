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
        var j = InstalledSectionTensor.For(Rectangle(), A(sign * Alpha));
        Near(73.0 / 150, j.Iz.MetersToTheFourth, 1);
        Near(sign * 6.0 / 25, j.Iyz.MetersToTheFourth, 1);
        Near(26.0 / 75, j.Iy.MetersToTheFourth, 1);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(-1)]
    public void ThePrincipalConstructionReproducesTheFrozenRotatedRectangle(int sign)
    {
        // The rectangle has I1 = 2/3 along e1 = -z (phi = -pi/2) and I2 = 1/6, so beta = a - pi/2.
        var j = InstalledSectionTensor.FromPrincipal(I(2.0 / 3), I(1.0 / 6), -Math.PI / 2, A(sign * Alpha));
        Near(73.0 / 150, j.Iz.MetersToTheFourth, 1);
        Near(sign * 6.0 / 25, j.Iyz.MetersToTheFourth, 1);
        Near(26.0 / 75, j.Iy.MetersToTheFourth, 1);
    }

    [Fact]
    public void SharpLMatchesTheFrozenTensorAndMirrorsItBitForBitAtQuarterTurns()
    {
        // Hand-derived principal values of the sharp L: I1 = 11/12 + 1/3 = 5/4, I2 = 7/12, phi = pi/4.
        var principal = InstalledSectionTensor.FromPrincipal(I(5.0 / 4), I(7.0 / 12), Math.PI / 4, SectionInstallation.Zero);
        Near(11.0 / 12, principal.Iz.MetersToTheFourth, 4); Near(11.0 / 12, principal.Iy.MetersToTheFourth, 4);
        Near(-1.0 / 3, principal.Iyz.MetersToTheFourth, 4);

        var section = SharpL();
        var j0 = InstalledSectionTensor.For(section, SectionInstallation.Zero);
        Near(11.0 / 12, j0.Iz.MetersToTheFourth, 4); Near(11.0 / 12, j0.Iy.MetersToTheFourth, 4);
        Near(-1.0 / 3, j0.Iyz.MetersToTheFourth, 4);
        Assert.Equal(j0, InstalledSectionTensor.For(section, SectionInstallation.HalfTurn));
        foreach (var turn in new[] { SectionInstallation.QuarterTurn, A(-Math.PI / 2) })
        {
            var quarter = InstalledSectionTensor.For(section, turn);
            Assert.Equal(Bits(-j0.Iyz.MetersToTheFourth), Bits(quarter.Iyz.MetersToTheFourth));
            Assert.Equal(j0.Iy, quarter.Iz);
            Assert.Equal(j0.Iz, quarter.Iy);
        }
    }

    [Fact]
    public void PrincipalAxisConversionsOfARealAngleAreExactlyDiagonal()
    {
        // An unequal-leg angle with a nontrivial principal axis angle. Rotating its rounded coordinate moments
        // would leave roundoff coupling and perturbed diagonal entries; the principal construction must not.
        var section = new AngleSectionGeometry(M(0.1), M(0.06), M(0.008), M(0.01));
        var properties = section.GeometryProperties;
        double phi = properties.PrincipalAxisAngleRadians;
        Assert.NotEqual(0, phi);
        foreach (var u in new[] { SectionInstallation.FromPlanarAxis(section, SectionAxisDesignation.U), A(Math.PI - phi) })
        {
            var j = InstalledSectionTensor.For(section, u);
            Assert.Equal((properties.I2, Bits(0.0), properties.I1), (j.Iz, Bits(j.Iyz.MetersToTheFourth), j.Iy));
        }
        foreach (var v in new[] { SectionInstallation.FromPlanarAxis(section, SectionAxisDesignation.V), A(-Math.PI / 2 - phi) })
        {
            var j = InstalledSectionTensor.For(section, v);
            Assert.Equal((properties.I1, Bits(0.0), properties.I2), (j.Iz, Bits(j.Iyz.MetersToTheFourth), j.Iy));
        }
    }

    [Theory]
    [InlineData(Math.PI / 6)]
    [InlineData(-1.2)] // Here fl(fl(pi/2 - phi) + phi) differs from pi/2: only the alignment branch keeps V exact.
    public void ExtremeAnisotropyKeepsTheSmallPrincipalMomentAtPrincipalAlignment(double phi)
    {
        // I1 / I2 = 1e18 with a nontrivial principal axis angle. In global components the small eigenvalue is far
        // below the rounding of the large entries, so rotating raw Iy/Iz/Iyz back can corrupt or lose it. The
        // principal construction must return I1 and I2 exactly when a principal axis is aligned with y or z.
        var i1 = I(1);
        var i2 = I(1e-18);
        foreach (var u in new[] { A(-phi), A(Math.PI - phi) })
        {
            var j = InstalledSectionTensor.FromPrincipal(i1, i2, phi, u);
            Assert.Equal((Bits(1e-18), Bits(0.0), Bits(1.0)),
                (Bits(j.Iz.MetersToTheFourth), Bits(j.Iyz.MetersToTheFourth), Bits(j.Iy.MetersToTheFourth)));
        }
        foreach (var v in new[] { A(Math.PI / 2 - phi), A(-Math.PI / 2 - phi) })
        {
            var j = InstalledSectionTensor.FromPrincipal(i1, i2, phi, v);
            Assert.Equal((Bits(1.0), Bits(0.0), Bits(1e-18)),
                (Bits(j.Iz.MetersToTheFourth), Bits(j.Iyz.MetersToTheFourth), Bits(j.Iy.MetersToTheFourth)));
        }

        // The exact installation turns stay bitwise mirrors of J(0). At 1e18 the unaligned global components are
        // no longer positive definite in Binary64, so the mirror is checked at a representable anisotropy of 1e10.
        var moderate = I(1e-10);
        var j0 = InstalledSectionTensor.FromPrincipal(i1, moderate, phi, SectionInstallation.Zero);
        Assert.Equal(j0, InstalledSectionTensor.FromPrincipal(i1, moderate, phi, SectionInstallation.HalfTurn));
        foreach (var turn in new[] { SectionInstallation.QuarterTurn, A(-Math.PI / 2) })
        {
            var quarter = InstalledSectionTensor.FromPrincipal(i1, moderate, phi, turn);
            Assert.Equal((j0.Iy, Bits(-j0.Iyz.MetersToTheFourth), j0.Iz), (quarter.Iz, Bits(quarter.Iyz.MetersToTheFourth), quarter.Iy));
        }
    }

    [Theory]
    [InlineData(0.1)]
    [InlineData(-1.3)]
    [InlineData(2.7)]
    public void AStronglyAnisotropicTensorAtAGeneralAngleStaysPositiveDefiniteWithinItsPrincipalBounds(double radians)
    {
        // Diagonal entries of a symmetric tensor lie between its eigenvalues (here up to a few ulps of I1).
        var j = InstalledSectionTensor.FromPrincipal(I(1), I(1e-10), Math.PI / 6, A(radians));
        foreach (double diagonal in new[] { j.Iz.MetersToTheFourth, j.Iy.MetersToTheFourth })
            Assert.True(diagonal >= 1e-10 && diagonal <= 1 + 1e-15, $"diagonal {diagonal}");
        Near(1 + 1e-10, j.Iz.MetersToTheFourth + j.Iy.MetersToTheFourth, 4);
        Assert.True(Math.Abs(j.Iyz.MetersToTheFourth) < Math.Sqrt(j.Iy.MetersToTheFourth) * Math.Sqrt(j.Iz.MetersToTheFourth));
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
        Assert.Equal(Bits(0.0), Bits(InstalledSectionTensor.FromComponents(I(scale), I(scale), P(limit)).Iyz.MetersToTheFourth));
        Assert.Equal(Bits(0.0), Bits(InstalledSectionTensor.FromComponents(I(scale), I(scale), P(-limit / 2)).Iyz.MetersToTheFourth));
        double above = Math.BitIncrement(limit);
        Assert.Equal(above, InstalledSectionTensor.FromComponents(I(scale), I(scale), P(above)).Iyz.MetersToTheFourth);
        Assert.Equal(-2 * limit, InstalledSectionTensor.FromComponents(I(scale), I(scale), P(-2 * limit)).Iyz.MetersToTheFourth);
    }

    [Fact]
    public void StronglyAnisotropicCouplingIsKeptWhereAMaximumBasedRuleWouldDeleteIt()
    {
        // Iy / Iz = 1e12; the coupling is 1e-10 of the geometric mean 1e6, far above the roundoff budget, but only
        // 1e-16 of max(Iy, Iz), which a maximum-based rule would have set to zero.
        var j = InstalledSectionTensor.FromComponents(I(1), I(1e12), P(1e-4));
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
        var j = InstalledSectionTensor.FromPrincipal(I(2), I(2), 0, A(radians));
        Assert.Equal(Bits(0.0), Bits(j.Iyz.MetersToTheFourth));
    }

    [Fact]
    public void ADomainSectionExposingYAndZKeepsZeroCouplingEvenIfItsGeometryMeasuresAProductMoment()
    {
        // As an imported contour may do: the domain classified the product moment as zero and exposes Y/Z, while
        // the geometry still carries a measured Iyz. Only the axes are authoritative.
        var axes = Rectangle();
        var geometry = SharpL();
        Assert.NotEqual(0.0, geometry.GeometryProperties.Iyz.MetersToTheFourth);
        var section = new SameAxesOtherGeometry(axes, geometry);
        var iy = axes.GetAxis(SectionAxisDesignation.Y).SecondMomentOfArea;
        var iz = axes.GetAxis(SectionAxisDesignation.Z).SecondMomentOfArea;

        var j0 = InstalledSectionTensor.For(section, SectionInstallation.Zero);
        Assert.Equal((iz, Bits(0.0), iy), (j0.Iz, Bits(j0.Iyz.MetersToTheFourth), j0.Iy));
        var quarter = InstalledSectionTensor.For(section, SectionInstallation.QuarterTurn);
        Assert.Equal((iy, Bits(0.0), iz), (quarter.Iz, Bits(quarter.Iyz.MetersToTheFourth), quarter.Iy));
        Assert.Equal(InstalledSectionTensor.For(axes, A(0.4)), InstalledSectionTensor.For(section, A(0.4)));
    }

    private sealed class SameAxesOtherGeometry(IGeometricSectionDefinition axes, IGeometricSectionDefinition geometry)
        : IGeometricSectionDefinition
    {
        public Area Area => axes.Area;
        public IReadOnlyList<SectionAxisProperties> Axes => axes.Axes;
        public SectionAxisProperties GetAxis(SectionAxisDesignation axisDesignation) => axes.GetAxis(axisDesignation);
        public SpanDraft.Core.Sections.Geometry.SectionGeometry Geometry => geometry.Geometry;
        public SpanDraft.Core.Sections.Geometry.SectionGeometryProperties GeometryProperties => geometry.GeometryProperties;
    }

    [Theory]
    [InlineData(2.0)]
    [InlineData(-2.0)]
    [InlineData(1.0)]
    [InlineData(-1.0)]
    public void IndefiniteOrSemidefiniteComponentsAreRejected(double iyz) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => InstalledSectionTensor.FromComponents(I(1), I(1), P(iyz)));

    [Fact]
    public void AValidTensorWhoseRoundedComponentsAreSemidefiniteIsRejectedAsUnrepresentable()
    {
        // [[1, 1 - 2^-60], [1 - 2^-60, 1]] has eigenvalues 2 - 2^-60 and 2^-60 > 0, but its product moment rounds
        // to exactly 1 in Binary64. Core rejects the semidefinite representation deterministically.
        double product = 1 - Math.ScaleB(1, -60);
        Assert.Equal(1.0, product);
        Assert.Throws<ArgumentOutOfRangeException>(() => InstalledSectionTensor.FromComponents(I(1), I(1), P(product)));
        // The largest representable coupling below the semidefinite limit stays valid.
        double below = Math.BitDecrement(1.0);
        Assert.Equal(below, InstalledSectionTensor.FromComponents(I(1), I(1), P(below)).Iyz.MetersToTheFourth);
    }

    [Fact]
    public void InvalidPrincipalInputsAreRejected()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => InstalledSectionTensor.FromPrincipal(I(1), I(2), 0, default));
        Assert.Throws<ArgumentOutOfRangeException>(() => InstalledSectionTensor.FromPrincipal(I(1), default, 0, default));
        Assert.Throws<ArgumentOutOfRangeException>(() => InstalledSectionTensor.FromPrincipal(default, default, 0, default));
        Assert.Throws<ArgumentOutOfRangeException>(() => InstalledSectionTensor.FromPrincipal(I(2), I(1), Math.PI / 2, default));
        Assert.Throws<ArgumentOutOfRangeException>(() => InstalledSectionTensor.FromPrincipal(I(2), I(1), Math.BitDecrement(-Math.PI / 2), default));
        Assert.Throws<ArgumentOutOfRangeException>(() => InstalledSectionTensor.FromPrincipal(I(2), I(1), double.NaN, default));
        // The lower end of the principal angle range is valid.
        var vertical = InstalledSectionTensor.FromPrincipal(I(2), I(1), -Math.PI / 2, default);
        Assert.Equal((I(2), I(1)), (vertical.Iz, vertical.Iy));
    }

    [Fact]
    public void NonPositiveDiagonalInputsAreRejected()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => InstalledSectionTensor.FromComponents(default, I(1), default));
        Assert.Throws<ArgumentOutOfRangeException>(() => InstalledSectionTensor.FromComponents(I(1), default, default));
        Assert.Throws<ArgumentNullException>(() => InstalledSectionTensor.For(null!, default));
    }
}
