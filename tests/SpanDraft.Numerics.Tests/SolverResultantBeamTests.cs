using System.Collections.Immutable;
using System.Diagnostics;
using SpanDraft.Core.Beams;
using SpanDraft.Core.Loads;
using SpanDraft.Core.Materials;
using SpanDraft.Core.Sections;
using SpanDraft.Core.Sections.Parametric;
using SpanDraft.Core.Supports;
using SpanDraft.Core.Units;
using SpanDraft.Solver;
using SpanDraft.Solver.Kernel;
using SpanDraft.Tests.SolverReference;
using Xunit;
using static System.BitConverter;
using static SpanDraft.Tests.SolverResultantReference;
using Rational = SpanDraft.Tests.SolverExactRootOracle.Rational;

namespace SpanDraft.Tests;

/// <summary>
/// The resultant displacement of accepted installed solutions against the exact Hermite oracle of the same stored bits:
/// coefficient enclosure of every piece, and separately the enclosure of the global maximum, the gap at the actual witness
/// and the published error bound (docs/NUMERICS.md#continuous-resultant-certificates).
/// </summary>
public sealed class SolverResultantBeamTests
{
    private sealed record Model(Func<InstalledTestCase> Test, bool ForceGeneral = false);

    private static Model Principal(string name) => new(() => InstalledTestCase.From(
        InstalledBeamModelAdapter.Adapt(SolverCoupledAcceptanceTests.Principal[name].Beam())));

    private static Model Positive(string name) => new(() => SolverCoupledMechanicsTests.Positive[name]());

    // The 18 accepted cases of the Stage 3 acceptance matrix, from their own fixture definitions.
    private static readonly Dictionary<string, Model> Stage3 = SolverCoupledAcceptanceTests.Principal.Keys
        .Select(name => (Id: name[..3], Model: Principal(name)))
        .Concat(SolverCoupledAcceptanceTests.MultiSegment.Select(p => (Id: p.Key[..5], Model: new Model(p.Value))))
        .Concat(
        [
            ("NP-K4", Positive("K4 oblique cantilever, rho 10^4")),
            ("NP-K8", Positive("K8 oblique cantilever, rho 10^8")),
            ("NP-C13a", Positive("C13a fixed-fixed, two oblique sections, rho 10^4")),
            ("NP-C13b", Positive("C13b fixed-fixed, two oblique sections, rho 10^5")),
            ("NP-C5-4", Positive("C5-4 subnormal principal moments, normal products")),
            ("NP-B6-F2b", new Model(SolverInstalledDispatchTests.R1Witness, ForceGeneral: true))
        ])
        .ToDictionary(p => p.Item1, p => p.Item2);

    private static InstalledTestCase Cardinal(double dy, double dz) => InstalledTestCase.Uniform(2, 1, 5, 2, dy, dz)
        .Fixed(0).Roller(2).Force(0.7, -1).Line(0.2, 1.8, -2, 1);

    private static InstalledTestCase DecoupledSections() => new InstalledTestCase(3,
            new InstalledSection(0, 1.25, 1, 8, 2, 0, 1), new InstalledSection(1.25, 3, 2, 6, 3, -1, 0))
        .Fixed(0).Release(1.5).Spring(2, 30).Roller(3).Moment(1.25, 0.5).Force(2.5, -1).Line(0, 3, -1, 2);

    private static readonly Material Steel = new("Steel", Pressure.FromMegapascals(210000),
        Pressure.FromMegapascals(235), MaterialStrengthType.Re);

    // Self-weight as the product forms it: one uniform line load per segment through the public model.
    private static InstalledTestCase SelfWeight(double radians)
    {
        static Length M(double meters) => Length.FromMeters(meters);
        RectangleSectionGeometry[] sections = [new(M(0.04), M(0.08)), new(M(0.03), M(0.06))];
        BeamSegment[] segments = [.. sections.Select((section, i) => new BeamSegment(M(i), M(i + 1), Steel, section,
            new SegmentBending.InstalledGeometry(SectionInstallation.FromRadians(radians))))];
        double[] areas = [0.04 * 0.08, 0.03 * 0.06];
        BeamLoad[] weights = [.. areas.Select((area, i) => new DistributedLoad(M(i), M(i + 1),
            ForcePerLength.FromNewtonsPerMeter(-7850 * area * 9.80665)))];
        var beam = new BeamModel(M(2), segments,
            [new Support(default, SupportType.Fixed), new Support(M(2), SupportType.Roller)], weights);
        return InstalledTestCase.From(InstalledBeamModelAdapter.Adapt(beam));
    }

