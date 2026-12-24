using System.Diagnostics;
using System.Globalization;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using SpanDraft.Desktop;
using SpanDraft.Desktop.ViewModels;
using SpanDraft.Import;
using Xunit;

namespace SpanDraft.Tests;

/// <summary>Lines and arcs the user adds to a CAD drawing whose contour is incomplete.</summary>
[Collection("Avalonia")]
public sealed class CadDrawingToolTests
{
    // Units are millimetres. The right side of the first one and both level sides of the second one are missing.
    private const string OpenRight = "100 0 0 0|0 0 0 60|0 60 100 60", TwoSides = "0 0 0 60|100 60 100 0";

    [Theory]
    [InlineData(0)]
    [InlineData(4_500_000)]     // national grid coordinates
    public void ALineBetweenTwoEndsClosesTheContourExactlyAndLeavesFileAndViewAlone(double origin)
    {
        using var drawing = new Drawing(OpenRight, origin);
        var (model, canvas) = (drawing.Model, drawing.Canvas);
        drawing.Prepare();
        Assert.Null(model.Section);
        var file = model.Geometry!.Strokes.Count;
        drawing.Press("RailLineButton");
        Assert.True(model.IsLineMode);
        var view = (canvas.Zoom, canvas.Offset);

        // A few pixels beside the ends: the element takes over their exact coordinates.
        drawing.Click(100, 0, 5, -4);
        drawing.Move(100, 60, -3, 4);
        Assert.Equal(CadSnapKind.Endpoint, model.Sketch!.Snap);
        Assert.Equal(new PlacedPoint(origin + 100, origin + 60, 0), model.Sketch.Marker);
        Assert.Equal("60 mm", drawing.Named<TextBlock>("SketchMeasureText").Text);
        Assert.Equal(view, (canvas.Zoom, canvas.Offset));
        drawing.Click(100, 60, -3, 4);
        drawing.Settle();

        var line = Assert.Single(model.Geometry!.Strokes, stroke => model.AddedEntities.Contains(stroke.Entity));
        Assert.Equal([new Point(origin + 100, origin), new Point(origin + 100, origin + 60)], line.Points);
        Assert.Contains(line.Entity, model.SelectedEntities);
        Assert.Equal(file + 1, model.Geometry.Strokes.Count);
        Assert.Equal(6000, Area(model), 6);
        Assert.Equal("Ergänzt: 1 Linie", model.AdditionsText);
        Assert.True(drawing.Named<Grid>("AdditionsRow").IsVisible);

        // Taken back, the drawing is the one of the file again, and the place is open again.
        drawing.Press("UndoAdditionButton");
        drawing.Settle();
        Assert.Equal(file, model.Geometry!.Strokes.Count);
        Assert.Equal(file, model.SelectedEntities.Count);
        Assert.Null(model.Section);
        Assert.True(model.HasProblems);
        Assert.False(drawing.Named<Grid>("AdditionsRow").IsVisible);
    }

    [Theory]
    [InlineData(130, 30, 30, true)]        // a half circle outwards
    [InlineData(70, 30, -30, true)]        // the same one cut out
    [InlineData(110, 30, 10, false)]       // a flat arc
    [InlineData(180, 30, 80, false)]       // more than a half circle
    public void AnArcRunsThroughItsThreePointsOnTheSideOfTheThirdOne(double x, double y, double rise, bool smooth)
    {
        foreach (bool reversed in new[] { false, true })
        {
            using var drawing = new Drawing(OpenRight);
            var model = drawing.Model;
            drawing.Prepare();
            drawing.Press("RailArcButton");
            drawing.Click(100, reversed ? 60 : 0);
            drawing.Click(100, reversed ? 0 : 60);
            Assert.Empty(model.AddedEntities);
            // Close to a transition without a kink the exact one is taken.
            drawing.Move(x, y, smooth && rise > 0 ? 4 : 0);
            Assert.Equal(smooth && rise > 0 ? CadSnapKind.Tangent : CadSnapKind.None, model.Sketch!.Snap);
            drawing.Click(x, y, smooth && rise > 0 ? 4 : 0);
            drawing.Settle();

            // The segment above a chord of 60 with the given rise.
            double height = Math.Abs(rise), radius = (30 * 30 + height * height) / (2 * height);
            double segment = radius * radius * Math.Acos((radius - height) / radius) - (radius - height) * 30;
            Assert.Equal(6000 + Math.Sign(rise) * segment, Area(model), rise is 30 or -30 ? 6 : 0);
            Assert.Equal("Ergänzt: 1 Bogen", model.AdditionsText);
        }
    }

