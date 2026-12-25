using System.Collections.Immutable;
using Avalonia;
using SpanDraft.Desktop.Resources;
using SpanDraft.Import;

namespace SpanDraft.Desktop.ViewModels;

/// <summary>
/// The corrections of the user: added elements, decisions about gaps, elements taken out of the selection at a place, and turning
/// or mirroring the drawing. Each completed one can be taken back in the order in which they were made and made again, and all of
/// them together lead back to the drawing as it was read. The choice of areas is a step in the same order, but no correction.
/// Selecting single elements, viewing and walking through the places are no steps. The history ends with the file.
/// </summary>
public sealed partial class CadImportWorkspaceViewModel
{
    /// <summary>
    /// The way back from a correction. Going it gives the way to the correction again in the same form, so that one step serves
    /// both directions.
    /// </summary>
    /// <param name="Additions">The added elements before the correction. The entries share the elements themselves.</param>
    /// <param name="Decisions">The decisions about gaps before the correction.</param>
    /// <param name="Poses">How the drawing spaces were shown before the correction.</param>
    /// <param name="Deselected">What the correction took out of the selection.</param>
    /// <param name="Selected">What it added to the selection.</param>
    /// <param name="IsReset">Whether it took back all corrections before it.</param>
    /// <param name="Turned">The drawing space that was turned or mirrored, if the correction was nothing else.</param>
    /// <param name="Choice">If areas were chosen: the ones before, and whether none of them stayed.</param>
    private sealed record Correction(ImmutableArray<RawEntity> Additions, ImmutableDictionary<(ImportEndpointId, ImportEndpointId), bool> Decisions,
        ImmutableDictionary<RawBlockId, CadDrawingPose> Poses, ImmutableHashSet<ImportEntityId> Deselected, ImmutableHashSet<ImportEntityId> Selected,
        bool IsReset, RawBlockId? Turned = null, (ImmutableArray<Point> Picks, bool StartsOver)? Choice = null);

    /// <summary>
    /// The state before the first change that the drawing on display does not contain yet. It ends when the drawing has been
    /// placed, or comes back if that is stopped or fails. A step back is such a change as well.
    /// </summary>
    /// <param name="Selection">Whether an element that corrections have selected or deselected since then was selected before.</param>
    private sealed record Unplaced(ImmutableArray<RawEntity> Additions, ImmutableDictionary<(ImportEndpointId, ImportEndpointId), bool> Decisions,
        ImmutableDictionary<RawBlockId, CadDrawingPose> Poses, ImmutableList<Correction> History, ImmutableList<Correction> Undone, ImmutableArray<Point> Picks,
        Dictionary<ImportEntityId, bool> Selection);

    private static readonly ImmutableDictionary<(ImportEndpointId, ImportEndpointId), bool> NoDecisions = ImmutableDictionary<(ImportEndpointId, ImportEndpointId), bool>.Empty;

    // In the order they were drawn. An identity is never used twice, so nothing kept for a removed element applies to another one.
    private ImmutableArray<RawEntity> additions = [];
    // What the user decided about single gaps, by the two ends they join. It holds while units and tolerances stay the same,
    // also when other elements are selected: a refused repair never comes back by itself.
    private ImmutableDictionary<(ImportEndpointId, ImportEndpointId), bool> gapDecisions = NoDecisions;
    private ImmutableList<Correction> history = [];
    // What was taken back, the last one at the end. A new correction ends it.
    private ImmutableList<Correction> undone = [];
    private Unplaced? unplaced;

    /// <summary>Takes back the last correction.</summary>
    public ActionCommand UndoEditCommand { get; private set; } = null!;
    /// <summary>Makes the correction taken back last again.</summary>
    public ActionCommand RedoEditCommand { get; private set; } = null!;
    /// <summary>Takes back all corrections in one step.</summary>
    public ActionCommand ResetEditsCommand { get; private set; } = null!;

