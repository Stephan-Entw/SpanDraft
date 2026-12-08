using SpanDraft.Core.Beams;
using SpanDraft.Core.Sections;
using SpanDraft.Core.Sections.Parametric;
using SpanDraft.Core.Units;
using SpanDraft.Core.Sections.Geometry;
using Xunit;

namespace SpanDraft.Tests;

/// <summary>
/// DEV-96: the installation about global x is a finite canonical angle in (-pi, pi]. The axis conversion is the
/// explicit Etappe-0 rule that keeps the positive transverse side of the old planar axis at global +z.
/// </summary>
public sealed class SectionInstallationTests
{
    private static Length M(double meters) => Length.FromMeters(meters);
    private static long Bits(double value) => BitConverter.DoubleToInt64Bits(value);

    // The sharp L of the frozen fixtures: an angle with b = h = 2, t = 1, r = 0. Iy = Iz, Iyz = -1/3, so phi = pi/4.
    private static AngleSectionGeometry SharpL() => new(M(2), M(2), M(1), M(0));

    [Theory]
    [InlineData(0.0)]
    [InlineData(0.5)]
    [InlineData(-0.5)]
    [InlineData(Math.PI / 2)]
    [InlineData(-Math.PI / 2)]
    [InlineData(Math.PI)]
    [InlineData(-3.1415926535897927)] // The largest representable value below -pi stays as it is.
    public void CanonicalAnglesKeepTheirBits(double radians) =>
        Assert.Equal(Bits(radians), Bits(SectionInstallation.FromRadians(radians).Radians));

    [Fact]
    public void NegativeZeroAndMinusPiNormalizeToTheirCanonicalValues()
    {
        Assert.Equal(Bits(0.0), Bits(SectionInstallation.FromRadians(-0.0).Radians));
        Assert.Equal(Bits(Math.PI), Bits(SectionInstallation.FromRadians(-Math.PI).Radians));
        Assert.Equal(Bits(Math.PI), Bits(SectionInstallation.FromRadians(3 * Math.PI).Radians));
        Assert.Equal(Bits(0.0), Bits(SectionInstallation.FromRadians(Math.Tau).Radians));
        Assert.Equal(Bits(0.0), Bits(default(SectionInstallation).Radians));
        Assert.Equal(Bits(Math.PI / 2), Bits(SectionInstallation.QuarterTurn.Radians));
        Assert.Equal(Bits(Math.PI), Bits(SectionInstallation.HalfTurn.Radians));
        Assert.Equal(SectionInstallation.Zero, SectionInstallation.FromRadians(0));
    }

    [Theory]
    [InlineData(3)]
    [InlineData(-3)]
    [InlineData(5)]
    [InlineData(-5)]
    public void ARemainderOnTheLowerEndOfTheRangeIsTheHalfTurn(int halfTurns)
    {
        // Binary64 remainders of odd multiples of Math.PI by Tau land on -Math.PI or +Math.PI.
        double radians = halfTurns * Math.PI;
        Assert.Equal(Math.PI, Math.Abs(Math.IEEERemainder(radians, Math.Tau)));
        Assert.Equal(Bits(Math.PI), Bits(SectionInstallation.FromRadians(radians).Radians));
    }

    [Theory]
    [InlineData(1e6)]
    [InlineData(-1e6)]
    [InlineData(1e300)]
    [InlineData(-double.MaxValue)]
    [InlineData(7.5)]
    public void LargeAnglesNormalizeIntoTheCanonicalRangeIdempotently(double radians)
    {
        // A deterministic Binary64 remainder, not an exact modulo: only range and idempotence are contracts here.
        double angle = SectionInstallation.FromRadians(radians).Radians;
        Assert.True(double.IsFinite(angle));
        Assert.True(angle > -Math.PI && angle <= Math.PI, $"{radians} gave {angle}");
        Assert.Equal(Bits(angle), Bits(SectionInstallation.FromRadians(angle).Radians));
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void NonFiniteAnglesAreRejected(double radians) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => SectionInstallation.FromRadians(radians));