    [Fact]
    public void SnappingFindsEndsFirstThenIntersectionsAndTheOpenOneOfTwoCloseEnds()
    {
        // A cross, a circle around its centre, and a corner whose second line starts beside the first one.
        using var drawing = new Drawing("-20 0 20 0|0 -20 0 20|50 0 80 0|80.0000001 0 90 10|50 0 50 -20", circle: "0 0 5");
        var model = drawing.Model;
        model.SetSelection([drawing.Entity(2), drawing.Entity(4)]);
        drawing.Press("RailLineButton");
        Assert.Equal((CadSnapKind.Intersection, new PlacedPoint(0, 0, 0)), Found(0, 0));
        Assert.Equal((CadSnapKind.Intersection, new PlacedPoint(5, 0, 0)), Found(5, 0));
        Assert.Equal((CadSnapKind.Intersection, new PlacedPoint(0, -5, 0)), Found(0, -5));
        Assert.Equal((CadSnapKind.Endpoint, new PlacedPoint(20, 0, 0)), Found(20, 0));
        Assert.Equal((CadSnapKind.Endpoint, new PlacedPoint(80, 0, 0)), Found(80, 0));
        // On a line, but away from every point of it, nothing is taken over.
        drawing.Move(12, 0);
        Assert.Equal((CadSnapKind.None, null), (model.Sketch!.Snap, model.Sketch.Marker));

        // With Shift the line stays level while its length still follows the point.
        drawing.Click(50, -20);
        drawing.Move(20, 0, 0, 0, KeyModifiers.Shift);
        Assert.Equal(new Point(20, -20), model.Sketch!.Points[^1]);
        Assert.Null(model.Sketch.Marker);

        (CadSnapKind, PlacedPoint?) Found(double x, double y)
        {
            drawing.Move(x, y, 1, 1);
            var marker = model.Sketch!.Marker;
            return (model.Sketch.Snap, marker is { } at ? new(Math.Round(at.X, 9), Math.Round(at.Y, 9), at.Z) : null);
        }
    }

    [Fact]
    public void ALineCanBeDrawnByDraggingAndAreaSelectionPausesMeanwhile()
    {
        using var drawing = new Drawing(OpenRight);
        var model = drawing.Model;
        drawing.Canvas.ZoomBy(false);
        var view = (drawing.Canvas.Zoom, drawing.Canvas.Offset);
        drawing.Press("RailLineButton");
        drawing.Pointer(100, 0, press: true);
        drawing.Move(100, 60);
        drawing.Pointer(100, 60, press: false);
        drawing.Settle();
        Assert.Single(model.AddedEntities);
        Assert.Equal(view, (drawing.Canvas.Zoom, drawing.Canvas.Offset));
        // Only the line is selected. Before the first preparation nothing is prepared by itself.
        Assert.Equal(model.AddedEntities, model.SelectedEntities);
        Assert.Null(model.OutcomeTitle);
        // Two clicks at the same place are no line.
        drawing.Click(0, 0);
        drawing.Click(0, 0);
        Assert.Single(model.AddedEntities);
        Assert.Equal("Endpunkt", drawing.Named<TextBlock>("SketchStepText").Text!.TrimEnd(' ', '·'));
    }

