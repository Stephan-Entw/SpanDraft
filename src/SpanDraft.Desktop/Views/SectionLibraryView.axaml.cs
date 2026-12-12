using Avalonia.Controls;
using Avalonia.Input;
using SpanDraft.Desktop.ViewModels;

namespace SpanDraft.Desktop.Views;

public partial class SectionLibraryView : UserControl
{
    public SectionLibraryView()
    {
        InitializeComponent();
        Loaded += (_, _) => Search.Focus();
        KeyDown += (_, e) =>
        {
            if (e.Handled || DataContext is not SectionLibraryViewModel model) return;
            if (e.Key == Key.Escape) { e.Handled = true; model.BackCommand.Execute(null); }
            else if (e.Key == Key.Enter && e.Source is ListBoxItem) { e.Handled = true; model.EditCommand.Execute(null); }
        };
    }
}
