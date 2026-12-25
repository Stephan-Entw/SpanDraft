using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using SpanDraft.Desktop;
using SpanDraft.Desktop.ViewModels;
using Xunit;

namespace SpanDraft.Tests;

/// <summary>What part of the drawing is visible once the section is finished, and when that changes.</summary>
[Collection("Avalonia")]
public sealed class CadSectionViewTests
{
    // An upright rectangle 20 x 120 with two holes, and far apart from it the frame of the sheet.
    private const string Outline = "0 0 20 0|20 0 20 120|20 120 0 120|0 120 0 0";
    private const string Holes = "|5 10 15 10|15 10 15 30|15 30 5 30|5 30 5 10|5 90 15 90|15 90 15 110|15 110 5 110|5 110 5 90";
    private const string Sheet = "|-300 -100 700 -100|700 -100 700 600|700 600 -300 600|-300 600 -300 -100";

    [Fact]
    public void TheFinishedSectionIsShownWithAMarginAndTheRestOfTheDrawingMayLieOutside()
    {
        using var drawing = Opened();
        var canvas = drawing.Canvas;
        double sheet = canvas.Zoom;
        Prepare(drawing);
        // Also beside the result column, which has just appeared.
        AssertSectionFitted(canvas, drawing.Model);
        Assert.True(canvas.Zoom > 3 * sheet);
        Assert.False(new Rect(canvas.Bounds.Size).Contains(canvas.Screen(new(-300, -100))));

        // It stays whole in a window of another size.
        DesktopControlEnvironment.ArrangeSection(drawing.Window, 1100, 650);
        AssertSectionFitted(canvas, drawing.Model);
    }

