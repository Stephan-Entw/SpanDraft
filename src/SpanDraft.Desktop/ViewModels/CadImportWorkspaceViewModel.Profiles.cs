using System.Collections.Immutable;
using Avalonia;
using SpanDraft.Desktop.Resources;
using SpanDraft.Import;

namespace SpanDraft.Desktop.ViewModels;

/// <summary>
/// Selecting a profile with one click on its material. It selects the elements on its contours, voids included, and prepares
/// them at once, because such a selection is complete. Single contours and elements can still be selected by their lines.
/// </summary>
public sealed partial class CadImportWorkspaceViewModel
{
    // Positions in the picked areas, in drawing coordinates. They find the areas again when the drawing got other elements.
    private ImmutableArray<Point> picks = [];
    private (CadProfileAreas? Areas, IReadOnlyList<CadProfileArea> Picked)? known;
    private CadProfileArea? _hoveredArea;

    private CadProfileAreas? Areas => CurrentSpace?.Areas;

    /// <summary>The picked areas, as long as exactly their elements are selected.</summary>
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
                if (picks.IsEmpty || Areas is not { } areas) return [];
                var picked = picks.Select(at => areas.At(at)?.Area).OfType<CadProfileArea>().DistinctBy(area => area.Id).ToArray();
                return picked.Length == picks.Length && selected.SetEquals(areas.Elements(picked)) ? picked : [];
            }
        }
    }

    // The selection or the tool is another one: what was found for the last one has to be asked for again.
    private void ForgetAreas()
    {
        known = null;
        HoveredArea = null;
    }

    /// <summary>The area that a click at the pointer would select.</summary>
    internal CadProfileArea? HoveredArea
    {
        get => _hoveredArea;
        private set { if (_hoveredArea?.Id != value?.Id || _hoveredArea is null != value is null) { _hoveredArea = value; Notify(); } }
    }

    /// <summary>The pointer has moved to a position of the drawing, or has left it.</summary>
    /// <param name="line">The line within reach of the pointer.</param>
    internal void HoverArea(Point? at, ImportEntityId? line) =>
        HoveredArea = at is { } point && Target(point, line) is { Changes: true, InVoid: var inVoid, Area: var area } && !(inVoid && IsShown(area))
            && PickedAreas.All(picked => picked.Id != area.Id) ? area : null;

    /// <summary>
    /// A click with the contour tool. It selects the profile there, adds a neighboring part of a profile that lines divide, or
    /// takes a picked one out again. Returns false if the click concerns the line itself or nothing.
    /// </summary>
    internal bool PickArea(Point at, ImportEntityId? line)
    {
        if (Target(at, line) is not { Changes: true, Area: var area, InVoid: var inVoid } || Areas is not { } areas) return false;
        var picked = PickedAreas;
        // A click into a void of the selected profile means nothing. Its contour is taken out by its line.
        if (inVoid && IsShown(area)) return true;
        if (picked.Any(other => other.Id == area.Id)) picked = [.. picked.Where(other => other.Id != area.Id)];
        else picked = areas.Adjoins(area, picked) ? [.. picked, area] : [area];
        Select(areas, picked);
        return true;
    }

    /// <summary>Selects the profile of a drawing that shows only one.</summary>
    private Task SelectOnlyProfile()
    {
        if (closed || session is null || selected.Count > 0 || Areas is not { } areas || areas.Only() is not { } only) return Task.CompletedTask;
        return Select(areas, [only]);
    }

    private Task Select(CadProfileAreas areas, IReadOnlyList<CadProfileArea> picked)
    {
        if (picked.Count == 0)
        {
            ClearSelection();
            return Task.CompletedTask;
        }
        var elements = areas.Elements(picked);
        // Another selection is a new start. What was corrected in the drawing stays.
        selected.Clear();
        ForgetSelectionChanges();
        selected.UnionWith(elements);
        outer = null;
        following = false;
        picks = [.. picked.Select(areas.Inside)];
        SelectionChanged();
        // Edges that go on beyond the part wait for the next one. A question about them would only be in the way.
        if (picked.Any(areas.IsPart) && !areas.AreComplete(picked))
        {
            StatusText = Strings.CadImportStatusPart;
            return Task.CompletedTask;
        }
        return PrepareAsync();
    }

    // What the pointer means. On a line it depends on the selection: without one, or beside picked areas, the line stands for the
    // profile it belongs to. On the contour of a selected profile it stands for this contour alone, so that single voids can be
    // taken out and added again. A selection made by hand is continued by hand. The parts of a divided profile are always areas.
    private (bool Changes, CadProfileArea Area, bool InVoid)? Target(Point at, ImportEntityId? line)
    {
        // While the note at a place is open, the elements are corrected one by one. Beside them, another profile can still be chosen.
        bool correcting = IsReviewOpen && IsElementMode && modeBeforeReview == CadImportTool.Contour && line is null;
        if (!IsContourMode && !correcting || Areas is not { } areas) return null;
        var hit = areas.At(at) ?? (line is { } curve && areas.Beside(curve, at) is { } beside ? (beside, false) : null);
        if (hit is not var (area, inVoid)) return null;
        if (correcting) return IsShown(area) ? null : (true, area, inVoid);
        bool byHand = selected.Count > 0 && PickedAreas.Count == 0;
        return (line is null || !byHand && (areas.IsPart(area) || !IsShown(area)), area, inVoid);
    }

    private bool IsShown(CadProfileArea area) => Areas!.Around(area).All(selected.Contains);
}
