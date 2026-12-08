using SpanDraft.Core.Beams;
using SpanDraft.Core.Sections;
using SpanDraft.Core.Sections.Parametric;
using SpanDraft.Core.Units;
using Xunit;
using static SpanDraft.Tests.ExactTensorOracle;

namespace SpanDraft.Tests;

/// <summary>
/// DEV-96: the installed tensor J = R(beta) diag(I2, I1) R(beta)^T with the frozen Etappe-0 signs. Expected values are
/// frozen literals of docs/COUPLED_BENDING.md or come from <see cref="ExactTensorOracle"/>, never from the transform
/// under test. Three error contracts are checked separately: E1 the direction against the mathematical angle, E2 the
/// deliberate canonicalization, E3 the projection against the authoritative representation.
/// </summary>
public sealed class InstalledSectionTensorTests
{
    private static Length M(double meters) => Length.FromMeters(meters);
    private static long Bits(double value) => BitConverter.DoubleToInt64Bits(value);
    private static SecondMomentOfArea I(double value) => SecondMomentOfArea.FromMetersToTheFourth(value);
    private static SectionInstallation A(double radians) => SectionInstallation.FromRadians(radians);
    private static InstalledSectionTensor Principal(double i1, double i2, double phi, double installation) =>
        InstalledSectionTensor.FromPrincipal(I(i1), I(i2), phi, A(installation));

    private static (double Iz, double Iyz, double Iy) Projected(InstalledSectionTensor j) =>
        (j.Projection.Iz.MetersToTheFourth, j.Projection.Iyz.MetersToTheFourth, j.Projection.Iy.MetersToTheFourth);

    private static (long, long, long) ProjectedBits(InstalledSectionTensor j)
    {
        var (iz, iyz, iy) = Projected(j);
        return (Bits(iz), Bits(iyz), Bits(iy));
    }

    // The rational rotation of the fixtures: cos = 4/5, sin = 3/5.
    private static readonly double Alpha = Math.Atan2(3, 4);
    private static readonly double U = Math.ScaleB(1, -53);
    private static readonly Q Underflow = Pow2(-1073);

    // Binary64 sine and cosine of a rounded angle: a few ulps of the largest entry.
    private static void Near(double expected, double actual, double scale) =>
        Assert.True(Math.Abs(expected - actual) <= 1e-15 * scale, $"expected {expected}, actual {actual}");

    private static RectangleSectionGeometry Rectangle() => new(M(2), M(1));
    private static AngleSectionGeometry SharpL() => new(M(2), M(2), M(1), M(0));

    /// <summary>
    /// Checks a tensor built from (i1, i2, phi, installation) against the exact oracle: E3 always, E1 and the total
    /// 16u bound when coupled, the E2 bounds when canonicalized.
    /// </summary>
    private static void AssertContract(double i1, double i2, double phi, double installation, InstalledSectionTensor j)
    {
        Assert.Equal((I(i1), I(i2)), (j.I1, j.I2));
        var (iz, iyz, iy) = Projected(j);
        var represented = Represented(i1, i2, j.Axis1Y, j.Axis1Z);
        // E3: the projection against the authoritative representation, exactly and without library sine, in the
        // documented relative units of u = 2^-53 plus the documented absolute underflow allowance.
        Within(iz, represented.Iz, 8, Underflow, "E3 Iz");
        Within(iy, represented.Iy, 8, Underflow, "E3 Iy");
        Within(iyz, represented.Iyz, 6, Underflow, "E3 Iyz");
        Assert.InRange(iz, i2, i1);
        Assert.InRange(iy, i2, i1);

        var (cos, sin, residual) = Installed(phi, installation);
        var exact = Tensor(i1, i2, cos, sin);
        Assert.Equal(j.Axis1Y == 0 || j.Axis1Z == 0, j.IsDecoupled);
        if (!j.IsDecoupled)
        {
            // The decision was made on this representation: it must fail the frozen criterion exactly.
            Assert.False(IsRoundoffCoupling(represented));
            // E1: the direction deviates from the exact axis by at most 4u |r| plus half the smallest subnormal.
            Q y = Exact(j.Axis1Y), z = Exact(j.Axis1Z);
            Assert.True((y * cos + z * sin).Sign > 0, "direction in the wrong half plane");
            Q cross = y * sin - z * cos, bound = Exact(4 * U) * residual.Abs() + Pow2(-1075);
            Assert.True((cross * cross).CompareTo(bound * bound * (y * y + z * z)) <= 0, $"E1 failed for residual {residual.ToDouble()}");
            // Total: E1 and E3 together stay within 16u relative of the mathematical tensor, plus the same allowance.
            Within(iz, exact.Iz, 16, Underflow, "total Iz");
            Within(iy, exact.Iy, 16, Underflow, "total Iy");
            Within(iyz, exact.Iyz, 16, Underflow, "total Iyz");
        }
        else
        {
            Assert.Equal(0.0, represented.Iyz.ToDouble());
            // E2: the removed coupling satisfies the frozen criterion (up to the E1 difference between the decided
            // and the mathematical direction), and each diagonal moved by at most 2^-45 relative.
            Q slack = new Q(1, 1) + Pow2(-40);
            Assert.True((exact.Iyz * exact.Iyz).CompareTo(Pow2(-92) * slack * exact.Iz * exact.Iy) <= 0, "E2 coupling");
            Assert.True((represented.Iz - exact.Iz).Abs().CompareTo(Pow2(-45) * slack * exact.Iz) <= 0, "E2 Iz");
            Assert.True((represented.Iy - exact.Iy).Abs().CompareTo(Pow2(-45) * slack * exact.Iy) <= 0, "E2 Iy");
            // The canonical direction is the unit vector of the nearest quarter turn of the mathematical angle.
            Assert.True(residual.Abs().CompareTo(OraclePiOver2 / new Q(2, 1)) < 0);
            Assert.Equal(NearestCardinal(cos, sin, residual), (j.Axis1Y, j.Axis1Z));
        }
    }

