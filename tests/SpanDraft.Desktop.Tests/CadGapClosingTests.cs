using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using SpanDraft.Desktop;
using SpanDraft.Desktop.ViewModels;
using SpanDraft.Import;
using Xunit;

namespace SpanDraft.Tests;

/// <summary>Closing a gap from the note beside it, and drawing towards a corner that is not there yet.</summary>
[Collection("Avalonia")]
public sealed class CadGapClosingTests
{
    // A plate 100 x 60 without its upper right corner of 8 x 8.
    private const string Cut = "0 0 100 0|100 0 100 52|92 60 0 60|0 60 0 0";
    private const double Round = 6000 - (1 - Math.PI / 4) * 64;

    [Theory]
    [InlineData("BridgeButton", 5968, 1, "Gerade Linie, 11,3 mm", 0)]
    [InlineData("CornerButton", 6000, 2, "Ecke, 8 mm und 8 mm", 0)]
    [InlineData("CurveButton", Round, 1, "Bogen ohne Knick, R 8 mm", 0)]
    [InlineData("CornerButton", 6000, 2, "Ecke, 8 mm und 8 mm", 4_500_000.1)]   // national grid coordinates
    [InlineData("CurveButton", Round, 1, "Bogen ohne Knick, R 8 mm", 4_500_000.1)]
    public void EachWayShowsWhatItAddsAndClosesTheGapInOneStep(string button, double area, int elements, string text, double origin)
    {
        using var drawing = new CadImportDrawing(Cut, origin);
        var (model, canvas) = (drawing.Model, drawing.Canvas);
        drawing.Prepare();
        Assert.Equal(("Lücke 11,3 mm", "Automatisch verbinden mit:"), (model.ProblemTitle, model.ProblemDetail));
        Assert.Equal("Bogen", drawing.Named<Button>("CurveButton").Content);
        Assert.False(drawing.Named<Button>("CloseGapButton").IsVisible);
        Assert.Empty(canvas.GapPreview);

        Assert.True(drawing.Named<Button>(button).Focus());
        Assert.Equal(text, model.ProblemDetail);
        var shown = canvas.GapPreview.ToArray();
        Assert.Equal(new[] { new Point(origin + 100, origin + 52), new(origin + 92, origin + 60) }, new[] { shown[0], shown[^1] }.OrderByDescending(point => point.X));
        // Nothing is added by looking at it.
        Assert.Empty(model.AddedEntities);
        drawing.Named<Button>("ReviewCloseButton").Focus();
        Assert.Equal((0, "Automatisch verbinden mit:"), (canvas.GapPreview.Count, model.ProblemDetail));

        drawing.Press(button);
        drawing.Press(button);
        drawing.Settle();
        Assert.Equal(area, drawing.Area, 1e-3);
        Assert.Equal(elements, model.AddedEntities.Count);
        Assert.Empty(canvas.GapPreview);
        Assert.False(model.IsReviewOpen);
        // What was shown is what was added.
        var added = model.Geometry!.Strokes.Where(stroke => model.AddedEntities.Contains(stroke.Entity)).SelectMany(stroke => stroke.Points).ToArray();
        if (button != "CurveButton")
        {
            // The ends of the file themselves, however far from the origin.
            Assert.Contains(model.Geometry.Strokes[1].Points[1], added);
            Assert.Contains(model.Geometry.Strokes[2].Points[0], added);
        }
        Assert.All(shown, point => Assert.InRange(added.Min(other => Point.Distance(point, other)), 0, .2));

        CadEditHistoryTests.Undo(drawing);
        drawing.Settle();
        Assert.Empty(model.AddedEntities);
        Assert.False(model.CanUndoEdit);
        CadEditHistoryTests.Redo(drawing);
        drawing.Settle();
        Assert.Equal(area, drawing.Area, 1e-3);
    }

    [Fact]
    public void AnArcThatContinuesAnArcIsFoundAsWell()
    {
        // Half of the rounding is there already.
        string arc = string.Create(CultureInfo.InvariantCulture, $"0|ARC|5|200|100|AcDbEntity|8|0|100|AcDbCircle|10|92|20|52|30|0|40|8|100|AcDbArc|50|0|51|45|");
        using var drawing = new CadImportDrawing(Cut, raw: arc);
        var model = drawing.Model;
        drawing.Prepare();
        Assert.Equal("Bogen", model.CurveText);
        // A corner belongs to straight lines only.
        Assert.False(model.CanAddCorner);
        drawing.Press("CurveButton");
        drawing.Settle();
        Assert.Equal(Round, drawing.Area, 1e-3);
    }

