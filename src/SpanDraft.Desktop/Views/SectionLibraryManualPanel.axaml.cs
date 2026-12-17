using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using SpanDraft.Desktop.ViewModels;

namespace SpanDraft.Desktop.Views;

/// <summary>The content of a custom section (E4): no mask and no sketch, one column in the width of the detail pane under the shared header.</summary>
public partial class SectionLibraryManualPanel : UserControl
{
    public SectionLibraryManualPanel() => InitializeComponent();
    private SectionDefinitionViewModel? Editor => (DataContext as SectionLibraryViewModel)?.Editor;

    private void InputKeyDown(object? sender, KeyEventArgs e) => EditorInput.KeyDown(Editor, sender, e);
    private void ShapeSelectionChanged(object? sender, SelectionChangedEventArgs e) => EditorInput.ShapeSelectionChanged(Editor, sender);
    private void InputLostFocus(object? sender, RoutedEventArgs e) => EditorInput.LostFocus(Editor, sender);
}
