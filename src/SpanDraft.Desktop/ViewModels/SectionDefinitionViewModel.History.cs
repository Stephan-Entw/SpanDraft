using SpanDraft.Core.Beams;
using SpanDraft.Core.Sections;
using SpanDraft.Desktop.Libraries;
using SpanDraft.Desktop.State;

namespace SpanDraft.Desktop.ViewModels;

public sealed partial class SectionDefinitionViewModel
{
    // AutomaticName and the two valid states are derived from the inputs and are not compared as content.
    private sealed record DraftSnapshot(ManualAxisConfiguration Configuration, SectionAxisDesignation? Axis,
        Dictionary<ManualAxisConfiguration, SectionAxisDesignation?> ManualAxes,
        Dictionary<string, SectionDefinitionInput.Snapshot> Inputs,
        string AutomaticName, ValidState? LastValid, ValidState? ConfirmedValid, ContourSectionDefinition? Contour, bool KeepsInstallation);
    private sealed record HistoryState(SectionEditorType? Type, string? CustomName,
        Dictionary<SectionEditorType, DraftSnapshot> Drafts, LibraryMeta Meta, StoredName? Stored)
    {
        /// <summary>Set on the step that loaded a template: undo and redo take this form's draft exactly from the snapshot.</summary>
        public SectionEditorType? Replaced { get; init; }
    }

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
        // The library's name check is attached after construction: a duplicate that opens with its source's name is a conflict now.
        Refresh(refreshLibraryEntries: false);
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
        if (_customName != _baseline.CustomName) return "customName";
        // Generating the name afresh is a change only where it gives another name.
        if (_customName is null && !ReferenceEquals(_stored, _baseline.Stored) && _type is { } shown
            && _baseline.Drafts.TryGetValue(shown, out var shownBefore) && shownBefore.AutomaticName != Current.AutomaticName) return "automaticName";
        foreach (var (type, draft) in _drafts)
        {
            _baseline.Drafts.TryGetValue(type, out var before);
            // A library entry has no bending axis: its selection is normalized by the editor and never a change of content.
            if (before is not null && ((!IsManagement && draft.Axis != before.Axis) || draft.Configuration != before.Configuration)) return "axis/configuration";
            if (!SameContour(draft.Contour, before?.Contour)) return "contour";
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
        return !input.TryParsePendingValue(out double value) || value != original?.ConfirmedValue;
    }

    private readonly List<HistoryState> _undo = [], _redo = [];
    private readonly Func<bool>? _preserveInputs;
    private bool _restoringHistory;
    private HistoryState? _beforeInputChange;
    internal bool PreserveInputs => _restoringHistory || IsBusy || _preserveInputs?.Invoke() == true;
    // Typed text is part of the history snapshots, so it never blocks undo; only the open name field keeps its own undo.
    private bool CanUseHistory => !_restoringHistory && !IsBusy && !IsEditingName;
    public bool CanUndo => CanUseHistory && _undo.Count > 0;
    public bool CanRedo => CanUseHistory && _redo.Count > 0;

    /// <param name="committing">Inputs about to be confirmed: the state before the edit, without their typed text.</param>
    private HistoryState CaptureHistory(IReadOnlyCollection<SectionDefinitionInput>? committing = null) => new(_type, _customName,
        _drafts.ToDictionary(p => p.Key, p => new DraftSnapshot(p.Value.Configuration, p.Value.Axis, new(p.Value.ManualAxisSelections),
            p.Value.Inputs.ToDictionary(i => i.Key, i => i.Value.Capture(committing?.Contains(i.Value) == true)),
            p.Value.AutomaticName,
            // The values being confirmed are not part of the sketch that undo returns to.
            committing is not null && p.Key == _type ? p.Value.ConfirmedValid : p.Value.LastValid, p.Value.ConfirmedValid, p.Value.Contour, p.Value.KeepsInstallation)), _meta, _stored);

    private static bool SameState(HistoryState a, HistoryState b) => a.Type == b.Type && a.CustomName == b.CustomName && a.Meta == b.Meta && ReferenceEquals(a.Stored, b.Stored)
        && a.Drafts.Count == b.Drafts.Count && a.Drafts.All(p => b.Drafts.TryGetValue(p.Key, out var d)
            && SameContour(p.Value.Contour, d.Contour) && p.Value.Configuration == d.Configuration && p.Value.Axis == d.Axis
            && p.Value.ManualAxes.Count == d.ManualAxes.Count
            && p.Value.ManualAxes.All(x => d.ManualAxes.TryGetValue(x.Key, out var axis) && axis == x.Value)
            && p.Value.Inputs.Count == d.Inputs.Count
            && p.Value.Inputs.All(x => d.Inputs.TryGetValue(x.Key, out var input) && input == x.Value));

    private static bool SameContour(ContourSectionDefinition? a, ContourSectionDefinition? b) =>
        a is null || b is null ? a == b : ProjectState.SectionContentEquals(a, b);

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

    public bool Undo() => CanUndo && MoveHistory(_undo, _redo);
    public bool Redo() => CanRedo && MoveHistory(_redo, _undo);

    private bool MoveHistory(List<HistoryState> source, List<HistoryState> target)
    {
        var next = source[^1]; source.RemoveAt(source.Count - 1);
        CancelErrorReveal(); _pendingGeometryParameter = null;
        // The counter step keeps the complete state that is left, including fields the target does not have.
        Push(target, CaptureHistory() with { Replaced = next.Replaced });
        _restoringHistory = true;
        // Typed, not yet confirmed text survives a step on the same field of the same form.
        var typed = _drafts.Where(d => d.Key != next.Replaced)
            .SelectMany(d => d.Value.Inputs.Where(i => i.Value.IsPending).Select(i => (d.Key, i.Key, i.Value.PendingText))).ToList();
        try
        {
            _meta = next.Meta;
            Notify(nameof(GroupTarget)); Notify(nameof(IsFavorite));
            _customName = next.CustomName; _stored = next.Stored;
            _drafts.Clear();
            foreach (var (type, snapshot) in next.Drafts)
            {
                var draft = new FormDraft
                {
                    Configuration = snapshot.Configuration, Axis = snapshot.Axis, AutomaticName = snapshot.AutomaticName,
                    LastValid = snapshot.LastValid, ConfirmedValid = snapshot.ConfirmedValid,
                    Contour = snapshot.Contour, KeepsInstallation = snapshot.KeepsInstallation
                };
                foreach (var pair in snapshot.ManualAxes) draft.ManualAxisSelections.Add(pair.Key, pair.Value);
                _drafts.Add(type, draft);
                _type = type;
                EnsureInputs();
                // Inactive manual configurations also own confirmed input values.
                foreach (var (key, input) in snapshot.Inputs)
                {
                    if (!draft.Inputs.TryGetValue(key, out var field)) draft.Inputs.Add(key, field = CreateInput(key));
                    field.Restore(input);
                }
            }
            _type = next.Type; _choosing = _type is null;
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
        RevealTypedInput();
        return true;
    }

    private void RefreshHistoryAvailability()
    {
        Notify(nameof(CanUndo)); Notify(nameof(CanRedo));
    }
}
