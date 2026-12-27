using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using SpanDraft.Desktop.ViewModels;

namespace SpanDraft.Desktop.Views;

/// <summary>The content of the import dialog: every entry with its relation to the library and what happens to it.</summary>
public partial class LibraryImportView : UserControl
{
    public LibraryImportView()
    {
        InitializeComponent();
        ImportRows.AddHandler(KeyDownEvent, RowsKeyDown, RoutingStrategies.Tunnel);
    }

    // The list has only the lines in view, so by itself Tab would leave it after the last of them. Here it goes from decision to
    // decision through all lines; before the first and after the last one it leaves the list as usual.
    private void RowsKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Tab || e.KeyModifiers is not (KeyModifiers.None or KeyModifiers.Shift) || DataContext is not LibraryImportModel model
            || e.Source is not Control { DataContext: LibraryImportRow row } source) return;
        int step = e.KeyModifiers == KeyModifiers.Shift ? -1 : 1;
        var stops = Stops(row);
        int at = Array.FindIndex(stops, s => s == source || s.IsVisualAncestorOf(source));
        var next = at < 0 ? null : stops.ElementAtOrDefault(at + step);
        for (int i = Index(model, row) + step; next is null && i >= 0 && i < model.Rows.Count; i += step)
        {
            if (!model.Rows[i].HasChoices) continue;
            ImportRows.ScrollIntoView(i);
            ImportRows.UpdateLayout();
            var there = Stops(model.Rows[i]);
            next = step > 0 ? there.FirstOrDefault() : there.LastOrDefault();
        }
        if (next is null) return;
        e.Handled = true;
        next.Focus(NavigationMethod.Tab, e.KeyModifiers);
    }

    private static int Index(LibraryImportModel model, LibraryImportRow row)
    {
        for (int i = 0; i < model.Rows.Count; i++) if (ReferenceEquals(model.Rows[i], row)) return i;
        return -1;
    }

    /// <summary>The controls of a line: its decision and, while it is renamed, the new name.</summary>
    private Control[] Stops(LibraryImportRow row) => ImportRows.ContainerFromItem(row) is not { } line ? []
        : line.GetVisualDescendants().OfType<Control>().Where(c => c is ComboBox or TextBox && c.IsEffectivelyVisible).ToArray();
}
