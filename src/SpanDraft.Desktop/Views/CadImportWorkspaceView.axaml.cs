using System.ComponentModel;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Threading;
using SpanDraft.Desktop.Controls;
using SpanDraft.Desktop.ViewModels;
using SpanDraft.Import;

namespace SpanDraft.Desktop.Views;

/// <summary>
/// The workspace of the CAD import. The view only forwards canvas input to the view model and mirrors the
/// authoritative selection and markers into the drawing canvas.
/// </summary>
public sealed partial class CadImportWorkspaceView : UserControl
{
    private CadImportWorkspaceViewModel? _model;
    private CadPreviewCanvas.Geometry? _geometry;
    private int _drawing;

    public CadImportWorkspaceView()
    {
        InitializeComponent();
        // The rail shows icons only: its tooltips name the tool and explain it, as in the project workspace.
        foreach (var tool in ImportRailTools.Children.OfType<Button>())
            if (AutomationProperties.GetHelpText(tool) is { Length: > 0 } text)
                ToolTip.SetTip(tool, ContextHelp.Describe(AutomationProperties.GetName(tool), text));
        SizeChanged += (_, e) => { if (_model is not null) _model.WorkspaceWidth = e.NewSize.Width; };
        LayoutUpdated += (_, _) => ResultSummary.FitDrawing(ResultScroll, ResultBody);
        DrawingCanvas.ElementClicked += (entity, curve) => _model?.Click(entity, curve);
        DrawingCanvas.AreaPicked = (at, line) => _model?.PickArea(at, line) == true;
        DrawingCanvas.AreaHovered = (at, line) => _model?.HoverArea(at, line);
        DrawingCanvas.AreaSelected += entities => _model?.SelectArea(entities);
        DrawingCanvas.Hovered += (at, radius, straight) => { _model?.Hover(at, radius, straight); PlaceSketchLabel(); };
        DrawingCanvas.Picked += (at, radius, straight) => { _model?.Pick(at, radius, straight); PlaceSketchLabel(); };
        DrawingCanvas.CorrectionHovered += PlaceCorrectionLabel;
        DrawingCanvas.HoverEnded += () => { _model?.EndHover(); _model?.EndSeekMeasure(); PlaceSketchLabel(); };
        DrawingCanvas.EdgePicked += edge => { _model?.Align(edge); DrawingCanvas.HoverAgain(); PlaceSketchLabel(); };
        DrawingCanvas.EdgeSought += PlaceSketchLabel;
        DrawingCanvas.MeasureSought += (at, reach) => { _model?.SeekMeasure(at, reach); PlaceSketchLabel(); };
        DrawingCanvas.MeasurePicked += (at, reach) => { _model?.Measure(at, reach); PlaceSketchLabel(); };
        AnglePopup.PropertyChanged += (_, e) => { if (e.Property == Popup.IsOpenProperty) MarkRotate(); };
        AngleEditor.Finished += () => { AnglePopup.IsOpen = false; DrawingCanvas.Focus(); };
        // Escape first leaves what is being drawn, then the drawing tool, then the note. Only without them does it clear the selection.
        DrawingCanvas.ClearRequested += () =>
        {
            if (_model?.LeaveDrawing() == true) { DrawingCanvas.HoverAgain(); return; }
            if (_model is { IsReviewOpen: true }) _model.CloseReview();
            else _model?.ClearSelection();
        };
        foreach (var (button, way) in new[] { (CloseGapButton, CadGapClosing.Merge), (BridgeButton, CadGapClosing.Line), (CornerButton, CadGapClosing.Corner), (CurveButton, CadGapClosing.Arc) })
        {
            button.PointerEntered += (_, _) => _model?.PreviewGap(way);
            button.PointerExited += (_, _) => _model?.PreviewGap(null);
            button.GotFocus += (_, _) => _model?.PreviewGap(way);
            button.LostFocus += (_, _) => _model?.PreviewGap(null);
        }
        DrawingCanvas.Section = () => _model?.SectionBounds;
        DrawingCanvas.ViewChanged += PlaceReview;
        DrawingCanvas.ViewChanged += PlaceSketchLabel;
        // The label of a finished measurement is centred, so another text or unit moves it.
        SketchLabel.SizeChanged += (_, _) => { if (_model?.LabelledMeasure is not null) PlaceSketchLabel(); };
        ReviewFlyout.SizeChanged += (_, _) => PlaceReview();
        // A number is prepared when its entry is finished, as in the other forms.
        foreach (var input in new[] { ScaleInput, ContourToleranceInput, ConnectionToleranceInput, PlaneToleranceInput })
        {
            input.LostFocus += (_, _) => _model?.CommitInputs();
            input.KeyDown += (_, e) => { if (e.Key == Key.Enter) _model?.CommitInputs(); };
        }
    }

