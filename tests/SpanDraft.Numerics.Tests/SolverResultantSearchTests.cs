using System.Collections.Immutable;
using SpanDraft.Solver.Kernel;
using Xunit;
using static System.BitConverter;
using static SpanDraft.Tests.SolverResultantReference;
using Rational = SpanDraft.Tests.SolverExactRootOracle.Rational;

namespace SpanDraft.Tests;

/// <summary>
/// The resultant displacement search on exact analytic pieces (docs/NUMERICS.md#continuous-resultant-certificates): the concept
/// fixtures of validation/investigations/coupled-solver-design/stage4-block1, the exact stop rule, the directed roots and
/// the targeted negative controls. The refusal pieces are synthetic; no accepted beam with such fields is claimed.
/// </summary>
public sealed class SolverResultantSearchTests
{
    private static CandidateFraction Q(long numerator, long denominator = 1, long exponent = 0) =>
        CandidateFraction.Quotient(numerator, denominator, exponent);

    private static ResultantPiece Piece(CandidateFraction[] y, CandidateFraction[] z, double start = 0, double end = 1,
        CandidateFraction[]? yError = null)
    {
        ImmutableArray<ExactVector> coefficients = [.. Enumerable.Range(0, Math.Max(y.Length, z.Length)).Select(i =>
        {
            CandidateFraction b = i < y.Length ? y[i] : CandidateFraction.Zero;
            CandidateFraction c = i < z.Length ? z[i] : CandidateFraction.Zero;
            CandidateFraction e = yError is not null && i < yError.Length ? yError[i] : CandidateFraction.Zero;
            return new ExactVector(new(b - e, b + e), ExactInterval.Point(c));
        })];
        return new(start, end, 0, coefficients, []);
    }

    private static CandidateFraction[] P(params long[] values) => [.. values.Select(v => Q(v))];

    /// <summary>The certificate with tolerance scale / 10^8, checked against the independent reference of every piece.</summary>
    private static ResultantCertificate Check(CandidateFraction scale, params ResultantPiece[] pieces)
    {
        CandidateFraction tolerance = scale / 100_000_000;
        ResultantCertificate result = ResultantSearch.Find(pieces, tolerance, 4096);
        var references = pieces.Select(p => MaximumSquared(
            [.. p.Displacement.Select(c => R(c.Y.Low))], [.. p.Displacement.Select(c => R(c.Z.Low))])).ToArray();
        Rational low = references.Select(r => r.Low).Aggregate(Max), high = references.Select(r => r.High).Aggregate(Max);
        Assert.True(AtMost(R(result.LowerSquared), low), "The lower bound exceeds the maximum.");
        Assert.True(AtMost(high, R(result.UpperSquared)), "The upper bound misses the maximum.");
        Assert.True(RootsWithin(R(result.UpperSquared), R(result.LowerSquared), R(tolerance)));
        return result;
    }

    // wy = t (1 - t)^2, wz = t^2 (1 - t): the resultant maximum sqrt(2) / 8 at 1/2, the component maxima at 1/3 and 2/3.
    private static ResultantPiece Different(double start = 0, double end = 1) => Piece(P(0, 1, -2, 1), P(0, 0, 1, -1), start, end);

    [Fact]
    public void ResultantMaximumDiffersFromTheCombinationOfTheComponentMaxima()
    {
        ResultantCertificate result = Check(Q(1), Different());
        // The split counts of the concept prototype, which implements the same search with Python fractions.
        Assert.Equal(21, result.Splits);
        Assert.Equal(0.5, result.Position);
        Assert.Equal(FieldSide.Interior, result.Side);
        Assert.Equal(0, CandidateFraction.Compare(result.LowerSquared, Q(1, 32)));
        // Negative control: the separate component maxima 4/27 combine to a norm the beam never reaches.
        CandidateFraction combined = Q(4, 27) * Q(4, 27) * Q(2);
        Assert.True(CandidateFraction.Compare(combined, result.UpperSquared) > 0);
        // Negative control: an upper bound from the piece ends alone is zero and misses the interior maximum.
        Assert.All(new[] { Q(0), Q(1) }, t =>
            Assert.True(ExactVector.Polynomial(Different().Displacement, t).UpperNormSquared().IsZero));
    }

