using Avalonia;
using Avalonia.Controls;
using SpanDraft.Desktop.State;

namespace SpanDraft.Desktop.Controls;

/// <summary>
/// The note tooltip of a hovered entity label. It reuses the annotation hit test, resolves the note by entity ID from
/// the committed document and is shown only while the editor is neutral and exactly one entity label is under the
/// pointer. It never takes part in pointer routing.
/// </summary>
public partial class BeamEditorSurface
{
    private Guid? _noteToolTipId;
    private string? _noteToolTipText;

    /// <summary>The entity whose note tooltip is shown, for tests.</summary>
    internal Guid? NoteToolTipEntityId => _noteToolTipId;

    private void HoverNoteToolTip(Point point)
    {
        if (_editor is not { IsEditorNeutral: true, IsResultProbeTool: false } editor || _scene is null) { ClearNoteToolTip(); return; }
        var labels = _scene.HitTestLabels(point.X, point.Y);
        // Overlapping labels of different entities are ambiguous: no note rather than a possibly wrong one.
        var ids = labels.SelectMany(l => l.EntityIds).Distinct().ToArray();
        if (ids.Length != 1 || NoteOf(editor.Document, ids[0]) is not { } entity) { ClearNoteToolTip(); return; }
        string text = entity.Name + "\n" + entity.Note;
        if (_noteToolTipId == ids[0] && _noteToolTipText == text) return;
        _noteToolTipId = ids[0];
        _noteToolTipText = text;
        ToolTip.SetTip(BeamPane, text);
        ToolTip.SetIsOpen(BeamPane, true);
    }

    /// <summary>Keeps a shown tooltip only while its entity still has the same note and the editor stays neutral.</summary>
    private void RefreshNoteToolTip()
    {
        if (_noteToolTipId is not { } id) return;
        if (_editor is not { IsEditorNeutral: true, IsResultProbeTool: false } editor || NoteOf(editor.Document, id) is not { } entity
            || entity.Name + "\n" + entity.Note != _noteToolTipText) ClearNoteToolTip();
    }

    private void ClearNoteToolTip()
    {
        if (_noteToolTipId is null) return;
        _noteToolTipId = null;
        _noteToolTipText = null;
        ToolTip.SetIsOpen(BeamPane, false);
        ToolTip.SetTip(BeamPane, null);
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
