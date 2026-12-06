using Xunit;
using static SpanDraft.Tests.SolverReference.CoupledBendingFixtures;
using static SpanDraft.Tests.SolverReference.ExactRational;

namespace SpanDraft.Tests.SolverReference;

/// <summary>The exact coupled finite-element oracle against the frozen DEV-96 literals and the closed form.</summary>
public sealed class CoupledBendingOracleTests
{
    [Theory]
    [InlineData(0, 1)]
    [InlineData(1, 1)]
    [InlineData(2, 1)]
    [InlineData(3, 1)]
    [InlineData(4, 1)]
    [InlineData(5, 1)]
    [InlineData(2, 3)]
    [InlineData(4, 3)]
    [InlineData(5, 3)]
    public void OracleReproducesTheFrozenTipFixtureExactly(int index, int elements)
    {
        TipCase fixture = OneSegmentCases[index];
        CantileverSegment[] segments = [new(L, E, fixture.J)];
        CoupledOracleSolution solution = SolveTipLoaded(segments, elements, fixture.Force, fixture.Moment);
        Same(fixture.W, solution.W(L), $"{fixture.Name}, {elements} elements, w(1)");
        Same(fixture.Psi, solution.Psi(L), $"{fixture.Name}, {elements} elements, psi(1)");
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void OracleReproducesTheFrozenTwoSegmentFixtureExactly(int elementsPerSegment)
    {
        CantileverSegment[] segments = TwoSegmentCantilever();
        CoupledOracleSolution solution = SolveTipLoaded(segments, elementsPerSegment, TipDown, CoupledVector.Zero);
        Same(TwoSegmentTipW, solution.W(L), "two-segment w(1)");
        Same(TwoSegmentTipPsi, solution.Psi(L), "two-segment psi(1)");
        Same(TwoSegmentMidW, solution.W(Midspan), "two-segment w(1/2)");
        Same(TwoSegmentMidPsi, solution.Psi(Midspan), "two-segment psi(1/2)");
    }

    [Fact]
    public void EveryInteriorNodeMatchesTheClosedFormUnderPointLoads()
    {
        // Hermite elements are nodally exact for point loads; a refined mesh checks interior nodes too.
        CantileverSegment[] segments = TwoSegmentCantilever();
        CoupledVector force = CoupledVector.Of(R(1, 3), R(-1)), moment = CoupledVector.Of(R(-2, 7), R(1, 2));
        var oracle = CoupledBendingReferenceOracle.Cantilever(segments, elementsPerSegment: 4);
        oracle.AddForce(oracle.NodeCount - 1, force);
        oracle.AddMoment(oracle.NodeCount - 1, moment);
        CoupledOracleSolution solution = oracle.Solve();
        for (int node = 0; node < oracle.NodeCount; node++)
        {
            var expected = CoupledCantileverClosedForm.At(segments, force, moment, oracle.Position(node));
            Same(expected.W, solution.W(node), $"w at node {node}");
            Same(expected.Psi, solution.Psi(node), $"psi at node {node}");
        }
    }

    [Fact]
    public void ScaledPlanarCaseReproducesTheScalarCantileverFormula()
    {
        // E = 2, L = 3, Iy = 1/6, Iz = 2/3, Pz = −1: w = P L³/(3 E Iy) = −27, Θ = P L²/(2 E Iy) = −27/2.
        CantileverSegment[] segments = [new(R(3), R(2), Rectangle)];
        CoupledOracleSolution solution = SolveTipLoaded(segments, 2, TipDown, CoupledVector.Zero);
        Same(CoupledVector.Of(Zero, R(-27)), solution.W(R(3)), "scaled w(L)");
        Same(CoupledVector.Of(Zero, R(-27, 2)), solution.Psi(R(3)), "scaled psi(L)");
    }

    [Fact]
    public void ScaledCoupledCaseMatchesTheClosedForm()
    {
        CantileverSegment[] segments = [new(R(3, 4), R(5, 2), RectangleAlpha), new(R(3, 2), R(7, 3), SharpL)];
        CoupledVector force = CoupledVector.Of(R(2, 5), R(-3));
        CoupledOracleSolution solution = SolveTipLoaded(segments, 2, force, CoupledVector.Zero);
        var expected = CoupledCantileverClosedForm.Tip(segments, force, CoupledVector.Zero);
        Same(expected.W, solution.W(R(3, 2)), "scaled coupled w(L)");
        Same(expected.Psi, solution.Psi(R(3, 2)), "scaled coupled psi(L)");
    }

    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    public void UniformLoadGivesExactNodalTipValuesOnly(int elements)
    {
        // q = [qy, qz] on [0, L]: w(L) = J⁻¹ q L⁴/(8E), psi(L) = J⁻¹ q L³/(6E). No moment-field check under q.
        SolverExactNumber length = R(2), modulus = R(3);
        CoupledVector q = CoupledVector.Of(R(1, 2), R(-1));
        var oracle = CoupledBendingReferenceOracle.Cantilever([new(length, modulus, RectangleAlpha)], elements);
        for (int element = 0; element < elements; element++)
            oracle.AddUniformLoad(element, q);
        CoupledOracleSolution solution = oracle.Solve();
        CoupledVector jq = RectangleAlpha.Inverse() * q;
        Same((length * length * length * length / (R(8) * modulus)) * jq, solution.W(length), "UDL w(L)");
        Same((length * length * length / (R(6) * modulus)) * jq, solution.Psi(length), "UDL psi(L)");
        Assert.Throws<InvalidOperationException>(() => solution.ElementEndMoment(0, rightEnd: false));
    }

    [Fact]
    public void RecoveredClampMomentGivesTheFrozenCornerStresses()
    {
        CoupledOracleSolution solution = SolveTipLoaded([new(L, E, RectangleAlpha)], 2, TipDown, CoupledVector.Zero);
        CoupledVector clamp = solution.ElementEndMoment(0, rightEnd: false);
        Same(ClampMoment, clamp, "oracle m(0)");
        Same(CoupledVector.Of(Zero, R(-1, 2)), solution.ElementEndMoment(0, rightEnd: true), "oracle m(1/2−)");
        Same(CoupledVector.Of(Zero, R(-1, 2)), solution.ElementEndMoment(1, rightEnd: false), "oracle m(1/2+)");
        Same(CoupledVector.Zero, solution.ElementEndMoment(1, rightEnd: true), "oracle m(1)");
        Same(CornerStress, CoupledBendingContract.BendingStress(RotatedCorner, RectangleAlpha, clamp), "sigma(1/2, 1)");
        Same(Negate(CornerStress), CoupledBendingContract.BendingStress(R(-1) * RotatedCorner, RectangleAlpha, clamp),
            "sigma(−1/2, −1)");
    }

    [Fact]
    public void TipMomentGivesAConstantMomentField()
    {
        // m+ − m− = −c at the free end gives m = c = [0, Cy] along the whole beam.
        CoupledOracleSolution solution = SolveTipLoaded([new(L, E, RectangleAlpha)], 2, CoupledVector.Zero, TipMomentCy);
        for (int element = 0; element < 2; element++)
        {
            Same(TipMomentCy, solution.ElementEndMoment(element, rightEnd: false), $"m left of element {element}");
            Same(TipMomentCy, solution.ElementEndMoment(element, rightEnd: true), $"m right of element {element}");
        }
    }

    [Fact]
    public void HermiteBendingMatrixIsTheScalarEulerBernoulliStiffness()
    {
        SolverExactNumber[,] k = CoupledBendingReferenceOracle.HermiteBendingMatrix(R(2));
        SolverExactNumber[,] expected =
        {
            { R(3, 2), R(3, 2), R(-3, 2), R(3, 2) },
            { R(3, 2), R(2), R(-3, 2), One },
            { R(-3, 2), R(-3, 2), R(3, 2), R(-3, 2) },
            { R(3, 2), One, R(-3, 2), R(2) }
        };
        for (int i = 0; i < 4; i++)
            for (int j = 0; j < 4; j++)
                Same(expected[i, j], k[i, j], $"k[{i},{j}]");
    }

    internal static CoupledOracleSolution SolveTipLoaded(IReadOnlyList<CantileverSegment> segments, int elementsPerSegment,
        CoupledVector force, CoupledVector moment)
    {
        var oracle = CoupledBendingReferenceOracle.Cantilever(segments, elementsPerSegment);
        oracle.AddForce(oracle.NodeCount - 1, force);
        oracle.AddMoment(oracle.NodeCount - 1, moment);
        return oracle.Solve();
    }
}