    [Fact]
    public void EachQuantityUsesItsOwnPolynomialForBoundsAndWitness()
    {
        ResultantPiece displacement = Different();
        ResultantPiece shear = Piece(P(1), P(0, 4, -4));
        ResultantPiece moment = Piece(P(1), P(0, 1, 0, -1));
        ResultantPiece piece = displacement with { Shear = shear.Displacement, Moment = moment.Displacement };
        ResultantCertificate w = ResultantSearch.Find([piece], Q(1, 100_000_000), 4096);
        ResultantCertificate v = ResultantSearch.Find([piece], Q(1, 100_000_000), 4096, quantity: ResultantQuantity.ShearForce);
        ResultantCertificate m = ResultantSearch.Find([piece], Q(1, 100_000_000), 4096, quantity: ResultantQuantity.BendingMoment);
        Assert.Equal(0, CandidateFraction.Compare(w.LowerSquared, Q(1, 32)));
        Assert.Equal(0, CandidateFraction.Compare(v.LowerSquared, Q(2)));
        Assert.True(CandidateFraction.Compare(m.LowerSquared, Q(31, 27)) <= 0);
        Assert.True(CandidateFraction.Compare(m.UpperSquared, Q(31, 27)) >= 0);
        foreach (var (quantity, result) in new[] { (ResultantQuantity.Displacement, w), (ResultantQuantity.ShearForce, v), (ResultantQuantity.BendingMoment, m) })
        {
            CandidateFraction atWitness = ExactVector.Polynomial(piece.Coefficients(quantity), CandidateFraction.From(result.Position)).LowerNormSquared();
            Assert.Equal(0, CandidateFraction.Compare(atWitness, result.LowerSquared));
        }
        // Negative control: either other field gives a different witness value for shear.
        Assert.NotEqual(0, CandidateFraction.Compare(ExactVector.Polynomial(piece.Displacement, Q(1, 2)).LowerNormSquared(), v.LowerSquared));
        Assert.NotEqual(0, CandidateFraction.Compare(ExactVector.Polynomial(piece.Moment, Q(1, 2)).LowerNormSquared(), v.LowerSquared));
        AssertRefused(() => ResultantSearch.Find([piece], Q(1, 100_000_000), 0, quantity: ResultantQuantity.BendingMoment));
        ResultantPiece uncertain = Piece(P(1), P(0), yError: [Q(1, 1000)]);
        AssertRefused(() => ResultantSearch.Find([piece with { Shear = uncertain.Displacement }], Q(1, 100_000_000), 32, quantity: ResultantQuantity.ShearForce));
    }

    [Fact]
    public void AlternativeAcceptanceIsIndependentAndContinuesWithinTheSameBudget()
    {
        int calls = 0;
        var piece = Different();
        var certificate = ResultantSearch.Find([piece], Q(0), 100, accept: _ => false,
            alternativeAccept: c => { calls++; return c.Splits >= 2; });
        Assert.Equal(2, certificate.Splits);
        Assert.Equal(3, calls);
        AssertRefused(() => ResultantSearch.Find([piece], Q(0), 1, accept: _ => false,
            alternativeAccept: c => c.Splits >= 2));
        var constant = Piece(P(1), P(0), yError: [Q(1, 1000)]);
        AssertRefused(() => ResultantSearch.Find([constant], Q(0), 10, accept: _ => false,
            alternativeAccept: _ => false));
    }

