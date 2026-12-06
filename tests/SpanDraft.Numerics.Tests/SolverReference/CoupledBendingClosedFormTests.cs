using Xunit;
using static SpanDraft.Tests.SolverReference.CoupledBendingFixtures;
using static SpanDraft.Tests.SolverReference.ExactRational;

namespace SpanDraft.Tests.SolverReference;

/// <summary>
/// Validates the independent closed form and the section tensors against the frozen DEV-96 literals before the
/// finite-element oracle is trusted.
/// </summary>
public sealed class CoupledBendingClosedFormTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public void ClosedFormCantileverReproducesTheFrozenTipFixture(int index)
    {
        TipCase fixture = OneSegmentCases[index];
        var (w, psi) = CoupledCantileverClosedForm.Tip([new(L, E, fixture.J)], fixture.Force, fixture.Moment);
        Same(fixture.W, w, $"{fixture.Name} w(1)");
        Same(fixture.Psi, psi, $"{fixture.Name} psi(1)");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void TipForceFixturesFollowTheCantileverFormula(int index)
    {
        // w(L) = J⁻¹ p L³/(3E), psi(L) = J⁻¹ p L²/(2E), written out independently of the segment integration.
        TipCase fixture = OneSegmentCases[index];
        Assert.True(fixture.Moment.SameAs(CoupledVector.Zero));
        CoupledVector jp = fixture.J.Inverse() * fixture.Force;
        Same(fixture.W, (L * L * L / (R(3) * E)) * jp, $"{fixture.Name} w formula");
        Same(fixture.Psi, (L * L / (R(2) * E)) * jp, $"{fixture.Name} psi formula");
    }

    [Fact]
    public void ClosedFormTwoSegmentCantileverReproducesTheFrozenFixture()
    {
        CantileverSegment[] segments = TwoSegmentCantilever();
        var tip = CoupledCantileverClosedForm.Tip(segments, TipDown, CoupledVector.Zero);
        var mid = CoupledCantileverClosedForm.At(segments, TipDown, CoupledVector.Zero, Midspan);
        Same(TwoSegmentTipW, tip.W, "two-segment w(1)");
        Same(TwoSegmentTipPsi, tip.Psi, "two-segment psi(1)");
        Same(TwoSegmentMidW, mid.W, "two-segment w(1/2)");
        Same(TwoSegmentMidPsi, mid.Psi, "two-segment psi(1/2)");
    }

    [Fact]
    public void ClosedFormIsZeroAtTheClampAndContinuousAcrossTheSegmentBoundary()
    {
        CantileverSegment[] segments = TwoSegmentCantilever();
        var clamp = CoupledCantileverClosedForm.At(segments, TipDown, CoupledVector.Zero, Zero);
        Same(CoupledVector.Zero, clamp.W, "w(0)");
        Same(CoupledVector.Zero, clamp.Psi, "psi(0)");
        // Splitting one uniform segment at x = 1/2 must not change the result.
        CantileverSegment[] split = [new(Midspan, E, RectangleAlpha), new(L, E, RectangleAlpha)];
        var whole = CoupledCantileverClosedForm.Tip([new(L, E, RectangleAlpha)], TipDown, CoupledVector.Zero);
        var parts = CoupledCantileverClosedForm.Tip(split, TipDown, CoupledVector.Zero);
        Same(whole.W, parts.W, "split w(1)");
        Same(whole.Psi, parts.Psi, "split psi(1)");
    }

    [Fact]
    public void RectangleTensorFollowsFromAreaIntegrals()
    {
        Symmetric2 j = CentroidalTensor([(Box(Zero, R(2), Zero, One), One)], out CoupledVector centroid);
        Same(CoupledVector.Of(One, Midspan), centroid, "rectangle centroid");
        Same(Rectangle, j, "rectangle J0");
    }

    [Fact]
    public void SharpLTensorFollowsFromAreaIntegrals()
    {
        // Outer 2 × 2 square minus the upper-right 1 × 1 square.
        Symmetric2 j = CentroidalTensor(
            [(Box(Zero, R(2), Zero, R(2)), One), (Box(One, R(2), One, R(2)), R(-1))], out CoupledVector centroid);
        Same(SharpLCentroid, centroid, "sharp L centroid");
        Same(SharpL, j, "sharp L J");
        Same(R(105, 144), j.Determinant, "sharp L det J");
    }

    [Fact]
    public void StressFixtureHasTheFrozenSignAtTheRotatedCorners()
    {
        // m(0) = p L + c for the cantilever; p = [0, −1] gives m = [0, −1].
        Same(ClampMoment, L * TipDown, "clamp moment");
        Same(RotatedCorner, Alpha.Apply(RectangleCorner), "rotated centroid-relative corner");
        Same(CornerStress, CoupledBendingContract.BendingStress(RotatedCorner, RectangleAlpha, ClampMoment),
            "sigma at (1/2, 1)");
        Same(Negate(CornerStress),
            CoupledBendingContract.BendingStress(Negate(One) * RotatedCorner, RectangleAlpha, ClampMoment),
            "sigma at (−1/2, −1)");
        // Unrotated planar check: sigma = −My z / Iy, so a hogging moment puts the top fiber in tension.
        Same(R(3), CoupledBendingContract.BendingStress(RectangleCorner, Rectangle, ClampMoment), "planar top fiber");
    }

    private sealed record AreaIntegrals(SolverExactNumber A, SolverExactNumber Sy, SolverExactNumber Sz,
        SolverExactNumber Yy, SolverExactNumber Yz, SolverExactNumber Zz);

    // Exact origin integrals of an axis-parallel box [y0, y1] × [z0, z1].
    private static AreaIntegrals Box(SolverExactNumber y0, SolverExactNumber y1, SolverExactNumber z0, SolverExactNumber z1)
    {
        SolverExactNumber dy = y1 - y0, dz = z1 - z0;
        SolverExactNumber iy1 = (y1 * y1 - y0 * y0) / R(2), iz1 = (z1 * z1 - z0 * z0) / R(2);
        SolverExactNumber iy2 = (y1 * y1 * y1 - y0 * y0 * y0) / R(3), iz2 = (z1 * z1 * z1 - z0 * z0 * z0) / R(3);
        return new(dy * dz, iy1 * dz, dy * iz1, iy2 * dz, iy1 * iz1, dy * iz2);
    }

    private static Symmetric2 CentroidalTensor(IEnumerable<(AreaIntegrals Part, SolverExactNumber Sign)> parts,
        out CoupledVector centroid)
    {
        SolverExactNumber a = Zero, sy = Zero, sz = Zero, yy = Zero, yz = Zero, zz = Zero;
        foreach (var (part, sign) in parts)
        {
            a = Reduced(a + sign * part.A);
            sy = Reduced(sy + sign * part.Sy);
            sz = Reduced(sz + sign * part.Sz);
            yy = Reduced(yy + sign * part.Yy);
            yz = Reduced(yz + sign * part.Yz);
            zz = Reduced(zz + sign * part.Zz);
        }
        SolverExactNumber ys = sy / a, zs = sz / a;
        centroid = CoupledVector.Of(ys, zs);
        return Symmetric2.SectionTensor(yy - a * ys * ys, yz - a * ys * zs, zz - a * zs * zs);
    }
}
