using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace SpanDraft.Desktop.Controls;

/// <summary>A list inside a dialog.</summary>
internal static class DialogList
{
    /// <summary>Lets Enter confirm the dialog from within the list as well, which would take the key for its own selection.</summary>
    internal static void ConfirmWithEnter(ListBox list) => list.AddHandler(InputElement.KeyDownEvent, (_, e) =>
    {
        if (e.Key != Key.Enter || e.KeyModifiers != KeyModifiers.None || TopLevel.GetTopLevel(list) is not { } window) return;
        e.Handled = true;
        window.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter, Source = window });
    }, RoutingStrategies.Tunnel);
}