    [Fact]
    public void ConceptPolynomialsAreEnclosed()
    {
        Assert.Equal(13, Check(Q(1), Piece([Q(0), Q(1, 3), Q(-2), Q(3), Q(-2), Q(2, 3)], P(0, -1, 3, -4, 3, -1))).Splits);
        Assert.Equal(0, Check(Q(5), Piece(P(3), P(4))).Splits);
        ResultantCertificate zero = Check(Q(1), Piece(P(0), P(0)));
        Assert.True(zero.UpperSquared.IsZero);
        Assert.Equal((0d, FieldSide.Right), (zero.Position, zero.Side));
        Assert.Equal(1, Check(Q(1), Piece([Q(15, 16), Q(1, 2), Q(-3, 2), Q(2), Q(-1)], P(0))).Splits);
        Check(Q(1), Piece([Q(1), Q(-1, 1, -30), Q(-1)], P(0)));
        Assert.Equal(12, Check(Q(1), Piece([Q(1) - Q(1, 1, -24), Q(1, 1, -11), Q(-1)], P(0))).Splits);
        // Two equal interior maxima 1 - ((t - a)(t - b))^2 at a distance of 2^-11.
        CandidateFraction a = Q(1, 2) - Q(1, 1, -12), b = Q(1, 2) + Q(1, 1, -12), two = Q(2);
        Check(Q(1), Piece([Q(1) - a * a * b * b, two * a * b * (a + b), -((a + b) * (a + b)) - two * a * b,
            two * (a + b), Q(-1)], P(0)));
        Check(Q(1), Piece([Q(0), Q(1, 1, -40), Q(-1, 1, -40)], P(0)));
    }

    [Fact]
    public void StationaryPointsBesideAnExactBisectionRootAreNotLost()
    {
        // w = 1 - ((t - 1/2)^2 - d^2)^2 with d = 2^-52: stationary at 1/2, which bisection hits exactly, and the two
        // maxima of value 1 at 1/2 -+ d, closer to it than the isolation width 2^-48 of the reference.
        CandidateFraction c = Q(1, 4) - Q(1, 1, -104);
        CandidateFraction[] w = [Q(1) - c * c, Q(2) * c, -(Q(1) + Q(2) * c), Q(2), Q(-1)];
        Rational d = R(Math.ScaleB(1, -52)), half = R(1, 2);

        var roots = SolverExactRootOracle.InteriorRoots(SquaredNorm([.. w.Select(R)], [Rational.Zero]).Derivative());
        Assert.Equal(3, roots.Count);
        foreach (var (root, (low, high)) in new[] { half - d, half, half + d }.Zip(roots))
            Assert.True(AtMost(low, root) && AtMost(root, high), "A bracket misses its stationary point.");
        Assert.True(AtMost(roots[0].High, roots[1].Low) && AtMost(roots[1].High, roots[2].Low), "The brackets overlap.");

        var (_, maximum) = MaximumSquared([.. w.Select(R)], [Rational.Zero]);
        Assert.True(AtMost(Rational.One, maximum), "The reference misses the outer maxima.");
        // The search certificate against the exact maximum 1: here the reference bracket is wider than its upper bound.
        ResultantCertificate certificate = ResultantSearch.Find([Piece(w, P(0))], Q(1, 100_000_000), 4096);
        Assert.True(CandidateFraction.Compare(certificate.LowerSquared, Q(1)) <= 0);
        Assert.True(CandidateFraction.Compare(certificate.UpperSquared, Q(1)) >= 0);
    }

    [Fact]
    public void ExactTiesTakeTheEarliestPositionAndTheLeftSide()
    {
        ResultantCertificate result = Check(Q(1), Piece(P(1, -4, 4), P(0)), Piece(P(1, -4, 4), P(0), 1, 2));
        Assert.Equal((0d, FieldSide.Right, 0), (result.Position, result.Side, result.Piece));
        // A shared station of equal norm: the left side of the earlier piece precedes the right side of the next one.
        ResultantCertificate station = Check(Q(1), Piece(P(0, 1), P(0)), Piece(P(1, -1), P(0), 1, 2));
        Assert.Equal((1d, FieldSide.Left, 0), (station.Position, station.Side, station.Piece));
    }

    [Fact]
    public void GlobalQueueFindsTheLargerOfTwoPieces()
    {
        ResultantPiece larger = Different(1, 2);
        larger = larger with { Displacement = [.. larger.Displacement.Select(c => c.Scale(Q(3)))] };
        ResultantCertificate result = Check(Q(3), Different(), larger);
        Assert.Equal((1.5, 1), (result.Position, result.Piece));
    }

