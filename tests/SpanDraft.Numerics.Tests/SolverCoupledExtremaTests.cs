using SpanDraft.Solver;
using SpanDraft.Solver.Kernel;
using SpanDraft.Tests.SolverReference;
using Xunit;
using static SpanDraft.Tests.SolverExactRootOracle;
using static SpanDraft.Tests.SolverReference.ExactRational;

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

    private static readonly double Big = Math.ScaleB(1, 55);

    /// <summary>
    /// B4-F1 cancellation fixtures: load primitives of magnitude 2^55 whose exact sum is a small intensity with an interior
    /// root. Their state values at the piece starts can be smaller than their certified bounds, so only the load data
    /// determine roots against the field oracle; see CancellationCandidatesMatchTheExactRoots.
    /// </summary>
    internal static readonly Dictionary<string, Func<InstalledTestCase>> Cancellation = new()
    {
        // B4-F1: q = -2^55 + 2^55 + (2x - 1) on a cantilever; the exact intensity 2x - 1 has the root 0.5, where the
        // exact shear force has its minimum -1/4. A rounded running sum of the intensities loses q0 = -1.
        ["B4-F1 cancelling constant loads"] = CancellingConstants,
        // B4-F1, clipped: a roller at 0.3 clips the ramps -B..B and 0..-2B and the constant B; the interpolated clip
        // intensities at 0.3 carry rounding errors far above the exact q(0.3) = -0.4 of the small ramp.
        ["B4-F1 clipped cancelling ramps"] = () => InstalledTestCase.Uniform(1, 1, 100, 1, 0.6, 0.8).Fixed(0).Roller(0.3)
            .Line(0, 1, -Big, Big).Line(0, 1, Big).Line(0, 1, 0, -2 * Big).Line(0, 1, -1, 1),
        // B4-F1, slopes: ramps of slope B on [0, 1] and -B on [0, 0.7] cancel exactly; on the pieces behind the zero force
        // event at 0.3 the rounded share h / width of the short ramp and its interpolated intensity at 0.3 do not cancel.
        ["B4-F1 cancelling slopes of different widths"] = () => InstalledTestCase.Uniform(1, 1, 100, 1, 0.6, 0.8).Fixed(0)
            .Force(0.3, 0).Line(0, 1, 0, Big).Line(0, 0.7, 0, -(0.7 * Big)).Line(0, 1, -1, 1)
    };

    internal static readonly Dictionary<string, Func<InstalledTestCase>> All =
        Fixtures.Concat(Cancellation).ToDictionary(p => p.Key, p => p.Value);

    private static InstalledTestCase CancellingConstants() => InstalledTestCase.Uniform(1, 1, 100, 1, 0.6, 0.8).Fixed(0)
        .Line(0, 1, -Big).Line(0, 1, Big).Line(0, 1, -1, 1);

    private static InstalledTestCase CancellingRamps() => InstalledTestCase.Uniform(1, 1, 100, 1, 0.6, 0.8).Pinned(0)
        .Roller(1).Line(0, 1, 0.5, 1.5).Line(0, 1, 0, -1).Line(0, 1, -0.5).Force(0.3, -1).Force(0.7, -1);

    public static TheoryData<string> Cases => new(Fixtures.Keys);
    public static TheoryData<string> AllCases => new(All.Keys);
    public static TheoryData<string> CancellationCases => new(Cancellation.Keys);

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
                string context = $"{name} piece [{piece.Start:R}, {piece.End:R}] {component}";
                IReadOnlyList<double> candidates = piece.Candidates(component);
                if (derivative || polynomial.Trim().Degree >= 0)
                {
                    Match(polynomial, candidates, context);
                    continue;
                }

                // A constant exact field has no isolated stationary points. The numerical search still uses its
                // stored candidate polynomial, and each resulting field value must enclose the exact constant.
                var coefficients = component switch
                {
                    CoupledComponent.Wy => piece.PsiY,
                    CoupledComponent.Wz => piece.PsiZ,
                    CoupledComponent.Mz => piece.ShearY,
                    CoupledComponent.My => piece.ShearZ,
                    _ => throw new ArgumentOutOfRangeException(nameof(component))
                };
                Match(new Polynomial([.. coefficients.Select(c => Rational.From(SolverExactNumber.From(c)))]),
                    candidates, context);
                SolverExactNumber constant = CoupledResultChecks.Exact(
                    solution.FieldAt(SolverExactNumber.From(piece.Start), leftLimit: false), component);
                foreach (double t in candidates)
                {
                    var (position, side) = piece.CandidatePosition(t);
                    CoupledResultChecks.Encloses(constant, result.EvaluateAt(position, side)[component], context);
                }
            }
        }
    }

    [Fact]
    public void F2LateralDeflectionIsExactlyConstantWithTheSpringGuide()
    {
        InstalledTestCase test = Fixtures["F2 z spring at midspan"]();
        CoupledResult result = CoupledKernel.Solve(test.Snapshot());
        CoupledOracleSolution solution = test.Reference().Oracle().Solve();
        Assert.Contains(result.Reactions, r => r.Position == 0.5 && r.Kind == CoupledReactionKind.ForceY);
        foreach (CoupledPiece piece in result.Pieces)
        {
            Polynomial wy = FieldPolynomial(solution, piece.Start, piece.End, CoupledComponent.Wy);
            Assert.True(wy.Trim().Degree < 0);
            foreach (double t in piece.Candidates(CoupledComponent.Wy).Prepend(0).Append(1))
            {
                var (position, side) = piece.CandidatePosition(t);
                CoupledResultChecks.Encloses(Zero, result.EvaluateAt(position, side)[CoupledComponent.Wy], "F2 wy");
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
    [MemberData(nameof(AllCases))]
    public void PublishedExtremaAreReproducibleAndEnclosed(string name)
    {
        InstalledTestCase test = All[name]();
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
        PreparedBendingLoads raw = RawLoads(test, fields);
        bool differs = false;
        foreach (CoupledPiece piece in result.Pieces)
        {
            Assert.Equal(0UL, BitConverter.DoubleToUInt64Bits(Math.Abs(piece.IntensityChange)));
            Assert.Equal(2, piece.ShearZ.Length);
            double endDifference = 0;
            foreach (ScaledLineLoad line in raw.Segments[piece.Interval].Lines)
                endDifference += line.IntensityAt(piece.End, fields.EL).Value - line.IntensityAt(piece.Start, fields.EL).Value;
            differs |= endDifference != 0;
        }
        Assert.True(differs, "the rounded end intensities do not cancel on some piece (M32 precondition)");
    }

    [Theory]
    [MemberData(nameof(AllCases))]
    public void CandidateCoefficientsAreTheRoundedExactValuesOfTheCandidateData(string name)
    {
        // B4-F1: q0 and dq are the nearest doubles to the exact normalized intensity data of the reference model (exact
        // rationals of the stored primitives, independent of the kernel), and every other coefficient is the nearest double
        // to its expression in the exact candidate data (piece length, stored compliance, stored right values at x0).
        InstalledTestCase test = All[name]();
        CoupledResult result = CoupledKernel.Solve(test.Snapshot());
        CoupledReferenceModel model = test.Reference();
        CoupledFields fields = result.Fields;
        foreach (CoupledPiece piece in result.Pieces)
        {
            Expected expected = ExpectedCoefficients(model, fields, piece);
            string context = $"{name} piece [{piece.Start:R}, {piece.End:R}]";
            Nearest(expected.Q, piece.Intensity, $"{context} q0");
            Nearest(expected.Change, piece.IntensityChange, $"{context} dq");
            Assert.Equal(expected.PsiY.Length, piece.PsiY.Length);
            Assert.Equal(expected.ShearZ.Length, piece.ShearZ.Length);
            foreach (var (exact, actual, what) in expected.PsiY.Zip(piece.PsiY, (e, a) => (e, a, "psiY"))
                         .Concat(expected.PsiZ.Zip(piece.PsiZ, (e, a) => (e, a, "psiZ")))
                         .Concat(expected.ShearZ.Zip(piece.ShearZ, (e, a) => (e, a, "Vz"))))
                Nearest(exact, actual, $"{context} {what}");
            Assert.Equal([fields.EvaluateNormalized(piece.Start, FieldSide.Right).Values[(int)CoupledComponent.Vy]],
                piece.ShearY);
        }
    }

    [Theory]
    [MemberData(nameof(CancellationCases))]
    public void FormerRunningSumMissesTheExactShearRoot(string name)
    {
        // Negative controls for B4-F1: the former candidate data (a running Bounded sum of the clipped and interpolated
        // segment intensities, slopes times rounded shares) are not the rounded exact data, and their Vz roots contradict
        // the exact root oracle on some piece, so CancellationCandidatesMatchTheExactRoots rejects them. Two partial
        // mutants isolate the parts: the former q0 with the exact dq, and the exact q0 with the former dq.
        InstalledTestCase test = Cancellation[name]();
        CoupledResult result = CoupledKernel.Solve(test.Snapshot());
        CoupledOracleSolution solution = test.Reference().Oracle().Solve();
        CoupledReferenceModel model = test.Reference();
        bool intensityOff = false, changeOff = false, former = false, formerIntensity = false, formerChange = false;
        foreach (CoupledPiece piece in result.Pieces)
        {
            var (q, change) = FormerIntensity(test, result.Fields, piece);
            Expected expected = ExpectedCoefficients(model, result.Fields, piece);
            intensityOff |= !IsNearest(expected.Q, q);
            changeOff |= !IsNearest(expected.Change, change);
            Polynomial exact = FieldPolynomial(solution, piece.Start, piece.End, CoupledComponent.Vz).Derivative();
            former |= Contradicts(exact, q, change);
            formerIntensity |= Contradicts(exact, q, piece.IntensityChange);
            formerChange |= Contradicts(exact, piece.Intensity, change);
        }
        var expectation = name switch
        {
            "B4-F1 cancelling constant loads" => (true, false, true, true, false),
            _ => (true, true, true, true, true)
        };
        Assert.Equal(expectation, (intensityOff, changeOff, former, formerIntensity, formerChange));
    }

    /// <summary>True when the interior roots of q0 + dq tau do not match the interior exact roots one to one.</summary>
    private static bool Contradicts(Polynomial exact, double q, double change)
    {
        var roots = InteriorRoots(exact).Where(r => r.Low.ToDouble() > 1e-13 && r.High.ToDouble() < 1 - 1e-13).ToList();
        double[] candidates = [.. PolynomialRoots.InUnitInterval(q, change).Where(t => t > 1e-13 && t < 1 - 1e-13)];
        return roots.Count != candidates.Length || roots.Zip(candidates).Any(p =>
            p.Second < p.First.Low.ToDouble() - 1e-9 || p.Second > p.First.High.ToDouble() + 1e-9);
    }

    [Theory]
    [MemberData(nameof(CancellationCases))]
    public void CancellationCandidatesMatchTheExactRoots(string name)
    {
        // B4-F1 against independent exact roots. Vz depends on the load data only: its candidates match the roots of the
        // exact oracle intensity on every piece. The state-dependent components (w_a, My) take the right values at x0 of
        // the verified state; here those values can be smaller than their certified bounds (clipped ramps on [0, 0.3]:
        // Vz = 7e-17 with bound 1.2e-14), so the field oracle's roots are not determined by them. Their candidates are
        // compared with the exact roots of the candidate polynomial itself, whose coefficients are checked to be the
        // rounded exact values of the candidate data (CandidateCoefficientsAreTheRoundedExactValuesOfTheCandidateData).
        InstalledTestCase test = Cancellation[name]();
        CoupledResult result = CoupledKernel.Solve(test.Snapshot());
        CoupledOracleSolution solution = test.Reference().Oracle().Solve();
        int interiorShearRoots = 0;
        foreach (CoupledPiece piece in result.Pieces)
        {
            string context = $"{name} piece [{piece.Start:R}, {piece.End:R}]";
            Polynomial intensity = FieldPolynomial(solution, piece.Start, piece.End, CoupledComponent.Vz).Derivative();
            interiorShearRoots += Match(intensity, piece.Candidates(CoupledComponent.Vz), $"{context} Vz");
            foreach (var (component, coefficients) in new[]
            {
                (CoupledComponent.Wy, piece.PsiY), (CoupledComponent.Wz, piece.PsiZ), (CoupledComponent.My, piece.ShearZ)
            })
                Match(new Polynomial([.. coefficients.Select(c => Rational.From(SolverExactNumber.From(c)))]),
                    piece.Candidates(component), $"{context} {component}");
        }
        Assert.True(interiorShearRoots > 0, $"{name}: no interior Vz root");
    }

    /// <summary>The interior candidates match the interior exact roots one to one; returns their number.</summary>
    private static int Match(Polynomial polynomial, IReadOnlyList<double> candidates, string context)
    {
        const double boundary = 1e-13;
        var exact = InteriorRoots(polynomial).Where(r => r.Low.ToDouble() > boundary && r.High.ToDouble() < 1 - boundary)
            .ToList();
        double[] interior = [.. candidates.Where(t => t > boundary && t < 1 - boundary)];
        Assert.True(exact.Count == interior.Length, $"{context}: {exact.Count} exact roots, {interior.Length} candidates");
        foreach (var ((low, high), t) in exact.Zip(interior))
            Assert.True(t >= low.ToDouble() - 1e-9 && t <= high.ToDouble() + 1e-9,
                $"{context}: candidate {t:R} outside [{low.ToDouble():R}, {high.ToDouble():R}]");
        return interior.Length;
    }

    [Fact]
    public void CancellingLoadsOfferTheExactShearMinimumPosition()
    {
        // B4-F1 reproduction: the exact Vz has its interior minimum -1/4 at x = 0.5. The kernel offers 0.5 as a Vz
        // candidate, and its certified value there encloses -1/4. Which candidate is published as the minimum is decided
        // by the certified values with the scalar tie rule; their bounds reflect the 2^55 load magnitudes.
        InstalledTestCase test = CancellingConstants();
        CoupledResult result = CoupledKernel.Solve(test.Snapshot());
        CoupledPiece piece = Assert.Single(result.Pieces);
        Assert.Equal([0.5], piece.Candidates(CoupledComponent.Vz).Where(t => t > 0 && t < 1));
        CoupledPieceCandidates candidates = CoupledExtrema.Candidates(result.Fields, piece);
        BendingExtremum interior = Assert.Single(candidates.Candidates[CoupledComponent.Vz], c => c.Position == 0.5);
        CoupledResultChecks.Encloses(R(-1, 4), interior.Output, "Vz at 0.5");
        CoupledOracleSolution solution = test.Reference().Oracle().Solve();
        Assert.Equal(R(-1, 4), Reduced(CoupledResultChecks.Exact(solution.FieldAt(SolverExactNumber.From(0.5), false),
            CoupledComponent.Vz)));
        // The former data lose q0 = -1 entirely: the running sum of the three intensities is exactly zero.
        Assert.Equal((0.0, piece.IntensityChange), FormerIntensity(test, result.Fields, piece));
        Assert.NotEqual(0, piece.Intensity);
    }

    private sealed record Expected(SolverExactNumber Q, SolverExactNumber Change, SolverExactNumber[] PsiY,
        SolverExactNumber[] PsiZ, SolverExactNumber[] ShearZ);

    /// <summary>The exact coefficients of a piece from the reference model's loads and the stored candidate inputs.</summary>
    private static Expected ExpectedCoefficients(CoupledReferenceModel model, CoupledFields fields, CoupledPiece piece)
    {
        SolverExactNumber a = SolverExactNumber.From(piece.Start), b = SolverExactNumber.From(piece.End);
        SolverExactNumber scale = SolverExactNumber.PowerOfTwo(fields.Preparation.Scaling.LineLoadExponent);
        SolverExactNumber q = Zero, slope = Zero;
        foreach (ReferenceLineLoad load in model.LineLoads)
        {
            if (load.Start.CompareTo(a) > 0 || load.End.CompareTo(b) < 0)
                continue;
            q = Reduced(q + load.IntensityAt(a));
            slope = Reduced(slope + (load.EndIntensity - load.StartIntensity) / (load.End - load.Start));
        }
        SolverExactNumber h = Reduced((b - a) * SolverExactNumber.PowerOfTwo(-fields.EL));
        q = Reduced(q * scale);
        // dq = slope (B - A) in global units, normalized: the 2^-l of the piece length cancels against the slope.
        SolverExactNumber change = Reduced(slope * (b - a) * scale);
        NormalizedCoupledField start = fields.EvaluateNormalized(piece.Start, FieldSide.Right);
        SolverExactNumber V(CoupledComponent c) => SolverExactNumber.From(start.Values[(int)c]);
        SolverExactNumber H(int j, int k) => SolverExactNumber.From(fields.Preparation.Compliance(piece.Interval, j, k).Value);
        bool ramp = !IsZero(change);
        SolverExactNumber[] Psi(int j)
        {
            var psi = new List<SolverExactNumber>
            {
                V(CoupledComponent.PsiY + j), h * (H(j, 0) * V(CoupledComponent.Mz) + H(j, 1) * V(CoupledComponent.My)),
                h * h / R(2) * (H(j, 0) * V(CoupledComponent.Vy) + H(j, 1) * V(CoupledComponent.Vz)), h * h * h / R(6) * H(j, 1) * q
            };
            if (ramp)
                psi.Add(h * h * h / R(24) * H(j, 1) * change);
            return [.. psi.Select(Reduced)];
        }
        List<SolverExactNumber> shear = [V(CoupledComponent.Vz), Reduced(h * q)];
        if (ramp)
            shear.Add(Reduced(h * change / R(2)));
        return new(q, change, Psi(0), Psi(1), [.. shear]);
    }

    /// <summary>actual is a nearest double to exact (no other double is strictly closer).</summary>
    private static void Nearest(SolverExactNumber exact, double actual, string what) =>
        Assert.True(IsNearest(exact, actual), $"{what}: {actual:R} is not a nearest double to {ToDouble(exact):R}");

    private static bool IsNearest(SolverExactNumber exact, double actual)
    {
        SolverExactNumber distance = (SolverExactNumber.From(actual) - exact).Abs();
        return new[] { Math.BitIncrement(actual), Math.BitDecrement(actual) }.Where(double.IsFinite)
            .All(neighbor => distance.CompareTo((SolverExactNumber.From(neighbor) - exact).Abs()) <= 0);
    }

    /// <summary>
    /// The individual clipped loads in the normalization of the solve: the data of the former preparation, which the
    /// global path replaced by the exact net loads.
    /// </summary>
    private static PreparedBendingLoads RawLoads(InstalledTestCase test, CoupledFields fields)
    {
        InstalledScaling scaling = fields.Preparation.Scaling;
        return PreparedBendingLoads.Create(test.Primitives(), test.Snapshot().Stations(), scaling.EL,
            scaling.ForceExponent, scaling.MomentExponent, scaling.LineLoadExponent);
    }

    /// <summary>The intensity data of the implementation reviewed in B4-F1, kept as the negative control.</summary>
    private static (double Q, double Change) FormerIntensity(InstalledTestCase test, CoupledFields fields, CoupledPiece piece)
    {
        double a = piece.Start, b = piece.End;
        double h = RoundCounted.BoundedDistance(b, a, fields.EL).Value;
        Bounded intensity = default;
        double change = 0;
        foreach (ScaledLineLoad line in RawLoads(test, fields).Segments[piece.Interval].Lines)
        {
            if (!(ExactOrder.LessOrEqual(line.Start, a) && ExactOrder.GreaterOrEqual(line.End, b)))
                continue;
            if (!line.HasRamp)
            {
                intensity += new Bounded(line.StartValue);
                continue;
            }
            intensity += new Bounded(line.IntensityAt(a, fields.EL).Value);
            double width = RoundCounted.BoundedDistance(line.End, line.Start, fields.EL).Value;
            change += line.Rise.Value * (h / width);
        }
        return (intensity.Value, change);
    }
}
