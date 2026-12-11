using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using SpanDraft.Desktop.State;

namespace SpanDraft.Desktop.Controls;

/// <summary>
/// The note tooltip of a hovered entity label. It reuses the annotation hit test, resolves the note by entity ID from
/// the committed document and exists only while <see cref="NoteToolTipAllowed"/> holds and exactly one entity label is
/// under the pointer. Only a pointer hover opens it; lifecycle boundaries, a new scene that no longer puts the entity
/// under the pointer, or Avalonia closing it on its own end it. It never takes part in pointer routing.
/// </summary>
public partial class BeamEditorSurface
{
    private Guid? _noteToolTipId;
    private EntityToolTipContent? _noteToolTip;
    // The pointer in top-level coordinates, so a moved drawing origin is taken into account on revalidation.
    private Point? _noteToolTipPointer;
    private bool _clearingNoteToolTip;

    /// <summary>The entity whose note tooltip is shown, for tests.</summary>
    internal Guid? NoteToolTipEntityId => _noteToolTipId;

    /// <summary>The tooltip content shown in the drawing, for tests.</summary>
    internal EntityToolTipContent? NoteToolTipContent => _noteToolTip;

    /// <summary>A neutral, idle editor with a scene, no probe, gesture, placement, flyout or selection open.</summary>
    private bool NoteToolTipAllowed => _editor is { IsEditorNeutral: true, IsBusy: false, IsResultProbeTool: false }
        && _scene is not null && _labelGesture is null && _gesture is null && _loadGesture is null
        && _distributedGesture is null && _releaseGesture is null && _placementClick is null
        && !SelectionPopup.IsOpen && !SupportPopup.IsOpen && !LoadPopup.IsOpen && !DistributedLoadPopup.IsOpen
        && !MomentReleasePopup.IsOpen && !SelfWeightPopup.IsOpen;

    private void ObserveNoteToolTip() => BeamPane.PropertyChanged += (_, e) =>
    {
        // Avalonia may close the tooltip itself; the next valid hover must be able to open it again.
        if (e.Property == ToolTip.IsOpenProperty && !ToolTip.GetIsOpen(BeamPane) && !_clearingNoteToolTip) ClearNoteToolTip();
    };

    /// <summary>Called for every pointer move before any other handling, so no early return keeps a stale tooltip.</summary>
    private void PointerMovedNoteToolTip(PointerEventArgs e, bool overOverlay)
    {
        if (overOverlay || !NoteToolTipAllowed || _topLevel is null) { ClearNoteToolTip(); return; }
        var point = e.GetPosition(BeamPane);
        if (SoleEntity(point) is not { } id || NoteOf(_editor!.Document, id) is not { } entity) { ClearNoteToolTip(); return; }
        _noteToolTipPointer = e.GetPosition(_topLevel);
        if (_noteToolTipId == id && _noteToolTip?.Shows(entity.Name, entity.Note) == true) return;
        _noteToolTipId = id;
        _noteToolTip = new EntityToolTipContent(entity.Name, entity.Note);
        ToolTip.SetTip(BeamPane, _noteToolTip);
        ToolTip.SetIsOpen(BeamPane, true);
    }

    /// <summary>
    /// Keeps a shown tooltip only while it is still allowed, its entity still has the same identifier and note, and
    /// the current scene still puts that entity alone under the last pointer position. Never opens a tooltip.
    /// </summary>
    private void RefreshNoteToolTip()
    {
        if (_noteToolTipId is not { } id) return;
        if (!NoteToolTipAllowed || NoteOf(_editor!.Document, id) is not { } entity || _noteToolTip?.Shows(entity.Name, entity.Note) != true
            || _noteToolTipPointer is not { } pointer || _topLevel?.TranslatePoint(pointer, BeamPane) is not { } point
            || SoleEntity(point) != id)
            ClearNoteToolTip();
    }

    private Guid? SoleEntity(Point point)
    {
        // Overlapping labels of different entities are ambiguous: no note rather than a possibly wrong one.
        var ids = _scene?.HitTestLabelEntities(point.X, point.Y);
        return ids is { Count: 1 } ? ids[0] : null;
    }

    private void ClearNoteToolTip()
    {
        if (_noteToolTipId is null && _noteToolTip is null && _noteToolTipPointer is null) return;
        _noteToolTipId = null;
        _noteToolTip = null;
        _noteToolTipPointer = null;
        _clearingNoteToolTip = true;
        try
        {
            ToolTip.SetIsOpen(BeamPane, false);
            ToolTip.SetTip(BeamPane, null);
        }
        finally { _clearingNoteToolTip = false; }
    }

    private static (string Name, string Note)? NoteOf(EditorDocument document, Guid id)
    {
        (string Name, string? Note)? found =
            document.Supports.FirstOrDefault(s => s.Id == id) is { } s ? (s.Name, s.Note)
            : document.Loads.FirstOrDefault(l => l.Id == id) is { } l ? (l.Name, l.Note)
            : document.DistributedLoads.FirstOrDefault(q => q.Id == id) is { } q ? (q.Name, q.Note)
            : document.MomentReleases.FirstOrDefault(r => r.Id == id) is { } r ? (r.Name, r.Note) : null;
        return found is { Note: { } note } entity ? (entity.Name, note) : null;
    }
}
