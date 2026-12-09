using System.Collections.Immutable;
using SpanDraft.Solver.Kernel;
using SpanDraft.Tests.SolverReference;
using Xunit;
using static SpanDraft.Tests.SolverResultantReference;
using Polynomial = SpanDraft.Tests.SolverExactRootOracle.Polynomial;
using Rational = SpanDraft.Tests.SolverExactRootOracle.Rational;

namespace SpanDraft.Tests;

/// <summary>DEV-96 2B: continuous norms of all three physical fields, against independent Hermite/Sturm references.</summary>
public sealed class SolverResultantNormTests
{
    private static InstalledTestCase Rotated(double length = 2) => InstalledTestCase.Uniform(length, 1, 0.5, 0.25, 1, 1);
    private static InstalledTestCase Principal(double length = 2) => InstalledTestCase.Uniform(length, 1, 1, 0.5, 1, 0);

    private static InstalledTestCase Fixture(string name) => name switch
    {
        "ramp-cancellation" => Rotated().Fixed(0).Line(0, 2, -Math.ScaleB(1, 55)).Line(0, 2, Math.ScaleB(1, 55)).Line(0, 2, -1, 1),
        "guided" => Rotated(1).Fixed(0).Spring(0.5, 9).Force(1, -4),
        "udl" => Principal().Pinned(0).Roller(2).Line(0, 2, -1),
        "moment-left" => Rotated().Fixed(0).Force(2, -1).Moment(1, 3),
        "moment-right" => Rotated().Fixed(0).Force(2, -1).Moment(1, 1.5),
        "shear-left" => Rotated().Fixed(0).Force(2, -1).Force(1, -3).Line(0, 1, 1),
        "shear-right" => Rotated().Fixed(0).Force(2, -3).Force(1, 3).Line(0, 1, 1).Line(1, 2, -1),
        "pure-bending" => Rotated(1).Fixed(0).Moment(1, 2),
        "loaded-zero" => Rotated().Fixed(0).Force(0, -4).Moment(0, 2),
        "unloaded" => Rotated().Fixed(0),
        "release" => new InstalledTestCase(3, new InstalledSection(0, 1.25, 1, 8, 2, 0, 1),
            new InstalledSection(1.25, 3, 2, 6, 3, -1, 0)).Fixed(0).Release(1.5).Spring(2, 30).Roller(3)
            .Moment(1.25, 0.5).Force(2.5, -1).Line(0, 3, -1, 2),
        _ => throw new ArgumentOutOfRangeException(nameof(name))
    };

    [Theory]
    [InlineData("ramp-cancellation")]
    [InlineData("guided")]
    [InlineData("udl")]
    [InlineData("moment-left")]
    [InlineData("moment-right")]
    [InlineData("shear-left")]
    [InlineData("shear-right")]
    [InlineData("pure-bending")]
    [InlineData("loaded-zero")]
    [InlineData("unloaded")]
    [InlineData("release")]
    public void AllThreeNormsEncloseTheExactReference(string name)
    {
        InstalledTestCase test = Fixture(name);
        InstalledResult result = InstalledSolver.Solve(test.Snapshot());
        ResultantMaxima maxima = Check(test, result, name);
        switch (name)
        {
            case "ramp-cancellation":
                Contains(maxima.Displacement, R(392, 45));
                Contains(maxima.ShearForce, R(1, 4));
                Contains(maxima.BendingMoment, R(4, 9));
                Assert.True(Math.Abs(maxima.ShearForce.Position - 1) < 1e-3);
                break;
            case "guided":
                Contains(maxima.Displacement, R(13505, 2592));
                Contains(maxima.ShearForce, R(16));
                Contains(maxima.BendingMoment, R(4));
                // The independent component maxima occur at different x.
                Assert.True(AtMost(Square(R(maxima.ShearForce.UpperBound)), R(17)));
                Assert.True(AtMost(Square(R(maxima.BendingMoment.UpperBound)), R(9, 2)));
                break;
            case "udl":
                Contains(maxima.Displacement, R(25, 576));
                Contains(maxima.ShearForce, R(1));
                Contains(maxima.BendingMoment, R(1, 4));
                break;
            case "moment-left": CheckJump(result, maxima.BendingMoment, FieldSide.Left, R(4), CoupledComponent.Mz, CoupledComponent.My); break;
            case "moment-right": CheckJump(result, maxima.BendingMoment, FieldSide.Right, R(1), CoupledComponent.Mz, CoupledComponent.My); break;
            case "shear-left": CheckJump(result, maxima.ShearForce, FieldSide.Left, R(16), CoupledComponent.Vy, CoupledComponent.Vz); break;
            case "shear-right": CheckJump(result, maxima.ShearForce, FieldSide.Right, R(16), CoupledComponent.Vy, CoupledComponent.Vz); break;
            case "pure-bending":
                ExactZero(maxima.ShearForce);
                Contains(maxima.BendingMoment, R(4));
                Contains(maxima.Displacement, R(10));
                break;
            case "loaded-zero":
                Assert.False(result.IsUnloaded);
                ExactZero(maxima.Displacement); ExactZero(maxima.ShearForce); ExactZero(maxima.BendingMoment);
                break;
            case "unloaded":
                Assert.True(result.IsUnloaded);
                ExactZero(maxima.Displacement); ExactZero(maxima.ShearForce); ExactZero(maxima.BendingMoment);
                break;
        }
    }

