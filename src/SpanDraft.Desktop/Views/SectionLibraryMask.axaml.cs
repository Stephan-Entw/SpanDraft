using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using SpanDraft.Desktop.ViewModels;

namespace SpanDraft.Desktop.Views;

/// <summary>The input mask of a parametric library entry (E1, E3).</summary>
public partial class SectionLibraryMask : UserControl
{
    public SectionLibraryMask() => InitializeComponent();
    private SectionDefinitionViewModel? Editor => (DataContext as SectionLibraryViewModel)?.Editor;

    private void InputKeyDown(object? sender, KeyEventArgs e) => EditorInput.KeyDown(Editor, sender, e);
    private void ShapeSelectionChanged(object? sender, SelectionChangedEventArgs e) => EditorInput.ShapeSelectionChanged(Editor, sender);
    private void InputLostFocus(object? sender, RoutedEventArgs e) => EditorInput.LostFocus(Editor, sender);
    private void InputGotFocus(object? sender, RoutedEventArgs e) => EditorInput.GotFocus(Editor, sender);
}

/// <summary>Input behaviour shared by the mask, the manual panel and the name field of the detail pane: commit on Enter and blur, highlight the dimension in the sketch.</summary>
internal static class EditorInput
{
    public static void KeyDown(SectionDefinitionViewModel? editor, object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && e.KeyModifiers == KeyModifiers.None && sender is TextBox { DataContext: SectionDefinitionInput input })
        { e.Handled = true; editor?.CommitInput(input); }
    }

    public static void LostFocus(SectionDefinitionViewModel? editor, object? sender)
    {
        if (editor is null || editor.PreserveInputs || sender is not TextBox { DataContext: SectionDefinitionInput input }
            || !editor.IsActiveInput(input)) return;
        editor.CommitInput(input);
        editor.HighlightedParameter = null;
    }

    /// <summary>
    /// The binding has already offered the choice to the editor. A control that still shows another form was refused and goes
    /// back; the binding itself drops a notification raised while it is writing.
    /// </summary>
    public static void ShapeSelectionChanged(SectionDefinitionViewModel? editor, object? sender)
    {
        if (editor?.SelectedShape is { } active && sender is ComboBox { SelectedItem: { } shown } picker && !ReferenceEquals(shown, active))
            picker.SelectedItem = active;
    }

    public static void GotFocus(SectionDefinitionViewModel? editor, object? sender)
    {
        if (editor is not null && sender is TextBox { DataContext: SectionDefinitionInput input } && editor.IsActiveInput(input))
            editor.HighlightedParameter = input.Key;
    }

    /// <summary>Enter in the name field takes the name over; the edit stays open when that is refused. Escape belongs to the page.</summary>
    public static bool NameKeyDown(SectionDefinitionViewModel? editor, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return false;
        e.Handled = true;
        return editor?.CommitName() == true;
    }

    /// <summary>The focus left the name area (field, reset and apply together): the edit ends with the commit semantics of the editor.</summary>
    public static void NameLostFocus(SectionDefinitionViewModel? editor)
    {
        if (editor is null || editor.PreserveInputs || !editor.IsEditingName) return;
        editor.CommitName();
    }
}