    [Fact]
    public void CoordinateAxesConvertToTheExactQuarterTurns()
    {
        var rectangle = new RectangleSectionGeometry(M(2), M(1));
        Assert.Equal(Bits(0.0), Bits(SectionInstallation.FromPlanarAxis(rectangle, SectionAxisDesignation.Y).Radians));
        Assert.Equal(Bits(Math.PI / 2), Bits(SectionInstallation.FromPlanarAxis(rectangle, SectionAxisDesignation.Z).Radians));
    }

    [Fact]
    public void PrincipalAxesConvertToMinusPhiAndNinetyDegreesMinusPhi()
    {
        var angle = SharpL();
        // phi is pi/4 up to the rounding of the geometry kernel (a few ulps of the angle).
        Assert.Equal(-Math.PI / 4, SectionInstallation.FromPlanarAxis(angle, SectionAxisDesignation.U).Radians, 1e-14);
        Assert.Equal(Math.PI / 4, SectionInstallation.FromPlanarAxis(angle, SectionAxisDesignation.V).Radians, 1e-14);
    }

    [Theory]
    [InlineData(SectionAxisDesignation.U)]
    [InlineData(SectionAxisDesignation.V)]
    public void DirectedPrincipalAxesKeepTheirPositiveSideAtGlobalPlusZ(SectionAxisDesignation axis)
    {
        var section = SharpL();
        double phi = section.GeometryProperties.PrincipalAxisAngleRadians;
        // U bends towards e2 = (-sin phi, cos phi); V towards e1 = (cos phi, sin phi).
        (double y, double z) side = axis == SectionAxisDesignation.U ? (-Math.Sin(phi), Math.Cos(phi)) : (Math.Cos(phi), Math.Sin(phi));
        var (s, c) = Math.SinCos(SectionInstallation.FromPlanarAxis(section, axis).Radians);
        Assert.Equal(0, c * side.y - s * side.z, 1e-15);
        Assert.Equal(1, s * side.y + c * side.z, 1e-15);
    }

    [Theory]
    [InlineData(SectionAxisDesignation.Y)]
    [InlineData(SectionAxisDesignation.Z)]
    public void CoordinateAxisConversionKeepsTheSelectedSecondMomentExactly(SectionAxisDesignation axis)
    {
        var section = new ISectionGeometry(M(0.3), M(0.15), M(0.0071), M(0.0107), M(0.015));
        var tensor = InstalledSectionTensor.For(section, SectionInstallation.FromPlanarAxis(section, axis));
        Assert.True(tensor.IsDecoupled);
        Assert.Equal(section.GetAxis(axis).SecondMomentOfArea, tensor.Projection.Iy);
        Assert.Equal(0.0, tensor.Projection.Iyz.MetersToTheFourth);
    }

    [Theory]
    [InlineData(SectionAxisDesignation.U)]
    [InlineData(SectionAxisDesignation.V)]
    public void PrincipalAxisConversionKeepsTheSelectedSecondMoment(SectionAxisDesignation axis)
    {
        var section = new AngleSectionGeometry(M(0.1), M(0.06), M(0.008), M(0.01));
        var tensor = InstalledSectionTensor.For(section, SectionInstallation.FromPlanarAxis(section, axis));
        // U aligns principal axis 2 with z exactly. V is exact only for a cardinal phi; for this moderate anisotropy
        // its residual coupling is removed by the frozen roundoff criterion, so the selected moment is kept here.
        // This is not a general guarantee for V (see docs/COUPLED_BENDING.md).
        Assert.True(tensor.IsDecoupled);
        Assert.Equal(section.GetAxis(axis).SecondMomentOfArea, tensor.Projection.Iy);
        Assert.Equal(BitConverter.DoubleToInt64Bits(0.0), Bits(tensor.Projection.Iyz.MetersToTheFourth));
    }

