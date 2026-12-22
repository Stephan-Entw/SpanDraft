using System.Collections.Immutable;
using System.Numerics;
using SpanDraft.Solver.Kernel;
using Xunit;
using static SpanDraft.Tests.SolverResultantReference;
using Rational = SpanDraft.Tests.SolverExactRootOracle.Rational;

namespace SpanDraft.Tests;

/// <summary>
/// The primitives of the combined bending stress (docs/NUMERICS.md#continuous-stress-certificates): contour support, algebraic
/// bracket, compliance and rotation signs, directed rounding and the signed search, with the concept fixtures of
/// validation/investigations/coupled-solver-design/stage4-block2 and targeted negative controls. The contours and
/// gradient pieces are synthetic.
/// </summary>
public sealed class SolverStressPrimitiveTests
{
    private static CandidateFraction Q(long numerator, long denominator = 1, long exponent = 0) =>
        CandidateFraction.Quotient(numerator, denominator, exponent);

    private static ExactPoint G(long y, long z) => new(Q(y), Q(z));

    private static bool Same(CandidateFraction left, CandidateFraction right) => CandidateFraction.Compare(left, right) == 0;

    private static bool AtMostF(CandidateFraction left, CandidateFraction right) =>
        CandidateFraction.Compare(left, right) <= 0;

    private static StressCentroid Origin => new(new(0, 0), 0, 0, 0, 0, 0);

    private static ContourSupport Shape(params StressElement[] elements) => new(new([.. elements], Origin, 0, 0));

    private static ContourSupport Polygon(params (double Y, double Z)[] points) => Shape([.. points.Select((p, i) =>
    {
        var next = points[(i + 1) % points.Length];
        return new StressLine(new(p.Y, p.Z), new(next.Y, next.Z));
    })]);

    private static ContourSupport Square => Polygon((-1, -1), (1, -1), (1, 1), (-1, 1));

    private static StressArc Arc((double Y, double Z) start, (double Y, double Z) end, bool ccw = true,
        (double Y, double Z) center = default, (double Y, double Z)? anchor = null) => new(new(start.Y, start.Z),
        new(end.Y, end.Z), new(center.Y, center.Z), new((anchor ?? start).Y, (anchor ?? start).Z), ccw);

    private static ContourSupport Circle => Shape(Arc((1, 0), (1, 0)));

    private static ContourSupport Quarter => Shape(Arc((1, 0), (0, 1)));

    // ---------------------------------------------------------------------------------------------------------------
    // Support
    // ---------------------------------------------------------------------------------------------------------------

    [Fact]
    public void PolygonSupportIsExactAndSigned()
    {
        Assert.True(Same(Square.Upper(G(2, 3)), Q(5)));
        Assert.True(Square.Upper(G(0, 0)).IsZero);
        Assert.True(Same(Polygon((-3, 0), (-2, 1)).Upper(G(1, 0)), Q(-2)));
        // The sharp L fixture scaled by 6 about its centroid (5/6, 5/6): extremes 6 * 54/35 and -6 * 10/7.
        ContourSupport angle = Polygon((-5, -5), (7, -5), (7, 1), (1, 1), (1, 7), (-5, 7));
        var gradient = new ExactPoint(Q(16, 35), Q(44, 35));
        Assert.True(Same(angle.Upper(gradient), Q(6 * 54, 35)));
        Assert.True(Same(angle.Upper(-gradient), Q(60, 7)));
        var (lower, fibre) = angle.Witness(new(ExactInterval.Point(gradient.Y), ExactInterval.Point(gradient.Z)));
        Assert.True(Same(lower, Q(6 * 54, 35)));
        Assert.False(fibre.IsRadial);
        Assert.Equal(G(1, 7), fibre.Point);
    }

