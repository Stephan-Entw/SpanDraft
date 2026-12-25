using System.Collections.Immutable;
using Avalonia;
using SpanDraft.Desktop.Resources;
using SpanDraft.Import;

namespace SpanDraft.Desktop.ViewModels;

/// <summary>
/// Choosing the material by its areas. A click fills an area that contours enclose, a profile or a void alike, and another click
/// empties it. The elements on the common contours are selected and prepared at once. Each choice is one step of the history.
/// </summary>
public sealed partial class CadImportWorkspaceViewModel
{
    // Positions in the chosen areas, in drawing coordinates. They find the areas again when the drawing got other elements.
    private ImmutableArray<Point> picks = [];
    private (CadProfileAreas? Areas, IReadOnlyList<CadProfileArea> Picked)? known;
    private CadProfileArea? _hoveredArea;
    // The area emptied last. It is offered again only after the pointer has left it, or the click would seem to have no effect.
    private int? emptied;
    private CadProfileArea? sectionArea;
    // The areas change and are calculated in the same moment. What the status said until then stays, or it would flicker.
    private bool choosing;

    private CadProfileAreas? Areas => CurrentSpace?.Areas;

    /// <summary>The areas that are material, as far as the selected elements form closed contours or were chosen by their areas.</summary>
    internal IReadOnlyList<CadProfileArea> PickedAreas
    {
        get
        {
            if (known is { } last && ReferenceEquals(last.Areas, Areas)) return last.Picked;
            var found = Find();
            known = (Areas, found);
            return found;

            IReadOnlyList<CadProfileArea> Find()
            {
                if (selected.Count == 0 || Areas is not { } areas) return [];
                var chosen = picks.Select(at => areas.At(at)?.Area).OfType<CadProfileArea>().DistinctBy(area => area.Id).ToArray();
                var elements = areas.Elements(chosen);
                if (chosen.Length == 0 || chosen.Length != picks.Length) elements = [];
                if (elements.Count > 0 && selected.SetEquals(elements)) return chosen;
                // Single elements were selected or deselected as well: what they enclose now counts.
                if (areas.Enclosed(selected) is { Count: > 0 } enclosed) return enclosed;
                return elements.Count > 0 && elements.Intersect(areas.Bordering(chosen)).All(selected.Contains) ? chosen : [];
            }
        }
    }

    /// <summary>What the drawing shows as material: the calculated section itself, or before that the areas that are chosen.</summary>
    internal IReadOnlyList<CadProfileArea> Material => verified is not null && sectionArea is { } section ? [section] : PickedAreas;

    // The contours of a finished section as they are drawn. The preparation has found their elements and their order.
    private CadProfileArea? DrawnSection(CadContourCandidateResult found)
    {
        var strokes = (geometry?.Strokes ?? []).ToLookup(stroke => stroke.Curve);
        var contours = found.Chains.Select(chain => chain.Steps.Where(step => step.Curve is not null)
            .SelectMany(step => strokes[step.Curve!.Value].Take(1).SelectMany(stroke => step.Reversed ? stroke.Points.Reverse() : stroke.Points)).ToArray()).ToArray();
        if (contours.Length == 0 || contours.Any(contour => contour.Length < 3)) return null;
        var outline = contours.MaxBy(contour => contour.Max(point => point.X) - contour.Min(point => point.X))!;
        return new(-1, outline, [.. contours.Where(contour => contour != outline)], false);
    }

    // The selection or the tool is another one: what was found for the last one has to be asked for again.
    private void ForgetAreas()
    {
        known = null;
        HoveredArea = null;
    }

    /// <summary>The area that a click at the pointer would fill.</summary>
    internal CadProfileArea? HoveredArea
    {
        get => _hoveredArea;
        private set { if (_hoveredArea?.Id != value?.Id || _hoveredArea is null != value is null) { _hoveredArea = value; Notify(); } }
    }

    /// <summary>The pointer has moved to a position of the drawing, or has left it.</summary>
    /// <param name="line">The line within reach of the pointer.</param>
    internal void HoverArea(Point? at, ImportEntityId? line)
    {
        var area = at is { } point ? Target(point, line) : null;
        if (area?.Id != emptied) emptied = null;
        HoveredArea = area is null || area.Id == emptied || PickedAreas.Any(picked => picked.Id == area.Id) ? null : area;
    }

    /// <summary>
    /// A click with the area tool. It fills the area there or empties it again. An area that adjoins the chosen ones is added,
    /// any other one replaces them, because a section is one piece. Returns false if the click concerns the line or nothing.
    /// </summary>
    internal bool PickArea(Point at, ImportEntityId? line)
    {
        if (Target(at, line) is not { } area || Areas is not { } areas) return false;
        var picked = PickedAreas;
        bool isFilled = picked.Any(other => other.Id == area.Id);
        CadProfileArea[] next = isFilled ? [.. picked.Where(other => other.Id != area.Id)] : areas.Adjoins(area, picked) ? [.. picked, area] : [area];
        Choose(ElementsFor(areas, picked, next), [.. next.Select(areas.Inside)]);
        emptied = isFilled ? area.Id : null;
        return true;
    }

