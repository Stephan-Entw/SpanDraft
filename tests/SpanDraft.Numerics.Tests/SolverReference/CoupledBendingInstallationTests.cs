using Xunit;
using static SpanDraft.Tests.SolverReference.CoupledBendingFixtures;
using static SpanDraft.Tests.SolverReference.ExactRational;

namespace SpanDraft.Tests.SolverReference;

/// <summary>Installation transform, invariants and the legacy migration rule of the DEV-96 contract.</summary>
public sealed class CoupledBendingInstallationTests
{
    private static readonly CoupledVector PlusY = CoupledVector.Of(One, Zero), PlusZ = CoupledVector.Of(Zero, One);

    [Theory]
    [InlineData(0, 1, 0)]
    [InlineData(360, 1, 0)]
    [InlineData(90, 0, 1)]
    [InlineData(-270, 0, 1)]
    [InlineData(-90, 0, -1)]
    [InlineData(270, 0, -1)]
    [InlineData(180, -1, 0)]
    [InlineData(-180, -1, 0)]
    public void QuarterTurnsUseExactBranches(double degrees, int cos, int sin)
    {
        InstallationRotation rotation = InstallationRotation.Degrees(degrees);
        Same(R(cos), rotation.Cos, $"cos({degrees}°)");
        Same(R(sin), rotation.Sin, $"sin({degrees}°)");
    }

    [Fact]
    public void QuarterTurnsTransformTheTensorExactly()
    {
        foreach (Symmetric2 j in new[] { RectangleAlpha, SharpL })
        {
            Symmetric2 quarter = Symmetric2.SectionTensor(j.Iy, Negate(j.Iyz), j.Iz);
            Same(j, InstallationRotation.Degrees(0).Apply(j), "J(0°)");
            Same(quarter, InstallationRotation.Degrees(90).Apply(j), "J(90°)");
            Same(quarter, InstallationRotation.Degrees(-90).Apply(j), "J(−90°)");
            Same(j, InstallationRotation.Degrees(180).Apply(j), "J(180°)");
        }
        Same(RectangleRotated90, InstallationRotation.Degrees(90).Apply(Rectangle), "rectangle J(90°)");
        Same(PlusZ, InstallationRotation.Degrees(90).Apply(PlusY), "R(90°) +y");
    }

    [Fact]
    public void RationalRotationGivesTheFrozenTensors()
    {
        Same(RectangleAlpha, Alpha.Apply(Rectangle), "J(+α)");
        Same(RectangleMinusAlpha, MinusAlpha.Apply(Rectangle), "J(−α)");
        Same(R(1, 9), RectangleAlpha.Determinant, "det J(α)");
        Same(Rectangle.A11 + Rectangle.A22, RectangleAlpha.A11 + RectangleAlpha.A22, "trace invariant");
    }

    [Fact]
    public void RotationsComposeExactly()
    {
        InstallationRotation quarter = InstallationRotation.Degrees(90);
        Same(InstallationRotation.Identity.Apply(SharpL), Alpha.Then(MinusAlpha).Apply(SharpL), "R(α)R(−α)");
        Same(quarter.Apply(Alpha.Apply(SharpL)), Alpha.Then(quarter).Apply(SharpL), "R(α + 90°)");
        Same(Alpha.Apply(Alpha.Apply(Rectangle)), Alpha.Then(Alpha).Apply(Rectangle), "R(2α)");
        // J(a + 90°) swaps the diagonal and negates the product moment of J(a).
        Symmetric2 shifted = Alpha.Then(quarter).Apply(Rectangle);
        Same(Symmetric2.SectionTensor(RectangleAlpha.Iy, Negate(RectangleAlpha.Iyz), RectangleAlpha.Iz), shifted, "J(α + 90°)");
    }