    [Fact]
    public void ArcSectorsSupportOnlyTheirOwnDirections()
    {
        Assert.True(Same(Circle.Upper(G(3, 4)), Q(5)));
        Assert.True(Same(Quarter.Upper(G(3, 4)), Q(5)));
        Assert.True(Same(Quarter.Upper(G(-3, 4)), Q(4)));
        Assert.True(Same(Shape(Arc((0, 1), (1, 0), ccw: false)).Upper(G(-3, 4)), Q(4)));
        Assert.True(Same(Shape(Arc((0, 1), (1, 0), ccw: false)).Upper(G(3, 4)), Q(5)));
        Assert.True(Same(Shape(Arc((0, 1), (1, 0))).Upper(G(-1, 0)), Q(1)));          // major arc
        Assert.True(Same(Shape(Arc((1, 0), (0, 1), ccw: false)).Upper(G(-1, 0)), Q(1))); // its clockwise form
        Assert.True(Shape(Arc((1, 0), (-1, 0))).Upper(G(0, -1)).IsZero);               // semicircle, outside
        Assert.True(Same(Shape(Arc((1, 0), (-1, 0))).Upper(G(0, 1)), Q(1)));
        Assert.True(Same(Quarter.Upper(G(1, 0)), Q(1)));                              // boundary direction
        Assert.True(Same(Shape(Arc((3, 1), (3, 1), center: (2, 1))).Upper(G(3, 4)), Q(15)));
        // Unequal endpoint radii: the stored end point itself belongs to the contour.
        double longer = 1 + Math.ScaleB(1, -50);
        Assert.True(Same(Shape(Arc((1, 0), (0, longer))).Upper(G(0, 1)), CandidateFraction.From(longer)));
        // A centre far away: the large terms cancel exactly.
        double far = Math.ScaleB(1, 50);
        Assert.True(Same(Shape(Arc((1, 0), (1, 0), center: (1 - far, 0))).Upper(G(1, 0)), Q(1)));

        // The fibre descriptor of an aligned radial maximum keeps centre, exact radius and direction.
        var (lower, fibre) = Quarter.Witness(new(ExactInterval.Point(Q(3)), ExactInterval.Point(Q(4))));
        Assert.True(Same(lower, Q(5)));
        Assert.Equal((G(0, 0), G(3, 4)), (fibre.Point, fibre.Direction));
        Assert.True(Same(fibre.RadiusSquared, Q(1)));

        // Negative controls: the partial arc as a full circle and an endpoint-only arc support.
        Assert.False(Same(Circle.Upper(G(-3, 4)), Quarter.Upper(G(-3, 4))));
        Assert.False(Same(Polygon((1, 0), (0, 1)).Upper(G(3, 4)), Quarter.Upper(G(3, 4))));
    }

    [Fact]
    public void ArcRadiusIsTheExactDistanceOfTheOriginalStart()
    {
        // Irrational radius sqrt(2), forwards and as its reversal with the unchanged anchor.
        foreach (StressArc arc in new[] { Arc((1, 1), (-1, 1)), Arc((-1, 1), (1, 1), ccw: false, anchor: (1, 1)) })
        {
            CandidateFraction upper = Shape(arc).Upper(G(0, 1));
            Assert.True(AtMostF(Q(2), upper * upper));
            Assert.True(AtMostF(upper * upper, Q(2) + Q(1, 1, -90)));
        }
        // Endpoint radii differing by roundoff: a radius recomputed from the new start would enlarge the circle.
        double longer = 1 + Math.ScaleB(1, -50);
        StressArc reversed = Arc((0, longer), (1, 0), ccw: false, anchor: (1, 0));
        Assert.True(Same(Shape(reversed).Upper(G(3, 4)), Q(5)));
        Assert.True(AtMostF(Q(5) + Q(1, 1, -49), Shape(reversed with { RadiusAnchor = new(0, longer) }).Upper(G(3, 4))));
        // A shallow cap whose rounded radius 1 would erase its whole sagitta of about 2^-55.
        double half = Math.ScaleB(1, -27);
        CandidateFraction sagitta = Shape(Arc((0, -half), (0, half), center: (-1, 0))).Upper(G(1, 0));
        Assert.True(sagitta.Sign > 0);
        Assert.True(AtMostF(Q(1, 1, -56), sagitta) && AtMostF(sagitta, Q(1, 1, -55)));
        Assert.Equal(0d, Math.Sqrt(1 + half * half) - 1);
    }

    [Fact]
    public void DistinctEndpointsOnOneRayAreRefused()
    {
        var failure = Assert.Throws<KernelFailureException>(() => Shape(Arc((1, 0), (Math.BitIncrement(1d), 0))));
        Assert.Equal(KernelFailureCause.NumericalRange, failure.Cause);
    }