    [Fact]
    public void TheLabelAtThePointerNamesTheNextPointAndItsMeasureWithoutCoveringIt()
    {
        using var drawing = new Drawing(OpenRight);
        var (model, canvas) = (drawing.Model, drawing.Canvas);
        var label = drawing.Named<Border>("SketchLabel");
        // Room beside the drawing for the arc.
        for (int i = 0; i < 3; i++) canvas.ZoomBy(false);
        string legend = drawing.Named<TextBlock>("CanvasCaptionText").Text!;
        drawing.Move(50, 30);
        Assert.False(label.IsVisible);
        drawing.Press("RailArcButton");
        // The pointer is still at the button.
        Assert.False(label.IsVisible);
        drawing.Move(100, 0);
        Expect("Anfangspunkt", null);
        drawing.Click(100, 0);
        // The measure belongs to the point taken over and not to the position of the pointer.
        drawing.Move(100, 60, 6, -5);
        Expect("Endpunkt ·", "60 mm");
        drawing.Click(100, 60, 6, -5);
        // Straight between both ends there is no curvature yet.
        drawing.Move(100, 30);
        Expect("Wölbung", null);
        drawing.Move(130, 30);
        Expect("Wölbung ·", "R 30 mm");
        // One step back applies at once, without another movement.
        drawing.Key(Avalonia.Input.Key.Z, Application.Current!.PlatformSettings!.HotkeyConfiguration.CommandModifiers);
        Assert.StartsWith("Endpunkt", model.SketchStep);
        Assert.NotNull(model.SketchMeasure);
        // The legend keeps its text and place.
        Assert.Equal(legend, drawing.Named<TextBlock>("CanvasCaptionText").Text);

        // In every corner of the drawing the label is complete and leaves the pointer and its mark free.
        foreach (double x in new[] { 1, canvas.Bounds.Width - 1 })
        foreach (double y in new[] { 1, canvas.Bounds.Height - 1 })
        {
            drawing.MoveTo(new(x, y));
            Assert.True(label.IsVisible);
            var place = new Rect(Avalonia.Controls.Canvas.GetLeft(label), Avalonia.Controls.Canvas.GetTop(label), label.DesiredSize.Width, label.DesiredSize.Height);
            Assert.True(place.Width > 20 && new Rect(canvas.Bounds.Size).Contains(place), $"{x} {y}: {place}");
            Assert.False(place.Intersects(new Rect(x - 8, y - 8, 16, 16)), $"{x} {y}: {place}");
        }

        // It goes while the drawing is moved, outside of it and with the tool.
        drawing.Pointer(50, 30, press: true, button: MouseButton.Middle);
        Assert.False(label.IsVisible);
        drawing.Pointer(50, 30, press: false, button: MouseButton.Middle);
        Assert.True(label.IsVisible);
        drawing.Leave();
        Assert.False(label.IsVisible);
        drawing.Move(50, 30);
        Assert.True(label.IsVisible);
        drawing.Press("RailElementButton");
        Assert.False(label.IsVisible);

        void Expect(string step, string? measure)
        {
            Assert.True(label.IsVisible);
            Assert.Equal(step, drawing.Named<TextBlock>("SketchStepText").Text);
            Assert.Equal(measure, drawing.Named<TextBlock>("SketchMeasureText").Text);
            Assert.Equal(measure is not null, drawing.Named<TextBlock>("SketchMeasureText").IsVisible);
        }
    }

