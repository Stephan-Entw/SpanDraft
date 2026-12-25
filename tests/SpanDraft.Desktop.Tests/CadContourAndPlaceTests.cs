using System.Collections.Immutable;
using SpanDraft.Desktop.ViewModels;
using SpanDraft.Import;
using Xunit;

namespace SpanDraft.Tests;

/// <summary>The outer contour is always taken as a whole, and every place of a round keeps its identity.</summary>
[Collection("Avalonia")]
public sealed class CadContourAndPlaceTests
{
    // A plate whose last corner has a rounding gap, an opening in it, a second plate right beside it and a line at that one.
    private const string Plates = "0 0 100 0|100 0 100 60|100 60 0 60|0 60 0 0.00005" + "|20 20 40 20|40 20 40 40|40 40 20 40|20 40 20 20" +
        "|100.5 0 150 0|150 0 150 60|150 60 100.5 60|100.5 60 100.5 0|150 60 170 80";

    [Theory]
    [InlineData("")]
    [InlineData("1")]             // the clicked side
    [InlineData("3")]             // another side, beyond the gap
    [InlineData("0 2")]
    [InlineData("0 1 2 3")]
    [InlineData("4 5 6 7")]       // the opening
    [InlineData("1 4 5 6 7")]
    public void AClickOnTheMaterialTakesTheWholeSectionWhateverWasSelected(string before)
    {
        using var drawing = new CadImportDrawing(Plates);
        var model = drawing.Model;
        var known = before.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(int.Parse).ToArray();
        model.SetSelection(known.Select(drawing.Entity));
        drawing.Press("RailContourButton");
        drawing.Click(90, 30);
        drawing.Settle();
        // A selection that fills areas already only changes at the clicked one: the opening alone gets the material around it,
        // and the outer contour alone keeps the opening.
        (int[] Lines, double Area) expected = before switch
        {
            "4 5 6 7" => ([0, 1, 2, 3], 6000),
            "0 1 2 3" => ([4, 5, 6, 7], 400),
            _ => ([0, 1, 2, 3, 4, 5, 6, 7], 5600),
        };
        Assert.Equal(expected.Lines.Select(drawing.Entity).ToHashSet(), model.SelectedEntities);
        Assert.Equal(expected.Area, drawing.Area, 1e-3);
    }

