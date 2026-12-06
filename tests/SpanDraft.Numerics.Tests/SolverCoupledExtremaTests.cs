using SpanDraft.Solver.Kernel;
using SpanDraft.Tests.SolverReference;
using Xunit;
using static SpanDraft.Tests.SolverExactRootOracle;

namespace SpanDraft.Tests;

/// <summary>
/// Coupled extrema (DEV-96 block 4, D9 and R4): the candidate roots of every piece and extremum component match the exact
/// roots of the derivative polynomial isolated by a Sturm sequence on exactly interpolated Hermite oracle fields (no missed,
/// no spurious root), published extrema are reproducible by <see cref="CoupledResult.EvaluateAt"/>, and the intensity
/// change of a piece is the slope times its length, not a difference of rounded end intensities (M32).
/// </summary>
public sealed class SolverCoupledExtremaTests
{
    internal static readonly Dictionary<string, Func<InstalledTestCase>> Fixtures = new(SolverCoupledMechanicsTests.Positive)
    {
        // R4 (a): a piece of length 2^-40 inside a unit ramp, far from the origin; q = x - r changes sign inside it.
        ["R4a short piece in a long ramp"] = () => InstalledTestCase.Uniform(1, 1, 100, 1, 0.6, 0.8).Pinned(0).Roller(1)
            .Line(0, 1, -(0.75 + Math.ScaleB(1, -42)), 0.25 - Math.ScaleB(1, -42)).Force(0.75, -1)
            .Force(0.75 + Math.ScaleB(1, -40), -1),
        // R4 (b): opposite ramps and a constant whose exact sum vanishes; the rounded end intensities of the interior pieces
        // do not cancel.
        ["R4b cancelling ramps"] = CancellingRamps,
        // R4 (c): sign change of q inside a piece (also A5).
        ["R4c sign change of q"] = () => InstalledTestCase.Uniform(1, 1, 4, 1, -3, 4).Fixed(0).Line(0, 1, 1, -2)
    };

    private static InstalledTestCase CancellingRamps() => InstalledTestCase.Uniform(1, 1, 100, 1, 0.6, 0.8).Pinned(0)
        .Roller(1).Line(0, 1, 0.5, 1.5).Line(0, 1, 0, -1).Line(0, 1, -0.5).Force(0.3, -1).Force(0.7, -1);

    public static TheoryData<string> Cases => new(Fixtures.Keys);

    [Theory]
    [MemberData(nameof(Cases))]
    public void CandidatesMatchTheExactRootsOfEveryPiece(string name)
    {
        InstalledTestCase test = Fixtures[name]();
        CoupledResult result = CoupledKernel.Solve(test.Snapshot());
        CoupledOracleSolution solution = test.Reference().Oracle().Solve();
        foreach (CoupledPiece piece in result.Pieces)
        {
            Assert.Empty(piece.Candidates(CoupledComponent.Vy));
            foreach (var (component, field, derivative) in new[]
            {
                (CoupledComponent.Wy, CoupledComponent.PsiY, false), (CoupledComponent.Wz, CoupledComponent.PsiZ, false),
                (CoupledComponent.Mz, CoupledComponent.Vy, false), (CoupledComponent.My, CoupledComponent.Vz, false),
                (CoupledComponent.Vz, CoupledComponent.Vz, true)
            })
            {
                Polynomial polynomial = FieldPolynomial(solution, piece.Start, piece.End, field);
                if (derivative)
                    polynomial = polynomial.Derivative();
                // A root closer to an end than the local boundary tolerance is that endpoint candidate.
                const double boundary = 1e-13;
                var exact = InteriorRoots(polynomial).Where(r => r.Low.ToDouble() > boundary && r.High.ToDouble() < 1 - boundary)
                    .ToList();
                double[] candidates = [.. piece.Candidates(component).Where(t => t > boundary && t < 1 - boundary)];
                string context = $"{name} piece [{piece.Start:R}, {piece.End:R}] {component}";
                Assert.True(exact.Count == candidates.Length, $"{context}: {exact.Count} exact roots, {candidates.Length} candidates");
                foreach (var ((low, high), t) in exact.Zip(candidates))
                    Assert.True(t >= low.ToDouble() - 1e-9 && t <= high.ToDouble() + 1e-9,
                        $"{context}: candidate {t:R} outside [{low.ToDouble():R}, {high.ToDouble():R}]");
            }
        }
    }

