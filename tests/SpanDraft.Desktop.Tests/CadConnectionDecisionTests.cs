using Avalonia.Controls;
using SpanDraft.Desktop.ViewModels;
using SpanDraft.Import;
using Xunit;

namespace SpanDraft.Tests;

/// <summary>Selection, markings and preparation judge a connection alike, and the user chooses between the two ways to close a gap.</summary>
[Collection("Avalonia")]
public sealed class CadConnectionDecisionTests
{
    // A channel 40 x 30 with walls of 0.009 mm, whose legs have no end faces.
    private const string ThinChannel = "0 30 0 0|0 0 40 0|40 0 40 30|39.991 30 39.991 0.009|39.991 0.009 0.009 0.009|0.009 0.009 0.009 30";
    private const double Wall = .009, Full = 100 * Wall - 2 * Wall * Wall;
    // A plate with a gap at its lower left corner and at its upper right one.
    private const string Plate = "0 0 100 0|100 0 100 60|100 60.005 0 60|0 60 0 0.005";
    private const string Foreign = "|-0.003 -0.003 -50 -50";

    [Fact]
    public void AMissingEndFaceIsShownBeforeThePreparationAndClosedInEitherOfTwoWays()
    {
        using var drawing = new CadImportDrawing(ThinChannel);
        var model = drawing.Model;
        drawing.Tolerances("0,01", "0,01");
        // The contour tool stops at the open legs: inside and outside are two chains.
        var outside = model.Geometry!.Strokes[1];
        model.Click(outside.Entity, outside.Curve);
        Assert.Equal(3, model.SelectedEntities.Count);
        model.SetSelection(model.Geometry.Strokes.Select(stroke => stroke.Entity));
        Assert.Equal((4, 4, 0), (model.OpenNodes.Count, model.DecisionNodes.Count, model.ContourCount));
        Assert.True(model.EndsAreExpected && drawing.Canvas.EndsAreExpected); // not examined yet, so no mistake

        drawing.Prepare();
        Assert.Null(model.Section);
        Assert.Equal("2 Lücken zu entscheiden", model.OutcomeTitle);
        Assert.Equal((4, 4), (model.OpenNodes.Count, model.DecisionNodes.Count));
        Assert.Equal(("Lücke 0,009 mm", "Fehlt eine Stirnfläche, Linie wählen."), (model.ProblemTitle, model.ProblemDetail));
        Assert.True(drawing.Named<Control>("ReviewDecisionIcon").IsVisible);
        Assert.False(drawing.Named<Control>("ReviewErrorIcon").IsVisible);
        var (merge, line) = (drawing.Named<Button>("CloseGapButton"), drawing.Named<Button>("BridgeButton"));
        Assert.Equal(("Vereinen", "Linie"), (merge.Content, line.Content));
        Assert.True(merge.IsEffectivelyVisible && line.IsEffectivelyVisible);

        // A line leaves every end where it was, and the wall keeps its thickness.
        var before = model.Geometry.Strokes.Select(stroke => stroke.Points).ToArray();
        drawing.Press("BridgeButton");
        drawing.Settle();
        Assert.Equal("1 Lücke zu entscheiden", model.OutcomeTitle);
        drawing.Press("BridgeButton");
        drawing.Settle();
        Assert.Equal(Full, drawing.Area, 9);
        Assert.Equal(before, model.Geometry.Strokes.Take(before.Length).Select(stroke => stroke.Points));
        Assert.Equal("Ergänzt: 2 Linien", model.AdditionsText);
        Assert.StartsWith("Neue Elemente ergänzt · 2 Linien\n", model.DetailsText);
        Assert.DoesNotContain("angepasst ·", model.DetailsText);
        Assert.Empty(model.Repairs);

        // The other answer changes the section, and the overview names it as an adjustment.
        drawing.Load(ThinChannel);
        drawing.Tolerances("0,01", "0,01");
        drawing.Prepare();
        drawing.Press("ApproveRepairsMenuItem");
        drawing.Settle();
        Assert.InRange(drawing.Area, Full - Wall * 30 - 1e-9, Full - Wall * (30 - Wall) + 1e-9);
        Assert.StartsWith("Vorhandene Elemente angepasst · In der Mitte der Lücke angenähert: 2\n", model.DetailsText);
        Assert.EndsWith("2 Verbindungen korrigiert, unklare Lücken nach Ihrer Prüfung", model.OutcomeDetail);
        Assert.False(model.HasAdditions);
    }