    [Theory]
    [InlineData(-900)]
    [InlineData(900)]
    public void PowerOfTwoScalingKeepsTheCertificate(int exponent)
    {
        CandidateFraction scale = Q(1, 1, exponent);
        ResultantPiece piece = Different();
        piece = piece with { Displacement = [.. piece.Displacement.Select(c => c.Scale(scale))] };
        ResultantCertificate plain = Check(Q(1), Different()), scaled = Check(scale, piece);
        Assert.Equal((plain.Position, plain.Splits), (scaled.Position, scaled.Splits));
        Assert.Equal(0, CandidateFraction.Compare(scaled.LowerSquared, plain.LowerSquared * scale * scale));
    }

    [Fact]
    public void UnrepresentableInteriorWitnessIsRefused()
    {
        // Between two adjacent positions no interior x exists: w = t (1 - t) cannot be witnessed.
        double a = 1, b = Math.BitIncrement(1d);
        ResultantPiece piece = Piece(P(0, 1, -1), P(0), a, b);
        CandidateFraction tolerance = Q(1, 100_000_000);
        AssertRefused(() => ResultantSearch.Find([piece], tolerance, 64, 32));
        // Negative control: the value at the unrounded midpoint would close the gap although no stored x attains it.
        CandidateFraction midpoint = ExactVector.Polynomial(piece.Displacement, Q(1, 2)).LowerNormSquared();
        Assert.True(ResultantSearch.GapClosed(Q(1, 16), midpoint, tolerance));
    }

    [Fact]
    public void ConstantDetectionRequiresExactZeroIntervalsInBothComponents()
    {
        var zero = ExactVector.Zero;
        var uncertain = new ExactInterval(Q(0), Q(1, 1, -1074));
        Assert.True(ExactVector.IsConstant([new(uncertain, uncertain), zero]));
        Assert.False(ExactVector.IsConstant([zero, new(uncertain, ExactInterval.Zero)]));
        Assert.False(ExactVector.IsConstant([zero, new(ExactInterval.Zero, uncertain)]));
    }

    [Fact]
    public void UncertaintyWiderThanTheToleranceIsRefused()
    {
        ResultantPiece piece = Piece(P(1), P(0), yError: [Q(1, 1000)]);
        int observedSplits = -1;
        AssertRefused(() => ResultantSearch.Find([piece], Q(1), 32, accept: c => { observedSplits = c.Splits; return false; }));
        Assert.Equal(0, observedSplits);
        AssertRefused(() => ResultantSearch.Find([piece], Q(1, 100_000_000), 32));
        ResultantPiece variable = Piece(P(0, 4, -4), P(0));
        ResultantCertificate mixed = ResultantSearch.Find([piece, variable], Q(1), 32, accept: c => c.Splits >= 1);
        Assert.Equal(1, mixed.Splits);
        Assert.Equal(0, CandidateFraction.Compare(mixed.UpperSquared, Q(1001, 1000) * Q(1001, 1000)));
        // Negative control: without its error box the midpoint polynomial would be certified although the admissible
        // value 1 + 1/1000 lies above its upper bound.
        ResultantCertificate midpoint = ResultantSearch.Find([Piece(P(1), P(0))], Q(1, 100_000_000), 32);
        Assert.True(CandidateFraction.Compare(Q(1001, 1000) * Q(1001, 1000), midpoint.UpperSquared) > 0);
    }

    [Fact]
    public void ExhaustedBudgetReturnsNoResult()
    {
        CandidateFraction tolerance = Q(1, 100_000_000);
        int needed = ResultantSearch.Find([Different()], tolerance, 4096).Splits;
        Assert.True(needed > 0);
        Assert.Equal(needed, ResultantSearch.Find([Different()], tolerance, needed).Splits);
        AssertRefused(() => ResultantSearch.Find([Different()], tolerance, needed - 1));
        Assert.Equal(4096 + 64 * 3, ResultantSearch.SplitBudget(3));
        Assert.Throws<OverflowException>(() => ResultantSearch.SplitBudget(int.MaxValue / 2));
    }