    [Fact]
    public void CentroidFrameKeepsTheLeverArmsOfATranslatedContour()
    {
        // Rectangle from 2^53 to 2^53 + 2: the centroid 2^53 + 1 is not a double.
        double origin = Math.ScaleB(1, 53);
        var geometry = new StressSectionGeometry(
        [
            new StressLine(new(origin, 0), new(origin + 2, 0)), new StressLine(new(origin + 2, 0), new(origin + 2, 2)),
            new StressLine(new(origin + 2, 2), new(origin, 2)), new StressLine(new(origin, 2), new(origin, 0))
        ], new(new(origin, 0), 0, 1, 0, 1, 0), 0, 0);
        Assert.True(Same(new ContourSupport(geometry).Upper(G(1, 0)), Q(1)));
        // Negative control: the rounded absolute centroid gives the lever arm 2.
        var rounded = geometry with { Centroid = new(new(0, 0), 0, origin + 1, 0, 1, 0) };
        Assert.True(Same(new ContourSupport(rounded).Upper(G(1, 0)), Q(2)));
    }

    // ---------------------------------------------------------------------------------------------------------------
    // Algebraic bracket, rotation, compliance and rounding
    // ---------------------------------------------------------------------------------------------------------------

    [Fact]
    public void AlgebraicBracketEnclosesWithRelativeWidthAlsoUnderCancellation()
    {
        CandidateFraction large = Q(1, 1, 900), zero = CandidateFraction.Zero;
        (CandidateFraction A, CandidateFraction Q, int Sign)[] cases =
        [
            (zero, Q(2), 1), (Q(3), Q(2), -1), (Q(-3), Q(2), 1), (Q(3), Q(9), -1), (large, large * large + Q(1), -1),
            (-large, large * large + Q(1), 1), (zero, Q(1, 1, -1800), -1), (Q(5), zero, 1), (Q(1, 3), Q(2, 9), 1),
            (Q(-1), Q(1) + Q(1, 1, -54), 1), (large, Q(1, 1, -1800), 1)
        ];
        foreach (var (a, q, sign) in cases)
        {
            ExactInterval box = AlgebraicBracket.Of(a, q, sign);
            Assert.True(Order(box.Low) <= 0 && Order(box.High) >= 0, "The bracket misses the value.");
            CandidateFraction magnitude = box.Largest();
            Assert.True(AtMostF(box.High - box.Low, magnitude * Q(1, 1, -96)));

            // The sign of v - (a + s sqrt(q)), from signs and squares only.
            int Order(CandidateFraction v)
            {
                CandidateFraction d = v - a;
                int square = CandidateFraction.Compare(d * d, q);
                if (sign > 0)
                    return d.Sign < 0 ? -1 : square;
                return d.Sign > 0 ? (q.IsZero ? d.Sign : 1) : -square;
            }
        }
        Assert.True(AlgebraicBracket.Of(Q(3), Q(9), -1) == ExactInterval.Point(zero));
        Assert.True(AlgebraicBracket.Of(zero, Q(4, 9), 1) is var third && AtMostF(third.Low, Q(2, 3)) &&
                    AtMostF(Q(2, 3), third.High));
    }

    [Fact]
    public void RadialReusePreservesTheExhaustiveCertificate()
    {
        ContourSupport contour = Shape(Arc((1, 0), (0, 1)), Arc((0, -1), (-1, 0)));
        var piece = Piece(contour, P(3, -2, 1), P(-4, 2), yError: Q(1, 1, -35));
        var exhaustive = piece with { Support = new ExhaustiveSupport(contour) };
        foreach (int sign in new[] { -1, 1 })
            Assert.Equal(Find(sign, exhaustive), Find(sign, piece));
    }

    private sealed class ExhaustiveSupport(ContourSupport contour) : IStressSupport
    {
        private static IEnumerable<ExactPoint> Corners(ExactVector box) =>
            from y in new[] { box.Y.Low, box.Y.High }
            from z in new[] { box.Z.Low, box.Z.High }
            select new ExactPoint(y, z);

        public CandidateFraction Upper(ExactVector box) =>
            Corners(box).SelectMany(g => contour.Candidates(g).Select(f => ReferenceAt(f, g).High))
                .Aggregate(EngineeringAccuracy.Max);

        public (CandidateFraction Lower, StressWitness Witness) LowerWitness(ExactVector box)
        {
            var candidates = contour.Candidates(new(box.Y.Midpoint, box.Z.Midpoint))
                .Select(f => (Lower: Corners(box).Select(g => ReferenceAt(f, g).Low).Aggregate(EngineeringAccuracy.Min), Fiber: f));
            var winner = candidates.Aggregate((first, next) => AtMostF(next.Lower, first.Lower) ? first : next);
            return (winner.Lower, winner.Fiber);
        }
    }

