using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using SpanDraft.Desktop.ViewModels;
using System.ComponentModel;

namespace SpanDraft.Desktop.Views;

public partial class ProjectSetupView : UserControl
{
    private ProjectSetupViewModel? _model;
    private ProjectSetupPage _observedPage;
    private int _focusRequest;
    public ProjectSetupView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => Observe();
        AttachedToVisualTree += (_, _) => Observe();
        DetachedFromVisualTree += (_, _) =>
        {
            if (_model is null) return;
            _model.ScrollOffset = SetupScroll.Offset.Y;
            StopObserving();
        };
        AddHandler(KeyDownEvent, SetupKeyDown, RoutingStrategies.Bubble);
    }
    private void StopObserving()
    {
        if (_model is null) return;
        _model.PropertyChanged -= ModelChanged;
        _model.SegmentAdded -= FocusNewSegment;
        _model = null;
    }
    private void Observe()
    {
        StopObserving();
        _model = DataContext as ProjectSetupViewModel;
        _observedPage = _model?.Page ?? ProjectSetupPage.Overview;
        if (_model is not null)
        {
            _model.PropertyChanged += ModelChanged;
            _model.SegmentAdded += FocusNewSegment;
        }
        if (_model is { IsDocked: true } setup && DraftPanel.Content is null)
        {
            var panel = new ModelPanelView();
            panel.ShowDraft(setup);
            DraftPanel.Content = panel;
            SetupWorkspace.Background = Avalonia.Media.Brush.Parse("#26243B51");
            SetupDialog.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left;
            SetupDialog.VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top;
            SetupDialog.Margin = default;
            SetupDialog.CornerRadius = new(0, 0, 6, 0);
            SetupDialog.Bind(Border.BackgroundProperty, DockHeader.GetObservable(Border.BackgroundProperty));
            SetupDialog.BorderThickness = new(0, 0, 1, 1);
            SetupWorkspace.SizeChanged += (_, _) => SizeDock();
            SizeDock();
        }
        FocusStep();
    }
    private void SizeDock()
    {
        double width = SetupWorkspace.Bounds.Width;
        if (width <= 0) return;
        DraftPanel.Width = EditorViewModel.OpenModelPanelWidth(width);
        SetupDialog.Width = Math.Min(Math.Max(0, width - DraftPanel.Width), Math.Clamp(width * .45, 560, 600));
    }

    private void ModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_model is null) return;
        // Closing a form opened from a card returns the focus to the field that opened it.
        if (e.PropertyName == nameof(ProjectSetupViewModel.IsEditingMaterial) && _model.IsOverview) FocusStep("MaterialCardButton");
        if (e.PropertyName != nameof(ProjectSetupViewModel.Page)) return;
        string? card = _model.IsOverview && _observedPage != ProjectSetupPage.Overview
            ? _observedPage == ProjectSetupPage.SectionDefinition ? "SectionCardButton" : "MaterialCardButton" : null;
        _observedPage = _model.Page;
        FocusStep(card);
    }
    private void FocusNewSegment(Guid id) => FocusStep(segment: id);

    private void FocusStep(string? preferred = null, Guid? segment = null)
    {
        var model = _model; var page = model?.Page;
        int request = ++_focusRequest;
        Dispatcher.UIThread.Post(() =>
        {
            if (model is null || model != _model || page != model.Page || request != _focusRequest) return;
            if (model.IsOverview && model.ReturnField is not null)
            {
                preferred = model.ReturnField;
                model.ReturnField = null;
                SetupScroll.Offset = new(0, model.ScrollOffset);
            }
            var controls = this.GetVisualDescendants().OfType<Control>().Where(c => c.IsEffectivelyVisible && c.IsEffectivelyEnabled).ToArray();
            if (model.IsDocked && model.IsOverview)
                ((ModelPanelView)DraftPanel.Content!).RevealSegment(model.SelectedSegmentIndex);
            if (segment is { } id)
            {
                var length = controls.OfType<TextBox>().FirstOrDefault(c => c.Name == "SetupLengthInput"
                    && c.DataContext is SetupSegmentCard card && card.Id == id);
                length?.Focus(NavigationMethod.Tab);
                length?.GetVisualAncestors().OfType<Border>().FirstOrDefault(b => b.Name == "BeamCardSurface")?.BringIntoView();
                return;
            }
            // After a step the focus returns to the card of the segment that was edited.
            var control = controls.FirstOrDefault(c => preferred is not null && c.Name == preferred && c.DataContext is SetupSegmentCard { IsSelected: true })
                ?? controls.FirstOrDefault(c => preferred is not null && c.Name == preferred)
                ?? controls.FirstOrDefault(c => c is TextBox && c.DataContext is SetupSegmentCard { IsSelected: true })
                ?? controls.FirstOrDefault(c => c is TextBox) ?? controls.FirstOrDefault(c => c.Focusable);
            control?.BringIntoView();
            control?.Focus(NavigationMethod.Tab);
        }, DispatcherPriority.Loaded);
    }
    private async void SetupKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Handled || e.KeyModifiers != KeyModifiers.None || DataContext is not ProjectSetupViewModel model || model.IsSectionDefinition) return;
        if (e.Key == Key.Escape) { e.Handled = true; model.Escape(); }
        else if (e.Key == Key.Enter && !model.IsOverview && e.Source is not Button && e.Source is not ComboBox)
        { e.Handled = true; await model.ConfirmAsync(); }
    }
}
