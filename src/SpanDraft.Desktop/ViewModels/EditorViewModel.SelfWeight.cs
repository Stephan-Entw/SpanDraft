using SpanDraft.Core.Materials;
using SpanDraft.Desktop.Diagnostics;
using SpanDraft.Desktop.Presentation;
using SpanDraft.Desktop.Resources;
using SpanDraft.Desktop.State;
using SpanDraft.Reporting.Notation;

namespace SpanDraft.Desktop.ViewModels;

public sealed partial class EditorViewModel
{
    private bool _selfWeightFlyout;
    private string? _selfWeightFeedback;
    public ActionCommand ToggleSelfWeightCommand { get; }
    public ActionCommand ToggleSelfWeightVisibilityCommand { get; }
    public ActionCommand DisableSelfWeightCommand { get; }
    public bool IsSelfWeightEnabled => Document.SelfWeight?.Enabled == true;
    public bool IsSelfWeightVisible => EditorPresentation.SelfWeightVisible;
    public bool IsSelfWeightFlyoutVisible => _selfWeightFlyout && IsSelfWeightEnabled;
    public string SelfWeightVisibilityAction => IsSelfWeightVisible ? Strings.HideSelfWeight : Strings.ShowSelfWeight;
    // One segment: "g = …". Several segments: each segment's own value under its own name, "g1 = …; g2 = …".
    public string SelfWeightLabel => SelfWeightValue.PlainText;
    public TechnicalText SelfWeightValue => TechnicalText.Join("; ", SelfWeightDetails.Select(d => d.Intensity));

    /// <summary>One block per segment, in segment order, each with its own intensity, area and density.</summary>
    public IReadOnlyList<SelfWeightSegmentDetail> SelfWeightDetails
    {
        get
        {
            var loads = Document.SelfWeightLoads;
            return Array.AsReadOnly(loads.Select((load, index) =>
            {
                string name = EditorSelfWeight.SegmentName(index, loads.Count);
                var segment = Document.Segments[index];
                var intensity = new TechnicalText(new TechnicalRun(EditorSelfWeight.Symbol, Role: TechnicalRole.Variable))
                    + (name[EditorSelfWeight.Symbol.Length..] + " = "
                        + QuantityFormatter.FormatResult(load.StartIntensity.NewtonsPerMeter, QuantityKind.DistributedLoad, ResultPresentation));
                return new SelfWeightSegmentDetail(index + 1, name, intensity, Area(segment), Density(segment));
            }).ToArray());
        }
    }

    /// <summary>True when the flyout shows one block per segment instead of the single-segment rows.</summary>
    public bool HasSegmentedSelfWeight => Document.Segments.Count > 1;
    public bool HasSingleSelfWeight => !HasSegmentedSelfWeight;

    // The single-segment rows show the first segment, which is then the whole beam.
    public TechnicalText SelfWeightArea => Area(Document.Segments[0]);
    public TechnicalText SelfWeightDensity => Density(Document.Segments[0]);

    private TechnicalText Area(EditorSegment segment) => TechnicalSymbols.Area + " = "
        + SectionDisplay.Property(segment.Section, segment.Section.Area.SquareMeters, QuantityKind.Area, ResultPresentation);
    private TechnicalText Density(EditorSegment segment) => segment.Material.Density is { } density
        ? TechnicalSymbols.Density + QuantityFormatter.FormatInputEquation("", density.KilogramsPerCubicMeter, ResultPresentation.Profile[QuantityKind.Density], ResultPresentation)
        : TechnicalSymbols.Density + " = —";
    public string? SelfWeightFeedback => _selfWeightFeedback;
    public bool HasSelfWeightFeedback => SelfWeightFeedback is not null;

    public bool ToggleSelfWeight()
    {
        using var measurement = InteractionPerformance.Measure(_performance, InteractionAction.SelfWeight);
        if (IsBusy) return false;
        bool enable = !IsSelfWeightEnabled;
        CancelEditorInteraction();
        if (enable && Document.SelfWeightActivationError is { } error)
        {
            _selfWeightFeedback = error;
            NotifySelfWeightState();
            return false;
        }
        var weight = Document.SelfWeight is { } existing ? existing with { Enabled = enable } : new(Guid.NewGuid(), true);
        Commit(Document with { SelfWeight = weight }, Document.SelfWeight is null
            ? EditorPresentation.WithSelfWeightVisibility(true) : EditorPresentation);
        return true;
    }

    public bool EditSelfWeight(Guid id)
    {
        if (IsBusy || Document.SelfWeight is not { Enabled: true } weight || weight.Id != id) return false;
        if (IsSelfWeightFlyoutVisible) return true;
        if (!IsEditorNeutral) return false;
        _selfWeightFlyout = true;
        NotifySelfWeightState();
        return true;
    }

    public void ToggleSelfWeightVisibility()
    {
        using var measurement = InteractionPerformance.Measure(_performance, InteractionAction.SelfWeightVisibility);
        if (IsBusy || !IsSelfWeightEnabled) return;
        Commit(Document, EditorPresentation.WithSelfWeightVisibility(!IsSelfWeightVisible));
    }

    public void DisableSelfWeight()
    {
        if (!IsBusy && IsSelfWeightEnabled) ToggleSelfWeight();
    }

    public void CancelSelfWeightInteraction()
    {
        if (Session.IsFrozen) return;
        _selfWeightFlyout = false;
        _selfWeightFeedback = null;
        NotifySelfWeightState();
    }

    private bool CanApplyMaterial(Material material)
    {
        if (!IsSelfWeightEnabled || material.Density is not null) return true;
        _selfWeightFeedback = Strings.SelfWeightMissingDensity;
        NotifySelfWeightState();
        return false;
    }

    private void NotifySelfWeightState()
    {
        foreach (string name in new[] { nameof(IsSelfWeightEnabled), nameof(IsSelfWeightVisible), nameof(IsSelfWeightFlyoutVisible),
            nameof(SelfWeightVisibilityAction), nameof(SelfWeightFeedback), nameof(HasSelfWeightFeedback),
            nameof(IsEditorNeutral) }) Notify(name);
        NotifySelfWeightValues();
    }

    private void NotifySelfWeightValues()
    {
        foreach (string name in new[] { nameof(SelfWeightLabel), nameof(SelfWeightValue), nameof(SelfWeightArea), nameof(SelfWeightDensity),
            nameof(SelfWeightDetails), nameof(HasSegmentedSelfWeight), nameof(HasSingleSelfWeight) }) Notify(name);
    }
}

/// <summary>The self-weight values of one segment as the flyout shows them.</summary>
public sealed record SelfWeightSegmentDetail(int Number, string Name, TechnicalText Intensity, TechnicalText Area,
    TechnicalText Density)
{
    public string Heading => string.Format(System.Globalization.CultureInfo.CurrentUICulture, Strings.SegmentSelected, Number);
}