    /// <summary>The exact polynomial in u = (x - a) / (b - a) of one oracle field component on the piece [a, b].</summary>
    private static Polynomial FieldPolynomial(CoupledOracleSolution solution, double a, double b, CoupledComponent component)
    {
        const int points = 6;
        var us = new Rational[points];
        var values = new Rational[points];
        Rational start = Rational.From(SolverExactNumber.From(a)), width = Rational.From(SolverExactNumber.From(b)) - start;
        for (int k = 0; k < points; k++)
        {
            SolverExactNumber x = k == 0 ? SolverExactNumber.From(a) : k == points - 1 ? SolverExactNumber.From(b)
                : SolverExactNumber.From(a) + (SolverExactNumber.From(b) - SolverExactNumber.From(a)) *
                    SolverExactNumber.Integer(k) / SolverExactNumber.Integer(points - 1);
            us[k] = (Rational.From(x) - start) / width;
            CoupledField field = solution.FieldAt(x, leftLimit: k == points - 1);
            values[k] = Rational.From(CoupledResultChecks.Exact(field, component));
        }
        return Polynomial.Interpolate(us, values);
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void PublishedExtremaAreReproducibleAndEnclosed(string name)
    {
        InstalledTestCase test = Fixtures[name]();
        CoupledResult result = CoupledKernel.Solve(test.Snapshot());
        CoupledOracleSolution solution = test.Reference().Oracle().Solve();
        foreach (CoupledExtrema extrema in result.SectionExtrema.Prepend(result.Extrema))
            foreach (var (range, w, v, m) in new[]
            {
                (extrema.Lateral, CoupledComponent.Wy, CoupledComponent.Vy, CoupledComponent.Mz),
                (extrema.Vertical, CoupledComponent.Wz, CoupledComponent.Vz, CoupledComponent.My)
            })
                foreach (var (pair, component) in new[] { (range.W, w), (range.V, v), (range.M, m) })
                    foreach (BendingExtremum extremum in new[] { pair.Minimum, pair.Maximum })
                    {
                        CoupledOutputField field = result.EvaluateAt(extremum.Position, extremum.Side);
                        Assert.Equal(extremum.Output, field[component]);
                        CoupledResultChecks.Encloses(CoupledResultChecks.Exact(solution.FieldAt(
                                SolverExactNumber.From(extremum.Position), extremum.Side == FieldSide.Left), component),
                            extremum.Output, $"{name} extremum {component}");
                    }
    }

    [Fact]
    public void IntensityChangeIsTheSlopeTimesThePieceLength()
    {
        // R4 (b), M32: the exact intensity of the cancelling ramps is zero. The change of every piece is the exact zero (the
        // slopes cancel bit for bit), while the difference of the rounded end intensities does not vanish on some piece, so
        // a change formed from end intensities (M32) differs from the implemented one.
        InstalledTestCase test = CancellingRamps();
        CoupledResult result = CoupledKernel.Solve(test.Snapshot());
        CoupledFields fields = result.Fields;
        bool differs = false;
        foreach (CoupledPiece piece in result.Pieces)
        {
            Assert.Equal(0UL, BitConverter.DoubleToUInt64Bits(Math.Abs(piece.IntensityChange)));
            Assert.Equal(2, piece.ShearZ.Length);
            double endDifference = 0;
            foreach (ScaledLineLoad line in fields.Loads.Segments[piece.Interval].Lines)
                endDifference += line.IntensityAt(piece.End, fields.EL).Value - line.IntensityAt(piece.Start, fields.EL).Value;
            differs |= endDifference != 0;
        }
        Assert.True(differs, "the rounded end intensities do not cancel on some piece (M32 precondition)");
    }
}