    private static ExactInterval ReferenceAt(StressFiber fiber, ExactPoint gradient)
    {
        var offset = fiber.Point.Dot(gradient);
        if (!fiber.IsRadial)
            return ExactInterval.Point(offset);

        var projection = fiber.Direction.Dot(gradient);
        return AlgebraicBracket.Of(offset,
            fiber.RadiusSquared * projection * projection / fiber.Direction.Dot(fiber.Direction),
            projection.Sign < 0 ? -1 : 1);
    }

    [Fact]
    public void RadialReusePreservesBracketsAtExtremeScalesAndUnderCancellation()
    {
        foreach (var scale in new[] { Q(1, 1, -900), Q(1), Q(1, 1, 900) })
        {
            var direction = new ExactPoint(scale, scale * Q(2));
            var fiber = new StressFiber(0, -direction, direction.Dot(direction), direction);
            Assert.Equal(ReferenceAt(fiber, direction), fiber.At(direction));
            Assert.Equal(ExactInterval.Point(Q(0)), fiber.At(direction));
            var opposite = -direction;
            Assert.Equal(ReferenceAt(fiber, opposite), fiber.At(opposite));

            var perturbed = direction with { Y = direction.Y + scale * Q(1, 1, -54) };
            var nearlyCancelling = fiber with { RadiusSquared = fiber.RadiusSquared + scale * scale * Q(1, 1, -52) };
            Assert.Equal(ReferenceAt(nearlyCancelling, perturbed), nearlyCancelling.At(perturbed));
        }
    }

    [Fact]
    public void IntegerSquareRootAndBinaryLogarithmAreExact()
    {
        BigInteger large = BigInteger.One << 2000, square = BigInteger.Pow(10, 60);
        foreach (BigInteger n in new[] { 0, 1, 2, 3, 4, 15, 16, large - 1, large, large + 1, square - 1, square })
        {
            BigInteger k = AlgebraicBracket.IntegerSquareRoot(n);
            Assert.True(k * k <= n && (k + 1) * (k + 1) > n);
        }
        Assert.Equal(-2, AlgebraicBracket.FloorLog2(Q(1, 3)));
        Assert.Equal(1, AlgebraicBracket.FloorLog2(Q(3)));
        Assert.Equal(-1074, AlgebraicBracket.FloorLog2(CandidateFraction.From(double.Epsilon)));
        Assert.Equal(900, AlgebraicBracket.FloorLog2(Q(1, 1, 900)));
    }

    [Fact]
    public void DirectedRoundingBracketsSignedValuesAtZeroSubnormalsAndExtremes()
    {
        CandidateFraction half = Q(1, 1, -1075), max = CandidateFraction.From(double.MaxValue);
        Assert.Equal((0d, double.Epsilon), (InstalledBendingStress.RoundDown(half), InstalledBendingStress.RoundUp(half)));
        Assert.Equal((-double.Epsilon, 0d), (InstalledBendingStress.RoundDown(-half), InstalledBendingStress.RoundUp(-half)));
        Assert.Equal((0d, 0d), (InstalledBendingStress.RoundDown(Q(0)), InstalledBendingStress.RoundUp(Q(0))));
        Assert.Equal((Math.BitDecrement(-1d), -1d),
            (InstalledBendingStress.RoundDown(Q(-1) - Q(1, 1, -80)), InstalledBendingStress.RoundUp(Q(-1) - Q(1, 1, -80))));
        Assert.Equal((double.MaxValue, double.MaxValue),
            (InstalledBendingStress.RoundDown(max), InstalledBendingStress.RoundUp(max)));
        Assert.Throws<KernelFailureException>(() => InstalledBendingStress.RoundUp(max * Q(2)));
        Assert.Throws<KernelFailureException>(() => InstalledBendingStress.RoundDown(-max * Q(2)));
    }

    [Fact]
    public void IntervalProductTakesEverySignCombination()
    {
        ExactInterval mixed = new(Q(-2), Q(3)), negative = new(Q(-5), Q(-4)), zero = ExactInterval.Zero;
        Assert.Equal(new ExactInterval(Q(-15), Q(10)), mixed * negative);
        Assert.Equal(new ExactInterval(Q(-6), Q(9)), mixed * mixed);
        Assert.Equal(new ExactInterval(Q(16), Q(25)), negative * negative);
        Assert.Equal(zero, mixed * zero);
        Assert.True(Same(mixed.Midpoint, Q(1, 2)));
    }

