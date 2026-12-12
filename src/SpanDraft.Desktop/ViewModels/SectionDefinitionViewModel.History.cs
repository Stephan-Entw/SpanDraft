using SpanDraft.Core.Beams;
using SpanDraft.Core.Sections;
using SpanDraft.Desktop.State;

namespace SpanDraft.Desktop.ViewModels;

public sealed partial class SectionDefinitionViewModel
{
    private sealed record DraftSnapshot(string? CustomName, ManualAxisConfiguration Configuration,
        SectionAxisDesignation? Axis, Dictionary<ManualAxisConfiguration, SectionAxisDesignation?> ManualAxes,
        Dictionary<string, SectionDefinitionInput.Snapshot> Inputs);
    private sealed record HistoryState(SectionEditorType? Type, SectionDefinitionInput.Snapshot? Installation,
        SectionInstallation? ConfirmedInstallation,
        Dictionary<SectionEditorType, DraftSnapshot> Drafts);

    private readonly HistoryState _baseline;

    // History contains interaction flags. Closing compares content, including text not committed yet.
    internal bool HasPendingChanges
    {
        get
        {
            if (_editingName && PendingName.Trim() != DisplayName) return true;
            if (_baseline.Type is not null && _type != _baseline.Type ||
                _confirmedInstallation != _baseline.ConfirmedInstallation) return true;
            if (InstallationInput is { } angle && Changed(angle, _baseline.Installation)) return true;
            foreach (var (type, draft) in _drafts)
            {
                _baseline.Drafts.TryGetValue(type, out var before);
                if (draft.CustomName != before?.CustomName || before is not null &&
                    (draft.Axis != before.Axis || draft.Configuration != before.Configuration)) return true;
                foreach (var (key, input) in draft.Inputs)
                    if (Changed(input, before?.Inputs.GetValueOrDefault(key))) return true;
            }
            return false;
        }
    }

    private static bool Changed(SectionDefinitionInput input, SectionDefinitionInput.Snapshot? original)
    {
        if (input.HasParseError) return true;
        if (!input.IsPending) return input.ConfirmedValue != original?.ConfirmedValue;
        if (string.IsNullOrWhiteSpace(input.PendingText)) return original?.ConfirmedValue is not null;
        return !input.TryParsePendingValue(out double value) || (input.Normalize?.Invoke(value) ?? value) != original?.ConfirmedValue;
    }

    private readonly List<HistoryState> _undo = [], _redo = [];
    private readonly Func<bool>? _preserveInputs;
    private bool _restoringHistory;
    private HistoryState? _beforeInputChange;
    private HistoryState? _installationGesture;
    public void BeginInstallationGesture()
    {
        if (!IsBusy && ShowInstallationControls) _installationGesture ??= CaptureHistory();
    }
    public void EndInstallationGesture()
    {
        var before = _installationGesture;
        _installationGesture = null;
        if (before is not null) RecordHistory(before);
    }
    public void MoveInstallation(double degrees)
    {
        if (IsBusy || !ShowInstallationControls || InstallationInput is null) return;
        SectionInstallation next;
        if (DiscreteInstallation)
        {
            if (OrientationChoices.Count == 0) return;
            next = OrientationChoices.MinBy(c => Math.Abs(Math.IEEERemainder(c.Installation.Radians * 180 / Math.PI - degrees, 360)))!.Installation;
        }
        else next = SectionInstallation.FromRadians(degrees * Math.PI / 180);
        if (_confirmedInstallation == next && !InstallationInput.IsPending && !InstallationInput.HasError) return;
        var before = _installationGesture is null ? CaptureHistory() : null;
        _confirmedInstallation = next;
        InstallationInput.Load(next.Radians);
        Refresh(refreshLibraryEntries: false);
        if (before is not null) RecordHistory(before);
    }
    public void StepInstallation(int direction)
    {
        if (IsBusy || !DiscreteInstallation || OrientationChoices.Count == 0) return;
        double current = PreviewInstallation?.Radians ?? 0;
        var choices = OrientationChoices;
        var next = direction > 0 ? choices.FirstOrDefault(c => c.Installation.Radians > current) ?? choices[0]
            : choices.LastOrDefault(c => c.Installation.Radians < current) ?? choices[^1];
        ChooseOrientation(next);
    }
    internal bool PreserveInputs => _restoringHistory || IsBusy || _preserveInputs?.Invoke() == true;
    private bool CanUseHistory => !_restoringHistory && !IsBusy && !IsEditingName
        && ActiveInstallation?.IsPending != true
        && !_drafts.Values.SelectMany(d => d.Inputs.Values).Any(i => i.IsPending);
    public bool CanUndo => CanUseHistory && _undo.Count > 0;
    public bool CanRedo => CanUseHistory && _redo.Count > 0;

