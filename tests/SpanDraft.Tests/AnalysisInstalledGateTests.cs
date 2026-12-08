using SpanDraft.Analysis;
using SpanDraft.Core.Beams;
using SpanDraft.Core.Loads;
using SpanDraft.Core.Materials;
using SpanDraft.Core.Sections;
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
/// The default application gate for installed beams (DEV-96 block 5; verification E7, negative control M26) and the
/// explicit installed path beside it: by default the application validates Core first and refuses every Core-valid
/// installed beam before the solver, stable or not, in range or not; the direct solver keeps its own complete sequence and
/// typed failures; direct engineering and the explicit path assess an installed solution or refuse it as a whole.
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
    public void DirectEngineeringAssessesAnInstalledSolutionWithoutScalarProperties()
    {
        BeamSolution solution = new EulerBernoulliBeamSolver().Solve(Stable());
        Assert.Throws<InvalidOperationException>(() => solution.Beam.Segments[0].BendingAxisProperties);
        BeamEngineeringResult result = BeamEngineeringAnalysis.Analyze(solution);
        Assert.NotNull(result.ResultantDisplacement);
        Assert.True(result.GoverningSegment.InstalledStress!.IsNonzeroStressProven);
        Assert.True(double.IsFinite(result.SafetyFactor));
    }

    [Fact]
    public void ExplicitInstalledPathSolvesOnceAndAssesses()
    {
        BeamModel beam = Stable();
        var before = InstalledSolverDiagnostics.PathEntries;
        BeamAnalysisOutcome outcome = BeamAnalysis.Analyze(beam, allowInstalledGeometry: true);
        var after = InstalledSolverDiagnostics.PathEntries;
        Assert.Equal(1, after.Scalar + after.Coupled - before.Scalar - before.Coupled);
        BeamAnalysisResult result = Assert.IsType<BeamAnalysisResult>(outcome.Result);
        Assert.Null(outcome.Failure);
        Assert.Same(beam, result.Beam);
        Assert.NotNull(result.Engineering.ResultantDisplacement);
        Assert.NotNull(result.Engineering.GoverningSegment.InstalledStress);
    }

    [Fact]
    public void DefaultPathIsTheExplicitPathWithoutInstalledGeometry()
    {
        BeamAnalysisFailure failure = BeamAnalysis.Analyze(Stable(), allowInstalledGeometry: false).Failure!;
        Assert.Equal(BeamAnalysisFailureCode.InvalidModel, failure.Code);
        Assert.Equal(BeamAnalysisFailure.InstalledNotAvailableMessage, failure.TechnicalMessage);
    }

    [Theory]
    [InlineData("invalid", SolverErrorCode.InvalidModel)]
    [InlineData("unstable", SolverErrorCode.UnstableModel)]
    [InlineData("out of range", SolverErrorCode.NumericalFailure)]
    public void ExplicitInstalledPathKeepsTheSolverFailures(string name, SolverErrorCode code)
    {
        BeamModel beam = name == "invalid" ? Invalid() : CoreValid(name);
        BeamSolverException direct = Assert.Throws<BeamSolverException>(() => new EulerBernoulliBeamSolver().Solve(beam));
        Assert.Equal(code, direct.Code);
        BeamAnalysisFailure failure = BeamAnalysis.Analyze(beam, allowInstalledGeometry: true).Failure!;
        Assert.Equal(BeamAnalysisFailure.MapSolverErrorCode(code), failure.Code);
        Assert.Equal(direct.ValidationErrors, failure.ValidationErrors);
        Assert.Equal(direct.Message, failure.TechnicalMessage);
    }

    // E I is 1/12 N m^2 and the moments and deflections are moderate, but the bending stress is about 6 * 2^1250 Pa.
    private static BeamModel UnrepresentableStress()
    {
        double side = Math.ScaleB(1, -250);
        var material = new Material("Stiff", Pressure.FromPascals(Math.ScaleB(1, 1000)), Pressure.FromPascals(1),
            MaterialStrengthType.Re);
        return new(M(1), [new BeamSegment(M(0), M(1), material, new RectangleSectionGeometry(M(side), M(side)),
                new SegmentBending.InstalledGeometry(SectionInstallation.FromRadians(0)))],
            [new Support(M(0), SupportType.Fixed)], [new PointForce(M(1), Force.FromNewtons(-Math.ScaleB(1, 500)))]);
    }

    [Fact]
    public void ARefusedCertificateOfASolvedBeamIsATypedFailureWithoutAPartialResult()
    {
        BeamModel beam = UnrepresentableStress();
        // The mechanical solve succeeds.
        BeamSolution solution = new EulerBernoulliBeamSolver().Solve(beam);
        Assert.Equal(BendingMode.InstalledGeometry, solution.BendingMode);
        Assert.True(solution.EvaluateAt(M(1), EvaluationSide.Left).DisplacementZ!.Value.Meters < -Math.ScaleB(1, 500));
        Assert.NotNull(solution.FindInstalledResultantMaximum());
        // Then the assessment refuses with the typed solver exception.
        BeamSolverException direct = Assert.Throws<BeamSolverException>(() => BeamEngineeringAnalysis.Analyze(solution));
        Assert.Equal(SolverErrorCode.NumericalFailure, direct.Code);
        // Then the application reports the same failure.
        BeamAnalysisOutcome outcome = BeamAnalysis.Analyze(beam, allowInstalledGeometry: true);
        Assert.False(outcome.IsSuccess);
        Assert.Null(outcome.Result);
        BeamAnalysisFailure failure = outcome.Failure!;
        Assert.Equal(BeamAnalysisFailureCode.NumericalFailure, failure.Code);
        Assert.Empty(failure.ValidationErrors);
        Assert.StartsWith(BeamAnalysisFailure.InstalledPostprocessingContext, failure.TechnicalMessage);
        Assert.Contains(direct.Message, failure.TechnicalMessage);
        Assert.Contains(direct.InnerException!.Message, failure.TechnicalMessage);
    }

    [Fact]
    public void ARefusedGateOfTheAssessmentIsAnIllConditionedFailure()
    {
        BeamSolution solution = new EulerBernoulliBeamSolver().Solve(Stable());
        var refusal = BeamSolverException.Rejected(KernelFailureCause.Gate,
            new KernelFailureException(KernelFailureCause.Gate, "Segment 0: no certificate."));
        BeamAnalysisFailure failure = BeamAnalysis.Assess(solution, _ => throw refusal).Failure!;
        Assert.Equal(BeamAnalysisFailureCode.IllConditionedSystem, failure.Code);
        Assert.StartsWith(BeamAnalysisFailure.InstalledPostprocessingContext, failure.TechnicalMessage);
        Assert.EndsWith("Segment 0: no certificate.", failure.TechnicalMessage);
        // Unexpected exceptions propagate.
        Assert.Throws<InvalidOperationException>(() =>
            BeamAnalysis.Assess(solution, _ => throw new InvalidOperationException()));
    }

    private static BeamModel Planar() => new(M(2), [new BeamSegment(M(0), M(2), Steel,
            new RectangleSectionGeometry(M(0.1), M(0.2)), SectionAxisDesignation.Y)],
        [new Support(M(0), SupportType.Fixed)], [new PointForce(M(2), Force.FromNewtons(-1000))]);

    [Fact]
    public void PlanarBeamsDoNotDependOnTheFlag()
    {
        BeamModel beam = Planar();
        BeamEngineeringResult closed = BeamAnalysis.Analyze(beam, allowInstalledGeometry: false).Result!.Engineering;
        BeamEngineeringResult open = BeamAnalysis.Analyze(beam, allowInstalledGeometry: true).Result!.Engineering;
        static object Indicators(BeamEngineeringResult r) => (r.MaximumBendingStress, r.SafetyFactor, r.BendingStressPosition,
            r.BendingStressSide, (r.CriticalBendingMoment.Position, r.CriticalBendingMoment.Side, r.CriticalBendingMoment.Value),
            (r.CriticalTransverseDisplacement.Position, r.CriticalTransverseDisplacement.Side,
                r.CriticalTransverseDisplacement.Value));
        Assert.Equal(Indicators(closed), Indicators(open));
        Assert.Null(open.ResultantDisplacement);
    }

    [Fact]
    public void PlanarAssessmentExceptionsStillPropagate()
    {
        BeamSolution solution = new EulerBernoulliBeamSolver().Solve(Planar());
        var refusal = new BeamSolverException(SolverErrorCode.NumericalFailure, "planar");
        Assert.Same(refusal, Assert.Throws<BeamSolverException>(() => BeamAnalysis.Assess(solution, _ => throw refusal)));
    }
}