    [Fact]
    public void EscapeAndUndoGoBackStepByStep()
    {
        using var drawing = new Drawing(OpenRight);
        var model = drawing.Model;
        drawing.Prepare();
        Assert.True(model.IsReviewOpen);
        drawing.Press("RailLineButton");
        drawing.Click(100, 0);
        drawing.Click(50, 30);
        drawing.Settle();
        drawing.Press("RailArcButton");
        drawing.Click(50, 30);
        drawing.Click(100, 60);
        Undo();
        Assert.StartsWith("Endpunkt", model.SketchStep);
        Undo();
        Assert.Equal("Anfangspunkt", model.SketchStep);
        Assert.Single(model.AddedEntities);
        Undo();
        Assert.Empty(model.AddedEntities);
        Assert.True(model.IsArcMode);

        drawing.Click(100, 0);
        Escape();
        Assert.True(model.IsArcMode && model.Sketch is not { Points.Length: > 0 });
        Escape();
        Assert.True(model.IsElementMode && model.IsReviewOpen);
        Escape();
        Assert.False(model.IsReviewOpen);
        Assert.Equal(3, model.SelectedEntities.Count);
        Assert.True(model.IsContourMode);
        Escape();
        Assert.Empty(model.SelectedEntities);

        void Escape() => drawing.Key(Avalonia.Input.Key.Escape, KeyModifiers.None);
        void Undo()
        {
            var gesture = Application.Current!.PlatformSettings!.HotkeyConfiguration.Undo[0];
            drawing.Key(gesture.Key, gesture.KeyModifiers);
            drawing.Settle();
        }
    }

    [Fact]
    public void TheNoteClosesAGapWithALineAndTheDrawingToolStaysForTheNextPlace()
    {
        using var drawing = new Drawing(TwoSides);
        var model = drawing.Model;
        drawing.Prepare();
        // The nearest ends are those of the same side, 60 apart. The user draws one level side, the note offers none.
        drawing.Press("RailLineButton");
        drawing.Click(0, 0);
        drawing.Click(100, 0);
        drawing.Settle();
        Assert.True(model.IsLineMode);
        Assert.True(model.HasProblems);
        drawing.Press("NextProblemButton");
        Assert.True(model.IsLineMode);
        while (model.IsCurrentSolved) drawing.Press("NextProblemButton");
        Assert.True(model.IsLineMode);
        Assert.True(drawing.Named<Button>("BridgeButton").IsVisible);
        Assert.False(drawing.Named<Button>("CloseGapButton").IsVisible);
        drawing.Press("BridgeButton");
        drawing.Settle();
        Assert.Equal(6000, Area(model), 6);
        Assert.Equal("Ergänzt: 2 Linien", model.AdditionsText);
        // The section is complete: the note is gone and the tool from before the corrections is back.
        Assert.False(model.IsReviewOpen);
        Assert.True(model.IsContourMode);
    }

    [Fact]
    public void WhereTheDrawingContinuesTheSelectionIsTheAnswerAndNoLineIsOffered()
    {
        using var drawing = new Drawing(OpenRight + "|100 0 100 60");
        var model = drawing.Model;
        model.SetSelection(Enumerable.Range(0, 3).Select(drawing.Entity));
        drawing.Complete(drawing.Window.PrepareAsync());
        Assert.True(model.IsCurrentOpen);
        Assert.False(model.CanBridge);
    }

    [Fact]
    public void NoLineIsOfferedPastALoosePartOfTheContour()
    {
        // The upper side is interrupted and the right side is missing: the loose part belongs between the other two ends.
        using var drawing = new Drawing("100 0 0 0|0 0 0 60|0 60 40 60|70 60 100 60");
        var model = drawing.Model;
        drawing.Prepare();
        Assert.Contains(model.Problems, place => place is { Kind: CadImportProblemKind.OpenConnection, Ends.Length: 2 });
        Assert.DoesNotContain(model.Problems, place => place.CanBridge);
    }

    [Fact]
    public void AnAddedElementGoesWhenItIsDeselectedAndCanBeBroughtBack()
    {
        using var drawing = new Drawing(OpenRight);
        var model = drawing.Model;
        drawing.Prepare();
        drawing.Press("RailLineButton");
        drawing.Click(100, 0);
        drawing.Click(100, 60);
        drawing.Settle();
        Assert.NotNull(model.Section);
        drawing.Press("RailElementButton");
        var added = Assert.Single(model.AddedEntities);
        model.Click(added, added);
        drawing.Settle();
        Assert.Empty(model.AddedEntities);
        Assert.Equal("Nichts ergänzt", model.AdditionsText);
        Assert.Null(model.Section);
        drawing.Press("UndoAdditionButton");
        drawing.Settle();
        Assert.Equal(added, Assert.Single(model.AddedEntities));
        Assert.Equal(6000, Area(model), 6);

        // Another file has nothing of it.
        drawing.Load(OpenRight);
        Assert.Empty(model.AddedEntities);
        Assert.False(model.ShowsAdditions);
        Assert.False(model.UndoAdditionCommand.CanExecute(null));
        Assert.Equal(3, model.Geometry!.Strokes.Count);
    }

