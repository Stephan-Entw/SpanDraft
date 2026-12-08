using SpanDraft.Core.Beams;
using SpanDraft.Core.Validation;
using SpanDraft.Engineering;
using SpanDraft.Solver;

namespace SpanDraft.Analysis;

/// <summary>Application entry point for solving and assessing one beam.</summary>
public static class BeamAnalysis
{
    /// <summary>
    /// The default application path, which does not analyze global bending beams, with geometric or manual sections,
    /// without their consumers presenting the certificates: <see cref="Analyze(BeamModel, bool)"/> without installed
    /// geometry.
    /// </summary>
    public static BeamAnalysisOutcome Analyze(BeamModel beam) => Analyze(beam, allowInstalledGeometry: false);

    /// <summary>
    /// Solves and assesses once and returns expected solver failures. For a planar beam the flag has no effect, and
    /// engineering and unexpected exceptions propagate. Without installed geometry an installed beam is refused before the
    /// solver runs: a Core-invalid one with its structured validation errors, every Core-valid one (stable or not, in
    /// range or not) with <see cref="BeamAnalysisFailureCode.InvalidModel"/>, empty validation errors and a distinct
    /// technical message. With installed geometry it takes the normal path, and a refused certificate of the assessment
    /// is a failure as well.
    /// </summary>
    public static BeamAnalysisOutcome Analyze(BeamModel beam, bool allowInstalledGeometry)
    {
        ArgumentNullException.ThrowIfNull(beam);
        if (!allowInstalledGeometry && beam.BendingMode == BendingMode.InstalledGeometry)
        {
            IReadOnlyList<ValidationError> errors = BeamModelValidator.Validate(beam);
            return BeamAnalysisOutcome.FromFailure(errors.Count != 0
                ? BeamAnalysisFailure.InvalidModel(errors)
                : BeamAnalysisFailure.InstalledNotAvailable());
        }

        BeamSolution solution;
        try
        {
            solution = new EulerBernoulliBeamSolver().Solve(beam);
        }
        catch (BeamSolverException exception)
        {
            return BeamAnalysisOutcome.FromFailure(new BeamAnalysisFailure(exception));
        }

        return Assess(solution, BeamEngineeringAnalysis.Analyze);
    }

    /// <summary>Completes a solved beam; the assessment is a parameter so that tests can refuse a certificate.</summary>
    internal static BeamAnalysisOutcome Assess(BeamSolution solution,
        Func<BeamSolution, BeamEngineeringResult> assess)
    {
        BeamEngineeringResult engineering;
        try
        {
            engineering = assess(solution);
        }
        catch (BeamSolverException exception) when (solution.BendingMode == BendingMode.InstalledGeometry)
        {
            return BeamAnalysisOutcome.FromFailure(BeamAnalysisFailure.InstalledPostprocessing(exception));
        }

        return BeamAnalysisOutcome.Success(new BeamAnalysisResult(solution, engineering));
    }
}
