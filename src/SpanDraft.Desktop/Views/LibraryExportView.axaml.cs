using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using SpanDraft.Desktop.ViewModels;

namespace SpanDraft.Desktop.Views;

/// <summary>
/// The content of the export dialog: the entries of the library by groups. The list is one stop of the Tab key; in it the arrow
/// keys move, Space selects, and Left and Right close and open a group.
/// </summary>
public partial class LibraryExportView : UserControl
{
    public LibraryExportView()
    {
        InitializeComponent();
        ExportRows.AddHandler(KeyDownEvent, RowsKeyDown, RoutingStrategies.Tunnel);
        Controls.DialogList.ConfirmWithEnter(ExportRows);
        // A click on a line makes it the current one for the keyboard as well.
        ExportRows.AddHandler(Button.ClickEvent, (_, e) => { if ((e.Source as StyledElement)?.DataContext is LibraryExportRow row) ExportRows.SelectedItem = row; });
    }

    private LibraryExportModel? Model => DataContext as LibraryExportModel;

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Dispatcher.UIThread.Post(Start, DispatcherPriority.Loaded);
    }

    /// <summary>Shows the entry chosen on the page and starts in the search, once the dialog is laid out.</summary>
    private void Start()
    {
        if (TopLevel.GetTopLevel(this) is null) return;
        if (Model?.VisibleRows.FirstOrDefault(r => !r.IsGroup && r.IsMarked) is { } chosen) { ExportRows.SelectedItem = chosen; ExportRows.ScrollIntoView(chosen); }
        ExportSearch.Focus();
    }

    // Enter and Down go from the search to its first hit. Without a search Enter confirms the dialog as everywhere.
    private void SearchKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyModifiers != KeyModifiers.None || Model is not { } model) return;
        if (e.Key != Key.Down && !(e.Key == Key.Enter && model.IsSearching)) return;
        e.Handled = true;
        if ((model.IsSearching ? model.VisibleRows.FirstOrDefault(r => !r.IsGroup) : model.VisibleRows.FirstOrDefault()) is { } row) MoveTo(row);
    }

    private void RowsKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyModifiers != KeyModifiers.None || Model is not { } model || ExportRows.SelectedItem is not LibraryExportRow row) return;
        switch (e.Key)
        {
            case Key.Space: row.IsSelected = row.IsSelected != true; break;
            case Key.Right when row.IsGroup: model.SetExpanded(row, true); break;
            case Key.Left when row.IsGroup: model.SetExpanded(row, false); break;
            case Key.Left: MoveTo(row.Group!); break;
            default: return;
        }
        e.Handled = true;
    }

    private void ExpanderClick(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is LibraryExportRow group) Model?.SetExpanded(group, !group.IsExpanded);
    }

    private void MoveTo(LibraryExportRow row)
    {
        ExportRows.SelectedItem = row;
        ExportRows.ScrollIntoView(row);
        ExportRows.UpdateLayout();
        ((Control?)ExportRows.ContainerFromItem(row) ?? ExportRows).Focus(NavigationMethod.Directional);
    }
}
