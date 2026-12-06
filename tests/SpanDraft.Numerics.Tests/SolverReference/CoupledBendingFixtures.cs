using Xunit;
using static SpanDraft.Tests.SolverReference.ExactRational;

namespace SpanDraft.Tests.SolverReference;

/// <summary>
/// Frozen DEV-96 fixtures (docs/COUPLED_BENDING.md#frozen-fixtures). E = L = 1, cantilever fixed at x = 0.
/// Every expected value is a literal from the contract, never derived from the oracle.
/// </summary>
internal static class CoupledBendingFixtures
{
    internal static readonly SolverExactNumber E = One, L = One, Midspan = R(1, 2);

    /// <summary>Rectangle b = 2 along y, h = 1 along z: J0 = [[2/3, 0], [0, 1/6]].</summary>
    internal static readonly Symmetric2 Rectangle = Symmetric2.SectionTensor(R(2, 3), Zero, R(1, 6));
    internal static readonly Symmetric2 RectangleRotated90 = Symmetric2.SectionTensor(R(1, 6), Zero, R(2, 3));

    /// <summary>cos α = 4/5, sin α = 3/5.</summary>
    internal static readonly InstallationRotation Alpha = InstallationRotation.Pythagorean(R(4, 5), R(3, 5));
    internal static readonly InstallationRotation MinusAlpha = InstallationRotation.Pythagorean(R(4, 5), R(-3, 5));
    internal static readonly Symmetric2 RectangleAlpha = Symmetric2.SectionTensor(R(73, 150), R(6, 25), R(26, 75));
    internal static readonly Symmetric2 RectangleMinusAlpha = Symmetric2.SectionTensor(R(73, 150), R(-6, 25), R(26, 75));

    /// <summary>Sharp L: outer 2 × 2 with the upper-right 1 × 1 removed (angle b = h = 2, t = 1, r = 0).</summary>
    internal static readonly CoupledVector SharpLCentroid = CoupledVector.Of(R(5, 6), R(5, 6));
    internal static readonly Symmetric2 SharpL = Symmetric2.SectionTensor(R(11, 12), R(-1, 3), R(11, 12));

    internal static readonly CoupledVector TipDown = CoupledVector.Of(Zero, R(-1));
    internal static readonly CoupledVector TipMomentCy = CoupledVector.Of(Zero, One);

    internal sealed record TipCase(string Name, Symmetric2 J, CoupledVector Force, CoupledVector Moment,
        CoupledVector W, CoupledVector Psi);

    internal static readonly TipCase[] OneSegmentCases =
    [
        new("rectangle α=0, Pz=−1", Rectangle, TipDown, CoupledVector.Zero,
            CoupledVector.Of(Zero, R(-2)), CoupledVector.Of(Zero, R(-3))),
        new("rectangle α=+90°, Pz=−1", RectangleRotated90, TipDown, CoupledVector.Zero,
            CoupledVector.Of(Zero, R(-1, 2)), CoupledVector.Of(Zero, R(-3, 4))),
        new("rectangle +α, Pz=−1", RectangleAlpha, TipDown, CoupledVector.Zero,
            CoupledVector.Of(R(18, 25), R(-73, 50)), CoupledVector.Of(R(27, 25), R(-219, 100))),
        new("rectangle −α, Pz=−1", RectangleMinusAlpha, TipDown, CoupledVector.Zero,
            CoupledVector.Of(R(-18, 25), R(-73, 50)), CoupledVector.Of(R(-27, 25), R(-219, 100))),
        new("sharp L, Pz=−1", SharpL, TipDown, CoupledVector.Zero,
            CoupledVector.Of(R(-16, 105), R(-44, 105)), CoupledVector.Of(R(-8, 35), R(-22, 35))),
        new("rectangle +α, Cy=+1", RectangleAlpha, CoupledVector.Zero, TipMomentCy,
            CoupledVector.Of(R(-27, 25), R(219, 100)), CoupledVector.Of(R(-54, 25), R(219, 50)))
    ];

    /// <summary>+α on [0, 1/2], −α on [1/2, 1], tip Pz = −1.</summary>
    internal static CantileverSegment[] TwoSegmentCantilever() =>
        [new(Midspan, E, RectangleAlpha), new(L, E, RectangleMinusAlpha)];

    internal static readonly CoupledVector TwoSegmentTipW = CoupledVector.Of(R(27, 50), R(-73, 50));
    internal static readonly CoupledVector TwoSegmentTipPsi = CoupledVector.Of(R(27, 50), R(-219, 100));
    internal static readonly CoupledVector TwoSegmentMidW = CoupledVector.Of(R(9, 40), R(-73, 160));
    internal static readonly CoupledVector TwoSegmentMidPsi = CoupledVector.Of(R(81, 100), R(-657, 400));

    /// <summary>Stress fixture: centroid-relative corner (y, z) = (1, 1/2) of the unrotated rectangle.</summary>
    internal static readonly CoupledVector RectangleCorner = CoupledVector.Of(One, Midspan);
    internal static readonly CoupledVector RotatedCorner = CoupledVector.Of(Midspan, One);
    internal static readonly CoupledVector ClampMoment = CoupledVector.Of(Zero, R(-1));
    internal static readonly SolverExactNumber CornerStress = R(33, 10);

    internal static void Same(CoupledVector expected, CoupledVector actual, string what) =>
        Assert.True(expected.SameAs(actual), $"{what}: expected {expected}, actual {actual}.");

    internal static void Same(Symmetric2 expected, Symmetric2 actual, string what) =>
        Assert.True(expected.SameAs(actual), $"{what}: expected {expected}, actual {actual}.");

    internal static void Same(SolverExactNumber expected, SolverExactNumber actual, string what) =>
        Assert.True(ExactRational.Same(expected, actual),
            $"{what}: expected {ExactRational.Format(expected)}, actual {ExactRational.Format(actual)}.");
}