    private static readonly Dictionary<string, Model> Further = new()
    {
        ["principal axis 1 along y, fast path"] = new(() => Cardinal(1, 0)),
        ["principal axis 1 along z, fast path"] = new(() => Cardinal(0, 1)),
        ["principal axis 1 along y, forced coupled"] = new(() => Cardinal(1, 0), ForceGeneral: true),
        ["principal axis 1 along z, forced coupled"] = new(() => Cardinal(0, 1), ForceGeneral: true),
        ["decoupled sections with release, spring and point moment"] = new(DecoupledSections),
        ["self-weight, oblique"] = new(() => SelfWeight(0.7)),
        ["self-weight, upright"] = new(() => SelfWeight(0)),
        // Every load on a rigid support: the response vanishes, the certified scale stays positive.
        ["force on a support, coupled"] = new(() => InstalledTestCase.Uniform(1, 1, 5, 1, 3, 4)
            .Pinned(0).Pinned(1).Force(1, -1)),
        ["force on a support, fast path"] = new(() => InstalledTestCase.Uniform(1, 1, 5, 1, 0, 1)
            .Pinned(0).Pinned(1).Force(1, -1)),
        ["unloaded, coupled"] = new(() => InstalledTestCase.Uniform(1, 1, 5, 1, 3, 4).Fixed(0)),
        ["unloaded, fast path"] = new(() => InstalledTestCase.Uniform(1, 1, 5, 1, 0, 1).Fixed(0))
    };

    public static TheoryData<string> Stage3Cases => new(Stage3.Keys);

    public static TheoryData<string> FurtherCases => new(Further.Keys);

    [Fact]
    public void TheStage3MatrixIsComplete() => Assert.Equal(18, Stage3.Count);

    [Theory]
    [MemberData(nameof(Stage3Cases))]
    public void Stage3MaximumIsCertified(string id) => Verify(Stage3[id], id);

    [Theory]
    [MemberData(nameof(FurtherCases))]
    public void FurtherInstalledMaximumIsCertified(string name)
    {
        var (result, maximum) = Verify(Further[name], name);
        if (result.Path == InstalledPath.ScalarFastPath)
            Assert.All(result.Stations, station =>
                Assert.Equal(default, (station.Right ?? station.Left)![CoupledComponent.Wy]));
        if (name.StartsWith("unloaded"))
            Assert.Equal(new ResultantMaximum(0, FieldSide.Right, 0, 0, 0, 0), maximum);
        if (name.StartsWith("force on a support"))
        {
            Assert.False(result.IsUnloaded);
            Assert.True(ResultantDisplacement.Tolerance(result).Sign > 0);
        }
    }

    private static InstalledResult Solve(Model model) =>
        InstalledSolver.Solve(model.Test().Snapshot(), new InstalledSolveOptions(model.ForceGeneral));

    private static (InstalledResult Result, ResultantMaximum Maximum) Verify(Model model, string name)
    {
        InstalledTestCase test = model.Test();
        InstalledResult result = Solve(model);
        ResultantMaximum maximum = ResultantDisplacement.Find(result);
        Assert.Equal(maximum, ResultantDisplacement.Find(result));
        Assert.Equal(maximum, ResultantDisplacement.Find(Solve(model)));
        Assert.All(new[] { maximum.Position, maximum.Value, maximum.LowerBound, maximum.UpperBound,
            maximum.AbsoluteErrorBound }, v => Assert.True(double.IsFinite(v) && v >= 0));
        Check(test, result, maximum, name);
        return (result, maximum);
    }