    [Fact]
    public void ALooseAddedLineIsRemovedFromTheNote()
    {
        using var drawing = new Drawing(OpenRight);
        var model = drawing.Model;
        drawing.Prepare();
        drawing.Press("RailLineButton");
        drawing.Click(100, 0);
        drawing.Click(100, 60);
        drawing.Click(30, 20);
        drawing.Click(60, 35);
        drawing.Settle();
        Assert.Equal(2, model.AddedEntities.Count);
        while (!model.CanDeselect) drawing.Press(model.IsReviewOpen ? "NextProblemButton" : "ShowProblemButton");
        drawing.Press("DeselectButton");
        drawing.Settle();
        Assert.Single(model.AddedEntities);
        Assert.Equal(6000, Area(model), 6);
    }

    private static double Area(CadImportWorkspaceViewModel model) => model.Section?.GeometryProperties.Area.SquareMillimeters ?? double.NaN;

    private sealed class Drawing : IDisposable
    {
        private readonly DesktopControlEnvironment environment = new();
        private readonly UiCultureScope culture = new("de-DE");
        private readonly double origin;
        private readonly Pointer mouse = new(1, PointerType.Mouse, true);

        internal Drawing(string lines, double origin = 0, string? circle = null)
        {
            this.origin = origin;
            Window = new CadImportPreviewWindow();
            Window.Show();
            Load(lines, circle);
        }

        internal CadImportPreviewWindow Window { get; }
        internal CadImportWorkspaceViewModel Model => Window.Model;
        internal CadPreviewCanvas Canvas => Named<CadPreviewCanvas>("DrawingCanvas");
        internal ImportEntityId Entity(int line) => Model.Geometry!.Strokes[line].Entity;

        internal void Load(string lines, string? circle = null)
        {
            string At(string value) => (double.Parse(value, CultureInfo.InvariantCulture) + origin).ToString("R", CultureInfo.InvariantCulture);
            var text = new StringBuilder("0|SECTION|2|HEADER|9|$ACADVER|1|AC1015|0|ENDSEC|0|SECTION|2|ENTITIES|");
            int id = 0x100;
            foreach (string line in lines.Split('|'))
                if (line.Split(' ') is [var x1, var y1, var x2, var y2])
                    text.Append(CultureInfo.InvariantCulture, $"0|LINE|5|{id++:X}|100|AcDbEntity|8|0|100|AcDbLine|10|{At(x1)}|20|{At(y1)}|30|0|11|{At(x2)}|21|{At(y2)}|31|0|");
            if (circle?.Split(' ') is [var x, var y, var radius])
                text.Append(CultureInfo.InvariantCulture, $"0|CIRCLE|5|{id:X}|100|AcDbEntity|8|0|100|AcDbCircle|10|{At(x)}|20|{At(y)}|30|0|40|{radius}|");
            using var stream = new MemoryStream(Encoding.ASCII.GetBytes((text + "0|ENDSEC|0|EOF|").Replace('|', '\n')));
            Complete(Window.LoadDrawingAsync(CadReaders.CreateDefault().Read(stream, CadFormat.Dxf, TestContext.Current.CancellationToken)));
            Relayout();
        }

        /// <summary>Selects the whole drawing and prepares it.</summary>
        internal void Prepare()
        {
            Model.SetSelection(Model.Geometry!.Strokes.Select(stroke => stroke.Entity));
            Complete(Window.PrepareAsync());
            Relayout();
        }