    [Fact]
    public void ExactQuarterTurnsPermuteTheEnclosedDyadicOffset()
    {
        var (cos, sin) = InstallationRotationEnclosure.Enclose(0, -0.3);
        static ExactInterval Negate(ExactInterval interval) => new(-interval.High, -interval.Low);
        Assert.Equal((Negate(sin), cos), InstallationRotationEnclosure.Enclose(1, -0.3));
        Assert.Equal((Negate(cos), Negate(sin)), InstallationRotationEnclosure.Enclose(2, -0.3));
        Assert.Equal((sin, Negate(cos)), InstallationRotationEnclosure.Enclose(3, -0.3));
        Assert.Equal(ExactInterval.Zero, InstallationRotationEnclosure.Enclose(Math.PI / 2).Cos);
        Assert.True(InstallationRotationEnclosure.Enclose(0, Math.PI / 2).Cos.Low.Sign > 0);
    }

    [Fact]
    public void GradientUsesTheFullInverseTensorAndTheInstallationRotation()
    {
        static InstalledSection Section(double e) => new(0, 1, e, 8, 2, 1, 1);
        ExactVector vertical = new(ExactInterval.Zero, ExactInterval.Point(Q(1)));
        var upright = InstalledBendingStress.Frame(Section(1), 0);
        // J^-1 = [[5/16, 3/16], [3/16, 5/16]] and g = -J^-1 m.
        ExactVector g = upright.Gradient(vertical);
        Assert.True(Same(g.Y.Low, Q(-3, 16)) && Same(g.Z.Low, Q(-5, 16)) && g.Y.Low == g.Y.High);
        // A prescribed moment gives a stress independent of E.
        Assert.Equal(upright, InstalledBendingStress.Frame(Section(7), 0));
        // Half turn negates the local gradient although the stored tensor direction is the same; a quarter turn permutes.
        Assert.Equal(g.Scale(Q(-1)), InstalledBendingStress.Frame(Section(1), Math.PI).Gradient(vertical));
        ExactVector quarter = InstalledBendingStress.Frame(Section(1), Math.PI / 2).Gradient(vertical);
        Assert.Equal((g.Z, g.Y.Scale(Q(-1))), (quarter.Y, quarter.Z));
        ExactVector back = InstalledBendingStress.Frame(Section(1), -Math.PI / 2).Gradient(vertical);
        Assert.Equal((g.Z.Scale(Q(-1)), g.Y), (back.Y, back.Z));
        // Negative control: without the product term the lateral gradient of a vertical moment would vanish.
        Assert.False((upright with { Jyz = CandidateFraction.Zero }).Gradient(vertical).Y.Low == g.Y.Low);
    }

    /// <summary>The rounded interval contains the original one, exceeds it by less than two grid steps of the largest
    /// magnitude and has dyadic endpoints of bounded length.</summary>
    private static void EnclosesOnTheGrid(ExactInterval exact, ExactInterval rounded)
    {
        Assert.True(AtMost(R(rounded.Low), R(exact.Low)) && AtMost(R(exact.High), R(rounded.High)), "The rounding is not outward.");
        Rational low = R(exact.Low), high = R(exact.High), largest = Max(high, -low);
        Rational step = largest * Rational.PowerOfTwo(-128);
        Assert.True(AtMost(low - R(rounded.Low), step) && AtMost(R(rounded.High) - high, step), "The rounding is too wide.");
        foreach (CandidateFraction end in new[] { rounded.Low, rounded.High })
            Assert.True(end.Denominator.IsOne && BigInteger.Abs(end.Numerator).GetBitLength() <= 129, "The endpoint is not bounded.");
    }

    [Fact]
    public void OutwardRoundingEnclosesEveryMemberWithBoundedEndpoints()
    {
        foreach (long exponent in new[] { -2000L, -1, 0, 1, 2000 })
            foreach (var (low, high) in new[] { (Q(1, 3), Q(1, 3)), (Q(-1, 3), Q(-1, 3)), (Q(-2, 7), Q(5, 11)),
                         (Q(-5, 7), Q(-1, 3)), (Q(1, 3, -300), Q(10, 3)), (Q(-10, 3), Q(-1, 3, -300)), (Q(0), Q(1, 3)) })
            {
                CandidateFraction scale = Q(1, 1, exponent);
                ExactInterval exact = new(low * scale, high * scale);
                ExactInterval rounded = exact.Outward();
                EnclosesOnTheGrid(exact, rounded);
                Assert.Equal(rounded, rounded.Outward());
            }
        // An exact zero stays a structural zero, and a stored value stays a point.
        Assert.Equal(ExactInterval.Zero, ExactInterval.Zero.Outward());
        ExactInterval stored = ExactInterval.Point(CandidateFraction.From(-0.1));
        Assert.Equal(stored, stored.Outward());
        // A nonzero value never becomes zero, however small.
        ExactInterval small = ExactInterval.Point(Q(1, 3, -5000)).Outward();
        Assert.True(small.Low.Sign > 0 && CandidateFraction.Compare(small.Low, small.High) < 0);
    }