    [Fact]
    public void TheButtonAndTheKeyStillShowTheWholeDrawingAndItStays()
    {
        using var drawing = Opened();
        var (model, canvas) = (drawing.Model, drawing.Canvas);
        foreach (bool key in new[] { false, true })
        {
            Prepare(drawing);
            AssertSectionFitted(canvas, model);
            if (key) drawing.Key(Key.D0, KeyModifiers.None);
            else drawing.Named<Button>("RailFitButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            AssertSheetVisible();
            DesktopControlEnvironment.ArrangeSection(drawing.Window, 1100, 650);
            AssertSheetVisible();
            var view = (canvas.Zoom, canvas.Offset);
            model.TurnLeftCommand.Execute(null);
            Assert.Equal(view, (canvas.Zoom, canvas.Offset));
            model.TurnRightCommand.Execute(null);
        }

        void AssertSheetVisible()
        {
            var room = new Rect(canvas.Bounds.Size);
            Assert.All(new Point[] { new(-300, -100), new(700, -100), new(700, 600), new(-300, 600) }, corner => Assert.True(room.Contains(canvas.Screen(corner))));
        }
    }

    [Fact]
    public void AFinishedSectionStaysWholeWhenItIsTurnedMirroredOrTakenBack()
    {
        using var drawing = Opened();
        var (model, canvas) = (drawing.Model, drawing.Canvas);
        Prepare(drawing);
        double upright = canvas.Zoom;
        Step(() => model.TurnLeftCommand.Execute(null));
        // Lying it has more room in the width: only fitting it again makes use of that.
        Assert.NotEqual(upright, canvas.Zoom, 1e-3);
        Step(() => model.MirrorSidewaysCommand.Execute(null));
        Step(() => { model.AngleText = "33"; Assert.True(model.ConfirmAngle()); });
        Step(() => model.UndoEditCommand.Execute(null));
        Step(() => model.RedoEditCommand.Execute(null));
        Step(() => model.ResetEditsCommand.Execute(null));
        Assert.Equal(upright, canvas.Zoom, 1e-9);

        void Step(Action change)
        {
            change();
            Assert.True(model.CanApply);
            AssertSectionFitted(canvas, model);
        }
    }

    [Theory]
    [InlineData("button")]
    [InlineData("wheel")]
    [InlineData("pan")]
    public void AViewTheUserHasChosenIsNeverFittedAgain(string way)
    {
        using var drawing = Opened();
        var (model, canvas) = (drawing.Model, drawing.Canvas);
        Prepare(drawing);
        if (way == "button") drawing.Named<Button>("RailZoomOutButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        else if (way == "wheel") canvas.RaiseEvent(new PointerWheelEventArgs(canvas, new Pointer(7, PointerType.Mouse, true), drawing.Window, new(400, 400), 0, new PointerPointProperties(), KeyModifiers.None, new(0, 1)));
        else
        {
            drawing.Pointer(10, 60, press: true, button: MouseButton.Middle);
            drawing.Move(14, 66);
            drawing.Pointer(14, 66, press: false, button: MouseButton.Middle);
        }
        var view = (canvas.Zoom, canvas.Offset);
        foreach (var command in new[] { model.TurnLeftCommand, model.MirrorUprightCommand, model.UndoEditCommand, model.RedoEditCommand, model.ResetEditsCommand })
        {
            command.Execute(null);
            Assert.Equal(view, (canvas.Zoom, canvas.Offset));
        }
        double zoom = canvas.Zoom;
        DesktopControlEnvironment.ArrangeSection(drawing.Window, 1100, 650);
        Assert.Equal(zoom, canvas.Zoom);

        // Asking for the section again is asking to see it.
        Prepare(drawing);
        AssertSectionFitted(canvas, model);
    }

    [Fact]
    public void SelectingFurtherElementsLeavesTheViewAlone()
    {
        using var drawing = Opened();
        var (model, canvas) = (drawing.Model, drawing.Canvas);
        Prepare(drawing);
        var view = (canvas.Zoom, canvas.Offset);
        foreach (int hole in new[] { 4, 8 })
        {
            double area = drawing.Area;
            model.Click(model.Geometry!.Strokes[hole].Entity, model.Geometry.Strokes[hole].Curve);
            Assert.Equal(view, (canvas.Zoom, canvas.Offset));
            drawing.Complete(model.Running);
            Assert.Equal(area - 200, drawing.Area, 1e-6);
            Assert.Equal(view, (canvas.Zoom, canvas.Offset));
        }
        // The next turn shows it completely all the same.
        model.TurnLeftCommand.Execute(null);
        AssertSectionFitted(canvas, model);
    }

    [Fact]
    public void ASelectionThatChangesTheOuterDimensionsLeavesTheViewAloneToo()
    {
        using var drawing = Opened();
        var (model, canvas) = (drawing.Model, drawing.Canvas);
        Prepare(drawing);
        // The frame of the sheet becomes the outer contour, with the rectangle as its hole.
        var view = (canvas.Zoom, canvas.Offset);
        Frame(1000);
        // The next turn shows the larger section completely.
        model.TurnLeftCommand.Execute(null);
        AssertSectionFitted(canvas, model);
        // Without the frame again, in a view the user has chosen.
        canvas.ZoomBy(true);
        view = (canvas.Zoom, canvas.Offset);
        Frame(120);

        void Frame(double width)
        {
            model.Click(model.Geometry!.Strokes[12].Entity, model.Geometry.Strokes[12].Curve);
            drawing.Complete(model.Running);
            Assert.NotNull(model.Section);
            Assert.Equal(width, model.SectionBounds!.Value.MaxX - model.SectionBounds.Value.MinX, 1e-6);
            Assert.Equal(view, (canvas.Zoom, canvas.Offset));
        }
    }

    [Fact]
    public void WithoutAFinishedSectionTheViewWaitsForTheNextOne()
    {
        using var drawing = Opened();
        var (model, canvas) = (drawing.Model, drawing.Canvas);
        Prepare(drawing);
        var view = (canvas.Zoom, canvas.Offset);
        // The section is being examined again: it is not finished at the moment, so turning keeps the view.
        using (var gate = new CadWorkGate(model))
        {
            model.Click(model.Geometry!.Strokes[4].Entity, model.Geometry.Strokes[4].Curve);
            model.TurnLeftCommand.Execute(null);
            Assert.Null(model.Section);
            Assert.Equal(view, (canvas.Zoom, canvas.Offset));
        }
        drawing.Complete(model.Running);
        Assert.NotNull(model.Section);
        AssertSectionFitted(canvas, model);
    }

    [Fact]
    public void ASelectionThatIsNoSectionYetIsNotFitted()
    {
        using var drawing = Opened();
        var (model, canvas) = (drawing.Model, drawing.Canvas);
        var view = (canvas.Zoom, canvas.Offset);
        Select(drawing, 4);
        Assert.Equal(view, (canvas.Zoom, canvas.Offset));
        model.TurnLeftCommand.Execute(null);
        Assert.Equal(view, (canvas.Zoom, canvas.Offset));
        Assert.Null(model.SectionBounds);
    }

    private static CadImportDrawing Opened() => new(Outline + Holes + Sheet);

    private static void Select(CadImportDrawing drawing, int lines) =>
        drawing.Model.SetSelection(drawing.Model.Geometry!.Strokes.Take(lines).Select(stroke => stroke.Entity));

    // The outline without the holes and the sheet.
    private static void Prepare(CadImportDrawing drawing)
    {
        Select(drawing, 4);
        drawing.Complete(drawing.Window.PrepareAsync());
        drawing.Settle();
        Assert.NotNull(drawing.Model.Section);
    }

    /// <summary>The selection lies in the middle, and in the direction that limits it, it leaves exactly the margin free.</summary>
    internal static void AssertSectionFitted(CadPreviewCanvas canvas, CadImportWorkspaceViewModel model)
    {
        var points = model.Geometry!.Strokes.Where(stroke => model.SelectedEntities.Contains(stroke.Entity)).SelectMany(stroke => stroke.Points).Select(canvas.Screen).ToArray();
        double left = points.Min(p => p.X), right = canvas.Bounds.Width - points.Max(p => p.X), top = points.Min(p => p.Y), bottom = canvas.Bounds.Height - points.Max(p => p.Y);
        Assert.Equal(left, right, 1e-6);
        Assert.Equal(top, bottom, 1e-6);
        double side = left / canvas.Bounds.Width, edge = top / canvas.Bounds.Height;
        Assert.InRange(Math.Min(side, edge), .1, .15);
        Assert.True(side > .12 - 1e-9 && edge > .12 - 1e-9);
    }
}