    /// <summary>The published maximum against the exact oracle; also used by the floating-point mode test.</summary>
    internal static void Check(InstalledTestCase test, InstalledResult result, ResultantMaximum maximum, string name)
    {
        CoupledOracleSolutionView view = CoupledOracleSolutionView.Of(test);
        ImmutableArray<ResultantPiece> pieces = ResultantPieces.Of(result);
        Assert.Equal(view.Oracle.ElementCount, pieces.Length);
        Rational low = Rational.Zero, high = Rational.Zero;
        for (int e = 0; e < pieces.Length; e++)
        {
            ResultantPiece piece = pieces[e];
            Assert.Equal(0, R(piece.Start).CompareTo(Rational.From(view.Oracle.Position(e))));
            Rational[] y = ElementPolynomial(view, e, f => f.W.Y), z = ElementPolynomial(view, e, f => f.W.Z);
            Assert.True(Encloses(piece.Displacement, y, z), $"{name}: displacement coefficients of piece {e}");
            // Mz is the y entry and My the z entry of the oracle moment.
            Assert.True(Encloses(piece.Moment, ElementPolynomial(view, e, f => f.M.Y),
                ElementPolynomial(view, e, f => f.M.Z)), $"{name}: moment coefficients of piece {e}");
            var (pieceLow, pieceHigh) = MaximumSquared(y, z);
            low = Max(low, pieceLow);
            high = Max(high, pieceHigh);
        }

        if (result.IsUnloaded)
        {
            Assert.True(high.IsZero);
            return;
        }
        Rational scale = result.Coupled is { } coupled
            ? R(coupled.Quality.ScalesLowSI[0]) + R(coupled.Quality.ScalesLowSI[1])
            : R(result.Scalar!.Quality.ScalesLowSI[0]);
        Rational tolerance = scale / R(100_000_000);

        // (a) The published interval contains the global maximum.
        Assert.True(AtMost(Square(R(maximum.LowerBound)), low), $"{name}: lower bound above the maximum");
        Assert.True(AtMost(high, Square(R(maximum.UpperBound))), $"{name}: upper bound below the maximum");

        // (b) The exact norm at the actual witness is within T of the maximum.
        CoupledField exact = view.Solution.FieldAt(SolverExactNumber.From(maximum.Position),
            leftLimit: maximum.Side == FieldSide.Left);
        Rational witness = Square(Rational.From(exact.W.Y)) + Square(Rational.From(exact.W.Z));
        Assert.True(AtMost(witness, high));
        Assert.True(RootsWithin(high, witness, tolerance), $"{name}: witness gap above the tolerance");

        // (c) The error bound about Value covers the maximum and the witness norm.
        Rational value = R(maximum.Value), bound = R(maximum.AbsoluteErrorBound);
        Rational below = value - bound, above = value + bound;
        foreach (var (least, most) in new[] { (low, high), (witness, witness) })
        {
            Assert.True(below.Sign <= 0 || AtMost(Square(below), least), $"{name}: error bound, lower side");
            Assert.True(AtMost(most, Square(above)), $"{name}: error bound, upper side");
        }

        // Value is the nearest-even norm of the stored components at the witness.
        CoupledOutputField stored = result.EvaluateAt(maximum.Position,
            maximum.Side == FieldSide.Interior ? FieldSide.Left : maximum.Side);
        Rational norm = Square(R(stored[CoupledComponent.Wy].Value)) + Square(R(stored[CoupledComponent.Wz].Value));
        if (maximum.Value > 0)
        {
            Assert.True(AtMost(Square((R(Math.BitDecrement(maximum.Value)) + value) / R(2)), norm));
            Assert.True(AtMost(norm, Square((value + R(Math.BitIncrement(maximum.Value))) / R(2))));
        }

        bool start = result.Stations.Any(s => s.Position == maximum.Position);
        Assert.Equal(start, maximum.Side != FieldSide.Interior);

        ResultantCertificate certificate = ResultantDisplacement.Certify(result);
        double gap = GapOverTolerance(certificate, ResultantDisplacement.Tolerance(result));
        TestContext.Current.TestOutputHelper?.WriteLine(
            $"{name}: pieces {pieces.Length}, splits {certificate.Splits}, gap/T {gap:G3}, x {maximum.Position:R} " +
            $"{maximum.Side}, value {maximum.Value:R}, error {maximum.AbsoluteErrorBound:G3}");

        static Rational Square(Rational value) => value * value;
    }

    private static double GapOverTolerance(ResultantCertificate certificate, CandidateFraction tolerance)
    {
        CandidateFraction square = tolerance * tolerance;
        return ResultantDisplacement.NearestRoot(certificate.UpperSquared / square) -
               ResultantDisplacement.NearestRoot(certificate.LowerSquared / square);
    }

    private static bool Encloses(ImmutableArray<ExactVector> boxes, Rational[] y, Rational[] z)
    {
        if (y.Length > boxes.Length || z.Length > boxes.Length)
            return false;
        for (int j = 0; j < boxes.Length; j++)
        {
            Rational b = j < y.Length ? y[j] : Rational.Zero, c = j < z.Length ? z[j] : Rational.Zero;
            if (!(Within(boxes[j].Y, b) && Within(boxes[j].Z, c)))
                return false;
        }
        return true;

        static bool Within(ExactInterval box, Rational value) =>
            AtMost(R(box.Low), value) && AtMost(value, R(box.High));
    }

