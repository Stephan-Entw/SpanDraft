using System.Collections.Immutable;
using SpanDraft.Desktop.Resources;
using SpanDraft.Import;

namespace SpanDraft.Desktop.ViewModels;

/// <summary>
/// The corrections of the user: added elements, decisions about gaps, and elements taken out of the selection at a place. Each
/// completed one can be taken back in the order in which they were made, and all of them together lead back to the drawing as
/// it was read. Selecting, viewing and walking through the places is no correction. The history ends with the file.
/// </summary>
public sealed partial class CadImportWorkspaceViewModel
{
    /// <param name="Additions">The added elements before the correction. The entries share the elements themselves.</param>
    /// <param name="Decisions">The decisions about gaps before the correction.</param>
    /// <param name="Deselected">What the correction took out of the selection.</param>
    /// <param name="Selected">What it added to the selection.</param>
    /// <param name="Outer">The outer contour before the correction.</param>
    /// <param name="IsReset">Whether it took back all corrections before it.</param>
    private sealed record Correction(ImmutableArray<RawEntity> Additions, ImmutableDictionary<(ImportEndpointId, ImportEndpointId), bool> Decisions,
        ImmutableHashSet<ImportEntityId> Deselected, ImmutableHashSet<ImportEntityId> Selected, ImportEntityId? Outer, bool IsReset);

    private static readonly ImmutableDictionary<(ImportEndpointId, ImportEndpointId), bool> NoDecisions = ImmutableDictionary<(ImportEndpointId, ImportEndpointId), bool>.Empty;

    // In the order they were drawn. An identity is never used twice, so nothing kept for a removed element applies to another one.
    private ImmutableArray<RawEntity> additions = [];
    // What the user decided about single gaps, by the two ends they join. It holds while units and tolerances stay the same,
    // also when other elements are selected: a refused repair never comes back by itself.
    private ImmutableDictionary<(ImportEndpointId, ImportEndpointId), bool> gapDecisions = NoDecisions;
    private readonly List<Correction> history = [];

    /// <summary>Takes back the last correction.</summary>
    public ActionCommand UndoEditCommand { get; private set; } = null!;
    /// <summary>Takes back all corrections in one step.</summary>
    public ActionCommand ResetEditsCommand { get; private set; } = null!;

    public bool CanUndoEdit => history.Any(Changes);
    public bool CanResetEdits => !additions.IsEmpty || !gapDecisions.IsEmpty || Dropped().Any();
    /// <summary>Whether there is a correction to name or to take back.</summary>
    public bool ShowsEdits => CanUndoEdit || CanResetEdits;

    /// <summary>What the user has changed, one kind in each line.</summary>
    public string EditsText
    {
        get
        {
            var lines = new List<string>();
            if (HasAdditions) lines.Add(AdditionsText);
            if (gapDecisions.Count(gap => gap.Value) is > 0 and var merged) lines.Add(Format(Strings.CadImportEditsMerged, merged));
            if (gapDecisions.Count(gap => !gap.Value) is > 0 and var refused) lines.Add(Format(Strings.CadImportEditsRefused, refused));
            if (Dropped().Count() is > 0 and var dropped) lines.Add(Format(Strings.CadImportEditsDeselected, dropped));
            return lines.Count == 0 ? Strings.CadImportEditsNone : string.Join("\n", lines);
        }
    }

    private void CreateEditCommands()
    {
        UndoEditCommand = new ActionCommand(() => UndoEdit(), () => CanUndoEdit);
        ResetEditsCommand = new ActionCommand(() => Correct([], NoDecisions, select: Dropped(), reset: true), () => CanResetEdits);
    }

    private void NotifyEdits()
    {
        Notify(nameof(HasAdditions)); Notify(nameof(AdditionsText)); Notify(nameof(CanvasCaption));
        Notify(nameof(ShowsEdits)); Notify(nameof(EditsText)); Notify(nameof(CanUndoEdit)); Notify(nameof(CanResetEdits));
        UndoEditCommand.Refresh(); ResetEditsCommand.Refresh();
    }

    /// <summary>
    /// Completes a correction: it is remembered as one step, applied, and the new state is examined. Returns false if it
    /// changes nothing.
    /// </summary>
    private bool Correct(ImmutableArray<RawEntity>? elements = null, ImmutableDictionary<(ImportEndpointId, ImportEndpointId), bool>? decisions = null,
        IEnumerable<ImportEntityId>? deselect = null, IEnumerable<ImportEntityId>? select = null, bool reset = false)
    {
        var (next, decided) = (elements ?? additions, decisions ?? gapDecisions);
        var removed = additions.Where(entity => next.All(kept => kept.Id != entity.Id)).Select(entity => new ImportEntityId(entity.Id));
        var off = (deselect ?? []).Concat(removed).Where(IsSelected).ToImmutableHashSet();
        var on = (select ?? []).Where(id => !IsSelected(id)).ToImmutableHashSet();
        if (Same(next, additions) && Same(decided, gapDecisions) && off.IsEmpty && on.IsEmpty) return false;
        history.Add(new(additions, gapDecisions, off, on, outer, reset));
        Change(next, decided, off, on, outer);
        return true;
    }

