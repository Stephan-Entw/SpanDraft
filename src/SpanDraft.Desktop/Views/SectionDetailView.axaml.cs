using Avalonia.Controls;
using Avalonia.Interactivity;
using SpanDraft.Desktop.ViewModels;

namespace SpanDraft.Desktop.Views;

/// <summary>
/// The right pane of the section library and the project section editor: header, technical drawing, value table,
/// messages and the actions of the current context. It works on the shared <see cref="SectionLibraryViewModel"/>.
/// </summary>
public partial class SectionDetailView : UserControl
{
    public SectionDetailView()
    {
        InitializeComponent();
        LayoutUpdated += (_, _) => FitDrawing();
    }

    /// <summary>The drawing takes the height that header, values and storage leave free, so the pane does not scroll
    /// while there is room; below its minimum the pane scrolls instead of shrinking the technical drawing further.</summary>
    private void FitDrawing()
    {
        if (!Drawing.IsVisible || DetailScroll.Viewport.Height <= 0) return;
        double others = DetailBody.Bounds.Height - Drawing.Bounds.Height;
        if (Drawing.HeightAtFullWidth(Drawing.Bounds.Width) is not { } natural) return;
        // Never higher than the full width needs (values and storage follow directly), never below what the control can draw.
        double height = Math.Floor(Math.Max(182, Math.Min(natural, DetailScroll.Viewport.Height - others)));
        if (Math.Abs(Drawing.Height - height) >= 1) Drawing.Height = height;
    }

    private async void DetailStarClick(object? sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (DataContext is SectionLibraryViewModel { IsEditing: true } editing) { editing.ToggleDetailFavorite(); return; }
        if (DataContext is SectionLibraryViewModel { Selected: { } choice } model) await model.ToggleFavoriteAsync(choice);
    }

    private void CancelEditClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is SectionLibraryViewModel model) _ = model.TryLeaveEditAsync();
    }

    private void DetailMenuClick(object? sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (sender is Control control && DataContext is SectionLibraryViewModel { SelectedRow: { } row } model) SectionLibraryView.EntryMenu(model, row).ShowAt(control);
    }
}
