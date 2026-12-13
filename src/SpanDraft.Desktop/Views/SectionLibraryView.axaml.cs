using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using SpanDraft.Desktop.ViewModels;

namespace SpanDraft.Desktop.Views;

public partial class SectionLibraryView : UserControl
{
    private void SearchKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || e.KeyModifiers != KeyModifiers.None || SectionEntries.ItemCount == 0) return;
        e.Handled = true;
        SectionEntries.SelectedIndex = 0;
        SectionEntries.ScrollIntoView(0);
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            (SectionEntries.ContainerFromIndex(0) ?? SectionEntries).Focus(NavigationMethod.Tab));
    }

    private void EntriesDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (DataContext is not SectionLibraryViewModel model || e.Source is not Control source ||
            (source as ListBoxItem ?? source.FindAncestorOfType<ListBoxItem>()) is null) return;
        var command = model.IsSelection ? model.UseCommand : model.EditCommand;
        if (command.CanExecute(null)) command.Execute(null);
        e.Handled = true;
    }

    public SectionLibraryView()
    {
        InitializeComponent();
        Loaded += (_, _) => Search.Focus();
        KeyDown += (_, e) =>
        {
            if (e.Handled || DataContext is not SectionLibraryViewModel model) return;
            if (e.Key == Key.Escape) { e.Handled = true; model.BackCommand.Execute(null); }
            else if (e.Key == Key.Enter && e.Source is ListBoxItem) { e.Handled = true; (model.IsSelection ? model.UseCommand : model.EditCommand).Execute(null); }
        };
    }
}