    [Fact]
    public void WithoutASmoothArcOneClickInTheDrawingSetsTheCurvature()
    {
        using var drawing = new CadImportDrawing("0 0 100 0|100 0 100 40|92 60 0 60|0 60 0 0");
        var model = drawing.Model;
        drawing.Prepare();
        Assert.Equal("Bogen …", model.CurveText);
        Assert.True(model.CanAddCorner);
        drawing.Named<Button>("CurveButton").Focus();
        Assert.Equal((0, "Bogen, Wölbung danach anklicken"), (drawing.Canvas.GapPreview.Count, model.ProblemDetail));

        // Escape and undo do without it, and the tool from before is active again.
        foreach (var leave in new Action[] { () => drawing.Key(Key.Escape, KeyModifiers.None), () => CadEditHistoryTests.Undo(drawing), () => drawing.Press("ShowProblemMenuItem") })
        {
            drawing.Press("CurveButton");
            Assert.True(model.IsArcMode && model.IsReviewOpen);
            Assert.Equal("Wölbung in der Zeichnung anklicken.", model.ProblemDetail);
            leave();
            Assert.True(model.IsElementMode && model.IsReviewOpen);
            Assert.NotEqual("Wölbung in der Zeichnung anklicken.", model.ProblemDetail);
            Assert.Empty(model.AddedEntities);
        }

        drawing.Press("CurveButton");
        drawing.Move(99, 53);
        Assert.Equal(new Point[] { new(92, 60), new(100, 40) }, new[] { model.Sketch!.Points[0], model.Sketch.Points[^1] }.OrderBy(point => point.X));
        drawing.Click(99, 53);
        drawing.Settle();
        Assert.Single(model.AddedEntities);
        Assert.InRange(drawing.Area, 5921, 5999);
        Assert.True(model.IsContourMode);
        Assert.False(model.IsReviewOpen);
    }

    [Theory]
    [InlineData("100 0 0 0|0 0 0 60|0 60 100 60", false, "Bogen")]                  // a missing end face: the sides are parallel
    [InlineData("0 0 100 0|100 0 100 52|100 60 0 60|0 60 0 0", false, "Bogen …")]   // the straight line leads to the corner already
    [InlineData("0 0 100 0|100 0 100 52|99.999 60 0 60|0 60 0 0", false, "Bogen …")] // nearly so
    [InlineData("0 10 0 0|0 0 100 0|100 9 0 10", false, "Bogen …")]                 // they meet far away
    [InlineData("0 0 10 0|10 0 20 10|-10 10 0 0", false, "Bogen …")]                // a smooth arc would be more than half a circle
    [InlineData("0 0 100 0|100 0 99.9 30|100 32 0 60|0 60 0 0", false, "Bogen …")]  // the extensions do not meet
    [InlineData("0 0 100 0|100 0 101 30|100 32 0 34|0 34 0 0", true, "Bogen …")]
    public void ACornerIsOfferedOnlyWhereTheLinesMeet(string lines, bool corner, string arc)
    {
        using var drawing = new CadImportDrawing(lines);
        drawing.Prepare();
        Assert.True(drawing.Model.CanBridge);
        Assert.Equal((corner, arc), (drawing.Model.CanAddCorner, drawing.Model.CurveText));
        Assert.Equal(corner, drawing.Named<Button>("CornerButton").IsVisible);
    }

    [Fact]
    public void ASmallGapIsMergedInsteadOfGettingACorner()
    {
        using var drawing = new CadImportDrawing("0 0 100 0|100 0 100 59.96|99.96 60 0 60|0 60 0 0");
        var model = drawing.Model;
        drawing.Tolerances("0,1", "0,2");
        drawing.Prepare();
        Assert.True(model.CanCloseGap && model.CanBridge && !model.CanAddCorner);
        drawing.Named<Button>("CloseGapButton").Focus();
        Assert.Equal("Vorhandene Linien treffen sich", model.ProblemDetail);
        Assert.Equal(3, drawing.Canvas.GapPreview.Count);
        Assert.InRange(Point.Distance(new(100, 60), drawing.Canvas.GapPreview[1]), 0, 1e-6);
        drawing.Press("CloseGapButton");
        drawing.Settle();
        Assert.Equal(6000, drawing.Area, 1e-3);
        Assert.Empty(model.AddedEntities);
    }

