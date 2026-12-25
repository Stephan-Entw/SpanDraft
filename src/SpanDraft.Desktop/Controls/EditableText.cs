using Avalonia.Controls;
using Avalonia.VisualTree;

namespace SpanDraft.Desktop.Controls;

/// <summary>An input with the focus takes back its own entries, so the undo of a window has to know about it.</summary>
internal static class EditableText
{
    internal static TextBox? FocusedIn(TopLevel window)
    {
        var focused = window.FocusManager?.GetFocusedElement();
        var textBox = focused as TextBox ?? (focused as Control)?.FindAncestorOfType<TextBox>();
        return textBox is { IsReadOnly: false } ? textBox : null;
    }
}