    /// <summary>Takes back the last correction that still makes a difference. Returns whether there was one.</summary>
    private bool UndoEdit()
    {
        while (history.Count > 0)
        {
            var last = history[^1];
            history.RemoveAt(history.Count - 1);
            // The user may have restored the same state by hand, for example by selecting an element again.
            if (!Changes(last)) continue;
            Change(last.Additions, last.Decisions, last.Selected, last.Deselected, last.Outer);
            return true;
        }
        return false;
    }

    private bool Changes(Correction correction) => !Same(correction.Additions, additions) || !Same(correction.Decisions, gapDecisions)
        || correction.Deselected.Any(id => !IsSelected(id)) || correction.Selected.Any(IsSelected);

    private void Change(ImmutableArray<RawEntity> next, ImmutableDictionary<(ImportEndpointId, ImportEndpointId), bool> decided,
        IReadOnlySet<ImportEntityId> deselect, IReadOnlySet<ImportEntityId> select, ImportEntityId? boundary)
    {
        if (!Same(next, additions)) CancelSketch();
        additions = next;
        gapDecisions = decided;
        // An element that is not in the drawing yet is selected as soon as it is. A removed one stays as it is on display until then.
        joining.ExceptWith(deselect);
        selected.ExceptWith(deselect.Where(Exists));
        selected.UnionWith(select.Where(id => Exists(id) && IsPlaced(id)));
        joining.UnionWith(select.Where(id => Exists(id) && !IsPlaced(id)));
        joining.RemoveWhere(id => !Exists(id));
        outer ??= boundary;
        KeepOuterSelected();
        ForgetGaps();
        // The result does not contain the change yet: it is withdrawn at once, and the new state is examined completely.
        SelectionChanged();
    }

    private bool IsSelected(ImportEntityId id) => selected.Contains(id) || joining.Contains(id);
    private bool IsAddition(ImportEntityId id) => id.Entity.Value >= firstAddition;
    private bool Exists(ImportEntityId id) => !IsAddition(id) || additions.Any(entity => entity.Id == id.Entity);
    private bool IsPlaced(ImportEntityId id) => !IsAddition(id) || placedAdditions.Any(entity => entity.Id == id.Entity);

    private static bool Same(ImmutableArray<RawEntity> first, ImmutableArray<RawEntity> second) =>
        first.Select(entity => entity.Id).SequenceEqual(second.Select(entity => entity.Id));

    private static bool Same(ImmutableDictionary<(ImportEndpointId, ImportEndpointId), bool> first, ImmutableDictionary<(ImportEndpointId, ImportEndpointId), bool> second) =>
        ReferenceEquals(first, second) || first.Count == second.Count && first.All(gap => second.TryGetValue(gap.Key, out bool close) && close == gap.Value);

    // The elements of the file that corrections took out of the selection since the last reset and nobody selected again.
    private IEnumerable<ImportEntityId> Dropped() => history.AsEnumerable().Reverse().TakeWhile(correction => !correction.IsReset)
        .SelectMany(correction => correction.Deselected).Where(id => !IsAddition(id) && !selected.Contains(id)).Distinct();

    // Decisions were made for gaps of a certain size. With another unit, scale or tolerance none of them is valid, not even as an earlier state.
    private void ForgetDecisions()
    {
        gapDecisions = NoDecisions;
        for (int i = 0; i < history.Count; i++) history[i] = history[i] with { Decisions = NoDecisions };
        ForgetGaps();
        NotifyEdits();
    }

    // Without the selection they belonged to there is nothing to restore in it.
    private void ForgetSelectionChanges()
    {
        joining.Clear();
        for (int i = 0; i < history.Count; i++) history[i] = history[i] with { Deselected = [], Selected = [] };
    }

    // The changes that could not be placed are taken back, so that the list agrees with the drawing on display.
    private void RevertAdditions()
    {
        if (history.Any(correction => Same(correction.Additions, placedAdditions)))
            while (!Same(additions, placedAdditions))
            {
                var last = history[^1];
                history.RemoveAt(history.Count - 1);
                (additions, gapDecisions) = (last.Additions, last.Decisions);
                selected.UnionWith(last.Deselected.Where(IsPlaced));
            }
        additions = placedAdditions;
        joining.Clear();
        ForgetGaps();
        NotifyEdits();
    }
}