    [Fact]
    public void MirroringYFlipsOnlyTheYResponse()
    {
        foreach (Symmetric2 j in new[] { RectangleAlpha, SharpL })
        {
            CoupledOracleSolution original = CoupledBendingOracleTests.SolveTipLoaded([new(L, E, j)], 2, TipDown, TipMomentCy);
            CoupledOracleSolution mirrored = CoupledBendingOracleTests.SolveTipLoaded([new(L, E, j.MirrorY())], 2, TipDown, TipMomentCy);
            for (int node = 0; node < 3; node++)
            {
                Same(original.W(node).MirrorY(), mirrored.W(node), $"mirrored w at node {node}");
                Same(original.Psi(node).MirrorY(), mirrored.Psi(node), $"mirrored psi at node {node}");
            }
        }
    }

    [Fact]
    public void RotatingSectionAndLoadsTogetherRotatesTheResponse()
    {
        CoupledVector force = CoupledVector.Of(R(1, 3), R(-1)), moment = CoupledVector.Of(R(1, 4), R(2, 5));
        foreach (InstallationRotation rotation in new[] { Alpha, MinusAlpha, InstallationRotation.Degrees(90) })
        {
            CoupledOracleSolution reference = CoupledBendingOracleTests.SolveTipLoaded(
                [new(L, E, SharpL)], 2, force, moment);
            CoupledOracleSolution rotated = CoupledBendingOracleTests.SolveTipLoaded(
                [new(L, E, rotation.Apply(SharpL))], 2, rotation.Apply(force), rotation.Apply(moment));
            for (int node = 0; node < 3; node++)
            {
                Same(rotation.Apply(reference.W(node)), rotated.W(node), $"rotated w at node {node}");
                Same(rotation.Apply(reference.Psi(node)), rotated.Psi(node), $"rotated psi at node {node}");
            }
        }
    }

    [Theory]
    [InlineData(false, 0)]
    [InlineData(true, 90)]
    public void LegacyYAndZMigrateIndependentlyOfThePrincipalAngle(bool zAxis, double expected)
    {
        LegacyAxis axis = zAxis ? LegacyAxis.Z : LegacyAxis.Y;
        foreach (double phi in new[] { -90.0, 0, 45 })
            Assert.Equal(expected, CoupledBendingContract.LegacyInstallationDegrees(axis, phi));
    }

    [Fact]
    public void LegacyZMapsItsPositiveSideToZAndKeepsItsInertia()
    {
        InstallationRotation rotation = InstallationRotation.Degrees(CoupledBendingContract.LegacyInstallationDegrees(LegacyAxis.Z, 0));
        Same(PlusZ, rotation.Apply(PlusY), "Z side +y → +z");
        Same(Rectangle.Iz, rotation.Apply(Rectangle).Iy, "Iy after migration equals the old Iz");
    }

    [Fact]
    public void WideRectangleUAndVMigrateThroughExactBranches()
    {
        // b = 2 > h = 1: the larger principal axis e₁ is vertical and points toward −z, so φ = −90°.
        const double phi = -90;
        CoupledVector e1 = CoupledVector.Of(Zero, R(-1)), e2 = PlusY;
        double u = CoupledBendingContract.LegacyInstallationDegrees(LegacyAxis.U, phi);
        double v = CoupledBendingContract.LegacyInstallationDegrees(LegacyAxis.V, phi);
        Assert.Equal(90, u);
        Assert.Equal(180, v);
        InstallationRotation ru = InstallationRotation.Degrees(u), rv = InstallationRotation.Degrees(v);
        Same(PlusZ, ru.Apply(e2), "U side e₂ → +z");
        Same(PlusZ, rv.Apply(e1), "V side e₁ → +z");
        Same(R(2, 3), ru.Apply(Rectangle).Iy, "Iy after U equals I₁");
        Same(R(1, 6), rv.Apply(Rectangle).Iy, "Iy after V equals I₂");
        Same(Zero, ru.Apply(Rectangle).Iyz, "U leaves no coupling");
        Same(Zero, rv.Apply(Rectangle).Iyz, "V leaves no coupling");
    }

