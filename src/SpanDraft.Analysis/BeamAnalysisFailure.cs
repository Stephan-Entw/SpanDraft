using SpanDraft.Core.Validation;
using SpanDraft.Solver;

namespace SpanDraft.Analysis;

public enum BeamAnalysisFailureCode
{
    InvalidModel,
    UnstableModel,
    IllConditionedSystem,
    NumericalFailure
}

/// <summary>An expected solver failure with the original structured model diagnostics.</summary>
public sealed class BeamAnalysisFailure
{
    internal BeamAnalysisFailure(BeamSolverException exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        Code = MapSolverErrorCode(exception.Code);
        ValidationErrors = exception.ValidationErrors;
        TechnicalMessage = exception.Message;
    }

    private BeamAnalysisFailure(BeamAnalysisFailureCode code, IReadOnlyList<ValidationError> errors, string message)
    {
        Code = code;
        ValidationErrors = errors;
        TechnicalMessage = message;
    }

    /// <summary>The technical message of a Core-invalid model, the same as the solver's.</summary>
    internal const string ValidationFailedMessage = "Beam model validation failed. Inspect ValidationErrors for all model errors.";

    /// <summary>The technical message of the temporary application gate for installed beams.</summary>
    internal const string InstalledNotAvailableMessage = "Installed bending engineering assessment is not available yet.";

    /// <summary>A Core-invalid model refused before the solver, with its structured validation errors.</summary>
    internal static BeamAnalysisFailure InvalidModel(IReadOnlyList<ValidationError> errors) =>
        new(BeamAnalysisFailureCode.InvalidModel, Array.AsReadOnly(errors.ToArray()), ValidationFailedMessage);

    /// <summary>
    /// The temporary default refusal of a Core-valid installed beam: no solve and no assessment until the consumers of
    /// the default path present the certificates (DEV-96 stage 5). It reuses <see cref="BeamAnalysisFailureCode.InvalidModel"/> with empty validation errors; the
    /// technical message distinguishes it.
    /// </summary>
    internal static BeamAnalysisFailure InstalledNotAvailable() =>
        new(BeamAnalysisFailureCode.InvalidModel, Array.AsReadOnly(Array.Empty<ValidationError>()),
            InstalledNotAvailableMessage);

    internal const string InstalledPostprocessingContext = "Installed bending postprocessing failed.";

    /// <summary>
    /// A refused certificate of a solved installed beam, with the solver's code. The outer solver message is generic, so
    /// the technical message adds the context and the underlying diagnostic.
    /// </summary>
    internal static BeamAnalysisFailure InstalledPostprocessing(BeamSolverException exception) =>
        new(MapSolverErrorCode(exception.Code), exception.ValidationErrors,
            string.Join(' ', new[] { InstalledPostprocessingContext, exception.Message, exception.InnerException?.Message }
                .Where(part => part is not null)));

    internal static BeamAnalysisFailureCode MapSolverErrorCode(SolverErrorCode code) => code switch
    {
        SolverErrorCode.InvalidModel => BeamAnalysisFailureCode.InvalidModel,
        SolverErrorCode.UnstableModel => BeamAnalysisFailureCode.UnstableModel,
        SolverErrorCode.IllConditionedSystem => BeamAnalysisFailureCode.IllConditionedSystem,
        SolverErrorCode.NumericalFailure => BeamAnalysisFailureCode.NumericalFailure,
        _ => throw new ArgumentOutOfRangeException(nameof(code), code, "Unknown solver error code.")
    };

    public BeamAnalysisFailureCode Code { get; }
    public IReadOnlyList<ValidationError> ValidationErrors { get; }
    /// <summary>Original diagnostic message for logging, not a localized UI text.</summary>
    public string TechnicalMessage { get; }
}