    // The unit vector of the quarter turn beta - r, read from the exact cos and sin of beta.
    private static (double, double) NearestCardinal(Q cos, Q sin, Q residual)
    {
        // cos(beta - r) and sin(beta - r) have exact values in {-1, 0, 1}; the sign of the larger component decides.
        bool alongY = cos.Abs().CompareTo(sin.Abs()) > 0 || residual.IsZero && sin.IsZero;
        return alongY ? ((double)cos.Sign, 0.0) : (0.0, (double)sin.Sign);
    }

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
            Assert.True(j.IsDecoupled);
            Assert.Equal((Bits(iz), Bits(0.0), Bits(iy)), ProjectedBits(j));
        }
        foreach (var turn in new[] { SectionInstallation.QuarterTurn, A(-Math.PI / 2) })
        {
            var j = InstalledSectionTensor.For(section, turn);
            Assert.True(j.IsDecoupled);
            Assert.Equal((Bits(iy), Bits(0.0), Bits(iz)), ProjectedBits(j));
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(-1)]
    public void RationalRotationOfTheRectangleMatchesTheFrozenTensorAndItsMirror(int sign)
    {
        var (iz, iyz, iy) = Projected(InstalledSectionTensor.For(Rectangle(), A(sign * Alpha)));
        Near(73.0 / 150, iz, 1);
        Near(sign * 6.0 / 25, iyz, 1);
        Near(26.0 / 75, iy, 1);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(-1)]
    public void ThePrincipalConstructionReproducesTheFrozenRotatedRectangle(int sign)
    {
        // The rectangle has I1 = 2/3 along e1 = -z (phi = -pi/2, an exact cardinal) and I2 = 1/6.
        var j = Principal(2.0 / 3, 1.0 / 6, -Math.PI / 2, sign * Alpha);
        var (iz, iyz, iy) = Projected(j);
        Near(73.0 / 150, iz, 1);
        Near(sign * 6.0 / 25, iyz, 1);
        Near(26.0 / 75, iy, 1);
        AssertContract(2.0 / 3, 1.0 / 6, -Math.PI / 2, A(sign * Alpha).Radians, j);
    }

    [Fact]
    public void SharpLMatchesTheFrozenTensorAndMirrorsItBitForBitAtQuarterTurns()
    {
        // Hand-derived principal values of the sharp L: I1 = 11/12 + 1/3 = 5/4, I2 = 7/12, phi = pi/4.
        var (pz, pyz, py) = Projected(Principal(5.0 / 4, 7.0 / 12, Math.PI / 4, 0));
        Near(11.0 / 12, pz, 4); Near(11.0 / 12, py, 4); Near(-1.0 / 3, pyz, 4);

        var section = SharpL();
        var j0 = InstalledSectionTensor.For(section, SectionInstallation.Zero);
        var (iz, iyz, iy) = Projected(j0);
        Near(11.0 / 12, iz, 4); Near(11.0 / 12, iy, 4); Near(-1.0 / 3, iyz, 4);
        foreach (var turn in new[] { SectionInstallation.QuarterTurn, A(-Math.PI / 2) })
        {
            var quarter = Projected(InstalledSectionTensor.For(section, turn));
            Assert.Equal((Bits(iy), Bits(-iyz), Bits(iz)), (Bits(quarter.Iz), Bits(quarter.Iyz), Bits(quarter.Iy)));
        }
    }

    [Fact]
    public void PrincipalAxisConversionsOfARealAngleAreExactlyDiagonal()
    {
        // An unequal-leg angle with a nontrivial principal axis angle.
        var section = new AngleSectionGeometry(M(0.1), M(0.06), M(0.008), M(0.01));
        var properties = section.GeometryProperties;
        double phi = properties.PrincipalAxisAngleRadians;
        Assert.NotEqual(0, phi);
        var u = SectionInstallation.FromPlanarAxis(section, SectionAxisDesignation.U);
        var ju = InstalledSectionTensor.For(section, u);
        // U is -phi: the exact sum a + phi is zero, so principal axis 1 lies exactly along +y.
        Assert.Equal((1.0, 0.0), (ju.Axis1Y, ju.Axis1Z));
        Assert.Equal((properties.I2, Bits(0.0), properties.I1), (ju.Projection.Iz, Bits(ju.Projection.Iyz.MetersToTheFourth), ju.Projection.Iy));

        // The dyadic parts cancel before the exact quarter turn is evaluated.
        var v = SectionInstallation.FromPlanarAxis(section, SectionAxisDesignation.V);
        var jv = InstalledSectionTensor.For(section, v);
        Assert.Equal((0.0, 1.0), (jv.Axis1Y, jv.Axis1Z));
        Assert.True(jv.IsDecoupled);
        Assert.Equal((properties.I1, Bits(0.0), properties.I2), (jv.Projection.Iz, Bits(jv.Projection.Iyz.MetersToTheFourth), jv.Projection.Iy));
    }

    [Fact]
    public void ExactVTurnKeepsTheSmallPrincipalMomentWhereItsDisplayAngleCouples()
    {
        const double phi = 0.3;
        var installation = SectionInstallation.FromParts(1, -phi);
        var tensor = InstalledSectionTensor.FromPrincipal(I(100000000), I(1), phi, installation);
        Assert.Equal((0.0, 1.0), (tensor.Axis1Y, tensor.Axis1Z));
        Assert.True(tensor.IsDecoupled);
        Assert.Equal(Bits(1), Bits(tensor.VerticalSecondMoment.MetersToTheFourth));
        Assert.False(Principal(100000000, 1, phi, 1.2707963267948967).IsDecoupled);
    }

    [Theory]
    [InlineData(Math.PI / 6)]
    [InlineData(-1.2)]
    [InlineData(0.9)]
    public void ExtremeAnisotropyKeepsTheSmallPrincipalMomentAndTheRealVResidual(double phi)
    {
        // I1 / I2 = 1e18. U is exactly aligned. V leaves a residual angle of about 1e-16 rad that is mechanically real
        // at this anisotropy: it is kept and matches the oracle instead of being snapped.
        var u = Principal(1, 1e-18, phi, -phi);
        Assert.Equal((Bits(1e-18), Bits(0.0), Bits(1.0)), ProjectedBits(u));
        double v = (InstallationAngle.Cardinal(1) + -InstallationAngle.FromRadians(phi)).NearestCanonicalRadians();
        var jv = Principal(1, 1e-18, phi, v);
        AssertContract(1, 1e-18, phi, v, jv);
        Assert.False(jv.IsDecoupled);
        Assert.Equal(1e-18, jv.I2.MetersToTheFourth);

        // The exact installation turns stay bitwise mirrors of J(0).
        var j0 = Principal(1, 1e-10, phi, 0);
        Assert.Equal(ProjectedBits(j0), ProjectedBits(Principal(1, 1e-10, phi, Math.PI)));
        foreach (double turn in new[] { Math.PI / 2, -Math.PI / 2 })
        {
            var (qz, qyz, qy) = Projected(Principal(1, 1e-10, phi, turn));
            var (iz, iyz, iy) = Projected(j0);
            Assert.Equal((Bits(iy), Bits(-iyz), Bits(iz)), (Bits(qz), Bits(qyz), Bits(qy)));
        }
    }

    [Theory]
    [InlineData(0.1)]
    [InlineData(-1.3)]
    [InlineData(2.7)]
    public void AStronglyAnisotropicTensorAtAGeneralAngleMeetsTheContract(double radians) =>
        AssertContract(1, 1e-10, Math.PI / 6, radians, Principal(1, 1e-10, Math.PI / 6, radians));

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
            Assert.True(j.IsDecoupled);
            Assert.Equal(Bits(0.0), Bits(j.Projection.Iyz.MetersToTheFourth));
            Assert.Equal(section.GetAxis(SectionAxisDesignation.Z).SecondMomentOfArea, j.Projection.Iz);
            Assert.Equal(section.GetAxis(SectionAxisDesignation.Y).SecondMomentOfArea, j.Projection.Iy);
        }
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
        Assert.Equal((iz, Bits(0.0), iy), (j0.Projection.Iz, Bits(j0.Projection.Iyz.MetersToTheFourth), j0.Projection.Iy));
        var quarter = InstalledSectionTensor.For(section, SectionInstallation.QuarterTurn);
        Assert.Equal((iy, Bits(0.0), iz), (quarter.Projection.Iz, Bits(quarter.Projection.Iyz.MetersToTheFourth), quarter.Projection.Iy));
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
    [InlineData(2.0, 0.3)]
    [InlineData(2.0, -2.9)]
    [InlineData(double.MaxValue, 2e-4)] // Isotropic at the top of the range must not overflow.
    [InlineData(double.MaxValue, -1.1)]
    [InlineData(double.Epsilon, 0.3)]
    [InlineData(2e-310, 1.0)]
    public void AnExactlyIsotropicTensorIsUnchangedAtEveryAngle(double moment, double radians)
    {
        var j = Principal(moment, moment, 0.4, radians);
        Assert.True(j.IsDecoupled);
        Assert.Equal((Bits(moment), Bits(0.0), Bits(moment)), ProjectedBits(j));
    }

    [Fact]
    public void TheCouplingCriterionIsDecidedExactlyAtEveryScaleAndAtItsBoundary()
    {
        // A diagonal-free tensor with I1 = 2 s, I2 = s and direction (1, t): the boundary t* is scale invariant. Find it
        // with the oracle, then require the production decision to agree on both sides at extreme scales.
        double t = Math.ScaleB(Math.Sqrt(2), -46);
        bool Oracle(double scale, double dz) => IsRoundoffCoupling(Represented(2 * scale, scale, 1, dz));
        while (Oracle(1, t)) t = Math.BitIncrement(t);
        while (!Oracle(1, t)) t = Math.BitDecrement(t);
        // t is the largest roundoff coupling; BitIncrement(t) is the smallest real one.
        foreach (double scale in new[] { 1.0, 1e-300, 1e300, double.Epsilon, double.MaxValue / 2, Math.ScaleB(1, -1022) })
        {
            foreach (double dz in new[] { Math.BitDecrement(t), t, Math.BitIncrement(t) })
            {
                bool expected = Oracle(scale, dz);
                Assert.Equal(expected, InstalledSectionTensor.IsRoundoffCoupling(2 * scale, scale, 1, dz));
                Assert.Equal(expected, InstalledSectionTensor.IsRoundoffCoupling(2 * scale, scale, -dz, 1));
            }
            Assert.True(InstalledSectionTensor.IsRoundoffCoupling(2 * scale, scale, 1, t));
            Assert.False(InstalledSectionTensor.IsRoundoffCoupling(2 * scale, scale, 1, Math.BitIncrement(t)));
        }
    }

    public static TheoryData<double, double, double, double> CanonicalizationBeforeProjection => new()
    {
        // Subnormal moments: the projected Iyz rounds to zero, but the normalized coupling is about 0.196.
        { 2 * double.Epsilon, double.Epsilon, 0, 0.3 },
        // Iy = Iz = 2e-310 with Iyz = Epsilon in components: a float threshold rounds up to Epsilon and deletes it.
        { 2e-310 + double.Epsilon, 2e-310 - double.Epsilon, 0, Math.PI / 4 },
        // A subnormal residual angle against an extreme anisotropy: normalized coupling about 2.98e-8.
        { double.MaxValue, double.Epsilon, 0, double.Epsilon },
    };

    [Theory]
    [MemberData(nameof(CanonicalizationBeforeProjection))]
    public void CouplingIsDecidedOnTheAuthoritativeRepresentationNotOnTheProjection(double i1, double i2, double phi, double installation)
    {
        var j = Principal(i1, i2, phi, installation);
        Assert.False(j.IsDecoupled);
        AssertContract(i1, i2, phi, installation, j);
    }

    [Fact]
    public void TheMaximumAnisotropySubnormalAngleCaseKeepsItsCoupling()
    {
        var j = Principal(double.MaxValue, double.Epsilon, 0, double.Epsilon);
        Assert.Equal((1.0, double.Epsilon), (j.Axis1Y, j.Axis1Z));
        Near(-double.MaxValue * double.Epsilon, j.Projection.Iyz.MetersToTheFourth, 1e-15);
    }

    [Fact]
    public void CanonicalizationIsADeliberateBoundedChangeToTheNearestCardinalDirection()
    {
        // I1 = 1 + 2^-45, I2 = 1 at 45 degrees: Iyz = 2^-46 lies on the frozen criterion, so the coupling is removed
        // and the diagonals move by 2^-46, about 64 ulps. This is E2, not a numerical error.
        double i1 = 1 + Math.ScaleB(1, -45);
        var j = Principal(i1, 1, 0, Math.PI / 4);
        Assert.True(j.IsDecoupled);
        AssertContract(i1, 1, 0, Math.PI / 4, j);

        // Nearly isotropic tensors snap to the cardinal direction nearest to beta, in every quadrant.
        double close = 1 + Math.ScaleB(1, -50);
        foreach (double beta in new[] { 0.3, 1.3, -2.0, 2.9, -0.7, 2.2 })
        {
            var near = Principal(close, 1, 0, beta);
            Assert.True(near.IsDecoupled);
            AssertContract(close, 1, 0, beta, near);
        }
    }

    [Fact]
    public void DecouplingIsDecidedFromTheStoredDirectionBits()
    {
        // A subnormal direction component is a mechanical coupling: the classification reads the stored bits, never a
        // floating comparison that DAZ would turn into zero (DEV-96 C5; the managed DAZ case is in the Numerics E8 tests).
        double tiny = Math.ScaleB(1.0, -1023);
        var coupled = Principal(Math.ScaleB(1.0, 1023), Math.ScaleB(1.0, -1000), tiny, 0);
        Assert.Equal((1.0, Bits(tiny)), (coupled.Axis1Y, Bits(coupled.Axis1Z)));
        Assert.False(coupled.IsDecoupled);

        foreach (double phi in new[] { 0, -Math.PI / 2 })
            foreach (double installation in new[] { 0, Math.PI / 2, Math.PI, -Math.PI / 2 })
            {
                var cardinal = Principal(2, 1, phi, installation);
                Assert.True(cardinal.Axis1Y == 0 || cardinal.Axis1Z == 0);
                Assert.True(cardinal.IsDecoupled);
            }
    }

    [Fact]
    public void TheProjectionCanBeIndefiniteWhileThePrincipalTensorIsExactAndPositiveDefinite()
    {
        // a = 2^-27 - 2^-80 takes the small-angle branch, so d = (1, a) without any library sine and the case is
        // platform independent. With n = fl(1 + a^2) = 1 and Delta = fl(1 - 1e-40) = 1 the projection is
        // Iz = fl(a^2) = 2^-54 - 2^-106, Iy = 1 and Iyz = -a: its determinant is fl(a^2) - a^2 = -2^-160.
        double a = Math.BitDecrement(Math.ScaleB(1.0, -27));
        Assert.Equal(0, Exact(a).CompareTo(Pow2(-27) - Pow2(-80)));
        var j = Principal(1, 1e-40, 0, a);
        AssertContract(1, 1e-40, 0, a, j);
        Assert.False(j.IsDecoupled);
        Assert.Equal((1.0, 1e-40), (j.I1.MetersToTheFourth, j.I2.MetersToTheFourth));
        Assert.Equal((1.0, a), (j.Axis1Y, j.Axis1Z));
        Assert.Equal((Bits(Math.ScaleB(1.0, -54) - Math.ScaleB(1.0, -106)), Bits(-a), Bits(1.0)), ProjectedBits(j));

        var (iz, iyz, iy) = Projected(j);
        Q determinant = Exact(iz) * Exact(iy) - Exact(iyz) * Exact(iyz);
        Assert.Equal(0, determinant.CompareTo(-Pow2(-160)));

        // The authoritative tensor (I1, I2, d) is positive definite: exactly I1 I2 > 0 with a positive trace.
        var represented = Represented(1, 1e-40, j.Axis1Y, j.Axis1Z);
        Q authoritative = represented.Iz * represented.Iy - represented.Iyz * represented.Iyz;
        Assert.Equal(0, authoritative.CompareTo(Exact(1.0) * Exact(1e-40)));
        Assert.True((represented.Iz + represented.Iy).Sign > 0);
    }

    public static TheoryData<double, double, double, double> NumericalCounterexamples => new()
    {
        // s*s underflowing before the multiplication by I1 lost a third of Iz.
        { 1e300, 2e-100, 0, 1e-200 },
        // fl(a + phi) == Math.PI / 2 although a + phi != pi/2: the coupling is of the order of the weak stiffness.
        { 1, 1e-32, 0.9, Math.BitIncrement(Math.PI / 2 - 0.9) },
        // A cardinal installation plus a phi next to -pi/2: the symbolic residual is about 2.8328e-16, not 2.22e-16.
        { 1, 1e-30, Math.BitIncrement(-Math.PI / 2), Math.PI / 2 },
        // beta = pi/2 + 2^-1074: a residual far below any rounded pi.
        { 1, 1e-300, double.Epsilon, Math.PI / 2 },
        // Mirror products that depend on the multiplication order.
        { 4.3, 1, 0, 0.1 },
        { 4.3, 1, 0, Math.PI / 2 + 0.1 },
    };

    [Theory]
    [MemberData(nameof(NumericalCounterexamples))]
    public void NumericalCounterexamplesMeetTheContract(double i1, double i2, double phi, double installation) =>
        AssertContract(i1, i2, phi, installation, Principal(i1, i2, phi, installation));

    [Fact]
    public void TheSmallAngleBranchMeetsTheContractOnBothSidesOfItsThreshold()
    {
        double threshold = Math.ScaleB(1, -27);
        foreach (double a in new[] { Math.BitDecrement(threshold), threshold, Math.BitIncrement(threshold), double.Epsilon,
                     Math.ScaleB(1, -1022), Math.BitDecrement(Math.ScaleB(1, -1022)) })
        {
            // Maximal anisotropy keeps even a subnormal residual angle mechanically coupled.
            var j = Principal(double.MaxValue, double.Epsilon, 0, a);
            Assert.False(j.IsDecoupled);
            AssertContract(double.MaxValue, double.Epsilon, 0, a, j);
            if (a <= threshold)
                Assert.Equal((1.0, a), (j.Axis1Y, j.Axis1Z));
        }
    }

    [Fact]
    public void ASystematicSweepOverExponentExtremesMeetsAllThreeContracts()
    {
        var random = new Random(9601);
        double[] cardinals = [0, Math.PI / 2, -Math.PI / 2, Math.PI];
        for (int n = 0; n < 160; n++)
        {
            double i1 = Math.Pow(10, random.NextDouble() * 616 - 308);
            double i2 = Math.Max(i1 * Math.Pow(10, -random.NextDouble() * 40), double.Epsilon);
            if (n % 5 == 0) i2 = i1 / (1 + Math.ScaleB(1, -random.Next(40, 53)));
            if (n % 17 == 0) (i1, i2) = (double.MaxValue, double.Epsilon);
            double installation = A((n % 4) switch
            {
                0 => random.NextDouble() * 2 * Math.PI - Math.PI,
                1 => random.Next(2) == 0 ? Math.BitIncrement(cardinals[random.Next(3)]) : Math.BitDecrement(cardinals[random.Next(4)]),
                2 => double.Epsilon * random.Next(1, 9),
                _ => cardinals[random.Next(4)]
            }).Radians;
            double phi = (n % 3) switch
            {
                0 => random.NextDouble() * Math.PI - Math.PI / 2,
                1 => Math.BitIncrement(-Math.PI / 2),
                _ => Math.Abs(installation) < Math.PI / 2 ? -installation : 0
            };
            AssertContract(i1, i2, phi, installation, Principal(i1, i2, phi, installation));
        }
    }

    [Fact]
    public void SymbolicTurnsAndMirroringAreExactAndHalfTurnsDescribeTheSameTensor()
    {
        foreach (var (i1, i2, phi) in new[] { (4.3, 1.0, 0.1), (1.0, 1e-18, -1.2), (1e300, 1e-300, 0.7),
                     (2 * double.Epsilon, double.Epsilon, 0.3), (1.0, 0.5, Math.BitIncrement(-Math.PI / 2)) })
        {
            var j0 = Principal(i1, i2, phi, 0);
            // Half turn: the opposite direction, structurally different, but the same tensor and projection.
            var half = Principal(i1, i2, phi, Math.PI);
            Assert.Equal((Bits(-j0.Axis1Y + 0.0), Bits(-j0.Axis1Z + 0.0)), (Bits(half.Axis1Y), Bits(half.Axis1Z)));
            Assert.Equal(ProjectedBits(j0), ProjectedBits(half));
            Assert.NotEqual(j0, half); // Record equality is structural; d and -d are different representations.
            Assert.Equal(j0.IsDecoupled, half.IsDecoupled);
            var (a, b) = (Represented(i1, i2, j0.Axis1Y, j0.Axis1Z), Represented(i1, i2, half.Axis1Y, half.Axis1Z));
            Assert.Equal(0, a.Iz.CompareTo(b.Iz)); Assert.Equal(0, a.Iy.CompareTo(b.Iy)); Assert.Equal(0, a.Iyz.CompareTo(b.Iyz));

            // Quarter turn: d -> (-dz, dy) bit for bit, and the projection mirrors.
            var quarter = Principal(i1, i2, phi, Math.PI / 2);
            Assert.Equal((Bits(-j0.Axis1Z + 0.0), Bits(j0.Axis1Y)), (Bits(quarter.Axis1Y), Bits(quarter.Axis1Z)));
            var (iz, iyz, iy) = Projected(j0);
            Assert.Equal((Bits(iy), Bits(iyz == 0 ? 0.0 : -iyz), Bits(iz)), ProjectedBits(quarter));

            // beta -> -beta: (a, phi) -> (-a, -phi) mirrors the coupling.
            if (phi > -Math.PI / 2)
            {
                foreach (double installation in new[] { 0.3, -2.5 })
                {
                    var (pz, pyz, py) = Projected(Principal(i1, i2, phi, installation));
                    var mirrored = Principal(i1, i2, -phi, -installation);
                    Assert.Equal((Bits(pz), Bits(pyz == 0 ? 0.0 : -pyz), Bits(py)), ProjectedBits(mirrored));
                }
            }
        }
    }

    [Fact]
    public void ConstructionIsTotalForEveryValidInput()
    {
        double[] moments = [double.Epsilon, Math.ScaleB(1, -1022), 1e-300, 1, 1e300, double.MaxValue];
        double[] angles = [0, double.Epsilon, Math.BitIncrement(-Math.PI / 2), -Math.PI / 2, 0.7, Math.BitDecrement(Math.PI / 2)];
        double[] installations = [0, double.Epsilon, Math.PI / 2, Math.BitIncrement(Math.PI / 2), Math.PI,
            Math.BitDecrement(Math.PI), Math.BitIncrement(-Math.PI), -Math.PI / 2, 2.5];
        foreach (double i1 in moments)
        foreach (double i2 in moments.Where(m => m <= i1))
        foreach (double phi in angles)
        foreach (double installation in installations)
        {
            var j = Principal(i1, i2, phi, installation);
            var (iz, iyz, iy) = Projected(j);
            Assert.InRange(iz, i2, i1);
            Assert.InRange(iy, i2, i1);
            Assert.True(double.IsFinite(iyz));
        }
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
        Assert.Throws<ArgumentOutOfRangeException>(() => InstalledSectionTensor.FromPrincipal(I(double.PositiveInfinity), I(1), 0, default));
        Assert.Throws<ArgumentNullException>(() => InstalledSectionTensor.For(null!, default));
        // The lower end of the principal angle range is valid and exactly cardinal.
        var vertical = InstalledSectionTensor.FromPrincipal(I(2), I(1), -Math.PI / 2, default);
        Assert.Equal((0.0, -1.0), (vertical.Axis1Y, vertical.Axis1Z));
        Assert.Equal((I(2), I(1)), (vertical.Projection.Iz, vertical.Projection.Iy));
    }
}