    [Fact]
    public void TallRectangleUAndVMigrateLikeYAndZ()
    {
        // b = 1 < h = 2: e₁ = +y, φ = 0, so U has side +z like Y and V has side +y like Z.
        Symmetric2 tall = Symmetric2.SectionTensor(R(1, 6), Zero, R(2, 3));
        Assert.Equal(CoupledBendingContract.LegacyInstallationDegrees(LegacyAxis.Y, 0),
            CoupledBendingContract.LegacyInstallationDegrees(LegacyAxis.U, 0));
        Assert.Equal(CoupledBendingContract.LegacyInstallationDegrees(LegacyAxis.Z, 0),
            CoupledBendingContract.LegacyInstallationDegrees(LegacyAxis.V, 0));
        Same(R(2, 3), InstallationRotation.Degrees(CoupledBendingContract.LegacyInstallationDegrees(LegacyAxis.U, 0)).Apply(tall).Iy, "U → I₁");
        Same(R(1, 6), InstallationRotation.Degrees(CoupledBendingContract.LegacyInstallationDegrees(LegacyAxis.V, 0)).Apply(tall).Iy, "V → I₂");
    }

    [Fact]
    public void SharpLMigrationDiagonalizesWithinBinary64RotationRounding()
    {
        // φ = 45°: Iy = Iz = 11/12 and Iyz = −1/3 give I₁ = 5/4 along e₁ = (1, 1)/√2 and I₂ = 7/12.
        // cos/sin of ±45° are rounded Binary64 values. Each is within one ulp (≤ 2⁻⁵² relative), so every
        // quadratic factor c², s², cs is within about 3 · 2⁻⁵² of its exact value. Summed over the entries of
        // J weighted by |Iz| + 2|Iyz| + |Iy| = 5/2, a budget of 16 · 2⁻⁵² · 5/2 bounds the deviation with margin.
        // The results are exact consequences of the rounded cos/sin, not mathematical identities.
        double tolerance = 16 * Math.Pow(2, -52) * 2.5;
        const double phi = 45;
        double u = CoupledBendingContract.LegacyInstallationDegrees(LegacyAxis.U, phi);
        double v = CoupledBendingContract.LegacyInstallationDegrees(LegacyAxis.V, phi);
        Assert.Equal(-45, u);
        Assert.Equal(45, v);
        Symmetric2 ju = InstallationRotation.Degrees(u).Apply(SharpL), jv = InstallationRotation.Degrees(v).Apply(SharpL);
        AssertWithin(R(5, 4), ju.Iy, tolerance, "Iy after U");
        AssertWithin(R(7, 12), ju.Iz, tolerance, "Iz after U");
        AssertWithin(Zero, ju.Iyz, tolerance, "Iyz after U");
        AssertWithin(R(7, 12), jv.Iy, tolerance, "Iy after V");
        AssertWithin(R(5, 4), jv.Iz, tolerance, "Iz after V");
        AssertWithin(Zero, jv.Iyz, tolerance, "Iyz after V");

        // The U side e₂ = (−sin φ, cos φ) and the V side e₁ = (cos φ, sin φ) reach +z within rounding.
        InstallationRotation e = InstallationRotation.Degrees(phi);
        CoupledVector e1 = CoupledVector.Of(e.Cos, e.Sin), e2 = CoupledVector.Of(Negate(e.Sin), e.Cos);
        CoupledVector uSide = InstallationRotation.Degrees(u).Apply(e2), vSide = InstallationRotation.Degrees(v).Apply(e1);
        AssertWithin(Zero, uSide.Y, 8 * Math.Pow(2, -52), "U side y");
        AssertWithin(One, uSide.Z, 8 * Math.Pow(2, -52), "U side z");
        AssertWithin(Zero, vSide.Y, 8 * Math.Pow(2, -52), "V side y");
        AssertWithin(One, vSide.Z, 8 * Math.Pow(2, -52), "V side z");
    }

    [Fact]
    public void PythagoreanRotationRequiresAnExactUnitPair()
    {
        Assert.Throws<ArgumentException>(() => InstallationRotation.Pythagorean(R(4, 5), R(1, 2)));
        Assert.Throws<ArgumentOutOfRangeException>(() => InstallationRotation.Degrees(double.NaN));
    }

    private static void AssertWithin(SolverExactNumber expected, SolverExactNumber actual, double tolerance, string what) =>
        Assert.True(Within(actual, expected, tolerance),
            $"{what}: expected {ExactRational.Format(expected)}, actual ≈ {ToDouble(actual):R}, tolerance {tolerance:R}.");
}
