using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using SpanDraft.Desktop;
using SpanDraft.Desktop.Controls;
using SpanDraft.Import;
using Xunit;

namespace SpanDraft.Tests;

/// <summary>What the preparation corrected by itself, as a number in the panel and as marks in the drawing.</summary>
[Collection("Avalonia")]
public sealed class CadCorrectionMarkTests
{
    // The upper corner on the right lacks 0.006 mm of the side, the lower one on the left is 0.004 mm too short in the side below.
    // Both are closed without a question. The two ends of the void lie beside each other and meet in the middle.
    private const string Plate = "0.004 0 100 0|100 0 100 59.994|100 60 0 60|0 60 0 0|40 20 60 20|60 20 60 40|60 40 40 40|40 40 40 20";
    private const string Other = "|200 0 240 0|240 0 240 60|240 60 200 60|200 60 200 0";

    [Theory]
    [InlineData("de-DE", "Automatische Korrekturen", "Korrekturstellen anzeigen", "Elemente verlängert oder gekürzt", "Verschiebung: 0,006 mm")]
    [InlineData("en-US", "Automatic corrections", "Show corrected places", "Elements lengthened or shortened", "Displacement: 0.006 mm")]
    public void ThePanelCountsAndTheMarksExplainOnlyOnRequest(string language, string heading, string option, string what, string way)
    {
        using var drawing = Corrected(language);
        var (model, canvas) = (drawing.Model, drawing.Canvas);
        Assert.Equal((2, true, false), (model.CorrectionCount, model.HasCorrections, model.ShowsCorrections));
        Assert.Equal("2", drawing.Named<TextBlock>("CorrectionsValue").Text);
        Assert.Contains(drawing.Named<Grid>("CorrectionsRow").Children.OfType<TextBlock>(), text => text.Text == heading);
        var eye = drawing.Named<ToggleButton>("ShowCorrectionsButton");
        Assert.True(eye.IsEffectivelyVisible && eye.IsChecked == false);
        Assert.Equal((option, option), (AutomationProperties.GetName(eye), ToolTip.GetTip(eye)));
        // The number stays on the edge of the other numbers, and the row is no higher than the others.
        TextBlock[] numbers = [drawing.Named<TextBlock>("SelectedElementsValue"), drawing.Named<TextBlock>("CorrectionsValue")];
        Assert.Single(numbers.Select(number => Math.Round(number.TranslatePoint(new(number.Bounds.Width, 0), drawing.Window)!.Value.X, 2)).Distinct());
        Assert.Single(numbers.Select(number => ((Control)number.Parent!).Bounds.Height).Distinct());
        // Without the option nothing is marked or explained.
        Assert.Empty(canvas.Marks);
        drawing.Move(100, 60);
        Assert.False(drawing.Named<Border>("CorrectionLabel").IsVisible);

        // Crossed out while hidden, open while shown.
        Assert.Equal((false, true), Icons());
        eye.IsChecked = true;
        Assert.Equal((true, false), Icons());
        Assert.NotEqual(option, ToolTip.GetTip(eye));
        Assert.Equal(new Point[] { new(0, 0), new(100, 60) }, canvas.Marks.Select(mark => new Point(mark[0].At.X, mark[0].At.Y)).OrderBy(at => at.X));
        drawing.Move(100, 60, dx: 3);
        Assert.True(drawing.Named<Border>("CorrectionLabel").IsVisible);
        Assert.Equal((what, way), (drawing.Named<TextBlock>("CorrectionKindText").Text, drawing.Named<TextBlock>("CorrectionWayText").Text));
        drawing.Move(50, 50);
        Assert.False(drawing.Named<Border>("CorrectionLabel").IsVisible);
        drawing.Move(100, 60);
        drawing.Leave();
        Assert.False(drawing.Named<Border>("CorrectionLabel").IsVisible);

        (bool, bool) Icons() => (drawing.Named<PathIcon>("CorrectionsShownIcon").IsVisible, drawing.Named<PathIcon>("CorrectionsHiddenIcon").IsVisible);
    }

    [Fact]
    public void ShowingTheMarksChangesNothingElse()
    {
        using var drawing = Corrected();
        var (model, canvas) = (drawing.Model, drawing.Canvas);
        var section = model.Section;
        var before = State();
        model.ShowsCorrections = true;
        drawing.Move(100, 60);
        Assert.Equal(before, State());
        Assert.Same(section, model.Section);
        Assert.True(model.Running.IsCompleted);
        // A click on a mark means what it means without it.
        drawing.Click(100, 60, dx: 1, dy: -1);
        drawing.Settle();
        var clicked = State();
        CadEditHistoryTests.Undo(drawing);
        drawing.Settle();
        model.ShowsCorrections = false;
        drawing.Click(100, 60, dx: 1, dy: -1);
        drawing.Settle();
        Assert.Equal(clicked, State());

        (string, double, bool, bool, bool, string, double, Vector, int) State() => (string.Join(' ', model.SelectedEntities.Select(id => id.Entity.Value).Order()),
            drawing.Area, model.CanApply, model.CanUndoEdit, model.CanResetEdits, model.StatusText, canvas.Zoom, canvas.Offset, model.Problems.Count);
    }

