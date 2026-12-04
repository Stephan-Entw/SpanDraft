using SpanDraft.Analysis;
using SpanDraft.Core.Validation;
using SpanDraft.Desktop.Presentation;
using SpanDraft.Engineering;
using SpanDraft.Desktop.Resources;

namespace SpanDraft.Desktop.State;

public enum AnalysisPresentationKind
{
    Success, MissingSupports, IncompleteModel, UnstableModel, IllConditionedSystem, NumericalFailure
}

/// <summary>Presentation classification and the original successful result; no copied engineering data.</summary>
public sealed record AnalysisPresentationState
{
    public AnalysisPresentationState(AnalysisPresentationKind kind, BeamAnalysisResult? result,
        ResultPresentationOptions? options = null, bool hasMomentReleases = false)
    {
        Kind = kind;
        Result = result;
        Options = options ?? ResultPresentationOptions.Default;
        HasMomentReleases = hasMomentReleases;
    }

    /// <summary>True when the analysed beam has moment releases; an unstable model may then have too many of them.</summary>
    public bool HasMomentReleases { get; }

    public AnalysisPresentationKind Kind { get; }
    public BeamAnalysisResult? Result { get; }
    public ResultPresentationOptions Options { get; }

    public AnalysisPresentationState WithPresentation(ResultPresentationOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return Options == options ? this : new(Kind, Result, options, HasMomentReleases);
    }

    public static AnalysisPresentationState FromOutcome(BeamAnalysisOutcome outcome, ResultPresentationOptions? options = null,
        bool hasMomentReleases = false)
    {
        if (outcome.Result is { } result) return new(AnalysisPresentationKind.Success, result, options, hasMomentReleases);
        var failure = outcome.Failure!;
        var kind = failure.Code switch
        {
            BeamAnalysisFailureCode.InvalidModel when failure.ValidationErrors.Any(
                error => error.Code == ValidationErrorCode.MissingSupports) => AnalysisPresentationKind.MissingSupports,
            BeamAnalysisFailureCode.InvalidModel => AnalysisPresentationKind.IncompleteModel,
            BeamAnalysisFailureCode.UnstableModel => AnalysisPresentationKind.UnstableModel,
            BeamAnalysisFailureCode.IllConditionedSystem => AnalysisPresentationKind.IllConditionedSystem,
            BeamAnalysisFailureCode.NumericalFailure => AnalysisPresentationKind.NumericalFailure,
            _ => throw new ArgumentOutOfRangeException(nameof(outcome))
        };
        return new(kind, null, options, hasMomentReleases);
    }

    public string? HelpTopic => Kind == AnalysisPresentationKind.MissingSupports ? "status-missing-supports" : null;

    public bool IsSuccess => Result is not null;
    public bool IsInstalled => Result?.Engineering.ResultantDisplacement is not null;
    public string DisplacementLabel => Strings.MaximumDeflection;
    // The historical planar report consumes the governing assessment.
    internal string Stress => Result is { } r
        ? Format(r.Engineering.GoverningSegment.MaximumBendingStress.Pascals, QuantityKind.Stress) : "";
    internal string SafetyFactor => Result is { } r ? Format(r.Engineering.SafetyFactor, QuantityKind.SafetyFactor) : "";
    public string StressLabel => Strings.MaximumBendingStress;
    public string SafetyFactorLabel => Strings.SafetyFactorLabel;
    public string StatusTitle => Kind switch
    {
        AnalysisPresentationKind.Success => Strings.CalculationComplete,
        AnalysisPresentationKind.MissingSupports or AnalysisPresentationKind.IncompleteModel => Strings.NoResultsYet,
        AnalysisPresentationKind.UnstableModel => Strings.ModelUnstable,
        _ => Strings.CalculationNotPossible
    };

    public string StatusText => Kind switch
    {
        AnalysisPresentationKind.Success => Strings.CalculationComplete,
        AnalysisPresentationKind.MissingSupports => Strings.SupportsMissing,
        AnalysisPresentationKind.UnstableModel => HasMomentReleases ? Strings.InsufficientSupportWithMomentReleases : Strings.InsufficientSupport,
        AnalysisPresentationKind.IncompleteModel => Strings.IncompleteModel,
        AnalysisPresentationKind.IllConditionedSystem => Strings.AnalysisAccuracyUnavailable,
        AnalysisPresentationKind.NumericalFailure => Strings.AnalysisNumericalFailure,
        _ => Strings.CalculationNotPossible
    };

    public string DisplacementNumber => Result is { } r
        ? QuantityFormatter.FormatResultNumber(r.Engineering.TransverseDisplacementMagnitude.Meters,
            QuantityKind.TransverseDisplacement, Options) : "";
    public string DisplacementUnit => Result is null ? "" : Options.Profile[QuantityKind.TransverseDisplacement].Symbol;
    public string Displacement => Result is { } r
        ? Format(r.Engineering.TransverseDisplacementMagnitude.Meters, QuantityKind.TransverseDisplacement) : "";
    public string Moment => Result is { } r
        ? Format(r.Engineering.BendingMomentMagnitude.NewtonMeters, QuantityKind.Moment) : "";

    internal ProjectOverviewSegmentAssessment FormatAssessment(BeamSegmentAssessment assessment, bool showHeading)
    {
        bool stressBound = assessment.InstalledStress is { IsZeroStressProven: false }
            && !assessment.HasLocalRelativeAccuracy;
        bool safetyBound = assessment.InstalledStress is not null
            && (stressBound || double.IsSubnormal(assessment.SafetyFactor) || assessment.SafetyFactor == double.MaxValue);
        string stress = stressBound
            ? "≤ " + QuantityFormatter.FormatBound(assessment.InstalledStress!.MagnitudeUpperBound.Pascals,
                QuantityKind.Stress, Options, upper: true)
            : Format(assessment.MaximumBendingStress.Pascals, QuantityKind.Stress);
        string safety = safetyBound
            ? "≥ " + QuantityFormatter.FormatBound(assessment.SafetyFactor, QuantityKind.SafetyFactor, Options, upper: false)
            : assessment.InstalledStress is not null
                ? QuantityFormatter.FormatCertifiedSafetyFactor(assessment.SafetyFactor, Options)
                : Format(assessment.SafetyFactor, QuantityKind.SafetyFactor);
        bool governing = showHeading && assessment.SegmentIndex == Result!.Engineering.GoverningSegmentIndex
            && (assessment.InstalledStress is not null
                ? !double.IsPositiveInfinity(Result.Engineering.SafetyFactor)
                : assessment.MaximumBendingStress.Pascals != 0);
        return new(showHeading ? SegmentLabels.Title(assessment.SegmentIndex + 1) : null,
            governing, stress, safety, stressBound, safetyBound);
    }

    private string Format(double siValue, QuantityKind kind) =>
        QuantityFormatter.FormatResult(siValue, kind, Options);
}
