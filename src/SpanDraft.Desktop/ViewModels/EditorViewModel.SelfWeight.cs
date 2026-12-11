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
    public TechnicalText SelfWeightValue
    {
        get
        {
            var loads = Document.SelfWeightLoads;
            return TechnicalText.Join("; ", loads.Select((load, index) =>
            {
                string name = EditorSelfWeight.SegmentName(index, loads.Count);
                return new TechnicalText(new TechnicalRun(EditorSelfWeight.Symbol, Role: TechnicalRole.Variable))
                    + (name[EditorSelfWeight.Symbol.Length..] + " = "
                        + QuantityFormatter.FormatResult(load.StartIntensity.NewtonsPerMeter, QuantityKind.DistributedLoad, ResultPresentation));
            }));
        }
    }
    // The flyout shows the area and density of the first segment; further segments have their own values in Project Setup.
    public TechnicalText SelfWeightArea => TechnicalSymbols.Area + " = "
        + SectionDisplay.Property(Document.Segments[0].Section, Document.Segments[0].Section.Area.SquareMeters, QuantityKind.Area, ResultPresentation);
    public TechnicalText SelfWeightDensity => Document.Segments[0].Material.Density is { } density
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
        foreach (string name in new[] { nameof(SelfWeightLabel), nameof(SelfWeightValue), nameof(SelfWeightArea), nameof(SelfWeightDensity) }) Notify(name);
    }
}
