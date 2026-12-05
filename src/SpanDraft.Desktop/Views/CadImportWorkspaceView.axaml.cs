using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Interactivity;
using SpanDraft.Desktop.Controls;
using SpanDraft.Desktop.ViewModels;
using SpanDraft.Import;

namespace SpanDraft.Desktop.Views;

/// <summary>
/// Experimental CAD import workspace. The view only forwards canvas input to the view model and mirrors the
/// authoritative selection and markers into the drawing canvas.
/// </summary>
public sealed partial class CadImportWorkspaceView : UserControl
{
    private CadImportWorkspaceViewModel? _model;
    private CadPreviewCanvas.Geometry? _geometry;

    public CadImportWorkspaceView()
    {
        InitializeComponent();
        DrawingCanvas.ElementClicked += (entity, curve) => _model?.Click(entity, curve);
        DrawingCanvas.AreaSelected += entities => _model?.SelectArea(entities);
        DrawingCanvas.ClearRequested += () => _model?.ClearSelection();
    }

    internal CadPreviewCanvas Canvas => DrawingCanvas;

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_model is not null) _model.PropertyChanged -= ModelChanged;
        _model = DataContext as CadImportWorkspaceViewModel;
        if (_model is not null) _model.PropertyChanged += ModelChanged;
        SyncCanvas();
    }

    private void ModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(CadImportWorkspaceViewModel.CanvasRevision) or nameof(CadImportWorkspaceViewModel.Geometry)
            or nameof(CadImportWorkspaceViewModel.ActiveSpace) or nameof(CadImportWorkspaceViewModel.SelectedEntities)
            or nameof(CadImportWorkspaceViewModel.OuterBoundary))
            SyncCanvas();
    }

    private void SyncCanvas()
    {
        var model = _model;
        var canvas = DrawingCanvas;
        canvas.Selected = model?.SelectedEntities ?? new HashSet<ImportEntityId>();
        canvas.OuterBoundary = model?.OuterBoundary;
        canvas.OpenNodes = model?.OpenNodes ?? [];
        canvas.ProposedJoints = model?.ProposedJoints ?? [];
        bool spaceChanged = canvas.Space != model?.ActiveSpace;
        canvas.Space = model?.ActiveSpace;
        if (!ReferenceEquals(_geometry, model?.Geometry))
        {
            _geometry = model?.Geometry;
            canvas.SetGeometry(_geometry);
        }
        else if (spaceChanged)
            canvas.Fit();
        canvas.InvalidateVisual();
    }

    private void ZoomIn(object? sender, RoutedEventArgs e) => DrawingCanvas.ZoomBy(true);
    private void ZoomOut(object? sender, RoutedEventArgs e) => DrawingCanvas.ZoomBy(false);
    private void FitDrawing(object? sender, RoutedEventArgs e) => DrawingCanvas.Fit();

    private void AxisBlockSelected(object? sender, RoutedEventArgs e)
    {
        if (sender is SectionAxisBlock { DataContext: SectionDefinitionAxisValue block } && block.IsSelectable)
            _model?.SelectAxis(block.Axis);
    }
}
