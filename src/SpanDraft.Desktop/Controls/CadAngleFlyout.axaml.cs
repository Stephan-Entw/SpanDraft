using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using SpanDraft.Desktop.ViewModels;

namespace SpanDraft.Desktop.Controls;

/// <summary>Asks for the angle by which the CAD drawing is turned.</summary>
public sealed partial class CadAngleFlyout : UserControl
{
    public CadAngleFlyout() => InitializeComponent();

    /// <summary>The entry has ended, with or without a turn.</summary>
    internal event Action? Finished;

    internal void FocusAngle() { AngleInput.Focus(); AngleInput.SelectAll(); }

    private void Confirm(object? sender, RoutedEventArgs e) => Confirm();
    private void Cancel(object? sender, RoutedEventArgs e) => Finished?.Invoke();

    private void Confirm()
    {
        if ((DataContext as CadImportWorkspaceViewModel)?.ConfirmAngle() == true) Finished?.Invoke();
    }

    private void FlyoutKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape) Finished?.Invoke();
        // The buttons keep their own Enter.
        else if (e.Key == Key.Enter && e.Source is TextBox) Confirm();
        else return;
        e.Handled = true;
    }
}
