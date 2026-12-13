using Avalonia.Automation;
using Avalonia;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using SpanDraft.Core.Beams;
using SpanDraft.Core.Units;
using SpanDraft.Desktop.Controls;
using SpanDraft.Desktop.Presentation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using SpanDraft.Desktop.Resources;
using SpanDraft.Desktop.ViewModels;

namespace SpanDraft.Desktop.Views;

/// <summary>The segment cards of the project setup: one per segment, with the length, section, material and a menu.</summary>
public partial class SegmentCardsView : UserControl
{
    private bool _draggingAngle;
    public SegmentCardsView()
    {
        InitializeComponent();
        AddHandler(PointerPressedEvent, (_, e) =>
        {
            _draggingAngle = e.Source is Visual visual &&
                visual.GetSelfAndVisualAncestors().OfType<Slider>().Any(s => s.Name == "DraftAngleSlider");
        }, RoutingStrategies.Tunnel);
        AddHandler(PointerReleasedEvent, (_, _) => _draggingAngle = false, RoutingStrategies.Tunnel);
        AddHandler(PointerCaptureLostEvent, (_, _) => _draggingAngle = false, RoutingStrategies.Tunnel);
    }

    private static SetupSegmentCard? CardOf(object? sender) => (sender as Control)?.DataContext as SetupSegmentCard;
    private bool Busy => DataContext is ProjectSetupViewModel { IsBusy: true };

    private void RememberEditorOrigin(object? sender, RoutedEventArgs e)
    {
        if (sender is Button button && DataContext is ProjectSetupViewModel { IsBusy: false } setup &&
            this.FindAncestorOfType<ScrollViewer>() is { } scroll)
        {
            setup.ReturnField = button.Name;
            setup.ScrollOffset = scroll.Offset.Y;
        }
    }

    private void SliderMoved(object? sender, RangeBaseValueChangedEventArgs e)
    {
        if (sender is Slider slider && slider.DataContext is SetupSegmentCard { Expanded: true } card &&
            slider.IsEffectivelyVisible && slider.Bounds.Width > 0 && e.NewValue != card.Degrees &&
            (_draggingAngle || slider.IsKeyboardFocusWithin))
            card.Slide(e.NewValue, _draggingAngle ? slider.Bounds.Width * (TopLevel.GetTopLevel(slider)?.RenderScaling ?? 1) : 0);
    }

    private void OpenAngle(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: SetupSegmentCard card } anchor || Busy) return;
        if (card.Docked)
        {
            card.Expanded = !card.Expanded || card.HasAngleError;
            return;
        }
        var original = card.Installation;
        var initial = InputQuantityFormatter.FormatAngle(original.Radians);
        var field = new TextBox { Text = initial, Width = 104, Name = "AngleInput" };
        AutomationProperties.SetName(field, Strings.InstallationAngle);
        var rotation = new RotateTransform();
        var preview = new SectionShapeIcon { Profile = card.Profile, Type = card.SectionType, RenderTransform = rotation };
        var apply = new Button { Content = Strings.Apply };
        var error = new TextBlock { MaxWidth = 290, TextWrapping = TextWrapping.Wrap };
        var flyout = new Flyout
        {
            Placement = PlacementMode.BottomEdgeAlignedRight,
            Content = new StackPanel
            {
                Spacing = 6, Children =
                {
                    new TextBlock { Text = Strings.InstallationAngle },
                    new StackPanel
                    {
                        Orientation = Avalonia.Layout.Orientation.Horizontal, Spacing = 6, Children =
                        {
                            new Grid { Width = 34, Height = 34, Children = { preview } },
                            field, new TextBlock { Text = "°", VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center }, apply
                        }
                    },
                    error
                }
            }
        };
        SectionInstallation candidate = original;
        void Refresh()
        {
            bool valid = InputQuantityFormatter.TryParse(field.Text ?? "", UnitCatalog.Degree, out var radians);
            if (valid)
            {
                candidate = field.Text == initial ? original : SectionInstallation.FromRadians(radians);
                rotation.Angle = -candidate.Radians * 180 / Math.PI;
                preview.Width = preview.Height = SetupSegmentCard.IconSize(rotation.Angle);
            }
            preview.IsVisible = valid;
            apply.IsEnabled = valid && card.Allowed(candidate);
            error.IsVisible = !apply.IsEnabled;
            error.Text = valid ? Strings.OrientationCoupled : Strings.InvalidInstallationAngle;
        }
        void Confirm()
        {
            Refresh();
            if (!apply.IsEnabled) return;
            card.ApplyAngle(candidate);
            flyout.Hide();
        }
        Refresh();
        field.TextChanged += (_, _) => Refresh();
        apply.Click += (_, _) => Confirm();
        field.KeyDown += (_, key) =>
        {
            if (key.Key is not (Key.Enter or Key.Escape)) return;
            key.Handled = true;
            if (key.Key == Key.Enter) Confirm(); else flyout.Hide();
        };
        flyout.Opened += (_, _) => { field.Focus(); field.SelectAll(); };
        flyout.Closed += (_, _) => { if (anchor.IsEffectivelyVisible) anchor.Focus(); };
        FlyoutBase.SetAttachedFlyout(anchor, flyout);
        flyout.ShowAt(anchor);
    }

    private void OpenPicker(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: SetupSegmentCard card } button ||
            DataContext is not ProjectSetupViewModel { IsBusy: false } setup) return;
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
            (sender as Control)?.FindAncestorOfType<Border>()?.GetVisualDescendants().OfType<Button>()
                .FirstOrDefault(b => b.Name == "SectionCardButton")?.Focus(NavigationMethod.Tab);
        }
    }
}