    [Fact]
    public void TheMarksStayAtTheirPlacesWhenTheDrawingIsMovedTurnedAndMirrored()
    {
        using var drawing = Corrected();
        var (model, canvas) = (drawing.Model, drawing.Canvas);
        model.ShowsCorrections = true;
        foreach (var command in new[] { model.TurnLeftCommand, model.MirrorSidewaysCommand, model.TurnRightCommand, model.MirrorUprightCommand })
        {
            command.Execute(null);
            drawing.Settle();
            canvas.ZoomBy(true);
            Assert.Equal(2, canvas.Marks.Count);
            drawing.Move(100, 60);
            Assert.Equal(new Point(100, 60), Shown());
            drawing.Move(0, 0);
            Assert.Equal(new Point(0, 0), Shown());
        }

        Point? Shown() => canvas.HoveredCorrection is [var correction, ..] ? new(correction.At.X, correction.At.Y) : null;
    }

    [Fact]
    public void PlacesThatCannotBeToldApartShareOneMark()
    {
        using var drawing = Corrected();
        var canvas = drawing.Canvas;
        drawing.Model.ShowsCorrections = true;
        while (canvas.Zoom > .05) canvas.ZoomBy(false);
        Assert.Equal(2, Assert.Single(canvas.Marks).Length);
        drawing.Move(canvas.Marks[0][0].At.X, canvas.Marks[0][0].At.Y);
        Assert.Equal("2 Stellen: Elemente verlängert oder gekürzt", drawing.Named<TextBlock>("CorrectionKindText").Text);
        Assert.Equal("Größte Verschiebung: 0,006 mm", drawing.Named<TextBlock>("CorrectionWayText").Text);
        while (canvas.Zoom < 1) canvas.ZoomBy(true);
        Assert.Equal(2, canvas.Marks.Count);
    }

    [Fact]
    public void TheMarksFollowTheSelectionAndTheRowsDoNotJumpMeanwhile()
    {
        using var drawing = Corrected();
        var (model, canvas) = (drawing.Model, drawing.Canvas);
        model.ShowsCorrections = true;
        // As long as the click is calculated in silence.
        drawing.Click(50, 30);
        Assert.False(model.CanApply);
        Assert.Equal((2, true), (model.CorrectionCount, model.ShowsHoles));
        drawing.Settle();
        Assert.Equal(6000, drawing.Area, 1);
        Assert.Equal((2, true), (model.CorrectionCount, model.ShowsHoles));
        // The other profile is exact: there is nothing to tell, and the choice of the user waits.
        drawing.Click(220, 30);
        drawing.Settle();
        Assert.False(model.HasCorrections || drawing.Named<Grid>("CorrectionsRow").IsEffectivelyVisible);
        Assert.Empty(canvas.Marks);
        CadEditHistoryTests.Undo(drawing);
        drawing.Settle();
        Assert.Equal((2, 2), (model.CorrectionCount, canvas.Marks.Count));
        model.ClearSelection();
        drawing.Settle();
        Assert.False(model.HasCorrections);
        Assert.Empty(canvas.Marks);
        // Another file starts without them.
        drawing.Load(Plate);
        Assert.False(model.ShowsCorrections);
    }

    [Fact]
    public void AGapTheUserHasClosedIsNoAutomaticCorrection()
    {
        using var drawing = new CadImportDrawing("0 0 100 0|100 0 100 59.95|100 60 0 60|0 59.996 0 0");
        drawing.Tolerances("0,1", "0,1");
        drawing.Prepare();
        var model = drawing.Model;
        Assert.Equal(1, model.CorrectionCount);
        Assert.True(model.CanCloseGap);
        drawing.Press("CloseGapButton");
        drawing.Settle();
        Assert.True(model.CanApply);
        Assert.Equal(1, model.CorrectionCount);
    }

    private static CadImportDrawing Corrected(string language = "de-DE")
    {
        var drawing = new CadImportDrawing(Plate + Other, language: language);
        string limit = language == "de-DE" ? "0,01" : "0.01";
        drawing.Tolerances(limit, limit);
        drawing.Click(5, 5);
        drawing.Settle();
        Assert.True(drawing.Model.CanApply, drawing.Model.StatusText);
        return drawing;
    }
}