    [Theory]
    [InlineData(Plate, 4, 0, 0, 1)]                                                       // closes by itself
    [InlineData("0 0 100 0|100 0 100 60|100 60.05 0 60|0 60 0 0.005", 4, 2, 2, 0)]           // needs a decision
    [InlineData("0 0 100 0|100 0 100 60|100 60.5 0 60|0 60 0 0.005", 4, 2, 0, 0)]            // too far apart
    [InlineData("0 0 100 0|100 0 100 60|100 60.05 0 60|0 60 0 0.05", 2, 4, 4, 0)]            // two decisions
    [InlineData(Plate + Foreign, 4, 0, 0, 1)]                                             // an end outside the selection
    public void TheContourToolGoesAsFarAsTheMarkingsAllow(string lines, int sides, int open, int decisions, int closed)
    {
        using var drawing = new CadImportDrawing(lines);
        var model = drawing.Model;
        drawing.Tolerances("0,1", "0,1");
        var side = model.Geometry!.Strokes[0];
        model.Click(side.Entity, side.Curve);
        Assert.Equal(sides, model.SelectedEntities.Count);
        model.SetSelection(model.Geometry.Strokes.Take(4).Select(stroke => stroke.Entity));
        Assert.Equal((open, decisions, closed), (model.OpenNodes.Count, model.DecisionNodes.Count, model.ContourCount));

        // The preparation finds the same, and what it closes by itself it had announced.
        drawing.Complete(drawing.Window.PrepareAsync());
        Assert.Equal((open, decisions), (model.OpenNodes.Count, model.DecisionNodes.Count));
        Assert.Equal(closed == 1, model.Section is not null);
    }

    [Fact]
    public void ThreeCloseEndsAreAQuestionInTheSelectionAndInThePreparation()
    {
        using var drawing = new CadImportDrawing(Plate + Foreign);
        var model = drawing.Model;
        drawing.Tolerances("0,01", "0,01");
        model.SetSelection(model.Geometry!.Strokes.Select(stroke => stroke.Entity));
        // Three undecided ends at the corner and the far end of the third line. The other gap closes by itself.
        Assert.Equal((4, 3), (model.OpenNodes.Count, model.DecisionNodes.Count));
        drawing.Prepare();
        Assert.Equal((4, 3), (model.OpenNodes.Count, model.DecisionNodes.Count));
        var place = Assert.Single(model.Problems, problem => problem.Ends.Length == 3);
        Assert.True(place.NeedsDecision);
        // Nothing tells which two ends belong together, so neither action is offered.
        Assert.False(model.HasGapActions);
        Assert.False(place.CanBridge);
    }

    [Fact]
    public void AnElementLeftOutBesideAKnownGapTakesNeitherActionAway()
    {
        using var drawing = new CadImportDrawing("0 0 100 0|100 0 100 60|100 60 0 60|0 60 0 0.05|-0.003 0 -50 -50");
        var model = drawing.Model;
        drawing.Tolerances("0,1", "0,1");
        model.SetSelection(Enumerable.Range(0, 4).Select(drawing.Entity));
        drawing.Complete(drawing.Window.PrepareAsync());
        Assert.True(model.CanCloseGap && model.CanBridge);
        drawing.Press("BridgeButton");
        drawing.Settle();
        Assert.Equal(6000, drawing.Area, 6);
    }

    [Theory]
    [InlineData(8, "60.005", false)]     // within the tolerance: the end of a spline is not moved, a line can be added
    [InlineData(8, "60", true)]
    public void AnEndThatCannotBeAdjustedOffersOnlyTheLine(int flags, string end, bool closed)
    {
        // The right side is a spline from the lower to the upper side.
        string spline = $"0|SPLINE|5|200|100|AcDbEntity|8|0|100|AcDbSpline|70|{flags}|71|3|72|8|73|4|74|0|" +
            string.Concat(new[] { 0, 0, 0, 0, 1, 1, 1, 1 }.Select(knot => $"40|{knot}|")) +
            $"10|100|20|0|30|0|10|110|20|20|30|0|10|110|20|40|30|0|10|100|20|{end}|30|0|";
        using var drawing = new CadImportDrawing("100 60 0 60|0 60 0 0|0 0 100 0", raw: spline);
        var model = drawing.Model;
        drawing.Tolerances("0,01", "0,01");
        var side = model.Geometry!.Strokes[0];
        model.Click(side.Entity, side.Curve);
        Assert.Equal(4, model.SelectedEntities.Count); // connected at the lower corner in any case
        Assert.Equal((closed ? 0 : 2, 0), (model.OpenNodes.Count, model.DecisionNodes.Count));
        drawing.Prepare();
        if (closed)
        {
            Assert.NotNull(model.Section);
            return;
        }
        Assert.Equal(("Lücke 0,005 mm", "Automatisch verbinden mit:"), (model.ProblemTitle, model.ProblemDetail));
        Assert.True(drawing.Named<Control>("ReviewErrorIcon").IsVisible);
        Assert.False(model.CanCloseGap);
        Assert.True(model.CanBridge);
        drawing.Press("BridgeButton");
        drawing.Settle();
        Assert.NotNull(model.Section);
    }