    [Fact]
    public void AcceptanceCallbackContinuesTheSameSearchAndHonorsItsBudget()
    {
        var piece = Different();
        int calls = 0;
        ResultantCertificate refined = ResultantSearch.Find([piece], Q(1), 4096,
            accept: c => { calls++; return c.Splits >= 3; });
        Assert.Equal(3, refined.Splits);
        Assert.True(calls > 1);
        AssertRefused(() => ResultantSearch.Find([piece], Q(1), 2, accept: c => c.Splits >= 3));
        AssertRefused(() => ResultantSearch.Find([Piece(P(1), P(0))], Q(1), 32, accept: _ => false));
    }

    private static void AssertRefused(Func<ResultantCertificate> search) =>
        Assert.Equal(KernelFailureCause.Gate, Assert.Throws<KernelFailureException>(() => search()).Cause);

    [Fact]
    public void StopRuleIsExactAtItsBoundaryAndChecksTheSign()
    {
        Assert.True(ResultantSearch.GapClosed(Q(4), Q(1), Q(1)));
        Assert.False(ResultantSearch.GapClosed(Q(4) + Q(1, 1, -2000), Q(1), Q(1)));
        // d = U - L - T^2 is negative here; squaring it without the sign check would report an open gap.
        Assert.True(ResultantSearch.GapClosed(Q(1), Q(1), Q(10)));
        Assert.True(ResultantSearch.GapClosed(Q(0), Q(0), Q(0)));
        Assert.False(ResultantSearch.GapClosed(Q(1), Q(0), Q(0)));
    }

    [Fact]
    public void RootsBracketTheExactSquareRootOnTheBitLattice()
    {
        CandidateFraction max = CandidateFraction.From(double.MaxValue);
        CandidateFraction[] squares = [Q(0), Q(1, 1, -2148), Q(1, 1, -2150), Q(1, 1, -2045), Q(2), Q(1, 1, 1800),
            Q(1, 1, 2000), max * max];
        foreach (CandidateFraction square in squares)
        {
            var (floor, ceiling) = ResultantDisplacement.Roots(square);
            Assert.True(CandidateFraction.Compare(Square(floor), square) <= 0);
            Assert.True(CandidateFraction.Compare(Square(ceiling), square) >= 0);
            Assert.True(floor == ceiling || DoubleToUInt64Bits(ceiling) == DoubleToUInt64Bits(floor) + 1);
        }
        Assert.Equal((0d, double.Epsilon), ResultantDisplacement.Roots(Q(1, 1, -2150)));
        Assert.Equal(KernelFailureCause.NonFinite, Assert.Throws<KernelFailureException>(
            () => ResultantDisplacement.Roots(max * max + Q(1))).Cause);

        foreach (double a in new[] { 0, 1, Math.BitIncrement(1d), Math.BitDecrement(Math.BitDecrement(double.MaxValue)) })
        {
            double b = Math.BitIncrement(a);
            CandidateFraction middle = (CandidateFraction.From(a) + CandidateFraction.From(b)) * Q(1, 2);
            CandidateFraction step = (CandidateFraction.From(b) - CandidateFraction.From(a)) * Q(1, 4);
            double even = (DoubleToUInt64Bits(a) & 1) == 0 ? a : b;
            Assert.Equal(even, ResultantDisplacement.NearestRoot(middle * middle));
            Assert.Equal(a, ResultantDisplacement.NearestRoot((middle - step) * (middle - step)));
            Assert.Equal(b, ResultantDisplacement.NearestRoot((middle + step) * (middle + step)));
        }

        static CandidateFraction Square(double value) => CandidateFraction.From(value) * CandidateFraction.From(value);
    }

    [Fact]
    public void ExactComparisonAndDivisionOfFractions()
    {
        Assert.True(CandidateFraction.Compare(Q(1, 3), Q(1, 3, -4000)) > 0);
        Assert.True(CandidateFraction.Compare(Q(-1, 1, 3000), Q(1, 1, -3000)) < 0);
        Assert.Equal(0, CandidateFraction.Compare(Q(1, 3, 5) / Q(-7, 9, -5), Q(-3, 7, 10)));
        Assert.Equal(KernelFailureCause.InternalInconsistency,
            Assert.Throws<KernelFailureException>(() => Q(1) / CandidateFraction.Zero).Cause);
    }
}