        internal T Named<T>(string name) where T : Control =>
            Assert.Single(Window.GetLogicalDescendants().OfType<T>(), control => control.Name == name);

        internal void Press(string name)
        {
            var button = Named<Button>(name);
            Assert.True(button.IsEffectivelyEnabled, name);
            button.Command!.Execute(button.CommandParameter);
        }

        internal void Key(Key key, KeyModifiers modifiers) =>
            Canvas.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = key, KeyModifiers = modifiers });

        // Positions are given in the drawing, with a deviation in pixels.
        private Point Screen(double x, double y, double dx, double dy) => Canvas.TranslatePoint(new(
            (x + origin) * Canvas.Zoom + Canvas.Offset.X + dx, Canvas.Offset.Y - (y + origin) * Canvas.Zoom + dy), Window)!.Value;

        internal void Move(double x, double y, double dx = 0, double dy = 0, KeyModifiers modifiers = KeyModifiers.None) =>
            Canvas.RaiseEvent(new PointerEventArgs(InputElement.PointerMovedEvent, Canvas, mouse, Window, Screen(x, y, dx, dy), 0,
                new PointerPointProperties(), modifiers));

        /// <summary>Moves to a position of the canvas itself.</summary>
        internal void MoveTo(Point at) => Canvas.RaiseEvent(new PointerEventArgs(InputElement.PointerMovedEvent, Canvas, mouse, Window,
            Canvas.TranslatePoint(at, Window)!.Value, 0, new PointerPointProperties(), KeyModifiers.None));

        internal void Leave() => Canvas.RaiseEvent(new PointerEventArgs(InputElement.PointerExitedEvent, Canvas, mouse, Window, default, 0,
            new PointerPointProperties(), KeyModifiers.None));

        internal void Pointer(double x, double y, bool press, double dx = 0, double dy = 0, MouseButton button = MouseButton.Left)
        {
            bool left = button == MouseButton.Left;
            var at = Screen(x, y, dx, dy);
            if (press)
                Canvas.RaiseEvent(new PointerPressedEventArgs(Canvas, mouse, Window, at, 0,
                    new PointerPointProperties(left ? RawInputModifiers.LeftMouseButton : RawInputModifiers.MiddleMouseButton,
                        left ? PointerUpdateKind.LeftButtonPressed : PointerUpdateKind.MiddleButtonPressed), KeyModifiers.None, 1));
            else
                Canvas.RaiseEvent(new PointerReleasedEventArgs(Canvas, mouse, Window, at, 0,
                    new PointerPointProperties(RawInputModifiers.None, left ? PointerUpdateKind.LeftButtonReleased : PointerUpdateKind.MiddleButtonReleased),
                    KeyModifiers.None, button));
        }

        internal void Click(double x, double y, double dx = 0, double dy = 0)
        {
            Pointer(x, y, press: true, dx, dy);
            Pointer(x, y, press: false, dx, dy);
        }

        /// <summary>Waits until the drawing contains the last change and the preparation that follows from it is done.</summary>
        internal void Settle()
        {
            Complete(Model.Rebuilding);
            Complete(Model.Running);
            Relayout();
        }

        internal void Complete(Task task)
        {
            var clock = Stopwatch.StartNew();
            while (!task.IsCompleted && clock.Elapsed < TimeSpan.FromSeconds(5))
            {
                Dispatcher.UIThread.RunJobs();
                Thread.Yield();
            }
            Assert.True(task.IsCompletedSuccessfully, task.Exception?.ToString() ?? "The background CAD operation did not complete.");
        }

        private void Relayout()
        {
            DesktopControlEnvironment.ArrangeSection(Window, 1301, 801);
            DesktopControlEnvironment.ArrangeSection(Window, 1300, 800);
        }

        public void Dispose()
        {
            Window.Close();
            culture.Dispose();
            environment.Dispose();
        }
    }
}
