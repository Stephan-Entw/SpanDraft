using System.Globalization;
using SpanDraft.Desktop.Resources;
using SpanDraft.Desktop.State;

namespace SpanDraft.Desktop.ViewModels;

public enum SegmentOperation { Remove, Duplicate }

/// <summary>
/// A segment change that elements of the beam stand in the way of. It stays open, following every change of the
/// model, until the user confirms or cancels it; transient, never part of the document.
/// </summary>
/// <param name="Elements">The names of the elements in the way, one per element.</param>
/// <param name="CanRemove">The removal can be confirmed; this deletes the elements of <paramref name="EntityIds"/> too.</param>
public sealed record SegmentRejection(Guid SegmentId, SegmentOperation Operation, string Title, string Message,
    IReadOnlyList<string> Elements, IReadOnlyList<Guid> EntityIds, bool CanRemove)
{
    public bool HasElements => Elements.Count > 0;
    public string ConfirmLabel => HasElements ? Strings.SegmentRemoveAll : Strings.SegmentRemove;
}

public sealed partial class EditorViewModel
{
    private SegmentRejection? _segmentRejection;

    public SegmentRejection? SegmentRejection => _segmentRejection;

    /// <summary>Removes a segment in one undo step, or opens the refusal below its row.</summary>
    internal void RemoveSegment(Guid id) => ChangeSegment(id, SegmentOperation.Remove, Document.RemoveSegment);

    /// <summary>Copies a segment behind itself in one undo step.</summary>
    internal void DuplicateSegment(Guid id) => ChangeSegment(id, SegmentOperation.Duplicate, Document.DuplicateSegment);

    /// <summary>Removes the segment of the open refusal together with the elements in the way, in one undo step.</summary>
    internal void ConfirmSegmentRemoval()
    {
        if (_segmentRejection is { CanRemove: true } pending)
            ChangeSegment(pending.SegmentId, SegmentOperation.Remove, Document.RemoveSegmentWithBlockers);
    }

    private void ChangeSegment(Guid id, SegmentOperation operation, Func<Guid, GeometryChange> change)
    {
        if (IsBusy) return;
        CancelEditorInteraction();
        ClearSegmentRejection();
        var result = change(id);
        if (result.Document is { } document) Commit(document);
        else SetSegmentRejection(Refusal(Document, id, operation, result));
    }

    /// <summary>Escape ends an open flyout or tool first, and only then the open refusal.</summary>
    internal void EscapeEditor()
    {
        bool interacting = IsSupportFlyoutVisible || IsLoadFlyoutVisible || IsDistributedLoadFlyoutVisible
            || IsMomentReleaseFlyoutVisible || IsSelfWeightFlyoutVisible || PlacementTool is not null || _springTool is not null
            || LoadTool is not null || IsDistributedLoadTool || IsMomentReleaseTool || IsResultProbeTool
            || DimensionLength.IsEditing;
        CancelEditorInteraction();
        if (!interacting) ClearSegmentRejection();
    }

    /// <summary>The model changed: the open refusal names what is still in the way.</summary>
    private void FollowSegmentRejection(EditorDocument document)
    {
        if (_segmentRejection is not { } pending) return;
        int index = document.Segments.ToList().FindIndex(s => s.Id == pending.SegmentId);
        bool remove = pending.Operation == SegmentOperation.Remove;
        if (index < 0 || remove && document.Segments.Count == 1) { ClearSegmentRejection(); return; }
        var result = remove ? document.RemoveSegment(pending.SegmentId) : document.DuplicateSegment(pending.SegmentId);
        if (!result.IsAccepted) SetSegmentRejection(Refusal(document, pending.SegmentId, pending.Operation, result));
        else if (!remove) ClearSegmentRejection();
        else SetSegmentRejection(new(pending.SegmentId, pending.Operation, Title(document, pending.SegmentId, pending.Operation),
            Strings.SegmentRemoveUnblocked, [], [], true));
    }

    private static string Title(EditorDocument document, Guid id, SegmentOperation operation) => string.Format(CultureInfo.CurrentCulture,
        operation == SegmentOperation.Remove ? Strings.SegmentRemoveTitle : Strings.SegmentDuplicateTitle,
        SegmentLabels.Title(document.Segments.ToList().FindIndex(s => s.Id == id) + 1));

    private static SegmentRejection? Refusal(EditorDocument document, Guid id, SegmentOperation operation, GeometryChange result)
    {
        bool remove = operation == SegmentOperation.Remove;
        if (result.Rejection != GeometryRejection.Conflicts)
            return result.Message is { } message ? new(id, operation, Title(document, id, operation), message, [], [], false) : null;
        // One line per element: a line load with both ends in the way is named once, without an end.
        var elements = result.Conflicts.GroupBy(c => c.EntityId)
            .Select(g => ConflictName(document, g.Count() == 1 ? g.First() : g.First() with { Role = null })).ToArray();
        string lead = !remove ? Strings.SegmentDuplicateBlocked
            : elements.Length == 1 ? Strings.SegmentRemoveBlockedOne : Strings.SegmentRemoveBlocked;
        return new(id, operation, Title(document, id, operation), lead, elements,
            result.Conflicts.Select(c => c.EntityId).Distinct().ToArray(), remove);
    }

    private static string ConflictName(EditorDocument document, GeometryConflict conflict)
    {
        string kind = document.Supports.Any(s => s.Id == conflict.EntityId) ? Strings.Support
            : document.MomentReleases.Any(r => r.Id == conflict.EntityId) ? Strings.MomentRelease
            : document.DistributedLoads.Any(l => l.Id == conflict.EntityId) ? Strings.DistributedLoad
            : document.Loads.OfType<EditorPointForce>().Any(l => l.Id == conflict.EntityId) ? Strings.PointForce
            : Strings.Moment;
        string role = conflict.Role switch
        {
            DistributedLoadEndpoint.Start => $" ({Strings.DistributedStartLabel})",
            DistributedLoadEndpoint.End => $" ({Strings.DistributedEndLabel})",
            _ => ""
        };
        return kind + " " + conflict.EntityName + role;
    }

    internal void ClearSegmentRejection() { if (_segmentRejection is not null) SetSegmentRejection(null); }

    private void SetSegmentRejection(SegmentRejection? rejection)
    {
        _segmentRejection = rejection;
        Notify(nameof(SegmentRejection));
        Notify(nameof(ConflictEntityIds));
    }
}
