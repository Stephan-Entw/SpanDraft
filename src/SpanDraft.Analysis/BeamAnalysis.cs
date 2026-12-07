using SpanDraft.Core.Beams;
using SpanDraft.Core.Validation;
using SpanDraft.Engineering;
using SpanDraft.Solver;

namespace SpanDraft.Analysis;

/// <summary>Application entry point for solving and assessing one beam.</summary>
public static class BeamAnalysis
{
    /// <summary>
    /// Returns expected solver failures; engineering and unexpected exceptions propagate. An installed beam is refused
    /// before the solver runs, because its engineering assessment is not available yet: a Core-invalid one with its
    /// structured validation errors, every Core-valid one (stable or not, in range or not) with
    /// <see cref="BeamAnalysisFailureCode.InvalidModel"/>, empty validation errors and a distinct technical message.
    /// </summary>
    public static BeamAnalysisOutcome Analyze(BeamModel beam)
    {
        ArgumentNullException.ThrowIfNull(beam);
        if (beam.BendingMode == BendingMode.InstalledGeometry)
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

        BeamEngineeringResult engineering = BeamEngineeringAnalysis.Analyze(solution);
        return BeamAnalysisOutcome.Success(new BeamAnalysisResult(solution, engineering));
    }
}