    [Fact]
    public void AContourThatIsNotClearEndsAtTheUnclearPlace()
    {
        using var drawing = new CadImportDrawing(Plates);
        var model = drawing.Model;
        // The neighbor has a branch, so nothing tells which way its contour goes.
        drawing.Press("RailContourButton");
        model.Click(drawing.Entity(8), drawing.Entity(8));
        Assert.Equal([drawing.Entity(8)], model.SelectedEntities);
        // The area it encloses is clear nevertheless.
        model.ClearSelection();
        drawing.Click(125, 5);
        Assert.Equal(Enumerable.Range(8, 4).Select(drawing.Entity).ToHashSet(), model.SelectedEntities);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1e6)]
    [InlineData(1e9)]
    public void TwoCloseGapsStayTwoPlacesHoweverFarTheDrawingOriginIsAway(double origin)
    {
        // Two gaps of 0.02 mm, 0.5 mm apart, on both sides of a short piece of the upper side.
        using var drawing = new CadImportDrawing("0 0 100 0|100 0 100 60|100 60 50.52 60|50.5 60 50 60|49.98 60 0 60|0 60 0 0", origin);
        var model = drawing.Model;
        drawing.Prepare();
        Assert.Equal(2, model.Problems.Count);
        var first = model.Problems[0];
        var second = model.Problems[1];
        Assert.InRange(Math.Abs(Middle(first) - Middle(second)), .5, .7);

        drawing.Press("BridgeButton");
        drawing.Settle();
        Assert.Equal(new[] { true, false }, model.Problems.Select(place => place.IsSolved));
        Assert.Equal(first.Ends, model.Problems[0].Ends);
        Assert.Equal(second.Ends, model.Problems[1].Ends);
        // The note went on to the gap that is still open, and the drawing shows it there.
        Assert.Equal("2 von 2", model.ProblemPosition);
        Assert.Same(model.Problems[1], model.Focus);
        Assert.Equal(Middle(second), Middle(model.Focus!), 1e-6);
        var ring = drawing.Canvas.ScreenOf(model.Focus!, model.BoundsOf(model.Focus!))!.Value;
        Assert.InRange(ring.Center.X, 0, drawing.Canvas.Bounds.Width);
        Assert.InRange(ring.Center.Y, 0, drawing.Canvas.Bounds.Height);

        // Another preparation of the same state changes nothing, and going back leads to the solved place.
        model.PreviousProblemCommand.Execute(null);
        Assert.Equal(Middle(first), Middle(model.Focus!), 1e-6);
        Assert.True(model.IsCurrentSolved);
        model.NextProblemCommand.Execute(null);
        drawing.Press("BridgeButton");
        drawing.Settle();
        Assert.All(model.Problems, place => Assert.True(place.IsSolved));
        Assert.Equal(2, model.Problems.Count);
        Assert.NotNull(model.Section);

        static double Middle(CadImportProblem place) => place.Points.Average(point => point.X);
    }

    [Fact]
    public void ALooseLineAtACornerFarAwayIsStillFoundByItsContactAndNotByTheOrigin()
    {
        // The line ends 0.5 mm beside the side. That is no contact, however large the coordinates are.
        const string lines = "0 0 100 0|100 0 100 60|100 60 0 60|0 60 0 0|100.5 30 104 30";
        string[] kinds = new string[2];
        for (int i = 0; i < 2; i++)
        {
            using var drawing = new CadImportDrawing(lines, i * 1e9);
            drawing.Prepare();
            kinds[i] = string.Join('|', drawing.Model.Problems.Select(place => $"{place.Kind} {place.Ends.Length} {place.Title}"));
        }
        Assert.Equal(kinds[0], kinds[1]);
    }

    [Fact]
    public void PlacesAreRecognizedByTheirEndsFirstAndByTheirPositionOnlyWhereTheElementsChanged()
    {
        var (a, b, c, d) = (End(1), End(2), End(3), End(4));
        var left = Place(CadImportProblemKind.OpenConnection, [a, b], 0);
        var right = Place(CadImportProblemKind.OpenConnection, [c, d], .5);

        // Both lie within the tolerance of each other. The one that is gone is solved, not the other one.
        var next = CadImportProblems.Continue([left, right], [right], 1, _ => true);
        Assert.Equal(new[] { true, false }, next.Select(place => place.IsSolved));
        next = CadImportProblems.Continue([left, right], [left], 1, _ => true);
        Assert.Equal(new[] { false, true }, next.Select(place => place.IsSolved));
        // The order of the findings does not matter.
        next = CadImportProblems.Continue([left, right], [right, left], 1, _ => true);
        Assert.Equal(new[] { left, right }, next);

        // The same end with another problem is the same place, and no second entry follows.
        var branch = Place(CadImportProblemKind.Branch, [a, End(7), End(8)], 0);
        Assert.Equal(new[] { branch, right }, CadImportProblems.Continue([left, right], [right, branch], 1, _ => true));

        // Both elements were replaced: the closest place within the tolerance is meant.
        var redrawn = Place(CadImportProblemKind.OpenConnection, [End(10), End(11)], .4);
        Assert.Equal(new[] { left with { IsSolved = true }, redrawn }, CadImportProblems.Continue([left, right], [redrawn], 1, _ => true));
        // Far from the origin only the rounding of the coordinates counts besides the tolerance.
        var far = Place(CadImportProblemKind.OpenConnection, [a, b], 1e9);
        var near = Place(CadImportProblemKind.OpenConnection, [End(12), End(13)], 1e9 + .5);
        Assert.Equal(2, CadImportProblems.Continue([far], [near], 1e-4, _ => true).Length);
        var rounded = near with { Points = [new(Math.BitIncrement(1e9), 0, 0)] };
        Assert.Equal(new[] { rounded }, CadImportProblems.Continue([far], [rounded], 1e-9, _ => true));

        static ImportEndpointId End(int entity) => new(new(new RawEntityId(entity)), ImportEndpoint.Start);
        static CadImportProblem Place(CadImportProblemKind kind, ImmutableArray<ImportEndpointId> ends, double x) =>
            new(kind, "", [new(x, 0, 0)], [.. ends.Select(end => end.Segment)]) { Ends = ends };
    }
}
