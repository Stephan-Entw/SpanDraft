using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using SpanDraft.Desktop.ViewModels;

namespace SpanDraft.Desktop.Views;

/// <summary>The single panel of a custom library entry (E4): no mask and no sketch, everything in the width of the detail pane.</summary>
public partial class SectionLibraryManualPanel : UserControl
{
    public SectionLibraryManualPanel() => InitializeComponent();
    private SectionDefinitionViewModel? Editor => (DataContext as SectionLibraryViewModel)?.Editor;

    private void InputKeyDown(object? sender, KeyEventArgs e) => EditorInput.KeyDown(Editor, sender, e);
    private void ShapeSelectionChanged(object? sender, SelectionChangedEventArgs e) => EditorInput.ShapeSelectionChanged(Editor, sender);
    private void InputLostFocus(object? sender, RoutedEventArgs e) => EditorInput.LostFocus(Editor, sender);
    private void NameKeyDown(object? sender, KeyEventArgs e) => EditorInput.NameKeyDown(Editor, e);
    private void NameLostFocus(object? sender, RoutedEventArgs e) => EditorInput.NameLostFocus(Editor);
    private void StarClick(object? sender, RoutedEventArgs e) => (DataContext as SectionLibraryViewModel)?.ToggleDetailFavorite();
}
