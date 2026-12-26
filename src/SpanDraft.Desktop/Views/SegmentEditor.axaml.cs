using Avalonia.Controls.Primitives;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using SpanDraft.Desktop.ViewModels;

namespace SpanDraft.Desktop.Views;

/// <summary>Edits one segment of the project draft.</summary>
public partial class SegmentEditor : UserControl
{
    private bool _draggingAngle;
    public SegmentEditor()
    {
        InitializeComponent();
        AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key == Key.Escape && AnglePanel.IsKeyboardFocusWithin && DataContext is SetupSegmentCard active)
            {
                active.CancelAngleEdit();
                OtherAngleButton.Focus();
                e.Handled = true;
                return;
            }
            if (DraftAngleSlider.IsKeyboardFocusWithin && DataContext is SetupSegmentCard { Expanded: true } card)
                StepAngle(card, e);
        }, RoutingStrategies.Tunnel);
        DraftAngleSlider.AddHandler(PointerPressedEvent, (_, _) => _draggingAngle = true, RoutingStrategies.Tunnel);
        DraftAngleSlider.AddHandler(PointerReleasedEvent, (_, _) => _draggingAngle = false, RoutingStrategies.Tunnel);
        DraftAngleSlider.PointerCaptureLost += (_, _) => _draggingAngle = false;
        // Leaving the angle panel confirms the angle, so Escape cannot discard it later.
        AnglePanel.PropertyChanged += (_, e) =>
        {
            if (e.Property == IsKeyboardFocusWithinProperty && !AnglePanel.IsKeyboardFocusWithin)
                (DataContext as SetupSegmentCard)?.KeepAngle();
        };
    }

    private static SetupSegmentCard? CardOf(object? sender) => (sender as Control)?.DataContext as SetupSegmentCard;
    private bool Busy => DataContext is not SetupSegmentCard { CanPick: true };

    private void RememberEditorOrigin(object? sender, RoutedEventArgs e)
    {
        if (sender is Button button && DataContext is SetupSegmentCard { Setup: { IsBusy: false } setup } &&
            this.FindAncestorOfType<ScrollViewer>() is { } scroll)
        {
            setup.ReturnField = button.Name;
            setup.ScrollOffset = scroll.Offset.Y;
        }
    }

    private static void StepAngle(SetupSegmentCard card, KeyEventArgs e)
    {
        // Without a restriction the page keys keep the larger steps of the slider.
        bool pages = card.DiscreteInstallation;
        int direction = e.Key is Key.Right or Key.Up || pages && e.Key == Key.PageUp ? 1 :
            e.Key is Key.Left or Key.Down || pages && e.Key == Key.PageDown ? -1 : 0;
        if (direction == 0) return;
        card.StepAngle(direction);
        e.Handled = true;
    }

    private void FinishAngle(object? sender, RoutedEventArgs e) => CardOf(sender)?.FinishAngleInput();

    private void AngleKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || CardOf(sender) is not { } card) return;
        card.FinishAngleInput();
        if (!card.HasAngleError) card.KeepAngle();
        e.Handled = true;
    }

    private void SliderMoved(object? sender, RangeBaseValueChangedEventArgs e)
    {
        if (sender is Slider slider && slider.DataContext is SetupSegmentCard { Expanded: true } card &&
            slider.IsEffectivelyVisible && slider.Bounds.Width > 0 && e.NewValue != card.Degrees &&
            (_draggingAngle || slider.IsKeyboardFocusWithin))
        {
            card.Slide(e.NewValue, _draggingAngle ? slider.Bounds.Width * (TopLevel.GetTopLevel(slider)?.RenderScaling ?? 1) : 0);
            slider.SetCurrentValue(RangeBase.ValueProperty, card.Degrees);
        }
    }

    private void OpenAngle(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: SetupSegmentCard { CanChooseAngle: true } card }) return;
        bool expand = !card.Expanded || card.HasAngleError;
        card.Select();
        card.Expanded = expand;
        if (!card.Expanded) return;
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            if (DataContext != card || !AngleInput.IsEffectivelyVisible) return;
            AngleInput.Focus();
            AngleInput.SelectAll();
            AnglePanel.BringIntoView();
        }, Avalonia.Threading.DispatcherPriority.Loaded);
    }

    private void OpenPicker(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: SetupSegmentCard card } button ||
            card.Setup is not { IsBusy: false } setup) return;
        setup.Activate(card.Id);
        new DefinitionPicker(button, setup, button.Name == "SectionCardButton").Open();
    }

    private void LengthGotFocus(object? sender, RoutedEventArgs e)
    { if (!Busy) CardOf(sender)?.LengthInput.Begin(); }

    private void LengthLostFocus(object? sender, RoutedEventArgs e) => CardOf(sender)?.LengthInput.LoseFocus();

    private void LengthKeyDown(object? sender, KeyEventArgs e)
    {
        if (Busy || CardOf(sender) is not { } card || e.KeyModifiers != KeyModifiers.None) return;
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            if (card.LengthInput.Confirm()) card.LengthInput.Begin();
        }
        else if (e.Key == Key.Escape && card.LengthInput.IsEditing)
        {
            e.Handled = true; card.LengthInput.Cancel();
            SectionCardButton.Focus(NavigationMethod.Tab);
        }
    }
}