    // What was selected or deselected by its lines stays as it is, except where a contour comes or goes.
    private ImmutableHashSet<ImportEntityId> ElementsFor(CadProfileAreas areas, IReadOnlyList<CadProfileArea> before, CadProfileArea[] next)
    {
        var (old, elements) = (areas.Elements(before), areas.Elements(next));
        if (selected.SetEquals(old) || !next.Any(area => before.Any(other => other.Id == area.Id))) return elements;
        var bordering = areas.Bordering(before);
        return selected.ToImmutableHashSet().Except(bordering.Except(areas.Bordering(next))).Union(elements.Except(bordering).Except(old));
    }

    private void Choose(ImmutableHashSet<ImportEntityId> elements, ImmutableArray<Point> at)
    {
        var before = PickedAreas;
        bool wasPrepared = IsPrepared;
        following = false;
        choosing = true;
        Correct(deselect: selected.Concat(joining).Except(elements).ToArray(), select: elements, choice: at, wasPrepared: wasPrepared);
        _ = PrepareChoice(before);
    }

    // The selection as it is has been calculated, or waits for it.
    private bool IsPrepared => following || queued;

    // Positions in the areas that are material, also if their elements were selected by a drag.
    private IEnumerable<Point> Chosen() => !picks.IsEmpty ? picks : Areas is { } areas ? PickedAreas.Select(areas.Inside) : [];

    /// <summary>Selects the profile of a drawing that shows only one. The history starts with it.</summary>
    private Task SelectOnlyProfile()
    {
        if (closed || session is null || selected.Count > 0 || Areas is not { } areas || areas.Only() is not { } only) return Task.CompletedTask;
        selected.UnionWith(areas.Elements([only]));
        picks = [areas.Inside(only)];
        SelectionChanged();
        return PrepareChoice([]);
    }

    /// <summary>Chosen areas are complete, so they are prepared without a request.</summary>
    /// <param name="before">The areas chosen before. As long as one of them stays, so does the view.</param>
    /// <param name="again">Whether this selection was calculated before, also if it encloses nothing.</param>
    private Task PrepareChoice(IReadOnlyList<CadProfileArea> before, bool again = false)
    {
        choosing = false;
        if (selected.Count > 0 && again || PickedAreas.Count > 0 && Unfinished is null)
            return PrepareAsync(keepView: PickedAreas.Any(area => before.Any(other => other.Id == area.Id)), quietly: true);
        SetCorrections([]);
        ShowHoles();
        ShowStatus();
        return Task.CompletedTask;
    }

    /// <summary>What the chosen areas still lack to be a section. It is no error, because the next click can complete them.</summary>
    private string? Unfinished => PickedAreas is not { Count: > 0 } picked || Areas is not { } areas ? null
        : !areas.AreConnected(picked) ? Strings.CadImportStatusApart
        // Edges that go on beyond the part wait for the next one. A question about them would only be in the way.
        : picked.Any(areas.IsPart) && !areas.AreComplete(picked) ? Strings.CadImportStatusPart : null;

    // Elements selected one by one or by a drag need no request either, as soon as they enclose something.
    private void PrepareIfClosed()
    {
        if (!following && PickedAreas.Count > 0 && Unfinished is null) _ = PrepareAsync();
    }

    // An element drawn beside a complete choice closes another area, which waits for its own click.
    private bool CompletesChoice => picks.IsEmpty || Areas is not { } areas || PickedAreas is not { Count: > 0 } picked
        || picked.Any(area => area.IsOpen) || !areas.AreComplete(picked);

    // The area a click means. Where the program finds no area, and in a selection that forms none, the click concerns the line.
    private CadProfileArea? Target(Point at, ImportEntityId? line)
    {
        // While the note at a place is open, the elements are corrected one by one. Beside them, other areas can still be chosen.
        bool correcting = IsReviewOpen && IsElementMode && modeBeforeReview == CadImportTool.Contour && line is null;
        if (!IsContourMode && !correcting || Areas is not { } areas) return null;
        var picked = PickedAreas;
        if (line is { } curve && (areas.IsOpenChain(curve) || selected.Count > 0 && picked.Count == 0)) return null;
        if (areas.Meant(at, line) is not { } area) return null;
        // What is being corrected stays.
        return correcting && (picked.Any(other => other.Id == area.Id) || picked.Count == 0 && areas.Around(area).All(selected.Contains)) ? null : area;
    }
}