    [Fact]
    public void ManualAndForcedGeneralPathsHaveIndependentReferences()
    {
        InstalledTestCase test = Principal().Pinned(0).Roller(2).Line(0, 2, -1);
        InstalledResult manual = InstalledSolver.Solve(new ManualCompatibleInput(2,
            [new ManualSection(0, 2, 1, 1, 1, 1)], test.Primitives()));
        Check(test, manual, "manual");
        Check(test, InstalledSolver.Solve(test.Snapshot(), new InstalledSolveOptions(ForceGeneral: true)), "forced general");

        // The reference is independently constructed, not copied from the adapted result.Snapshot.
        var first = new InstalledSection(0, 1, 1, 1, 1, 1, 0); // test-only fictitious lateral stiffness
        var second = new InstalledSection(1, 2, 2, 3, 1, 1, 0);
        var mixedReference = new InstalledTestCase(2, first, second).Fixed(0).Moment(1, 0.5).Line(0, 2, -1, 1);
        InstalledResult mixed = InstalledSolver.Solve(new ManualCompatibleInput(2,
            [new ManualSection(0, 1, 1, 1, 1, 1), new DecoupledGeometrySection(second)], mixedReference.Primitives()));
        Check(mixedReference, mixed, "mixed");
    }

    private static void CheckJump(InstalledResult result, ResultantMaximum maximum, FieldSide side, Rational square,
        CoupledComponent y, CoupledComponent z)
    {
        Contains(maximum, square);
        // Negative control: choosing the other side at the event misses the exact maximum.
        CoupledOutputField other = result.EvaluateAt(1, side == FieldSide.Left ? FieldSide.Right : FieldSide.Left);
        Assert.True(AtMost(Square(R(other[y].Value)) + Square(R(other[z].Value)), square));
        Assert.NotEqual(square, Square(R(other[y].Value)) + Square(R(other[z].Value)));
        // A near-maximizing interior witness is legal if the certificate covers the maximum.
        // At the exact event, however, only the correct side can have this norm.
        if (maximum.Position == 1)
            Assert.Equal(side, maximum.Side);
        Assert.True(Math.Abs(maximum.Position - 1) < 1e-6);
    }

    private static void ExactZero(ResultantMaximum maximum) => Assert.Equal(new ResultantMaximum(0, FieldSide.Right, 0, 0, 0, 0), maximum);

    private static Rational Square(Rational value) => value * value;

    private static void Contains(ResultantMaximum maximum, Rational square)
    {
        Assert.True(AtMost(Square(R(maximum.LowerBound)), square));
        Assert.True(AtMost(square, Square(R(maximum.UpperBound))));
    }