    [Fact]
    public void SearchGradientEnclosesTheExactGradientWithoutLongDenominators()
    {
        var frame = InstalledBendingStress.Frame(new InstalledSection(0, 1, 7, 3, 1.1, 0.3, 0.7), 0.4);
        ExactVector moment = new(new(Q(-5), Q(-5) + Q(1, 1, -40)), new(Q(3), Q(3) + Q(1, 1, -40)));
        ExactVector exact = frame.Gradient(moment), search = frame.SearchGradient(moment);
        EnclosesOnTheGrid(exact.Y, search.Y);
        EnclosesOnTheGrid(exact.Z, search.Z);
        // Negative control: the inverse tensor itself has a long denominator.
        Assert.True(exact.Y.Low.Denominator.GetBitLength() > 128);
        // The structural zero of an unloaded coefficient survives, so constant pieces remain recognizable.
        Assert.Equal(ExactVector.Zero, frame.SearchGradient(ExactVector.Zero));
    }

    [Fact]
    public void DyadicOperationsMatchTheRationalReferenceInCanonicalForm()
    {
        CandidateFraction[] values = [Q(0), Q(1), Q(-3), Q(5, 1, -60), Q(-5, 1, -60), Q(3, 1, 70),
            CandidateFraction.From(0.1), CandidateFraction.From(-0.1), Q(1, 3), Q(-2, 7, 5)];
        foreach (CandidateFraction a in values)
            foreach (CandidateFraction b in values)
            {
                Assert.Equal(F(R(a) + R(b)), a + b);
                Assert.Equal(F(R(a) - R(b)), a - b);
                Assert.Equal(F(R(a) * R(b)), a * b);
                int order = AtMost(R(a), R(b)) ? AtMost(R(b), R(a)) ? 0 : -1 : 1;
                Assert.Equal(order, Math.Sign(CandidateFraction.Compare(a, b)));
            }
    }

    // ---------------------------------------------------------------------------------------------------------------
    // Search
    // ---------------------------------------------------------------------------------------------------------------

    private static StressPiece Piece(ContourSupport shape, CandidateFraction[] y, CandidateFraction[] z, double start = 0,
        double end = 1, CandidateFraction? yError = null)
    {
        ImmutableArray<ExactVector> gradient = [.. Enumerable.Range(0, Math.Max(y.Length, z.Length)).Select(i =>
        {
            CandidateFraction b = i < y.Length ? y[i] : CandidateFraction.Zero;
            CandidateFraction c = i < z.Length ? z[i] : CandidateFraction.Zero;
            CandidateFraction e = yError ?? CandidateFraction.Zero;
            return new ExactVector(new(b - e, b + e), ExactInterval.Point(c));
        })];
        return new(start, end, gradient, shape);
    }

    private static CandidateFraction[] P(params long[] values) => [.. values.Select(v => Q(v))];

    private static readonly CandidateFraction Tolerance = Q(1, 100_000_000);

    private static StressCertificate Find(int sign, params StressPiece[] pieces) =>
        StressSearch.Find(pieces, sign, Tolerance, 4096);

    private static void Encloses(StressCertificate result, Rational low, Rational high)
    {
        Assert.True(AtMost(R(result.Lower), low), "The lower bound exceeds the maximum.");
        Assert.True(AtMost(high, R(result.Upper)), "The upper bound misses the maximum.");
        Assert.True(AtMost(R(result.Upper - result.Lower), R(Tolerance)));
    }

    [Fact]
    public void PolygonStressMatchesTheVertexPolynomialsInBothSigns()
    {
        // g = (2t - 2t^2, t^2 - t^3) on the square: the joint maximum is not at the separate component maxima.
        CandidateFraction[] y = P(0, 2, -2), z = P(0, 0, 1, -1);
        foreach (int sign in new[] { 1, -1 })
        {
            var vertices = new[] { (-1, -1), (1, -1), (1, 1), (-1, 1) }.Select(v => SolverStressReference.Maximum(
                [R(0), R(sign * 2 * v.Item1), R(sign * (-2 * v.Item1 + v.Item2)), R(-sign * v.Item2)])).ToArray();
            Encloses(Find(sign, Piece(Square, y, z)), vertices.Select(v => v.Low).Aggregate(Max),
                vertices.Select(v => v.High).Aggregate(Max));
        }
    }

