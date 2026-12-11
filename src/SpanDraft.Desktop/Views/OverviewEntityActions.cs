using Avalonia.Controls;
using Avalonia.Interactivity;
using SpanDraft.Desktop.State;
using SpanDraft.Desktop.ViewModels;

namespace SpanDraft.Desktop.Views;

/// <summary>Opens the editor for an entity clicked in a model or results panel table.</summary>
internal static class OverviewEntityActions
{
    public static void EntityNameClicked(object? dataContext, object? sender, RoutedEventArgs e)
    {
        if (dataContext is not EditorViewModel editor || editor.PreserveDrafts || sender is not Button button) return;
        Guid? id = button.DataContext switch
        {
            ProjectOverviewItem item => item.Id,
            ProjectOverviewReaction reaction => reaction.Id,
            ProjectOverviewReleaseResult result => result.Id,
            _ => null
        };
        if (id is not { } entityId) return;
        // Resolve by identity in the current document, never by the displayed name/type.
        Func<Guid, bool>? edit = editor.Document.Supports.Any(s => s.Id == entityId) ? editor.EditSupport
            : editor.Document.SelfWeight is { Enabled: true } weight && weight.Id == entityId ? editor.EditSelfWeight
            : editor.Document.Loads.Any(l => l.Id == entityId) ? editor.EditLoad
            : editor.Document.DistributedLoads.Any(l => l.Id == entityId) ? editor.EditDistributedLoad
            : editor.Document.MomentReleases.Any(r => r.Id == entityId) ? editor.EditMomentRelease : null;
        if (edit is null) return;
        bool alreadyEditing = editor.IsSupportFlyoutVisible && editor.SupportDraft?.OriginalId == entityId
            || editor.IsLoadFlyoutVisible && editor.LoadDraft?.OriginalId == entityId
            || editor.IsDistributedLoadFlyoutVisible && editor.DistributedLoadDraft?.OriginalId == entityId
            || editor.IsMomentReleaseFlyoutVisible && editor.MomentReleaseDraft?.OriginalId == entityId
            || editor.IsSelfWeightFlyoutVisible && editor.Document.SelfWeight?.Id == entityId;
        if (!alreadyEditing) editor.CancelEditorInteraction();
        edit(entityId);
        e.Handled = true;
    }
}