    private HistoryState CaptureHistory() => new(_type, InstallationInput?.Capture(), _confirmedInstallation, _drafts.ToDictionary(p => p.Key, p =>
        new DraftSnapshot(p.Value.CustomName, p.Value.Configuration, p.Value.Axis,
            new(p.Value.ManualAxisSelections), p.Value.Inputs.ToDictionary(i => i.Key, i => i.Value.Capture()))));

    private static bool SameState(HistoryState a, HistoryState b) => a.Type == b.Type && a.Installation == b.Installation
        && a.ConfirmedInstallation == b.ConfirmedInstallation
        && a.Drafts.Count == b.Drafts.Count && a.Drafts.All(p => b.Drafts.TryGetValue(p.Key, out var d)
            && p.Value.CustomName == d.CustomName && p.Value.Configuration == d.Configuration && p.Value.Axis == d.Axis
            && p.Value.ManualAxes.Count == d.ManualAxes.Count
            && p.Value.ManualAxes.All(x => d.ManualAxes.TryGetValue(x.Key, out var axis) && axis == x.Value)
            && p.Value.Inputs.Count == d.Inputs.Count
            && p.Value.Inputs.All(x => d.Inputs.TryGetValue(x.Key, out var input) && input == x.Value));

    private void RecordHistory(HistoryState before)
    {
        if (_restoringHistory || SameState(before, CaptureHistory())) return;
        Push(_undo, before); _redo.Clear(); RefreshHistoryAvailability();
    }

    private static void Push(List<HistoryState> stack, HistoryState state)
    {
        stack.Add(state);
        if (stack.Count > ProjectSession.HistoryLimit) stack.RemoveAt(0);
    }

    public bool Undo() { EndInstallationGesture(); return CanUndo && MoveHistory(_undo, _redo); }
    public bool Redo() { EndInstallationGesture(); return CanRedo && MoveHistory(_redo, _undo); }

    private bool MoveHistory(List<HistoryState> source, List<HistoryState> target)
    {
        var next = source[^1]; source.RemoveAt(source.Count - 1);
        Push(target, CaptureHistory());
        _restoringHistory = true;
        try
        {
            _drafts.Clear();
            foreach (var (type, snapshot) in next.Drafts)
            {
                var draft = new FormDraft { CustomName = snapshot.CustomName, Configuration = snapshot.Configuration, Axis = snapshot.Axis };
                foreach (var pair in snapshot.ManualAxes) draft.ManualAxisSelections.Add(pair.Key, pair.Value);
                _drafts.Add(type, draft);
                _type = type;
                EnsureInputs();
                // Inactive manual configurations also own confirmed input values.
                foreach (var (key, input) in snapshot.Inputs)
                {
                    if (!draft.Inputs.TryGetValue(key, out var field))
                    {
                        field = new(key, Presentation.Profile[QuantityOf(key)], InputChanged, key == "r", InputLabel(key), () => IsBusy);
                        field.BeforeCommittedValueChange += () => _beforeInputChange = CaptureHistory();
                        draft.Inputs.Add(key, field);
                    }
                    field.Restore(input);
                }
            }
            _type = next.Type; _choosing = _type is null;
            _confirmedInstallation = next.ConfirmedInstallation;
            if (next.Installation is { } installation) InstallationInput!.Restore(installation);
            _editingName = false; _pendingName = ""; _nameError = _saveError = _highlight = null;
            _beforeInputChange = null; _section = null; _axisValues = [];
            RefreshInputs();
            if (_type is not null) { NormalizeAxis(); Recalculate(null); }
            else { UpdateDraft(); Refresh(); }
            Notify(nameof(HighlightedParameter));
        }
        finally { _restoringHistory = false; RefreshHistoryAvailability(); }
        return true;
    }

    private void RefreshHistoryAvailability()
    {
        Notify(nameof(CanUndo)); Notify(nameof(CanRedo));
    }
}