    [Fact]
    public void CircleStressMatchesTheSquaredNormOfTheGradient()
    {
        CandidateFraction[] y = [Q(1, 8), Q(-5, 8), Q(7, 8), Q(-3, 8)], z = [Q(-1, 2), Q(3, 4), Q(1), Q(-7, 8)];
        var (low, high) = MaximumSquared([.. y.Select(R)], [.. z.Select(R)]);
        StressCertificate result = Find(1, Piece(Circle, y, z));
        Assert.True(AtMost(R(result.Lower * result.Lower), high) && AtMost(low, R(result.Upper * result.Upper)));
        Assert.True(AtMostF(result.Upper - result.Lower, Tolerance));
    }

    [Fact]
    public void ArcStationaryPointInsideTheSegmentIsFound()
    {
        // g = (3/4 + t - t^2) (1, 1) on the quarter circle: sqrt(2) at the interior position 1/2.
        CandidateFraction[] g = [Q(3, 4), Q(1), Q(-1)];
        StressCertificate result = Find(1, Piece(Quarter, g, g));
        Assert.Equal((0.5, FieldSide.Interior), (result.Position, result.Side));
        Assert.True(result.Fiber.IsRadial);
        Assert.True(AtMostF(result.Lower * result.Lower, Q(2)) && AtMostF(Q(2), result.Upper * result.Upper));
        Assert.True(AtMostF(result.Upper - result.Lower, Tolerance));
        // Deterministic.
        Assert.Equal(result, Find(1, Piece(Quarter, g, g)) with { Witness = result.Witness });
    }

    [Fact]
    public void BothSidesOfAnEventAreSeparateStates()
    {
        StressPiece left = Piece(Square, P(1), P(0)), right = Piece(Square, P(3), P(4), 1, 2);
        StressCertificate result = Find(1, left, right);
        Assert.Equal((1d, FieldSide.Right, 1), (result.Position, result.Side, result.Piece));
        Assert.True(Same(result.Lower, Q(7)));
        StressCertificate mirrored = Find(1, Piece(Square, P(3), P(4)), Piece(Square, P(1), P(0), 1, 2));
        Assert.Equal((0d, FieldSide.Right, 0), (mirrored.Position, mirrored.Side, mirrored.Piece));
        // A shared station of equal stress: the left side of the earlier piece precedes.
        StressCertificate station = Find(1, Piece(Square, P(0, 1), P(0)), Piece(Square, P(1, -1), P(0), 1, 2));
        Assert.Equal((1d, FieldSide.Left, 0), (station.Position, station.Side, station.Piece));
        // Negative control: discarding the right side of the event loses the maximum.
        Assert.True(Same(Find(1, left).Lower, Q(1)));
    }

    [Fact]
    public void NegativeSupportAndSignChangeKeepTheirSigns()
    {
        Assert.True(Same(Find(1, Piece(Polygon((-3, 0), (-2, 1)), P(1), P(0))).Lower, Q(-2)));
        StressCertificate changing = Find(-1, Piece(Square, P(1, -3), P(0)));
        Assert.Equal((1d, FieldSide.Left), (changing.Position, changing.Side));
        Assert.True(Same(changing.Lower, Q(2)));
    }

    [Theory]
    [InlineData(-900)]
    [InlineData(900)]
    public void PowerOfTwoScalingKeepsTheCertificate(int exponent)
    {
        CandidateFraction scale = Q(1, 1, exponent);
        CandidateFraction[] y = P(0, 2, -2), z = P(0, 0, 1, -1);
        StressCertificate plain = Find(1, Piece(Square, y, z));
        StressCertificate scaled = StressSearch.Find(
            [Piece(Square, [.. y.Select(v => v * scale)], [.. z.Select(v => v * scale)])], 1, Tolerance * scale, 4096);
        Assert.Equal((plain.Position, plain.Splits), (scaled.Position, scaled.Splits));
        Assert.True(Same(scaled.Lower, plain.Lower * scale));
    }

