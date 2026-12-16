using SpanDraft.Core.Beams;
using SpanDraft.Core.Sections;
using SpanDraft.Desktop.Libraries;
using SpanDraft.Desktop.State;
using SpanDraft.Desktop.Sections;

namespace SpanDraft.Desktop.ViewModels;

public sealed partial class SectionDefinitionViewModel
{
    private sealed record DraftSnapshot(string? CustomName, SectionInstallation? Installation, ManualAxisConfiguration Configuration,
        SectionAxisDesignation? Axis, Dictionary<ManualAxisConfiguration, SectionAxisDesignation?> ManualAxes,
        Dictionary<string, SectionDefinitionInput.Snapshot> Inputs);
    private sealed record HistoryState(SectionEditorType? Type, SectionDefinitionInput.Snapshot? Installation,
        SectionInstallation? ConfirmedInstallation,
        Dictionary<SectionEditorType, DraftSnapshot> Drafts, LibraryMeta Meta);

    /// <summary>The library-only part of the draft that is not a dimension: the group the entry is filed in and its favorite flag.</summary>
    internal sealed record LibraryMeta(SectionGroupTarget Group, bool IsFavorite);

    private LibraryMeta _meta = new(SectionGroupTarget.Shape, false), _metaBaseline = new(SectionGroupTarget.Shape, false);

    public SectionGroupTarget GroupTarget => _meta.Group;
    public bool IsFavorite => _meta.IsFavorite;
    /// <summary>The group instance the entry belonged to when the session started; a stale one is a conflict at save time.</summary>
    internal SectionLibraryGroup? OriginalGroup => (_metaBaseline.Group as SectionGroupTarget.Existing)?.Group;

    /// <summary>Sets the starting point of a library entry session; it is the reference of "unsaved changes" and not a history step.</summary>
    internal void BeginLibraryEntry(SectionGroupTarget group, bool isFavorite)
    {
        _meta = _metaBaseline = new(group, isFavorite);
        Notify(nameof(GroupTarget)); Notify(nameof(IsFavorite));
    }

    public bool SetGroupTarget(SectionGroupTarget group) => ChangeMeta(_meta with { Group = group });
    public bool SetFavorite(bool isFavorite) => ChangeMeta(_meta with { IsFavorite = isFavorite });

    private bool ChangeMeta(LibraryMeta next)
    {
        if (!IsManagement || IsBusy || next == _meta) return false;
        // Valid typed values become part of the draft first; unreadable ones stay typed and are untouched by the change.
        CommitPendingInput();
        var before = CaptureHistory();
        _meta = next;
        Notify(nameof(GroupTarget)); Notify(nameof(IsFavorite));
        RecordHistory(before);
        Refresh(refreshLibraryEntries: false);
        return true;
    }

    private HistoryState _baseline;

    /// <summary>Starts a new library entry with its form already chosen; the choice is the starting point, not a history step.</summary>
    internal void StartWithForm(SectionEditorType type)
    {
        SelectForm(type);
        _undo.Clear(); _redo.Clear();
        _baseline = CaptureHistory();
        RefreshHistoryAvailability();
    }

    // History contains interaction flags. Closing compares content, including text not committed yet.
    internal bool HasPendingChanges => FirstChange() is not null;

