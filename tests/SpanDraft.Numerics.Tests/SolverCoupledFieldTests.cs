using SpanDraft.Solver.Kernel;
using SpanDraft.Tests.SolverReference;
using Xunit;
using static SpanDraft.Tests.SolverReference.ExactRational;

namespace SpanDraft.Tests;

/// <summary>
/// Coupled fields (DEV-96 block 4): one-sided limits and ends (D1, D2), shared station kinematics (D3), the directional
/// release (D4), interior fields under loads (D6), bit-adjacent queries after certification (D7), the uniform piece
/// majorant L2 with the trace check of L3 (D8, Mtrace), the physical cross term (M25) and the query validation (M29).
/// </summary>
public sealed class SolverCoupledFieldTests
{
    private static readonly Dictionary<string, Func<InstalledTestCase>> Fixtures = SolverCoupledMechanicsTests.Positive;

    public static TheoryData<string> Cases => new(Fixtures.Keys);

    private static (InstalledTestCase Test, CoupledResult Result) Solve(string name)
    {
        InstalledTestCase test = Fixtures[name]();
        return (test, CoupledKernel.Solve(test.Snapshot()));
    }

    private static ulong Bits(double value) => BitConverter.DoubleToUInt64Bits(value);

    [Fact]
    public void OneSidedLimitsKeepTheJumpsOfLoadsAndSupports()
    {
        // D1, Mincl: at the force of -1 at 1/4 (no support) Vz jumps by exactly -1 and nothing is averaged; at the moment of
        // 1/2 there My jumps by -1/2; at the roller at 3/4 Vz jumps by reaction + 5. The oracle check covers every side.
        var (test, result) = Solve("A8 point loads at support, boundary and end");
        CoupledOracleSolution solution = test.Reference().Oracle().Solve();
        CoupledOutputField left = result.EvaluateAt(0.25, FieldSide.Left), right = result.EvaluateAt(0.25, FieldSide.Right);
        SolverExactNumber jump = SolverExactNumber.From(right[CoupledComponent.Vz].Value) -
            SolverExactNumber.From(left[CoupledComponent.Vz].Value);
        double slack = right[CoupledComponent.Vz].VerifiedOutputBound + left[CoupledComponent.Vz].VerifiedOutputBound;
        Assert.True(Within(jump, R(-1), slack * 2), "Vz jumps by the force");
        SolverExactNumber momentJump = SolverExactNumber.From(right[CoupledComponent.My].Value) -
            SolverExactNumber.From(left[CoupledComponent.My].Value);
        Assert.True(Within(momentJump, R(-1, 2), (right[CoupledComponent.My].VerifiedOutputBound +
            left[CoupledComponent.My].VerifiedOutputBound) * 2), "My jumps by minus the applied moment");
        CoupledField exactLeft = solution.FieldAt(R(1, 4), leftLimit: true), exactRight = solution.FieldAt(R(1, 4));
        Assert.False(Same(exactLeft.V.Z, exactRight.V.Z));
        CoupledResultChecks.Field(solution, left, "A8");
        CoupledResultChecks.Field(solution, right, "A8");
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void BeamEndsReturnThePhysicalInwardLimitOnBothSides(string name)
    {
        // D2: x = 0 and x = L report the inward side for both requested sides, bit for bit.
        var (_, result) = Solve(name);
        double length = result.Fields.Length;
        foreach (var (x, physical) in new[] { (0.0, FieldSide.Right), (length, FieldSide.Left) })
        {
            CoupledOutputField a = result.EvaluateAt(x, FieldSide.Left), b = result.EvaluateAt(x, FieldSide.Right);
            Assert.Equal(physical, a.Side);
            Assert.Equal(physical, b.Side);
            Assert.Equal(a.Components.Select(o => (Bits(o.Value), Bits(o.VerifiedOutputBound))),
                b.Components.Select(o => (Bits(o.Value), Bits(o.VerifiedOutputBound))));
        }
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void StationKinematicsAreSharedBitwise(string name)
    {
        // D3: at every interior mechanical station w and psi are the verified state on both sides (value and bound), except
        // psiZ at a release, whose left value comes from the left piece.
        var (_, result) = Solve(name);
        CoupledFields fields = result.Fields;
        for (int i = 1; i < fields.Stations.Length - 1; i++)
        {
            double x = fields.Stations[i].Position;
            NormalizedCoupledField left = fields.EvaluateNormalized(x, FieldSide.Left);
            NormalizedCoupledField right = fields.EvaluateNormalized(x, FieldSide.Right);
            for (int c = 0; c < 4; c++)
            {
                Assert.Equal(Bits(fields.State[8 * i + c]), Bits(right.Values[c]));
                Assert.Equal(Bits(fields.StateBound[8 * i + c]), Bits(right.Bounds[c]));
                if (fields.Stations[i].Release && c == (int)CoupledComponent.PsiZ)
                    continue;
                Assert.Equal(Bits(right.Values[c]), Bits(left.Values[c]));
                Assert.Equal(Bits(right.Bounds[c]), Bits(left.Bounds[c]));
            }
        }
    }

    [Fact]
    public void ReleaseLetsOnlyPsiZJumpAndTransmitsMz()
    {
        // D4: at the release of B12 My is the exact zero on both sides, psiZ jumps, psiY and Mz are continuous and Mz is
        // transmitted (nonzero).
        var (test, result) = Solve("B12 release with force, support and section boundary");
        CoupledOracleSolution solution = test.Reference().Oracle().Solve();
        CoupledOutputField left = result.EvaluateAt(0.5, FieldSide.Left), right = result.EvaluateAt(0.5, FieldSide.Right);
        Assert.Equal(0UL, Bits(left[CoupledComponent.My].Value));
        Assert.Equal(0UL, Bits(right[CoupledComponent.My].Value));
        CoupledField exactLeft = solution.FieldAt(R(1, 2), leftLimit: true), exactRight = solution.FieldAt(R(1, 2));
        Assert.False(Same(exactLeft.Psi.Z, exactRight.Psi.Z), "psiZ jumps");
        Assert.True(Same(exactLeft.M.Y, exactRight.M.Y) && !IsZero(exactLeft.M.Y), "Mz is continuous and transmitted");
        Assert.True(Same(exactLeft.Psi.Y, exactRight.Psi.Y), "psiY is continuous");
        Assert.NotEqual(Bits(left[CoupledComponent.PsiZ].Value), Bits(right[CoupledComponent.PsiZ].Value));
        Assert.Equal(Bits(left[CoupledComponent.PsiY].Value), Bits(right[CoupledComponent.PsiY].Value));
        CoupledResultChecks.Field(solution, left, "B12");
        CoupledResultChecks.Field(solution, right, "B12");
    }

    [Theory]
    [InlineData("A5 linear load with sign change, clipped at a support")]
    [InlineData("A9 overlapping, coincident and cancelling loads with self-weight")]
    [InlineData("F1 fixed, release, roller under a line load")]
    [InlineData("C13a fixed-fixed, two oblique sections, rho 10^4")]
    public void InteriorFieldsUnderLoadsEncloseTheBubbleOracle(string name)
    {
        // D6: 24 positions per piece under constant, linear, overlapping and clipped loads, against the exact
        // Hermite-plus-bubble fields.
        var (test, result) = Solve(name);
        CoupledOracleSolution solution = test.Reference().Oracle().Solve();
        foreach (CoupledPiece piece in result.Pieces)
            for (int k = 1; k < 25; k++)
            {
                double x = piece.Start + (piece.End - piece.Start) * k / 25;
                if (!ExactOrder.Greater(x, piece.Start) || !ExactOrder.Less(x, piece.End))
                    continue;
                CoupledResultChecks.Field(solution, result.EvaluateAt(x, FieldSide.Interior), name);
            }
    }

    [Theory]
    [InlineData("A8 point loads at support, boundary and end")]
    [InlineData("C13a fixed-fixed, two oblique sections, rho 10^4")]
    [InlineData("C5-4 subnormal principal moments, normal products")]
    [InlineData("Scaled beam with exponents away from zero")]
    public void BitAdjacentQueriesStayCertifiedAfterThePieceProof(string name)
    {
        // D7: after the whole-piece certification no query next to an event raises a range failure, and each encloses the
        // exact field; its normalized bound stays within the uniform majorant of the piece (L2).
        var (test, result) = Solve(name);
        CoupledOracleSolution solution = test.Reference().Oracle().Solve();
        foreach (CoupledPiece piece in result.Pieces)
            foreach (double x in new[] { Math.BitIncrement(piece.Start), Math.BitDecrement(piece.End) })
            {
                if (!ExactOrder.Greater(x, piece.Start) || !ExactOrder.Less(x, piece.End))
                    continue;
                CoupledResultChecks.Field(solution, result.EvaluateAt(x, FieldSide.Interior), name);
                NormalizedCoupledField field = result.Fields.EvaluateNormalized(x, FieldSide.Interior);
                for (int c = 0; c < 8; c++)
                    Assert.True(field.Bounds[c] <= piece.Quality.Bounds[c], $"{name}: bound at {x:R} above the majorant");
            }
    }

    [Theory]
    [InlineData("A5 linear load with sign change, clipped at a support")]
    [InlineData("A8 point loads at support, boundary and end")]
    [InlineData("A9 overlapping, coincident and cancelling loads with self-weight")]
    [InlineData("B12 release with force, support and section boundary")]
    [InlineData("F4 mixed coupled and decoupled sections")]
    [InlineData("C13b fixed-fixed, two oblique sections, rho 10^5")]
    public void EveryTracedNodeIsMajorizedByThePieceEnd(string name)
    {
        // L3 and L2: at interior positions and at x1 (left) the interior expression records the same number of nodes, and
        // each recorded Magnitude and Error at x is at most the one at x1, so the branch structure is constant and the
        // induction of L2 holds node by node. The query's SI bound stays within the gate budget of the piece (L4).
        var (_, result) = Solve(name);
        CoupledFields fields = result.Fields;
        foreach (CoupledPiece piece in result.Pieces)
        {
            List<Bounded> end = Trace(fields, piece.Interval, piece.End, FieldSide.Left);
            foreach (double share in new[] { 1e-9, 0.25, 0.5, 0.75, 1 - 1e-9 })
            {
                double x = piece.Start + (piece.End - piece.Start) * share;
                if (!ExactOrder.Greater(x, piece.Start) || !ExactOrder.Less(x, piece.End))
                    continue;
                List<Bounded> inner = Trace(fields, piece.Interval, x, FieldSide.Interior);
                Assert.Equal(end.Count, inner.Count);
                for (int k = 0; k < end.Count; k++)
                {
                    Assert.True(inner[k].Magnitude <= end[k].Magnitude, $"{name}: magnitude of node {k} at {x:R}");
                    Assert.True(inner[k].Error <= end[k].Error, $"{name}: error of node {k} at {x:R}");
                }
                CoupledOutputField query = fields.EvaluateAt(x, FieldSide.Interior);
                for (int c = 0; c < 8; c++)
                {
                    OutputGateCheck budget = BendingOutputQuality.Check(piece.Quality.Bounds[c],
                        result.Quality.ScalesLow[c], fields.Exponent(c));
                    Assert.True(query.Components[c].VerifiedOutputBound <= budget.BoundSI, $"{name}: SI bound at {x:R}");
                }
            }
        }
    }

    private static List<Bounded> Trace(CoupledFields fields, int interval, double x, FieldSide side)
    {
        using var trace = new BoundedTrace();
        fields.EvaluateInterior(interval, x, side);
        return [.. trace.Nodes];
    }

    [Fact]
    public void EndpointBoundsAloneDoNotMajorizeTheInterior()
    {
        // D8 adversarial: on the fixed-fixed C13a pieces the station sides carry the small state bounds, while an interior
        // query propagates the state error over the distance. The larger of the two endpoint bounds is below the interior
        // bound, so a maximum of endpoint bounds (M24-type mutation) is not a uniform bound; the L2 majorant is.
        var (_, result) = Solve("C13a fixed-fixed, two oblique sections, rho 10^4");
        CoupledFields fields = result.Fields;
        bool exceeded = false;
        foreach (CoupledPiece piece in result.Pieces)
        {
            NormalizedCoupledField start = fields.EvaluateNormalized(piece.Start, FieldSide.Right);
            NormalizedCoupledField end = fields.EvaluateNormalized(piece.End, FieldSide.Left);
            NormalizedCoupledField middle = fields.EvaluateNormalized((piece.Start + piece.End) / 2, FieldSide.Interior);
            for (int c = 0; c < 4; c++)
            {
                exceeded |= middle.Bounds[c] > Math.Max(start.Bounds[c], end.Bounds[c]);
                Assert.True(middle.Bounds[c] <= piece.Quality.Bounds[c]);
            }
        }
        Assert.True(exceeded, "an interior bound exceeds both endpoint bounds");
    }

    [Fact]
    public void DiscardedOverflowingOperandIsRejectedByTheMajorant()
    {
        // Mtrace: an operand with an infinite Magnitude that an exact-zero factor discards leaves a finite result, so only
        // the trace of every constructed node reveals it; the majorant check rejects the trace.
        using var trace = new BoundedTrace();
        var overflowing = new Bounded(1, 0, double.PositiveInfinity);
        Bounded product = default(Bounded) * overflowing;
        Assert.Equal(0, product.Magnitude);
        Assert.Throws<NumericalRangeException>(() => CoupledFields.RequireFinite(trace.Nodes));
        Assert.Throws<NumericalRangeException>(() => CoupledFields.RequireFinite([overflowing]));
        CoupledFields.RequireFinite([product, new Bounded(2, 1)]);
    }

    [Fact]
    public void MajorantRejectsAnOverflowThatOnlyADiscardedSubtreeHolds()
    {
        // L2 focus test at the production site (block 6, mutant "trace recorded but not checked"): at a release origin My
        // is the exact zero, so c1_a1 = s Hb_a1 enters only products that the exact-zero shortcut discards. With Hb_a1
        // just below MaxDouble / s the node keeps a finite value while its directed magnitude overflows; every field
        // component stays finite, so only the check of the whole trace in Majorant rejects the piece.
        InstalledTestCase test = InstalledTestCase.Uniform(1.5, 1, 100, 1, 0.6, 0.8).Fixed(0).Force(1.5, -1);
        CoupledFields fields = CoupledKernel.Solve(test.Snapshot()).Fields;
        Bounded s = RoundCounted.BoundedDistance(1.5, 0, fields.EL);
        double candidate = double.MaxValue / s.Value, huge = 0;
        Bounded node = default;
        for (int k = 0; k < 4096 && huge == 0; k++, candidate = Math.BitDecrement(candidate))
        {
            try
            {
                node = s * new Bounded(candidate, new RoundCounted(candidate, 1).Bound());
                if (!double.IsFinite(node.Magnitude))
                    huge = candidate;
            }
            catch (NumericalRangeException)
            {
            }
        }
        Assert.True(double.IsFinite(node.Value) && !double.IsFinite(node.Magnitude), "precondition: finite value, overflowing magnitude");
        RoundCounted[,] compliance = (RoundCounted[,])fields.Preparation.Compliances[0].Clone();
        compliance[0, 1] = compliance[1, 1] = new RoundCounted(huge, 1);
        double[] state = [.. fields.State], bound = [.. fields.StateBound];
        (state[5], bound[5]) = (0, 0);
        foreach (int c in new[] { 6, 7 })
            (state[c], bound[c]) = (1e-300, 1e-300);
        CoupledFields modified = fields with
        {
            Preparation = fields.Preparation with { Compliances = [compliance] },
            State = [.. state],
            StateBound = [.. bound]
        };
        Bounded[] field = modified.EvaluateInterior(0, 1.5, FieldSide.Left);
        Assert.All(field, f => Assert.True(double.IsFinite(f.Magnitude) && double.IsFinite(f.Error)));
        Assert.Throws<NumericalRangeException>(() => modified.Majorant(0, 1.5));
        // The unmodified piece passes the same check.
        Assert.True(fields.Majorant(0, 1.5).Nodes > 0);
    }

    [Fact]
    public void PhysicalBoundIncludesTheOtherMomentDirection()
    {
        // M25: on the oblique cantilever Mz = 0, My != 0 and H_yz != 0 with q_y = 0. The psiY bound of the piece must
        // include H_yz My; the exact tip psiY exceeds the bound without that cross term.
        var (test, result) = Solve("K4 oblique cantilever, rho 10^4");
        CoupledFields fields = result.Fields;
        CoupledPiece piece = Assert.Single(result.Pieces);
        NormalizedCoupledField start = fields.EvaluateNormalized(0, FieldSide.Right);
        double[] physical = CoupledOutputQuality.PhysicalUpper(fields, 0, 0, 1, start);
        CoupledOracleSolution solution = test.Reference().Oracle().Solve();
        SolverExactNumber tipPsiY = solution.FieldAt(One, leftLimit: true).Psi.Y.Abs() *
            SolverExactNumber.PowerOfTwo(-fields.Exponent((int)CoupledComponent.PsiY));
        Assert.True(tipPsiY.CompareTo(SolverExactNumber.From(physical[(int)CoupledComponent.PsiY])) <= 0);
        double h = 1, mzBar = Directed.Add(Math.Abs(start.Values[4]), start.Bounds[4], true);
        RoundCounted hyy = fields.Preparation.Compliance(0, 0, 0);
        double withoutCross = Directed.Add(Directed.Add(Math.Abs(start.Values[2]), start.Bounds[2], true),
            Directed.Multiply(h, Directed.Multiply(Directed.Add(Math.Abs(hyy.Value), hyy.Bound(), true),
                Directed.Add(mzBar, Directed.Multiply(h, Directed.Add(Math.Abs(start.Values[6]), start.Bounds[6], true), true),
                    true), true), true), true);
        Assert.True(tipPsiY.CompareTo(SolverExactNumber.From(withoutCross)) > 0, "the bound without H_yz My misses psiY");
        Assert.Equal(piece.Quality.PhysicalUpper[(int)CoupledComponent.PsiY], physical[(int)CoupledComponent.PsiY]);
    }

    [Fact]
    public void QueriesAreValidatedFromStoredBits()
    {
        // M29 (gradual; E8c repeats it under DAZ/FZ): -Epsilon is outside, Epsilon left of a beam with a station at 0 is
        // an interior query of the first piece, not the station; Interior at an event and an undefined side are rejected.
        var (test, result) = Solve("K4 oblique cantilever, rho 10^4");
        Assert.Throws<ArgumentOutOfRangeException>(() => result.EvaluateAt(-double.Epsilon, FieldSide.Left));
        Assert.Throws<ArgumentOutOfRangeException>(() => result.EvaluateAt(Math.BitIncrement(1.0), FieldSide.Left));
        Assert.Throws<ArgumentOutOfRangeException>(() => result.EvaluateAt(0.5, (FieldSide)7));
        Assert.Throws<ArgumentException>(() => result.EvaluateAt(1, FieldSide.Interior));
        CoupledOutputField near = result.EvaluateAt(double.Epsilon, FieldSide.Left);
        Assert.Equal(FieldSide.Left, near.Side);
        Assert.Equal(double.Epsilon, near.Position);
        CoupledOutputField station = result.EvaluateAt(0, FieldSide.Right);
        Assert.NotEqual(Bits(station[CoupledComponent.My].VerifiedOutputBound), Bits(near[CoupledComponent.My].VerifiedOutputBound));
        CoupledResultChecks.Field(test.Reference().Oracle().Solve(), near, "K4");
    }
}