    private static ResultantMaxima Check(InstalledTestCase test, InstalledResult result, string name)
    {
        ImmutableArray<ResultantPiece> pieces = ResultantPieces.Of(result);
        bool strict = name is "ramp-cancellation" or "guided" or "udl" or "manual";
        ResultantMaxima maxima = ResultantDisplacement.FindAll(result, pieces, engineeringAccuracy: strict);
        if (name is "guided" or "udl" or "manual")
            Assert.Equal(maxima, ResultantDisplacement.FindAll(result, pieces, engineeringAccuracy: strict));
        CoupledOracleSolutionView view = CoupledOracleSolutionView.Of(test);
        Assert.Equal(view.Oracle.ElementCount, pieces.Length);
        CheckOne(ResultantQuantity.Displacement, maxima.Displacement, f => f.W, CoupledComponent.Wy, CoupledComponent.Wz);
        CheckOne(ResultantQuantity.ShearForce, maxima.ShearForce, f => f.V, CoupledComponent.Vy, CoupledComponent.Vz);
        CheckOne(ResultantQuantity.BendingMoment, maxima.BendingMoment, f => f.M, CoupledComponent.Mz, CoupledComponent.My);
        return maxima;

        void CheckOne(ResultantQuantity quantity, ResultantMaximum maximum, Func<CoupledField, CoupledVector> field,
            CoupledComponent cy, CoupledComponent cz)
        {
            string what = $"{name}: {quantity}";
            var polynomials = new List<Polynomial>();
            for (int e = 0; e < pieces.Length; e++)
            {
                ResultantPiece p = pieces[e];
                Assert.Equal(0, R(p.Start).CompareTo(Rational.From(view.Oracle.Position(e))));
                Assert.Equal(0, (R(p.End) - R(p.Start)).CompareTo(Rational.From(view.Oracle.Length(e))));
                Rational[] y = ElementPolynomial(view, e, f => field(f).Y), z = ElementPolynomial(view, e, f => field(f).Z);
                ImmutableArray<ExactVector> boxes = p.Coefficients(quantity);
                Assert.True(y.Length <= boxes.Length && z.Length <= boxes.Length, what);
                for (int k = 0; k < boxes.Length; k++)
                {
                    Assert.True(Within(boxes[k].Y, k < y.Length ? y[k] : Rational.Zero), $"{what}: piece {e}, y coefficient {k}");
                    Assert.True(Within(boxes[k].Z, k < z.Length ? z[k] : Rational.Zero), $"{what}: piece {e}, z coefficient {k}");
                }
                polynomials.Add(SquaredNorm(y, z));
            }
            Rational l2 = Square(R(maximum.LowerBound)), u2 = Square(R(maximum.UpperBound));
            Rational witness;
            {
                CoupledVector f = field(view.Solution.FieldAt(SolverExactNumber.From(maximum.Position), leftLimit: maximum.Side == FieldSide.Left));
                witness = Square(Rational.From(f.Y)) + Square(Rational.From(f.Z));
            }
            Rational value = R(maximum.Value), error = R(maximum.AbsoluteErrorBound);
            Rational lo = value - error, hi = value + error;
            bool covered = false;
            foreach (int bits in new[] { 48, 96, 192, 384 })
            {
                var (low, high) = polynomials.Select(p => Maximum(p, bits)).Aggregate((a,b) => (Max(a.Low,b.Low),Max(a.High,b.High)));
                Assert.True(AtMost(l2, high) && AtMost(low, u2), $"{what}: disjoint reference and certificate");
                if (!AtMost(l2, low) || !AtMost(high, u2)) continue;
                if (!result.IsUnloaded && !RootsWithin(high, witness, R(ResultantDisplacement.Tolerance(result, quantity)))) continue;
                if (!(lo.Sign <= 0 || AtMost(Square(lo), low)) || !AtMost(high, Square(hi))) continue;
                if (strict && !AtMost(high, witness * Square(R(100_000_001, 100_000_000)))) continue;
                covered = true; break;
            }
            Assert.True(covered, $"{what}: full containment or witness gap not established");
            Assert.True(lo.Sign <= 0 || AtMost(Square(lo), witness), what);
            Assert.True(AtMost(witness, Square(hi)), what);

            CoupledOutputField stored = result.EvaluateAt(maximum.Position, maximum.Side == FieldSide.Interior ? FieldSide.Left : maximum.Side);
            Rational storedNorm = Square(R(stored[cy].Value)) + Square(R(stored[cz].Value));
            // Verify nearest rounding independently of ResultantDisplacement.NearestRoot.
            if (maximum.Value > 0)
                Assert.True(AtMost(Square((R(Math.BitDecrement(maximum.Value)) + value) / R(2)), storedNorm), what);
            else
                Assert.True(maximum.Value == 0, what);
            Assert.True(AtMost(storedNorm, Square((value + R(Math.BitIncrement(maximum.Value))) / R(2))), what);
            Assert.Equal(result.Stations.Any(s => s.Position == maximum.Position), maximum.Side != FieldSide.Interior);
        }
    }

    private static bool Within(ExactInterval interval, Rational value) => AtMost(R(interval.Low), value) && AtMost(value, R(interval.High));
}