    [Fact]
    public void ARefusedRepairStaysRefusedThroughOtherCorrectionsAndIsMarkedAsOpen()
    {
        using var drawing = new CadImportDrawing(Plate + "|100 0 130 -20");
        var model = drawing.Model;
        drawing.Tolerances("0,01", "0,01");
        model.SetSelection(Enumerable.Range(0, 4).Select(drawing.Entity));
        drawing.Complete(drawing.Window.PrepareAsync());
        Assert.NotNull(model.Section);
        model.Repairs[0].IsIncluded = false;
        drawing.Settle();
        Assert.StartsWith("Lücke ", model.Problems[0].Title);
        Assert.False(model.Problems[0].NeedsDecision);
        Assert.Equal((2, 0), (model.OpenNodes.Count, model.DecisionNodes.Count));

        // A line comes and goes, the selection is cleared and made again: the refusal is never taken back on the way.
        var loose = model.Geometry!.Strokes[4];
        model.ElementModeCommand.Execute(null);
        for (int i = 0; i < 2; i++)
        {
            model.Click(loose.Entity, loose.Curve);
            drawing.Settle();
            Assert.Null(model.Section);
            Assert.Contains(model.Problems, place => !place.IsSolved && place.Kind == CadImportProblemKind.OpenConnection);
        }
        model.ClearSelection();
        foreach (var side in model.Geometry.Strokes.Take(4)) model.Click(side.Entity, side.Curve);
        Assert.Equal((4, 2, 0), (model.SelectedEntities.Count, model.OpenNodes.Count, model.ContourCount));
        drawing.Settle();
        Assert.Null(model.Section);

        // Both ways to close it are offered again.
        Assert.True(model.CanCloseGap && model.CanBridge);
        drawing.Press("CloseGapButton");
        drawing.Settle();
        Assert.NotNull(model.Section);
        Assert.Empty(model.OpenNodes);
    }

    [Fact]
    public void UnitScaleAndTolerancesChangeWhatIsMarkedAtOnce()
    {
        using var drawing = new CadImportDrawing(Plate);
        var model = drawing.Model;
        model.SetSelection(model.Geometry!.Strokes.Select(stroke => stroke.Entity));
        Assert.Equal((4, 0), (model.OpenNodes.Count, model.DecisionNodes.Count));
        drawing.Tolerances("0,1", "0,1");
        Assert.Equal((0, 0, 1), (model.OpenNodes.Count, model.DecisionNodes.Count, model.ContourCount));
        model.ScaleText = "1:10";
        Assert.Equal((4, 4, 0), (model.OpenNodes.Count, model.DecisionNodes.Count, model.ContourCount));
        model.ScaleText = "1:1";
        model.UnitIndex = 2;
        Assert.Equal((4, 0), (model.OpenNodes.Count, model.DecisionNodes.Count));
        model.UnitIndex = 0;
        Assert.Empty(model.OpenNodes);
        // Without a valid number nothing is promised.
        model.ConnectionToleranceText = "0,";
        model.ConnectionToleranceText = "x";
        Assert.Equal((4, 0), (model.OpenNodes.Count, model.ContourCount));
    }

    [Theory]
    [InlineData("0 0 50 0|50.000001 0 100 0|", 1)]
    [InlineData("50.000001 0 100 0|0 0 50 0|", 0)]
    public void TheListShowsHowFarAGapWithinASideReallyMoved(string side, int middle)
    {
        using var drawing = new CadImportDrawing(side + "100 0.009 50 10|50 10 0 0.009");
        var model = drawing.Model;
        drawing.Tolerances("0,01", "0,01");
        drawing.Prepare();
        Assert.Equal(499.775, drawing.Area, 9);
        Assert.Equal(["1. Angenähert · 0,0045 mm", "2. Angenähert · 0,0045 mm", "3. Angenähert · 0,0045 mm"], model.Repairs.Select(repair => repair.Label));
        Assert.StartsWith("Vorhandene Elemente angepasst · In der Mitte der Lücke angenähert: 3\n", model.DetailsText);
        Assert.Equal("3 Verbindungen automatisch korrigiert", model.OutcomeDetail!.Split('\n')[^1]);

        // Left out, the gap in the middle has only its own small way, and nothing closes it on the quiet.
        model.Repairs[middle].IsIncluded = false;
        drawing.Settle();
        Assert.Null(model.Section);
        Assert.Equal(2, model.OpenNodes.Count);
        Assert.Equal(middle + 1 + ". Exakt · < 0,000001 mm", model.Repairs[middle].Label);
        Assert.False(model.Repairs[middle].IsIncluded);
        drawing.Press("UndoMenuItem");
        drawing.Settle();
        Assert.Equal(499.775, drawing.Area, 9);
        Assert.Equal(3, model.Repairs.Count(repair => repair.IsIncluded));
        Assert.Empty(model.OpenNodes);
    }
}