    [Fact]
    public void DrawingSnapsToTheCornerWhereOpenLinesWouldMeet()
    {
        // The dimension line beside the plate ends freely, but it is not selected.
        using var drawing = new CadImportDrawing(Cut + "|80 80 90 70");
        var model = drawing.Model;
        model.SetSelection(Enumerable.Range(0, 4).Select(drawing.Entity));
        drawing.Press("RailLineButton");
        drawing.Click(100, 52);
        drawing.Move(100, 60, 5, 4);
        Assert.Equal((CadSnapKind.Corner, new PlacedPoint(100, 60, 0)), (model.Sketch!.Snap, model.Sketch.Marker));
        Assert.Equal(new Point[] { new(92, 60), new(100, 52) }, model.Sketch.Guides.OrderBy(point => point.X));
        Assert.Equal("8 mm", model.SketchMeasure);
        // A point that exists comes first, and away from the corner there is none.
        drawing.Move(92, 60, 2, 2);
        Assert.Equal(CadSnapKind.Endpoint, model.Sketch.Snap);
        Assert.Empty(model.Sketch.Guides);
        drawing.Move(110, 50);
        Assert.Equal((CadSnapKind.None, 0), (model.Sketch.Snap, model.Sketch.Guides.Length));

        drawing.Click(100, 60, -4, 3);
        drawing.Settle();
        drawing.Click(100, 60, -4, 3);
        drawing.Click(92, 60);
        drawing.Settle();
        drawing.Press("RailContourButton");
        model.SetSelection(model.SelectedEntities.ToArray());
        drawing.Complete(drawing.Window.PrepareAsync());
        Assert.Equal(6000, drawing.Area, 1e-6);
        // Both lines share the corner exactly.
        Assert.Equal(2, model.Geometry!.Strokes.Count(stroke => stroke.Points.Contains(new Point(100, 60))));
    }

    [Fact]
    public void AnEndThatExistsComesBeforeTheCornerBesideIt()
    {
        using var drawing = new CadImportDrawing(Cut + "|100.3 60 120 75");
        var model = drawing.Model;
        model.SetSelection(Enumerable.Range(0, 4).Select(drawing.Entity));
        drawing.Press("RailLineButton");
        drawing.Move(100, 60);
        Assert.Equal((CadSnapKind.Endpoint, new PlacedPoint(100.3, 60, 0)), (model.Sketch!.Snap, model.Sketch.Marker));
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("en-US")]
    public void TheNoteStaysShortWithAllAnswersInOneRow(string language)
    {
        string point = language == "de-DE" ? "," : ".";
        foreach (string lines in new[]
        {
            Cut, "0 0 100 0|100 0 100 40|92 60 0 60|0 60 0 0", "0 0 100 0|100 0 100 59.96|99.96 60 0 60|0 60 0 0",
            "0 0 100 0|100 0 100 60|100 60 0 60|0 60 0 0|100 60 130 90", "0 0 100 0|100 0 100 60|100 60 0 60|0 60 0 0|50 20 60 30",
            "0 0 100 0|100 0 100 60|100 60 0 60|0 60 0 0|100 60 130 90|130 90 160 90",
        })
        {
            using var drawing = new CadImportDrawing(lines, language: language);
            drawing.Tolerances($"0{point}1", $"0{point}2");
            drawing.Prepare();
            var flyout = drawing.Named<Border>("ReviewFlyout");
            var answers = drawing.Named<StackPanel>("ReviewAnswers").Children.OfType<Button>().Where(button => button.IsVisible).ToArray();
            Assert.InRange(answers.Length, 1, 3);
            var row = answers.Prepend(drawing.Named<Button>("ReviewCloseButton")).Select(button =>
            {
                var at = button.TranslatePoint(default, flyout)!.Value;
                Assert.True(button.Bounds.Width >= button.DesiredSize.Width - .5, $"{button.Content}");
                return new Rect(at, button.Bounds.Size);
            }).ToArray();
            Assert.Single(row.Select(button => button.Y).Distinct());
            // Equal answers look equal, and the text of the quieter button stands in line with the note above it.
            Assert.Single(row.Skip(1).Select(button => Math.Round(button.Width, 1)).Distinct());
            var close = drawing.Named<Button>("ReviewCloseButton");
            Assert.Contains("ghost", close.Classes);
            Assert.Equal(drawing.Named<TextBlock>("ReviewDetail").TranslatePoint(default, flyout)!.Value.X, row[0].X + close.BorderThickness.Left + close.Padding.Left, 1);
            Assert.Equal(24, drawing.Named<Grid>("ReviewHeader").Bounds.Height, 1);
            for (int i = 1; i < row.Length; i++) Assert.True(row[i].X >= row[i - 1].Right + 7.9, $"{lines} {row[i - 1]} {row[i]}");
            Assert.True(row[^1].Right <= flyout.Bounds.Width - 16 + .5, $"{lines} {row[^1]}");
            Assert.Single(drawing.Named<TextBlock>("ReviewTitle").TextLayout.TextLines);
            foreach (var way in new CadGapClosing?[] { null, CadGapClosing.Merge, CadGapClosing.Line, CadGapClosing.Corner, CadGapClosing.Arc })
            {
                drawing.Model.PreviewGap(way);
                drawing.Relayout();
                Assert.Single(drawing.Named<TextBlock>("ReviewDetail").TextLayout.TextLines);
            }
        }
    }
}
