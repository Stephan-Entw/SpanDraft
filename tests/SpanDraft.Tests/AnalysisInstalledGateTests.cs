using SpanDraft.Analysis;
using SpanDraft.Core.Beams;
using SpanDraft.Core.Loads;
using SpanDraft.Core.Materials;
using SpanDraft.Core.Sections.Parametric;
using SpanDraft.Core.Supports;
using SpanDraft.Core.Units;
using SpanDraft.Core.Validation;
using SpanDraft.Engineering;
using SpanDraft.Solver;
using SpanDraft.Solver.Kernel;
using Xunit;

namespace SpanDraft.Tests;

/// <summary>
/// The temporary application gate for installed beams (DEV-96 block 5; verification E7, negative control M26): the
/// application validates Core first and refuses every Core-valid installed beam before the solver, stable or not, in range
/// or not; the direct solver keeps its own complete sequence and typed failures; direct engineering refuses an installed
/// solution before reading scalar section properties.
/// </summary>
public sealed class AnalysisInstalledGateTests
{
    private static readonly Material Steel = new("Steel", Pressure.FromMegapascals(210000), Pressure.FromMegapascals(235),
        MaterialStrengthType.Re);

    private static Length M(double meters) => Length.FromMeters(meters);

    private static BeamModel Installed(IEnumerable<Support> supports, Material? material = null, double size = 0.1,
        double radians = 0.3) => new(M(2),
        [new BeamSegment(M(0), M(2), material ?? Steel, new RectangleSectionGeometry(M(size), M(2 * size)),
            new SegmentBending.InstalledGeometry(SectionInstallation.FromRadians(radians)))],
        supports, [new PointForce(M(2), Force.FromNewtons(-1000))]);

    private static BeamModel Stable() => Installed([new Support(M(0), SupportType.Fixed)]);

    // A z-only spring leaves the lateral rigid rotation wy = b x: stable in the planar model, a coupled mechanism.
    private static BeamModel Unstable() => Installed([new Support(M(0), SupportType.Pinned),
        Support.CreateSpring(M(2), TranslationalStiffness.FromNewtonsPerMeter(1e5), null)]);

    // Core-valid, but both exact principal stiffnesses E I lie below the normal range.
    private static BeamModel OutOfRange() => Installed([new Support(M(0), SupportType.Fixed)],
        new Material("Soft", Pressure.FromPascals(1e-300), Pressure.FromPascals(1), MaterialStrengthType.Re), size: 1e-3);

    private static BeamModel Invalid() => Installed([]);

    public static TheoryData<string> CoreValidCases => new(["stable", "unstable", "out of range"]);

    private static BeamModel CoreValid(string name) => name switch
    {
        "stable" => Stable(),
        "unstable" => Unstable(),
        _ => OutOfRange()
    };

    [Theory]
    [MemberData(nameof(CoreValidCases))]
    public void CoreValidInstalledBeamsAreRefusedBeforeTheSolver(string name)
    {
        // E7, M26: InvalidModel with empty validation errors and the distinct gate message, without entering a solve path,
        // whatever the stability or numerical range; a gate after Solve would report the solver's own outcome.
        BeamModel beam = CoreValid(name);
        Assert.Empty(BeamModelValidator.Validate(beam));
        var before = InstalledSolverDiagnostics.PathEntries;
        BeamAnalysisOutcome outcome = BeamAnalysis.Analyze(beam);
        Assert.Equal(before, InstalledSolverDiagnostics.PathEntries);
        Assert.False(outcome.IsSuccess);
        Assert.Null(outcome.Result);
        BeamAnalysisFailure failure = Assert.IsType<BeamAnalysisFailure>(outcome.Failure);
        Assert.Equal(BeamAnalysisFailureCode.InvalidModel, failure.Code);
        Assert.Empty(failure.ValidationErrors);
        Assert.Equal("Installed bending engineering assessment is not available yet.", failure.TechnicalMessage);
    }

    [Fact]
    public void CoreInvalidInstalledBeamsKeepTheirStructuredDiagnostics()
    {
        // E7, M26: Core validation precedes the gate; errors and message are those of the direct solver.
        BeamModel beam = Invalid();
        BeamSolverException direct = Assert.Throws<BeamSolverException>(() => new EulerBernoulliBeamSolver().Solve(beam));
        Assert.Equal(SolverErrorCode.InvalidModel, direct.Code);
        BeamAnalysisFailure failure = Assert.IsType<BeamAnalysisFailure>(BeamAnalysis.Analyze(beam).Failure);
        Assert.Equal(BeamAnalysisFailureCode.InvalidModel, failure.Code);
        ValidationError error = Assert.Single(failure.ValidationErrors);
        Assert.Equal(ValidationErrorCode.MissingSupports, error.Code);
        Assert.Equal(direct.ValidationErrors, failure.ValidationErrors);
        Assert.Equal(direct.Message, failure.TechnicalMessage);
        Assert.Throws<NotSupportedException>(() => ((IList<ValidationError>)failure.ValidationErrors).Clear());
    }

    [Theory]
    [InlineData("stable", null)]
    [InlineData("unstable", SolverErrorCode.UnstableModel)]
    [InlineData("out of range", SolverErrorCode.NumericalFailure)]
    public void DirectSolverKeepsItsCompleteSequenceAndTypedFailures(string name, SolverErrorCode? expected)
    {
        // E7: the direct solver is independent of the application refusal.
        BeamModel beam = CoreValid(name);
        if (expected is null)
        {
            BeamSolution solution = new EulerBernoulliBeamSolver().Solve(beam);
            Assert.Equal(BendingMode.InstalledGeometry, solution.BendingMode);
            Assert.NotEqual(0, solution.EvaluateAt(M(2), EvaluationSide.Left).DisplacementY!.Value.Meters);
            return;
        }
        BeamSolverException exception = Assert.Throws<BeamSolverException>(() => new EulerBernoulliBeamSolver().Solve(beam));
        Assert.Equal(expected, exception.Code);
        Assert.Empty(exception.ValidationErrors);
    }

    [Fact]
    public void DirectEngineeringRefusesAnInstalledSolutionBeforeScalarAccess()
    {
        // E7: NotSupportedException, not the InvalidOperationException of the planar-only section properties, so the
        // refusal precedes every scalar access.
        BeamSolution solution = new EulerBernoulliBeamSolver().Solve(Stable());
        Assert.Throws<InvalidOperationException>(() => solution.Beam.Segments[0].BendingAxisProperties);
        Assert.Throws<NotSupportedException>(() => BeamEngineeringAnalysis.Analyze(solution));
    }
}