    internal CadPreviewCanvas Canvas => DrawingCanvas;

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_model is not null) { _model.PropertyChanged -= ModelChanged; _model.LocateRequested -= Locate; _model.ZoomRequested -= Zoom; _model.SectionFinished -= DrawingCanvas.FitSection; _model.HistoryMoved -= DrawingCanvas.HoverAgain; _model.VisibleCentre = null; }
        _model = DataContext as CadImportWorkspaceViewModel;
        if (_model is not null) _model.WorkspaceWidth = Bounds.Width;
        if (_model is not null) { _model.PropertyChanged += ModelChanged; _model.LocateRequested += Locate; _model.ZoomRequested += Zoom; _model.CopyText ??= CopyAsync; _model.SectionFinished += DrawingCanvas.FitSection; _model.HistoryMoved += DrawingCanvas.HoverAgain; _model.VisibleCentre = () => DrawingCanvas.VisibleCentre; }
        SyncCanvas();
    }

    private void ModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(CadImportWorkspaceViewModel.CanvasRevision) or nameof(CadImportWorkspaceViewModel.Geometry)
            or nameof(CadImportWorkspaceViewModel.ActiveSpace) or nameof(CadImportWorkspaceViewModel.SelectedEntities)
            or nameof(CadImportWorkspaceViewModel.Pose))
            SyncCanvas();
        if (e.PropertyName is nameof(CadImportWorkspaceViewModel.Sketch))
        {
            DrawingCanvas.Sketch = _model?.Sketch;
            DrawingCanvas.InvalidateVisual();
        }
        if (e.PropertyName is nameof(CadImportWorkspaceViewModel.GapPreview))
        {
            DrawingCanvas.GapPreview = _model?.GapPreview ?? [];
            DrawingCanvas.InvalidateVisual();
        }
        if (e.PropertyName is nameof(CadImportWorkspaceViewModel.CorrectionMarks)) DrawingCanvas.Corrections = _model?.CorrectionMarks ?? [];
        if (e.PropertyName is nameof(CadImportWorkspaceViewModel.HoveredArea))
        {
            DrawingCanvas.HoveredArea = _model?.HoveredArea;
            DrawingCanvas.InvalidateVisual();
        }
        if (e.PropertyName is nameof(CadImportWorkspaceViewModel.IsDrawing) && _model is { } model && model.IsDrawing != DrawingCanvas.IsDrawing)
        {
            DrawingCanvas.IsDrawing = model.IsDrawing;
            // The keys for drawing belong to the drawing, not to the button of the tool.
            if (model.IsDrawing) DrawingCanvas.Focus();
            PlaceSketchLabel();
        }
        if (e.PropertyName is nameof(CadImportWorkspaceViewModel.Measures))
        {
            DrawingCanvas.Measures = _model?.Measures ?? [];
            DrawingCanvas.InvalidateVisual();
            PlaceSketchLabel();
        }
        if (e.PropertyName is nameof(CadImportWorkspaceViewModel.IsMeasuring) && _model is { } measuring && measuring.IsMeasuring != DrawingCanvas.IsMeasuring)
        {
            DrawingCanvas.IsMeasuring = measuring.IsMeasuring;
            RailMeasureButton.Classes.Set("selected", measuring.IsMeasuring);
            PlaceSketchLabel();
            if (measuring.IsMeasuring) Dispatcher.UIThread.Post(() => DrawingCanvas.Focus(), DispatcherPriority.Input);
        }
        if (e.PropertyName is nameof(CadImportWorkspaceViewModel.IsAligning) && _model is { } aligning && aligning.IsAligning != DrawingCanvas.IsAligning)
        {
            DrawingCanvas.IsAligning = aligning.IsAligning;
            MarkRotate();
            PlaceSketchLabel();
            // The menu gives the focus back to its button first.
            if (aligning.IsAligning) Dispatcher.UIThread.Post(() => DrawingCanvas.Focus(), DispatcherPriority.Input);
        }
    }

    private void SyncCanvas()
    {
        var model = _model;
        var canvas = DrawingCanvas;
        canvas.Selected = model?.SelectedEntities ?? new HashSet<ImportEntityId>();
        canvas.OpenNodes = model?.OpenNodes ?? [];
        canvas.EndsAreExpected = model?.EndsAreExpected == true;
        canvas.DecisionNodes = model?.DecisionNodes ?? [];
        canvas.Focused = model?.Focus;
        canvas.Places = model?.Problems ?? [];
        canvas.Material = model?.Material ?? [];
        canvas.Corrections = model?.CorrectionMarks ?? [];
        canvas.HoveredArea = model?.HoveredArea;
        canvas.Added = model?.AddedEntities ?? new HashSet<ImportEntityId>();
        canvas.Sketch = model?.Sketch;
        canvas.IsAligning = model?.IsAligning == true;
        canvas.IsDrawing = model?.IsDrawing == true;
        canvas.IsMeasuring = model?.IsMeasuring == true;
        RailMeasureButton.Classes.Set("selected", canvas.IsMeasuring);
        canvas.Measures = model?.Measures ?? [];
        bool spaceChanged = canvas.Space != model?.ActiveSpace;
        canvas.Space = model?.ActiveSpace;
        canvas.Pose = model?.Pose ?? CadDrawingPose.Original;
        if (!ReferenceEquals(_geometry, model?.Geometry))
        {
            _geometry = model?.Geometry;
            canvas.SetGeometry(_geometry, keepView: _drawing == model?.DrawingRevision);
            _drawing = model?.DrawingRevision ?? 0;
        }
        else if (spaceChanged)
            canvas.Fit();
        canvas.FollowSection();
        canvas.InvalidateVisual();
        PlaceReview();
    }

    // The note stands beside its place: below, or above, right or left of it where the room is too small. It follows the place,
    // but never leaves the drawing. Where no side has enough room, it stands where it covers least of the place.
    private void PlaceReview()
    {
        if (_model?.CurrentProblem is not { } place || DrawingCanvas.ScreenOf(place, _model.BoundsOf(place)) is not { } at) return;
        const double gap = 14;
        var room = new Rect(DrawingCanvas.Bounds.Size).Deflate(BeamEditorSurface.FlyoutEdgeMargin);
        double width = ReviewFlyout.Width, height = ReviewFlyout.Bounds.Height > 0 ? ReviewFlyout.Bounds.Height : CadPreviewCanvas.NoteRoom;
        Point[] beside =
        [
            new(at.Center.X - width / 2, at.Bottom + gap), new(at.Center.X - width / 2, at.Top - gap - height),
            new(at.Right + gap, at.Center.Y - height / 2), new(at.Left - gap - width, at.Center.Y - height / 2),
        ];
        var position = beside.Select(point => new Point(Inside(point.X, width, room.Left, room.Right), Inside(point.Y, height, room.Top, room.Bottom)))
            .MinBy(point => (Covered(point, at), Covered(point, at.Inflate(gap))));
        Avalonia.Controls.Canvas.SetLeft(ReviewFlyout, position.X);
        Avalonia.Controls.Canvas.SetTop(ReviewFlyout, position.Y);

        double Covered(Point point, Rect area)
        {
            var common = new Rect(point, new Size(width, height)).Intersect(area);
            return common.Width * common.Height;
        }

        static double Inside(double start, double length, double from, double to) => Math.Max(from, Math.Min(start, to - length));
    }

    // The label stands below the pointer on the right, clear of the mark of a point taken over. At the edges of the drawing it
    // changes to the other side, so it never covers the point it belongs to.
    private void PlaceSketchLabel()
    {
        const double right = 16, below = 18, margin = 4;
        // A finished measurement keeps its label, also while the pointer is elsewhere.
        if (_model?.LabelledMeasure is { } measure)
        {
            var room = DrawingCanvas.Bounds.Size;
            var line = DrawingCanvas.DimensionLine(measure);
            var place = line is null ? DrawingCanvas.Screen(measure.At) : line.Tips[0] + (line.Tips[^1] - line.Tips[0]) / 2;
            SketchLabel.IsVisible = new Rect(room).Contains(place);
            if (line is null) { PlaceBeside(SketchLabel, place, right, below, margin); return; }
            SketchLabel.Measure(Size.Infinity);
            var label = DrawingCanvas.LabelPlace(line, SketchLabel.DesiredSize);
            Avalonia.Controls.Canvas.SetLeft(SketchLabel, label.X);
            Avalonia.Controls.Canvas.SetTop(SketchLabel, label.Y);
            return;
        }
        SketchLabel.IsVisible = DrawingCanvas is { IsMeasuring: true, PointerAt: not null } or { IsDrawing: true, PointerAt: not null } or { IsAligning: true, PointerAt: not null };
        if (DrawingCanvas.PointerAt is not { } at || !SketchLabel.IsVisible) return;
        PlaceBeside(SketchLabel, at, right, below, margin);
    }

    // What was corrected at the mark below the pointer. The label belongs to the mark, so it does not move with the pointer.
    private void PlaceCorrectionLabel()
    {
        CorrectionLabel.IsVisible = DrawingCanvas.HoveredCorrection is not null;
        if (DrawingCanvas.HoveredCorrection is not { } marked) return;
        (CorrectionKindText.Text, CorrectionWayText.Text) = CadImportWorkspaceViewModel.Describe(marked);
        PlaceBeside(CorrectionLabel, DrawingCanvas.Screen(new(marked[0].At.X, marked[0].At.Y)), right: 14, below: 14, margin: 4);
    }

    private void PlaceBeside(Control label, Point at, double right, double below, double margin)
    {
        label.Measure(Size.Infinity);
        var (size, room) = (label.DesiredSize, DrawingCanvas.Bounds.Size);
        Avalonia.Controls.Canvas.SetLeft(label, at.X + right + size.Width + margin <= room.Width ? at.X + right : at.X - right - size.Width);
        Avalonia.Controls.Canvas.SetTop(label, at.Y + below + size.Height + margin <= room.Height ? at.Y + below : at.Y - below - size.Height);
    }

    private void ReviewKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape) return;
        if (_model?.LeaveDrawing() != true) _model?.CloseReview();
        DrawingCanvas.Focus();
        e.Handled = true;
    }

    // The group stays marked as long as one of its commands waits for the user.
    private void MarkRotate() => RailRotateButton.Classes.Set("selected", AnglePopup.IsOpen || _model?.IsAligning == true);

    // Next to the button, where its menu was.
    private void OpenAngle(object? sender, RoutedEventArgs e)
    {
        _model?.BeginAngle();
        AnglePopup.IsOpen = true;
        // The menu gives the focus back to its button first.
        Dispatcher.UIThread.Post(AngleEditor.FocusAngle, DispatcherPriority.Input);
    }

    // A text field takes back its own entries.
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || e.Source is TextBox) return;
        // Wherever the focus is, Escape ends picking an edge and measuring.
        if (e.Key == Key.Escape && _model is { IsAligning: true } or { IsMeasuring: true })
        {
            e.Handled = _model.LeaveDrawing();
            DrawingCanvas.HoverAgain();
            return;
        }
        if (Application.Current?.PlatformSettings?.HotkeyConfiguration is not { } keys) return;
        // The same commands as in the menu.
        var command = keys.Undo.Any(key => key.Matches(e)) ? _model?.UndoCommand : keys.Redo.Any(key => key.Matches(e)) ? _model?.RedoCommand : null;
        if (command?.CanExecute(null) != true) return;
        command.Execute(null);
        e.Handled = true;
    }

    private void Locate(CadImportProblem place) => DrawingCanvas.Show(place, _model?.BoundsOf(place), _model?.SelectionBounds);

    private void Zoom(bool? closer)
    {
        if (closer is { } way) DrawingCanvas.ZoomBy(way); else DrawingCanvas.Fit();
    }

    private Task CopyAsync(string text) => TopLevel.GetTopLevel(this)?.Clipboard?.SetTextAsync(text) ?? Task.CompletedTask;

    private void ZoomIn(object? sender, RoutedEventArgs e) => DrawingCanvas.ZoomBy(true);
    private void ZoomOut(object? sender, RoutedEventArgs e) => DrawingCanvas.ZoomBy(false);
    private void FitDrawing(object? sender, RoutedEventArgs e) => DrawingCanvas.Fit();
}