    [Theory]
    [InlineData(-1.3)]
    [InlineData(0.9)]
    [InlineData(1e-17)]
    [InlineData(-1.5707963267948963)]
    [InlineData(0.0)]
    [InlineData(-Math.PI / 2)]
    public void PrincipalConversionsUseTheExactMeaningOfPhi(double phi)
    {
        var section = new PrincipalAngleOverride(new AngleSectionGeometry(M(0.1), M(0.06), M(0.008), M(0.01)), phi);
        var u = SectionInstallation.FromPlanarAxis(section, SectionAxisDesignation.U);
        var v = SectionInstallation.FromPlanarAxis(section, SectionAxisDesignation.V);
        int expectedQuarterTurns = phi == -Math.PI / 2 ? 1 : 0;
        double expectedOffset = phi == -Math.PI / 2 || phi == 0 ? 0 : -phi;
        Assert.Equal((expectedQuarterTurns, Bits(expectedOffset)), (u.QuarterTurns, Bits(u.OffsetRadians)));
        Assert.Equal((expectedQuarterTurns + 1, Bits(expectedOffset)), (v.QuarterTurns, Bits(v.OffsetRadians)));
        Assert.InRange(v.Radians, Math.BitIncrement(-Math.PI), Math.PI);
    }

    [Fact]
    public void PartArithmeticPreservesSubnormalOffsetsAndCanonicalZero()
    {
        var angle = SectionInstallation.FromParts(3, double.Epsilon);
        Assert.Equal(angle, angle.Negated().Negated());
        Assert.Equal(angle, angle.AddQuarterTurns(int.MinValue));
        Assert.Equal(0, angle.AddQuarterTurns(int.MaxValue).AddQuarterTurns(2).QuarterTurns);
        Assert.Equal(Bits(-double.Epsilon), Bits(angle.Negated().OffsetRadians));
        Assert.Equal(0L, Bits(SectionInstallation.QuarterTurn.Negated().OffsetRadians));
        Assert.Throws<ArgumentOutOfRangeException>(() => SectionInstallation.FromParts(0, -0d));
        Assert.Throws<ArgumentOutOfRangeException>(() => SectionInstallation.FromParts(4, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => SectionInstallation.FromParts(1, Math.PI));
        Assert.Throws<ArgumentOutOfRangeException>(() => SectionInstallation.FromParts(1, double.NaN));
        Assert.NotEqual(SectionInstallation.QuarterTurn, SectionInstallation.FromParts(0, Math.PI / 2));
    }

    // A real angle section whose principal axis angle is replaced, to reach phi values no parametric geometry hits.
    private sealed class PrincipalAngleOverride(AngleSectionGeometry inner, double phi) : IGeometricSectionDefinition
    {
        private readonly SectionGeometryProperties properties = Override(inner.GeometryProperties, phi);
        public Area Area => inner.Area;
        public IReadOnlyList<SectionAxisProperties> Axes => inner.Axes;
        public SectionAxisProperties GetAxis(SectionAxisDesignation axisDesignation) => inner.GetAxis(axisDesignation);
        public SectionGeometry Geometry => inner.Geometry;
        public SectionGeometryProperties GeometryProperties => properties;

        private static SectionGeometryProperties Override(SectionGeometryProperties p, double angle) => new(p.Area,
            p.Centroid, p.Iy, p.Iz, p.Iyz, p.I1, p.I2, angle, p.Axis1PositiveDistance, p.Axis1NegativeDistance,
            p.Axis2PositiveDistance, p.Axis2NegativeDistance, p.W1Positive, p.W1Negative, p.W2Positive, p.W2Negative);
    }

    [Fact]
    public void AnAxisTheSectionDoesNotOfferIsRejected()
    {
        Assert.Throws<ArgumentException>(() => SectionInstallation.FromPlanarAxis(SharpL(), SectionAxisDesignation.Y));
        Assert.Throws<ArgumentException>(() => SectionInstallation.FromPlanarAxis(
            new RectangleSectionGeometry(M(2), M(1)), SectionAxisDesignation.U));
        Assert.Throws<ArgumentOutOfRangeException>(() => SectionInstallation.FromPlanarAxis(
            new RectangleSectionGeometry(M(2), M(1)), (SectionAxisDesignation)99));
    }
}