    public bool CanUndoEdit => history.Any(Changes);
    public bool CanRedoEdit => undone.Any(Changes);
    public bool CanResetEdits => !additions.IsEmpty || !gapDecisions.IsEmpty || poses.Values.Any(pose => !pose.IsOriginal) || Dropped().Any();
    /// <summary>Whether there is a correction to name, to take back or to make again.</summary>
    public bool ShowsEdits => CanUndoEdit || CanRedoEdit || CanResetEdits;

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
            lines.AddRange(OrientationTexts());
            return lines.Count == 0 ? Strings.CadImportEditsNone : string.Join("\n", lines);
        }
    }

    private void CreateEditCommands()
    {
        UndoEditCommand = new ActionCommand(() => UndoEdit(), () => CanUndoEdit);
        RedoEditCommand = new ActionCommand(() => RedoEdit(), () => CanRedoEdit);
        ResetEditsCommand = new ActionCommand(() => Correct([], NoDecisions, select: Dropped(), reset: true), () => CanResetEdits);
    }

    private void NotifyEdits()
    {
        Notify(nameof(HasAdditions)); Notify(nameof(AdditionsText)); Notify(nameof(CanvasCaption));
        Notify(nameof(ShowsEdits)); Notify(nameof(EditsText)); Notify(nameof(CanUndoEdit)); Notify(nameof(CanRedoEdit)); Notify(nameof(CanResetEdits));
        UndoEditCommand.Refresh(); RedoEditCommand.Refresh(); ResetEditsCommand.Refresh();
    }

    /// <summary>
    /// Completes a correction: it is remembered as one step, applied, and the new state is examined. Returns false if it
    /// changes nothing.
    /// </summary>
    private bool Correct(ImmutableArray<RawEntity>? elements = null, ImmutableDictionary<(ImportEndpointId, ImportEndpointId), bool>? decisions = null,
        IEnumerable<ImportEntityId>? deselect = null, IEnumerable<ImportEntityId>? select = null, bool reset = false, ImmutableArray<Point>? choice = null)
    {
        var (next, decided) = (elements ?? additions, decisions ?? gapDecisions);
        var removed = additions.Where(entity => next.All(kept => kept.Id != entity.Id)).Select(entity => new ImportEntityId(entity.Id));
        var off = (deselect ?? []).Concat(removed).Where(IsSelected).ToImmutableHashSet();
        var on = (select ?? []).Where(id => !IsSelected(id)).ToImmutableHashSet();
        var shown = reset ? NoPoses : poses;
        if (Same(next, additions) && Same(decided, gapDecisions) && Same(shown, poses) && off.IsEmpty && on.IsEmpty) return false;
        var step = new Correction(additions, gapDecisions, poses, off, on, reset);
        if (choice is { } at) step = step with { Choice = (picks, !at.Any(picks.Contains)) };
        Change(history.Add(step), [], next, decided, shown, off, on, choice ?? picks);
        return true;
    }

    /// <summary>Takes back the last correction that still makes a difference. Returns whether there was one.</summary>
    private bool UndoEdit() => Go(back: true);

    /// <summary>Makes the correction taken back last again, if that still makes a difference. Returns whether there was one.</summary>
    private bool RedoEdit() => Go(back: false);

    private bool Go(bool back)
    {
        // The user may have restored the same state by hand, for example by selecting an element again.
        int index = (back ? history : undone).FindLastIndex(Changes);
        if (index < 0) return false;
        // Turning a drawing space out of sight would change it unnoticed.
        if ((back ? history : undone)[index].Turned is { } space && space != ActiveSpace)
            SelectedSpaceIndex = spaceItems.FindIndex(item => item.Id == space);
        var steps = back ? history : undone;
        var step = steps[index];
        steps = steps.GetRange(0, index);
        // The way in the other direction starts from the state as it is now.
        var opposite = new Correction(additions, gapDecisions, poses, step.Selected, step.Deselected, step.IsReset, step.Turned,
            step.Choice is { } made ? (picks, made.StartsOver) : null);
        var (past, future) = back ? (steps, undone.Add(opposite)) : (history.Add(opposite), steps);
        if (step.Turned is not null)
        {
            Change(past, future, additions, gapDecisions, step.Poses, [], [], picks);
            return true;
        }
        var before = PickedAreas;
        if (step.Choice is not null) following = false;
        Change(past, future, step.Additions, step.Decisions, step.Poses, step.Selected, step.Deselected, step.Choice?.Picks ?? picks);
        // A selection made by hand before was not prepared either.
        if (step.Choice is not null && !picks.IsEmpty) _ = PrepareChoice(before);
        return true;
    }

    private bool Changes(Correction correction) => correction.Turned is { } space ? !PoseOf(correction.Poses, space).ShowsAs(PoseOf(poses, space))
        : !Same(correction.Additions, additions) || !Same(correction.Decisions, gapDecisions) || !Same(correction.Poses, poses)
            || correction.Deselected.Any(id => !IsSelected(id)) || correction.Selected.Any(IsSelected);

    private void Change(ImmutableList<Correction> past, ImmutableList<Correction> future, ImmutableArray<RawEntity> next,
        ImmutableDictionary<(ImportEndpointId, ImportEndpointId), bool> decided, ImmutableDictionary<RawBlockId, CadDrawingPose> shown,
        ImmutableHashSet<ImportEntityId> deselect, ImmutableHashSet<ImportEntityId> select, ImmutableArray<Point> chosen)
    {
        bool turned = !Same(shown, poses);
        if (Same(next, additions) && Same(decided, gapDecisions) && !deselect.Any(IsSelected) && select.All(IsSelected))
        {
            // The drawing is only shown in another way. Nothing that was found in it changes, and what is being drawn goes on.
            (history, undone, poses) = (past, future, shown);
            NotifyEdits();
            if (turned) PosesChanged();
            return;
        }
        if (!Same(next, additions)) CancelSketch();
        unplaced ??= new(additions, gapDecisions, poses, history, undone, picks, []);
        picks = chosen;
        foreach (var id in deselect.Concat(select)) unplaced.Selection.TryAdd(id, selected.Contains(id));
        (history, undone, additions, gapDecisions, poses) = (past, future, next, decided, shown);
        // Decisions and the selection need no other drawing: such a change is complete at once.
        if (!PlacementPending) unplaced = null;
        // An element that is not in the drawing yet is selected as soon as it is. A removed one stays as it is on display until then.
        joining.ExceptWith(deselect);
        selected.ExceptWith(deselect.Where(Exists));
        selected.UnionWith(select.Where(id => Exists(id) && IsPlaced(id)));
        joining.UnionWith(select.Where(id => Exists(id) && !IsPlaced(id)));
        joining.RemoveWhere(id => !Exists(id));
        ForgetGaps();
        // The result does not contain the change yet: it is withdrawn at once, and the new state is examined completely.
        SelectionChanged();
        if (turned) PosesChanged();
    }

    private bool IsSelected(ImportEntityId id) => selected.Contains(id) || joining.Contains(id);
    private bool IsAddition(ImportEntityId id) => id.Entity.Value >= firstAddition;
    private bool Exists(ImportEntityId id) => !IsAddition(id) || additions.Any(entity => entity.Id == id.Entity);
    private bool IsPlaced(ImportEntityId id) => !IsAddition(id) || placedAdditions.Any(entity => entity.Id == id.Entity);

    private static bool Same(ImmutableArray<RawEntity> first, ImmutableArray<RawEntity> second) =>
        first.Select(entity => entity.Id).SequenceEqual(second.Select(entity => entity.Id));

    private static bool Same(ImmutableDictionary<(ImportEndpointId, ImportEndpointId), bool> first, ImmutableDictionary<(ImportEndpointId, ImportEndpointId), bool> second) =>
        ReferenceEquals(first, second) || first.Count == second.Count && first.All(gap => second.TryGetValue(gap.Key, out bool close) && close == gap.Value);

    // The elements of the file that corrections took out of the selection since the last reset and nobody selected again. They
    // belong to the areas chosen at that time.
    private IEnumerable<ImportEntityId> Dropped() => history.AsEnumerable().Reverse().TakeWhile(correction => correction is { IsReset: false, Choice: not { StartsOver: true } })
        .Where(correction => correction.Choice is null).SelectMany(correction => correction.Deselected).Where(id => !IsAddition(id) && !selected.Contains(id)).Distinct();

    // Decisions were made for gaps of a certain size. With another unit, scale or tolerance none of them is valid, not even as an earlier state.
    private void ForgetDecisions()
    {
        gapDecisions = NoDecisions;
        (history, undone) = (Without(history), Without(undone));
        if (unplaced is { } before) unplaced = before with { Decisions = NoDecisions, History = Without(before.History), Undone = Without(before.Undone) };
        ForgetGaps();
        NotifyEdits();

        static ImmutableList<Correction> Without(ImmutableList<Correction> steps) => [.. steps.Select(step => step with { Decisions = NoDecisions })];
    }

    // Without the selection they belonged to there is nothing to restore in it.
    private void ForgetSelectionChanges()
    {
        joining.Clear();
        picks = [];
        (history, undone) = (Without(history), Without(undone));
        if (unplaced is { } before) unplaced = before with { Picks = [], Selection = [], History = Without(before.History), Undone = Without(before.Undone) };

        static ImmutableList<Correction> Without(ImmutableList<Correction> steps) => [.. steps.Select(step => step with { Deselected = [], Selected = [], Choice = step.Choice is null ? null : ([], true) })];
    }

    // What the user selects or deselects by hand counts, also if a change made before it is taken back.
    private void SelectedByHand(IEnumerable<ImportEntityId> elements)
    {
        if (unplaced is null) return;
        foreach (var id in elements) unplaced.Selection.Remove(id);
    }

    // Placing the drawing was stopped or has failed: everything since the last drawing that could be placed is taken back.
    private void RevertUnplaced()
    {
        if (unplaced is not { } before) return;
        unplaced = null;
        bool turned = !Same(before.Poses, poses);
        (additions, gapDecisions, poses, history, undone) = (before.Additions, before.Decisions, before.Poses, before.History, before.Undone);
        joining.Clear();
        foreach (var (id, wasSelected) in before.Selection)
            if (wasSelected) selected.Add(id);
            else selected.Remove(id);
        picks = before.Picks;
        ForgetGaps();
        ForgetAreas();
        Notify(nameof(SelectedEntities));
        RefreshContext();
        ClearSelectionCommand.Refresh();
        NotifyEdits();
        if (turned) PosesChanged();
    }
}