    [Fact]
    public void CoefficientUncertaintyIsPartOfBothBounds()
    {
        CandidateFraction error = Q(1, 1, -50);
        CandidateFraction[] y = [Q(1, 4), Q(2), Q(-2)], z = [Q(-1, 4), Q(1), Q(-1)];
        StressCertificate small = Find(1, Piece(Square, y, z, yError: error));
        // The midpoint polynomial attains 3/4 at 1/2; the admissible ones differ there by up to 7/4 of the error.
        Assert.True(AtMostF(small.Lower, Q(3, 4) - error) && AtMostF(Q(3, 4) + error, small.Upper));

        StressPiece wide = Piece(Square, P(1), P(0), yError: Q(1, 1000));
        var constant = StressSearch.Start([wide], 1, 32);
        Assert.False(constant.CanSplit());
        Assert.Equal(0, constant.Current().Splits);
        AssertRefused(() => constant.Advance(Tolerance));
        AssertRefused(() => StressSearch.Find([wide], 1, Tolerance, 32));
        var mixed = StressSearch.Start([wide, Piece(Square, P(0, 4, -4), P(0))], 1, 32);
        Assert.True(mixed.CanSplit());
        mixed.SplitOnce();
        Assert.Equal(1, mixed.Current().Splits);
        Assert.True(Same(mixed.Current().Upper, Q(1001, 1000)));
        Assert.False(mixed.CanSplit());
        AssertRefused(() => mixed.Advance(Tolerance));
        // Negative controls: the midpoint gradient alone bounds too low, the largest corner support is no witness.
        ExactVector box = wide.Gradient[0];
        Assert.False(AtMostF(Q(1001, 1000), Square.Upper(new ExactPoint(box.Y.Midpoint, box.Z.Midpoint))));
        ExactVector across = new(new(Q(-1), Q(1)), ExactInterval.Zero);
        Assert.True(Same(Square.Upper(across), Q(1)));
        Assert.True(Same(Square.Witness(across).Lower, Q(-1)));
    }

    [Fact]
    public void UnrepresentableInteriorWitnessIsRefused()
    {
        StressPiece piece = Piece(Square, P(0, 1, -1), P(0), 1, Math.BitIncrement(1d));
        AssertRefused(() => StressSearch.Find([piece], 1, Tolerance, 64, 32));
        // Negative control: the value at the unrounded midpoint would close the gap although no stored x attains it.
        CandidateFraction midpoint = Square.Witness(ExactVector.Polynomial(piece.Gradient, Q(1, 2))).Lower;
        Assert.True(AtMostF(Q(1, 4) - midpoint, Tolerance));
    }

    [Fact]
    public void StopRuleIsExactAndBudgetsReturnNoResult()
    {
        StressPiece piece = Piece(Square, P(0, 1, -1), P(0));
        // Without a split: the lower bound is 1/4 at 1/2, the Bernstein upper bound 1/3.
        StressCertificate initial = StressSearch.Find([piece], 1, Q(1, 12), 0);
        Assert.Equal(0, initial.Splits);
        Assert.True(Same(initial.Upper - initial.Lower, Q(1, 12)));
        AssertRefused(() => StressSearch.Find([piece], 1, Q(1, 12) - Q(1, 1, -2000), 0));
        int needed = StressSearch.Find([piece], 1, Tolerance, 4096).Splits;
        Assert.True(needed > 0);
        var resumed = StressSearch.Start([piece], 1, needed);
        Assert.Equal(initial, resumed.Advance(Q(1, 12)));
        Assert.Equal(StressSearch.Find([piece], 1, Tolerance, needed), resumed.Advance(Tolerance));
        var limited = StressSearch.Start([piece], 1, needed - 1);
        limited.Advance(Q(1, 12));
        AssertRefused(() => limited.Advance(Tolerance));
        Assert.Equal(needed - 1, limited.Current().Splits);
        AssertRefused(() => StressSearch.Find([piece], 1, Tolerance, needed - 1));
        AssertRefused(() => StressSearch.Find([piece], 1, Tolerance, 4096, 0));
        StressPiece cubic = Piece(Square, P(0, 1, -2, 1), P(0));
        StressCertificate tight = StressSearch.Find([cubic], 1, Tolerance, 4096);
        Assert.True(tight.Splits > 1);
        var continuation = StressSearch.Start([cubic], 1, tight.Splits);
        continuation.Advance(Q(1));
        Assert.Equal(tight, continuation.Advance(Tolerance));
        var exhausted = StressSearch.Start([cubic], 1, tight.Splits - 1);
        exhausted.SplitOnce();
        AssertRefused(() => exhausted.Advance(Tolerance));
        Assert.Equal(tight.Splits - 1, exhausted.Current().Splits);
    }

    private static void AssertRefused(Func<StressCertificate> search) =>
        Assert.Equal(KernelFailureCause.Gate, Assert.Throws<KernelFailureException>(() => search()).Cause);
}
