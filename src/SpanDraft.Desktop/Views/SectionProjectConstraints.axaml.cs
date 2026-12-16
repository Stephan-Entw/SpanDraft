using Avalonia.Controls;
using Avalonia.Interactivity;
using SpanDraft.Desktop.ViewModels;

namespace SpanDraft.Desktop.Views;

public partial class SectionProjectConstraints : UserControl
{
    public SectionProjectConstraints() => InitializeComponent();
    private void ChooseOrientation(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: InstallationChoice choice }) (DataContext as SectionDefinitionViewModel)?.ChooseOrientation(choice);
    }
}
