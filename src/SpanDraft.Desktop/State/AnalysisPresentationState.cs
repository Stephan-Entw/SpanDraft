using System.Globalization;
using SpanDraft.Analysis;
using SpanDraft.Core.Validation;
using SpanDraft.Desktop.Presentation;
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

    public bool IsSuccess => Result is not null;
    public bool IsInstalled => Result?.Engineering.ResultantDisplacement is not null;
    public string DisplacementLabel => IsInstalled ? Strings.CertifiedDeflection : Strings.MaximumDeflection;
    public string StressLabel => IsInstalled ? Strings.CertifiedStress : Strings.MaximumBendingStress;
    public string SafetyFactorLabel => IsInstalled ? Strings.ConservativeSafetyFactor : Strings.SafetyFactorLabel;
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

    public string Displacement => Result is { } r
        ? r.Engineering.ResultantDisplacement is { } certified
            ? Interval(certified.LowerBound.Meters, certified.UpperBound.Meters, QuantityKind.TransverseDisplacement)
            : Format(r.Engineering.TransverseDisplacementMagnitude.Meters, QuantityKind.TransverseDisplacement) : "";
    public string Moment => Result is { } r
        ? Format(r.Engineering.BendingMomentMagnitude.NewtonMeters, QuantityKind.Moment) : "";
    // Stress and safety factor describe the same, governing segment: a larger stress elsewhere may carry a larger reserve.
    public string Stress => Result is { } r
        ? IsInstalled && r.Engineering.SegmentAssessments[r.Engineering.GoverningSegmentIndex].InstalledStress is { } governing
            ? Interval(governing.MagnitudeLowerBound.Pascals, governing.MagnitudeUpperBound.Pascals, QuantityKind.Stress)
            : Format(r.Engineering.MaximumBendingStress.Pascals, QuantityKind.Stress) : "";
    /// <summary>The one-based number of the governing segment; stress and safety factor refer to it.</summary>
    public string GoverningSegment => Result is { } r ? (r.Engineering.GoverningSegmentIndex + 1).ToString(CultureInfo.CurrentUICulture) : "";
    public string SafetyFactor => Result is { } r
        ? IsInstalled ? QuantityFormatter.FormatBound(r.Engineering.SafetyFactor, QuantityKind.SafetyFactor, Options, upper: false)
            : Format(r.Engineering.SafetyFactor, QuantityKind.SafetyFactor) : "";

    private string Interval(double lower, double upper, QuantityKind kind) =>
        "[" + QuantityFormatter.FormatBound(lower, kind, Options, upper: false, includeUnit: false)
        + "; " + QuantityFormatter.FormatBound(upper, kind, Options, upper: true, includeUnit: false)
        + "] " + Options.Profile[kind].Symbol;
    private string Format(double siValue, QuantityKind kind) =>
        QuantityFormatter.FormatResult(siValue, kind, Options);
}