    /// <summary>Names the first difference to the starting point (for diagnostics); null when the draft equals the original.</summary>
    internal string? FirstChange()
    {
        if (_editingName && PendingName.Trim() != DisplayName) return "name";
        if (_meta != _metaBaseline) return "meta";
        if (_baseline.Type is not null && _type != _baseline.Type) return "form";
        if (_confirmedInstallation != _baseline.ConfirmedInstallation) return "installation";
        if (InstallationInput is { } angle && Changed(angle, _baseline.Installation)) return "angle";
        foreach (var (type, draft) in _drafts)
        {
            _baseline.Drafts.TryGetValue(type, out var before);
            if (draft.CustomName != before?.CustomName) return "customName";
            // A library entry has no bending axis: its selection is normalized by the editor and never a change of content.
            if (before is not null && ((!IsManagement && draft.Axis != before.Axis) || draft.Configuration != before.Configuration)) return "axis/configuration";
            foreach (var (key, input) in draft.Inputs)
                if (Changed(input, before?.Inputs.GetValueOrDefault(key))) return "input " + key;
        }
        return null;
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
        if (IsBusy || !HasDefinition || !ShowInstallationControls || InstallationInput is null) return;
        SectionInstallation next;
        if (DiscreteInstallation)
        {
            if (OrientationChoices.Count == 0) return;
            next = InstallationSelection.Nearest(OrientationChoices, degrees).Installation;
        }
        else next = SectionInstallation.FromRadians(degrees * Math.PI / 180);
        if (_confirmedInstallation == next && !InstallationInput.IsPending && !InstallationInput.HasError) return;
        var before = _installationGesture is null ? CaptureHistory() : null;
        LoadInstallation(next);
        Refresh(refreshLibraryEntries: false);
        if (before is not null) RecordHistory(before);
    }
    public void StepInstallation(int direction)
    {
        if (IsBusy || !DiscreteInstallation || OrientationChoices.Count == 0) return;
        double current = PreviewInstallation?.Radians ?? 0;
        ChooseOrientation(InstallationSelection.Step(OrientationChoices, current, direction));
    }
    internal bool PreserveInputs => _restoringHistory || IsBusy || _preserveInputs?.Invoke() == true;
    private bool CanUseHistory => !_restoringHistory && !IsBusy && !IsEditingName
        && ActiveInstallation?.IsPending != true
        // The library editor keeps typed text outside the history: undo and redo never discard or apply it.
        && (MultiInput || !_drafts.Values.SelectMany(d => d.Inputs.Values).Any(i => i.IsPending));
    public bool CanUndo => CanUseHistory && _undo.Count > 0;
    public bool CanRedo => CanUseHistory && _redo.Count > 0;

    private HistoryState CaptureHistory() => new(_type, InstallationInput?.Capture(), _confirmedInstallation, _drafts.ToDictionary(p => p.Key, p =>
        new DraftSnapshot(p.Value.CustomName, p.Value.Installation, p.Value.Configuration, p.Value.Axis,
            new(p.Value.ManualAxisSelections), p.Value.Inputs.ToDictionary(i => i.Key, i => i.Value.Capture()))), _meta);

    private static bool SameState(HistoryState a, HistoryState b) => a.Type == b.Type && a.Installation == b.Installation && a.Meta == b.Meta
        && a.ConfirmedInstallation == b.ConfirmedInstallation
        && a.Drafts.Count == b.Drafts.Count && a.Drafts.All(p => b.Drafts.TryGetValue(p.Key, out var d)
            && p.Value.CustomName == d.CustomName && p.Value.Installation == d.Installation && p.Value.Configuration == d.Configuration && p.Value.Axis == d.Axis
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
        CancelErrorReveal(); _pendingGeometryParameter = null;
        Push(target, CaptureHistory());
        _restoringHistory = true;
        // Typed, not yet confirmed text of the library editor survives every history step.
        var typed = MultiInput
            ? _drafts.SelectMany(d => d.Value.Inputs.Where(i => i.Value.IsPending).Select(i => (d.Key, i.Key, i.Value.PendingText))).ToList()
            : [];
        try
        {
            _meta = next.Meta;
            Notify(nameof(GroupTarget)); Notify(nameof(IsFavorite));
            _drafts.Clear();
            foreach (var (type, snapshot) in next.Drafts)
            {
                var draft = new FormDraft { CustomName = snapshot.CustomName, Installation = snapshot.Installation, Configuration = snapshot.Configuration, Axis = snapshot.Axis };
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
            foreach (var (type, key, text) in typed)
                if (_drafts.TryGetValue(type, out var restored) && restored.Inputs.TryGetValue(key, out var field)) field.RestorePendingText(text);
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