    [Fact]
    public void MissingCrossTermOrWrongIntensityIsCaughtOnAnActualBeam()
    {
        Model model = Stage3["MS-D1"];
        CoupledOracleSolutionView view = CoupledOracleSolutionView.Of(model.Test());
        ImmutableArray<ResultantPiece> pieces = ResultantPieces.Of(Solve(model));
        int caughtCross = 0, caughtLoad = 0, caughtChange = 0;
        for (int e = 0; e < pieces.Length; e++)
        {
            Rational[] y = ElementPolynomial(view, e, f => f.W.Y), z = ElementPolynomial(view, e, f => f.W.Z);
            ImmutableArray<ExactVector> boxes = pieces[e].Displacement;
            Assert.True(Encloses(boxes, y, z));
            bool Rejects(int j, ExactVector changed) => !Encloses(boxes.SetItem(j, changed), y, z);
            // Without H_yz the line load would not bend the beam in y.
            if (boxes[4].Y.Low.Sign != 0 && Rejects(4, boxes[4] with { Y = ExactInterval.Zero })) caughtCross++;
            if (boxes[4].Z.Low.Sign != 0 && Rejects(4, boxes[4].Scale(CandidateFraction.Units(1, 1)))) caughtLoad++;
            if (boxes[5].Z.Low.Sign != 0 && Rejects(5, ExactVector.Zero)) caughtChange++;
        }
        Assert.True(caughtCross > 0 && caughtLoad > 0 && caughtChange > 0, $"{caughtCross}, {caughtLoad}, {caughtChange}");
    }

    [Fact]
    public void CancellingLineLoadsKeepTheirExactIntensity()
    {
        // -2^55, +2^55 and 2 t - 1: a rounded sum loses the -1, the exact intensity is q0 = -1, dq = 2.
        double large = Math.ScaleB(1, 55);
        InstalledTestCase test = InstalledTestCase.Uniform(1, 1, 4, 1, 4, 3).Fixed(0)
            .Line(0, 1, -large).Line(0, 1, large).Line(0, 1, -1, 1);
        var (q, change) = CoupledPiece.ExactIntensity(test.Primitives().LineLoads, 0, 1, 0);
        Assert.Equal((0, 0), (CandidateFraction.Compare(q, CandidateFraction.From(-1)),
            CandidateFraction.Compare(change, CandidateFraction.From(2))));
        Assert.Equal(0d, -1 + -large + large);
        InstalledResult result = InstalledSolver.Solve(test.Snapshot());
        Check(test, result, ResultantDisplacement.Find(result), "cancelling line loads");
    }

    [Fact]
    public void PieceCoefficientsHaveBoundedDyadicEndpoints()
    {
        InstalledResult result = Solve(Further["self-weight, oblique"]);
        // Negative control: the exact compliance would bring its long denominator into the coefficients.
        CandidateFraction d = CandidateFraction.Units(
            CoupledCompliance.Exact(((InstalledMechanicalInput)result.Snapshot).Sections[0]).D, 0);
        Assert.True(d.Numerator.GetBitLength() > 128);
        foreach (ResultantPiece piece in ResultantPieces.Of(result))
        {
            foreach (ExactVector box in piece.Displacement)
                foreach (CandidateFraction end in new[] { box.Y.Low, box.Y.High, box.Z.Low, box.Z.High })
                    Assert.True(end.Denominator.IsOne && end.Numerator.GetBitLength() <= 129);
            // Moments and shears stay exact; only the divisor 6 of the load term leaves the denominator 3.
            foreach (ExactVector box in piece.Moment.Concat(piece.Shear))
                foreach (CandidateFraction end in new[] { box.Y.Low, box.Y.High, box.Z.Low, box.Z.High })
                    Assert.True(end.Denominator <= 3);
        }
    }

    [Fact]
    public void ExhaustedBudgetOnAnActualBeamIsARefusal()
    {
        InstalledResult result = Solve(Stage3["PA4"]);
        Assert.True(ResultantDisplacement.Certify(result).Splits > 0);
        Assert.Equal(KernelFailureCause.Gate,
            Assert.Throws<KernelFailureException>(() => ResultantDisplacement.Find(result, 0)).Cause);
    }

    [Theory]
    [InlineData("NP-K4")]
    [InlineData("NP-C13a")]
    [InlineData("MS-R2")]
    public void SearchCostIsRecorded(string id)
    {
        InstalledResult result = Solve(Stage3[id]);
        ResultantDisplacement.Find(result);
        long allocated = GC.GetAllocatedBytesForCurrentThread();
        var watch = Stopwatch.StartNew();
        ResultantMaximum maximum = ResultantDisplacement.Find(result);
        watch.Stop();
        allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;
        ResultantCertificate certificate = ResultantDisplacement.Certify(result);
        Assert.Equal(maximum.Position, certificate.Position);
        TestContext.Current.TestOutputHelper?.WriteLine(
            $"{id}: splits {certificate.Splits}, gap/T {GapOverTolerance(certificate, ResultantDisplacement.Tolerance(result)):G4}, " +
            $"{watch.Elapsed.TotalMilliseconds:F1} ms, {allocated / 1024.0 / 1024.0:F2} MiB");
    }
}
