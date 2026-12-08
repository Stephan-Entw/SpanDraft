using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;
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
using static SpanDraft.Tests.SolverReference.ExactRational;

namespace SpanDraft.Tests;

/// <summary>
/// The acceptance matrix of the coupled solver (DEV-96 Stage 3): an analytical principal-axis reference independent of
/// the product solver (PA), deterministic multi-segment models against the exact Hermite oracle (MS) and the numerical
/// acceptance profile of the existing range and certification fixtures (NP). With the environment variable
/// SPANDRAFT_ACCEPTANCE_RESULT set, the outcome of every case that ran is written to that file
/// (validation/investigations/coupled-solver-design/stage3).
/// </summary>
public sealed class SolverCoupledAcceptanceTests(SolverCoupledAcceptanceTests.Record record)
    : IClassFixture<SolverCoupledAcceptanceTests.Record>
{
    /// <summary>The machine-readable outcomes. A case is FAIL until its last assertion has passed.</summary>
    public sealed class Record : IDisposable
    {
        private readonly SortedDictionary<string, Dictionary<string, object?>> cases = new(StringComparer.Ordinal);

        internal void Run(string id, string name, string reference, Action<Dictionary<string, object?>> check)
        {
            var entry = new Dictionary<string, object?>
            {
                ["id"] = id, ["name"] = name, ["reference"] = reference, ["verdict"] = "FAIL"
            };
            lock (cases)
                cases[id] = entry;
            check(entry);
            entry["verdict"] = "PASS";
        }

        public void Dispose()
        {
            string? path = Environment.GetEnvironmentVariable("SPANDRAFT_ACCEPTANCE_RESULT");
            if (string.IsNullOrEmpty(path) || cases.Count == 0)
                return;
            File.WriteAllText(path, JsonSerializer.Serialize(new Dictionary<string, object>
            {
                ["operatingSystem"] = RuntimeInformation.OSDescription,
                ["architecture"] = RuntimeInformation.ProcessArchitecture.ToString(),
                ["runtime"] = RuntimeInformation.FrameworkDescription,
                ["cases"] = cases.Values
            }, new JsonSerializerOptions { WriteIndented = true }) + "\n");
        }
    }

    private const string PrincipalReference = "closed scalar Euler-Bernoulli solution per exact principal projector";
    private const string HermiteReference = "exact rational Hermite oracle of the stored bits; exact global equilibrium";

    // ---------------------------------------------------------------------------------------------------------------
    // PA: principal-axis decomposition. Principal axis directions: e = d / |d| carries I2, its normal I1. The exact
    // projectors d dT / n and dperp dperpT / n with n = dy^2 + dz^2 of the stored bits split the global z load into two
    // independent scalar Euler-Bernoulli problems with stiffness E I2 and E I1 and the same boundary conditions. No
    // product compliance, transfer equation or finite-element matrix enters.
    // ---------------------------------------------------------------------------------------------------------------

    private const double L = 1.5;

    private static readonly Material Steel = new("Steel", Pressure.FromMegapascals(210000), Pressure.FromMegapascals(235),
        MaterialStrengthType.Re);

    private static Length M(double meters) => Length.FromMeters(meters);

    private static BeamModel Installed(IGeometricSectionDefinition section, double radians, Support[] supports, BeamLoad load) =>
        new(M(L), [new BeamSegment(M(0), M(L), Steel, section,
            new SegmentBending.InstalledGeometry(SectionInstallation.FromRadians(radians)))], supports, [load]);

    private static SolverExactNumber X(double value) => SolverExactNumber.From(value);

    /// <summary>The deflection polynomial W of a scalar beam with E I = 1; slope, moment and shear are its derivatives.</summary>
    private static ExactPolynomial CantileverTipForce(double p) =>
        new([Zero, Zero, X(p) * X(L) / R(2), Zero - X(p) / R(6)]);

    private static ExactPolynomial CantileverLinearLoad(double start, double end)
    {
        SolverExactNumber l = X(L), q = X(start), s = (X(end) - X(start)) / l;
        // W'''' = q + s x with W(0) = W'(0) = 0 and W''(L) = W'''(L) = 0.
        SolverExactNumber b = Zero - (q * l + s * l * l / R(2)) / R(6);
        SolverExactNumber a = Zero - (R(6) * b * l + q * l * l / R(2) + s * l * l * l / R(6)) / R(2);
        return new([Zero, Zero, a, b, q / R(24), s / R(120)]);
    }

    private static ExactPolynomial CantileverTipMoment(double c) => new([Zero, Zero, X(c) / R(2)]);

    private static ExactPolynomial SimplySupportedUniform(double q)
    {
        SolverExactNumber l = X(L), c = X(q) / R(24);
        return new([Zero, c * l * l * l, Zero, Zero - R(2) * c * l, c]);
    }

    /// <summary>The exact coupled field at x: the sum of the two principal scalar solutions.</summary>
    private static CoupledField PrincipalField(InstalledSection section, ExactPolynomial w, SolverExactNumber x)
    {
        SolverExactNumber dy = X(section.DirectionY), dz = X(section.DirectionZ), n = Reduced(dy * dy + dz * dz);
        // The global z unit load projected on e (stiffness E I2) and on its normal (-dz, dy) (stiffness E I1).
        CoupledVector along = CoupledVector.Of(dy * dz / n, dz * dz / n), normal = CoupledVector.Of(Zero - dz * dy / n, dy * dy / n);
        SolverExactNumber weak = Reduced(X(section.E) * X(section.I2)), strong = Reduced(X(section.E) * X(section.I1));
        ExactPolynomial slope = w.Derivative(), moment = slope.Derivative(), shear = moment.Derivative();
        CoupledVector Kinematic(ExactPolynomial p) => p.At(x) / weak * along + p.At(x) / strong * normal;
        CoupledVector Resultant(ExactPolynomial p) => weak * (p.At(x) / weak * along) + strong * (p.At(x) / strong * normal);
        return new(Kinematic(w), Kinematic(slope), Resultant(moment), Resultant(shear));
    }

    internal sealed record PrincipalCase(Func<BeamModel> Beam, Func<ExactPolynomial> Deflection, bool Fixed);

    private static readonly Support[] Clamped = [new Support(default, SupportType.Fixed)];
    private static readonly RectangleSectionGeometry Rectangle = new(M(0.04), M(0.08));

    internal static readonly Dictionary<string, PrincipalCase> Principal = new()
    {
        ["PA1 rotated rectangle, cantilever with tip force"] = new(
            () => Installed(Rectangle, 0.6, Clamped, new PointForce(M(L), Force.FromNewtons(-1000))),
            () => CantileverTipForce(-1000), true),
        ["PA2 rotated rectangle, cantilever with linear line load"] = new(
            () => Installed(Rectangle, -1.1, Clamped, new DistributedLoad(M(0), M(L),
                ForcePerLength.FromNewtonsPerMeter(-800), ForcePerLength.FromNewtonsPerMeter(300))),
            () => CantileverLinearLoad(-800, 300), true),
        ["PA3 unequal angle section, cantilever with tip moment"] = new(
            () => Installed(new AngleSectionGeometry(M(0.06), M(0.1), M(0.008), M(0)), 0, Clamped,
                new PointMoment(M(L), Moment.FromNewtonMeters(250))),
            () => CantileverTipMoment(250), true),
        ["PA4 pinned and roller, oblique installation, uniform load"] = new(
            () => Installed(Rectangle, 0.9, [new Support(default, SupportType.Pinned), new Support(M(L), SupportType.Roller)],
                new DistributedLoad(M(0), M(L), ForcePerLength.FromNewtonsPerMeter(-500))),
            () => SimplySupportedUniform(-500), false)
    };

    public static TheoryData<string> PrincipalCases => new(Principal.Keys);

    [Theory]
    [MemberData(nameof(PrincipalCases))]
    public void PrincipalAxisSolutionLiesWithinTheCertifiedBounds(string name) =>
        record.Run(name[..3], name, PrincipalReference, entry =>
        {
            PrincipalCase test = Principal[name];
            InstalledMechanicalInput snapshot = InstalledBeamModelAdapter.Adapt(test.Beam());
            InstalledSection section = Assert.Single(snapshot.Sections);
            Assert.False(InstalledClassification.IsDecoupled(section));
            InstalledPlan plan = InstalledSolver.Prepare(snapshot);
            InstalledResult result = InstalledSolver.Solve(plan);
            Assert.Equal(InstalledPath.Coupled, result.Path);
            ExactPolynomial deflection = test.Deflection();

            Assert.Equal([0, L], result.Stations.Select(s => s.Position));
            CoupledOutputField[] fields = [.. result.Stations.SelectMany(s => new[] { s.Left, s.Right })
                .OfType<CoupledOutputField>()
                .Concat(new[] { 0.07, 0.25, 0.4, 0.63, 0.9 }.Select(share => result.EvaluateAt(L * share, FieldSide.Left)))];
            Assert.Equal(7, fields.Length);
            Assert.All(fields.Skip(2), f => Assert.True(f.Position > 0 && f.Position < L));

            // The reference reactions from the one-sided fields: R(0+) = [v, -m] at a support at 0, R(L-) = -v at L.
            CoupledField start = PrincipalField(section, deflection, Zero), end = PrincipalField(section, deflection, X(L));
            var reactions = new Dictionary<(double, CoupledReactionKind), SolverExactNumber>
            {
                [(0, CoupledReactionKind.ForceY)] = start.V.Y,
                [(0, CoupledReactionKind.ForceZ)] = start.V.Z
            };
            if (test.Fixed)
            {
                reactions[(0, CoupledReactionKind.MomentZ)] = Zero - start.M.Y;
                reactions[(0, CoupledReactionKind.MomentY)] = Zero - start.M.Z;
            }
            else
            {
                reactions[(L, CoupledReactionKind.ForceY)] = Zero - end.V.Y;
                reactions[(L, CoupledReactionKind.ForceZ)] = Zero - end.V.Z;
            }
            CoupledReaction[] bending = [.. result.Reactions.Where(r => r.Kind != CoupledReactionKind.Axial)];
            Assert.Equal(reactions.Keys.Order(), bending.Select(r => (r.Position, r.Kind)).Order());

            // The number of values of the reference of a section that lie outside value +- bound.
            int Misses(InstalledSection of)
            {
                int misses = 0;
                foreach (CoupledOutputField field in fields)
                {
                    CoupledField exact = PrincipalField(of, deflection, X(field.Position));
                    misses += CoupledResultChecks.All.Count(c => !Within(CoupledResultChecks.Exact(exact, c), field[c]));
                }
                return misses;
            }
            foreach (CoupledOutputField field in fields)
            {
                CoupledField exact = PrincipalField(section, deflection, X(field.Position));
                foreach (CoupledComponent component in CoupledResultChecks.All)
                    CoupledResultChecks.Encloses(CoupledResultChecks.Exact(exact, component), field[component],
                        $"{name} {component} at {field.Position:R} {field.Side}");
            }
            foreach (CoupledReaction reaction in bending)
                CoupledResultChecks.Encloses(reactions[(reaction.Position, reaction.Kind)], reaction.Output,
                    $"{name} reaction {reaction.Kind} at {reaction.Position:R}");
            // The coupling is real, and the enclosure discriminates: exchanged principal moments and a mirrored axis miss.
            Assert.Contains(fields, f => f[CoupledComponent.Wy].Value != 0);
            Assert.True(Misses(section with { I1 = section.I2, I2 = section.I1 }) > 0);
            Assert.True(Misses(section with { DirectionZ = -section.DirectionZ }) > 0);

            Profile(entry, "accepted", plan, result);
            // The exact n - 1 of the stored direction bits; the reference divides by n.
            entry["squaredDirectionNormMinusOne"] = ToDouble(X(section.DirectionY) * X(section.DirectionY) +
                X(section.DirectionZ) * X(section.DirectionZ) - One);
            entry["principalStiffnessRatio"] = section.I1 / section.I2;
            entry["fieldValuesChecked"] = fields.Length * CoupledResultChecks.All.Length;
            entry["reactionsChecked"] = bending.Length;
        });

    private static bool Within(SolverExactNumber exact, VerifiedOutput output) =>
        (exact - X(output.Value)).Abs().CompareTo(X(output.VerifiedOutputBound)) <= 0;

    // ---------------------------------------------------------------------------------------------------------------
    // MS: deterministic stable multi-segment models. Two statically determinate, two indeterminate, two with springs and
    // two with moment releases; 2 to 4 sections, principal stiffness ratios 1 to 100, mixed loads.
    // ---------------------------------------------------------------------------------------------------------------

    private static InstalledSection S(double start, double end, double e, double i1, double i2, double dy, double dz) =>
        new(start, end, e, i1, i2, dy, dz);

    internal static readonly Dictionary<string, Func<InstalledTestCase>> MultiSegment = new()
    {
        ["MS-D1 determinate cantilever, coupled and decoupled neighbours"] = () => new InstalledTestCase(2,
                S(0, 0.7, 1, 10, 1, 0.6, 0.8), S(0.7, 1.3, 2, 4, 1, 1, 0), S(1.3, 2, 1, 50, 2, -3, 4))
            .Fixed(0).Force(0.7, 0.5).Force(2, -1).Moment(1.3, -0.75).Line(0.5, 2, -1, 0.5),
        ["MS-D2 determinate overhanging beam"] = () => new InstalledTestCase(2.5,
                S(0, 1.25, 1, 100, 1, 1, 1), S(1.25, 2.5, 3, 5, 5, 2, -1))
            .Pinned(0).Roller(2).Force(0.5, -2).Force(2.5, -1).Moment(1.25, 1.5).Line(0, 2.5, -1.5, -0.25),
        ["MS-I1 indeterminate fixed-fixed beam, four sections"] = () => new InstalledTestCase(3,
                S(0, 0.75, 1, 20, 1, 0.6, 0.8), S(0.75, 1.5, 2, 100, 1, 0.8, -0.6), S(1.5, 2.25, 1, 7, 3, 0, 1),
                S(2.25, 3, 1, 2, 1, -0.28, 0.96))
            .Fixed(0).Fixed(3).Force(0.75, -3).Moment(1.5, 2).Line(0.3, 2.7, -1, 2),
        ["MS-I2 indeterminate continuous beam on four supports"] = () => new InstalledTestCase(3,
                S(0, 0.8, 1, 30, 1, 1, 2), S(0.8, 2.2, 1.5, 8, 2, -2, 1), S(2.2, 3, 1, 100, 4, 0.96, 0.28))
            .Pinned(0).Roller(1).Roller(2).Fixed(3).Force(0.5, -1).Moment(2.5, 0.5).Line(0, 3, -2, -1).Line(1, 2, 0.5, 1.5),
        ["MS-S1 vertical spring"] = () => new InstalledTestCase(2,
                S(0, 0.9, 1, 25, 1, -0.6, 0.8), S(0.9, 2, 2, 9, 3, 3, 1))
            .Pinned(0).Roller(1.2).Spring(2, 25).Force(0.6, -1).Force(2, -0.5).Moment(1.2, 0.25).Line(0, 2, -1, 0.5),
        ["MS-S2 rotational spring and combined springs"] = () => new InstalledTestCase(2,
                S(0, 0.5, 1, 6, 2, 0.28, 0.96), S(0.5, 1.5, 1, 80, 1, -1, 1), S(1.5, 2, 4, 3, 1, 0.8, 0.6))
            .Fixed(0).Spring(1, 0, 8).Spring(2, 40, 5).Force(0.5, -2).Moment(1.5, 1).Line(0.25, 1.75, -1, -3),
        ["MS-R1 moment release in a propped cantilever"] = () => new InstalledTestCase(2,
                S(0, 0.9, 1, 12, 1, 0.8, 0.6), S(0.9, 2, 2, 60, 3, -0.6, 0.8))
            .Fixed(0).Release(1.2).Roller(2).Force(0.6, -1).Force(1.2, -2).Moment(1.6, 0.5).Line(0, 2, -1, -0.5),
        ["MS-R2 two moment releases"] = () => new InstalledTestCase(3,
                S(0, 0.6, 1, 15, 1, 1, 3), S(0.6, 1.5, 1, 100, 2, -1, 2), S(1.5, 2.4, 2, 4, 4, 1, 1),
                S(2.4, 3, 1, 40, 1, 0.6, -0.8))
            .Fixed(0).Release(0.8).Roller(1.5).Release(2.2).Fixed(3).Force(1.1, -2).Moment(1.8, -1).Line(0, 3, -1, 1)
    };

    public static TheoryData<string> MultiSegmentCases => new(MultiSegment.Keys);

    [Theory]
    [MemberData(nameof(MultiSegmentCases))]
    public void MultiSegmentModelIsAcceptedAndEnclosesTheExactOracle(string name) =>
        record.Run(name[..5], name, HermiteReference, entry =>
        {
            InstalledTestCase test = MultiSegment[name]();
            Assert.InRange(test.Sections.Count, 2, 4);
            Assert.All(test.Sections, s => Assert.InRange(s.I1 / s.I2, 1, 100));
            Assert.Equal(test.Sections.Count, test.Sections.Select(s => (s.DirectionY, s.DirectionZ)).Distinct().Count());
            InstalledPlan plan = InstalledSolver.Prepare(test.Snapshot());
            InstalledResult result = InstalledSolver.Solve(plan);
            Assert.Equal(InstalledPath.Coupled, result.Path);
            Assert.True(result.Coupled!.Quality.GatePassed);
            int checks = CoupledResultChecks.Check(test, result, name);
            CoupledResultChecks.Equilibrium(test, result.Reactions, name);
            Assert.Contains(CoupledResultChecks.InteriorSamples(result),
                x => result.EvaluateAt(x, FieldSide.Left)[CoupledComponent.Wy].Value != 0);
            if (name.StartsWith("MS-D1"))
                Assert.Equal([false, true, false], test.Sections.Select(InstalledClassification.IsDecoupled));
            Profile(entry, "accepted", plan, result);
            entry["sections"] = test.Sections.Count;
            entry["valuesChecked"] = checks;
        });

    // ---------------------------------------------------------------------------------------------------------------
    // NP: the numerical acceptance profile of the existing fixtures. Acceptance, path and the cause and phase of a
    // rejection are expectations; dimension, mu and the largest gate quotient B / (tau S) are recorded.
    // ---------------------------------------------------------------------------------------------------------------

    private sealed record ProfileCase(string Fixture, Func<InstalledTestCase> Test, bool ForceGeneral, InstalledPath? Path,
        KernelFailureCause? Cause = null, string? Phase = null);

    private static InstalledTestCase Positive(string name) => SolverCoupledMechanicsTests.Positive[name]();

    private static readonly Dictionary<string, ProfileCase> Profiles = new()
    {
        ["NP-K4"] = new("K4", () => Positive("K4 oblique cantilever, rho 10^4"), false, InstalledPath.Coupled),
        ["NP-K8"] = new("K8", () => Positive("K8 oblique cantilever, rho 10^8"), false, InstalledPath.Coupled),
        ["NP-C13a"] = new("C13a", () => Positive("C13a fixed-fixed, two oblique sections, rho 10^4"), false, InstalledPath.Coupled),
        ["NP-C13b"] = new("C13b", () => Positive("C13b fixed-fixed, two oblique sections, rho 10^5"), false, InstalledPath.Coupled),
        ["NP-C14"] = new("C14", SolverCoupledStateProofTests.C14, false, InstalledPath.Coupled, KernelFailureCause.Gate,
            "output gate (Side)"),
        ["NP-C5-4"] = new("C5-4", () => Positive("C5-4 subnormal principal moments, normal products"), false, InstalledPath.Coupled),
        ["NP-N2"] = new("N2", () => SolverInstalledDispatchTests.N2(-Math.ScaleB(1, 100)), false, null,
            KernelFailureCause.NumericalRange, "coupled range check"),
        ["NP-B5-F1a"] = new("Decoupled N2, dispatch", SolverInstalledDispatchTests.DecoupledN2, false, InstalledPath.ScalarFastPath),
        ["NP-B5-F1b"] = new("Decoupled N2, forced coupled", SolverInstalledDispatchTests.DecoupledN2, true, null,
            KernelFailureCause.NumericalRange, "coupled range check"),
        ["NP-B6-F2a"] = new("B6-F2, dispatch", SolverInstalledDispatchTests.R1Witness, false, null,
            KernelFailureCause.NumericalRange, "vertical range check"),
        ["NP-B6-F2b"] = new("B6-F2, forced coupled", SolverInstalledDispatchTests.R1Witness, true, InstalledPath.Coupled)
    };

    public static TheoryData<string> ProfileCases => new(Profiles.Keys);

    [Theory]
    [MemberData(nameof(ProfileCases))]
    public void NumericalProfileMatchesTheSpecification(string id) =>
        record.Run(id, Profiles[id].Fixture, "specified acceptance of the existing fixture; accepted values against the exact oracle",
            entry =>
            {
                ProfileCase expected = Profiles[id];
                InstalledTestCase test = expected.Test();
                var options = new InstalledSolveOptions(expected.ForceGeneral);
                entry["expected"] = expected.Cause is null ? "accepted" : "rejected";
                if (expected.Path is not { } path)
                {
                    Exception rejection = Assert.ThrowsAny<Exception>(() => InstalledSolver.Prepare(test.Snapshot(), options));
                    Assert.Equal(expected.Cause, Cause(rejection));
                    Reject(entry, null, expected.Cause, expected.Phase);
                    return;
                }
                InstalledPlan plan = InstalledSolver.Prepare(test.Snapshot(), options);
                Assert.Equal(path, plan.Path);
                if (expected.Cause is null)
                {
                    InstalledResult result = InstalledSolver.Solve(plan);
                    Assert.True(CoupledResultChecks.Check(test, result, id) > 0);
                    Profile(entry, "accepted", plan, result);
                    return;
                }
                Exception failure = Assert.ThrowsAny<Exception>(() => InstalledSolver.Solve(plan));
                Assert.Equal(expected.Cause, Cause(failure));
                Reject(entry, path, expected.Cause, expected.Phase);
                if (expected.Cause != KernelFailureCause.Gate)
                    return;
                // C14: the stages up to the gate succeed; the phase and quotient come from the gate decision itself.
                CoupledSystem system = CoupledSetup.Build(test.Snapshot());
                VerifiedCoupledState state = CoupledStateSolver.Solve(system, out BendingSolveContext? context);
                CoupledQuality quality = CoupledOutputQuality.Assess(state, CoupledFields.From(state),
                    CoupledReactions.Calculate(state, context));
                Assert.False(quality.GatePassed);
                CoupledGateCheck first = Assert.NotNull(quality.FirstFailure);
                Assert.Equal(CoupledGatePhase.Side, first.Phase);
                entry["reducedDimension"] = system.Dimension;
                entry["contractionMu"] = quality.Mu;
                entry["maxGateQuotient"] = Quotient(quality);
                entry["firstFailure"] = string.Create(CultureInfo.InvariantCulture,
                    $"{first.Phase} {(CoupledComponent)first.Component} at x = {first.Position:R}");
                Assert.True(Quotient(quality) > 1);
            });

    private static KernelFailureCause? Cause(Exception exception) => exception switch
    {
        KernelFailureException kernel => kernel.Cause,
        NumericalRangeException range => range.Cause,
        _ => null
    };

    private static double Quotient(CoupledQuality quality) => quality.Worst is { } worst ? worst.Check.Ratio * 1e8 : 0;

    private static void Reject(Dictionary<string, object?> entry, InstalledPath? path, KernelFailureCause? cause, string? phase)
    {
        entry["expected"] = "rejected";
        entry["actual"] = "rejected";
        entry["path"] = path?.ToString() ?? "none";
        entry["reducedDimension"] = null;
        entry["contractionMu"] = null;
        entry["maxGateQuotient"] = null;
        entry["cause"] = cause.ToString();
        entry["phase"] = phase;
    }

    private static void Profile(Dictionary<string, object?> entry, string actual, InstalledPlan plan, InstalledResult result)
    {
        entry["expected"] = "accepted";
        entry["actual"] = actual;
        entry["path"] = result.Path.ToString();
        CoupledResult? coupled = result.Coupled;
        entry["reducedDimension"] = coupled?.State.System.Dimension;
        entry["contractionMu"] = coupled?.Quality.Mu;
        entry["maxGateQuotient"] = coupled is null ? null : Quotient(coupled.Quality);
        entry["unloaded"] = plan.IsUnloaded;
        if (coupled is not null)
            Assert.True(coupled.Quality.GatePassed && Quotient(coupled.Quality) <= 1);
    }
}
