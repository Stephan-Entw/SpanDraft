using System.Globalization;
using System.Text;
using Avalonia;
using Avalonia.Threading;
using SpanDraft.Desktop;
using SpanDraft.Import;
using Xunit;

namespace SpanDraft.Tests;

/// <summary>Selecting a profile in the import window with one click on its material.</summary>
[Collection("Avalonia")]
public sealed class CadProfileSelectionTests
{
    // A rectangle 100 x 60 with a void 20 x 20, crossed by a dimension line, and a smaller one 40 x 60 beside it.
    private const string First = "0 0 100 0|100 0 100 60|100 60 0 60|0 60 0 0|20 20 40 20|40 20 40 40|40 40 20 40|20 40 20 20|-20 -10 120 70";
    // The same rectangle with edges that end at two dividing lines.
    private const string Divided = "0 0 50 0|50 0 70 0|70 0 100 0|100 0 100 60|100 60 70 60|70 60 50 60|50 60 0 60|0 60 0 0|20 20 40 20|40 20 40 40|40 40 20 40|20 40 20 20|50 0 50 60|70 0 70 60";
    private const string Second = "|200 0 240 0|240 0 240 60|240 60 200 60|200 60 200 0";

    [Fact]
    public void OneClickOnTheMaterialGivesTheFinishedSection()
    {
        using var drawing = new CadImportDrawing(First + Second);
        var model = drawing.Model;
        drawing.Click(70, 10);
        drawing.Settle();
        Assert.Equal(5600, drawing.Area, 1e-6);
        Assert.Equal(8, model.SelectedEntities.Count);
        Assert.False(model.IsReviewOpen || model.CanUndoEdit);
        Assert.Equal(drawing.Canvas.PickedAreas, model.PickedAreas);
        Assert.Single(drawing.Canvas.PickedAreas);
        var room = new Rect(drawing.Canvas.Bounds.Size);
        Assert.True(room.Contains(drawing.Canvas.Screen(new(0, 0))) && room.Contains(drawing.Canvas.Screen(new(100, 60))));

        // A click into its void changes nothing, one on another profile replaces it.
        var version = model.CanvasRevision;
        drawing.Click(30, 30);
        Assert.Equal((version, 8), (model.CanvasRevision, model.SelectedEntities.Count));
        drawing.Click(220, 30);
        drawing.Settle();
        Assert.Equal(2400, drawing.Area, 1e-6);
        // On its material again it is deselected.
        drawing.Click(220, 30);
        drawing.Settle();
        Assert.Empty(model.SelectedEntities);
        Assert.Empty(drawing.Canvas.PickedAreas);
        Assert.Null(model.Section);
    }

    [Fact]
    public void TheLineOfAVoidTakesItOutAndAddsItAgainWithoutLosingTheProfile()
    {
        using var drawing = new CadImportDrawing(First + "|60 20 80 20|80 20 80 40|80 40 60 40|60 40 60 20" + Second);
        // Also a click beside the line means the whole profile first.
        drawing.Click(0, 30, dx: -4);
        drawing.Settle();
        Assert.Equal(5200, drawing.Area, 1e-6);
        foreach (var (x, area) in new[] { (30, 5600d), (70, 6000d), (30, 5600d), (70, 5200d) })
        {
            drawing.Click(x, 20);
            drawing.Settle();
            Assert.Equal(area, drawing.Area, 1e-6);
        }
        Assert.Single(drawing.Canvas.PickedAreas);
        // A click on the material restores all of it at once.
        drawing.Click(30, 20);
        drawing.Settle();
        Assert.Empty(drawing.Canvas.PickedAreas);
        drawing.Click(50, 50);
        drawing.Settle();
        Assert.Equal(5200, drawing.Area, 1e-6);
    }

    [Fact]
    public void ThePartsOfADividedProfileAreAddedByFurtherClicksAndTakenOutAgain()
    {
        using var drawing = new CadImportDrawing(Divided + Second);
        foreach (var (x, area) in new[] { (10, 2600d), (60, 3800d), (90, 5600d), (90, 3800d), (90, 5600d) })
        {
            drawing.Click(x, 10);
            drawing.Settle();
            Assert.Equal(area, drawing.Area, 1e-6);
            // The other parts stay in reach.
            Assert.True(new Rect(drawing.Canvas.Bounds.Size).Contains(drawing.Canvas.Screen(new(95, 5))) && new Rect(drawing.Canvas.Bounds.Size).Contains(drawing.Canvas.Screen(new(5, 5))));
        }
        Assert.Equal(12, drawing.Model.SelectedEntities.Count); // the dividing lines are not part of it
        Assert.Equal(3, drawing.Canvas.PickedAreas.Count);
        // Something apart from it cannot be a part of it.
        drawing.Click(220, 30);
        drawing.Settle();
        Assert.Equal(2400, drawing.Area, 1e-6);
        // Neither can a part that does not adjoin.
        drawing.Click(10, 10);
        drawing.Click(90, 10);
        drawing.Settle();
        Assert.Equal(1800, drawing.Area, 1e-6);
    }

    [Fact]
    public void APartWhoseEdgesGoOnWaitsForTheNextOneWithoutAQuestion()
    {
        // The lower edge is one line below both parts, and the dividing line meets the tip of a mark there.
        using var drawing = new CadImportDrawing("0 0 100 0|100 0 100 60|100 60 50 60|50 60 0 60|0 60 0 0|50 60 50 0|50 0 40 -20|40 -20 60 -20|60 -20 50 0" + Second);
        var model = drawing.Model;
        drawing.Click(20, 30);
        drawing.Settle();
        Assert.False(model.IsReviewOpen);
        Assert.Null(model.OutcomeTitle);
        Assert.Equal("Teil eines Profils ausgewählt. Angrenzende Teile dazuklicken.", model.StatusText);
        Assert.Single(drawing.Canvas.PickedAreas);
        drawing.Click(80, 30);
        drawing.Settle();
        Assert.Equal(6000, drawing.Area, 1e-6);
    }

    [Fact]
    public void AProfileThatIsNotClosedLeadsFromPlaceToPlaceUntilItIsFinished()
    {
        using var drawing = new CadImportDrawing("0 0 100 0|100 0 100 60|100 60 0 60|0 59 0 0|20 20 40 20|40 20 40 40|40 40 20 40" + Second);
        var model = drawing.Model;
        drawing.Click(70, 10);
        drawing.Settle();
        Assert.True(model.IsReviewOpen);
        Assert.Equal(2, model.Problems.Count);
        Assert.Null(model.Section);
        for (int i = 0; i < 2; i++)
        {
            Assert.True(model.CanBridge);
            drawing.Press("BridgeButton");
            drawing.Settle();
        }
        Assert.Equal(5600, drawing.Area, 1e-6);
        Assert.False(model.IsReviewOpen);
        Assert.True(model.IsContourMode);
        // The added lines are part of the profile now.
        Assert.Equal(9, model.SelectedEntities.Count);
        Assert.False(Assert.Single(drawing.Canvas.PickedAreas).IsOpen);
        CadEditHistoryTests.Undo(drawing);
        drawing.Settle();
        Assert.Null(model.Section);
        Assert.Contains(model.Problems, place => !place.IsSolved);
    }

    [Fact]
    public void AnotherProfileCanBeChosenWhileTheNoteOfThisOneIsOpen()
    {
        using var drawing = new CadImportDrawing("0 0 100 0|100 0 100 60|100 60 0 60|0 59 0 0" + Second);
        var model = drawing.Model;
        drawing.Click(70, 30);
        drawing.Settle();
        Assert.True(model.IsReviewOpen && model.IsElementMode);
        drawing.Canvas.Fit();
        // The profile that is being corrected stays, and so does the meaning of a click on a line.
        drawing.Click(70, 30);
        Assert.Equal(4, model.SelectedEntities.Count);
        drawing.Click(240, 30);
        Assert.Equal(5, model.SelectedEntities.Count);
        drawing.Click(240, 30);
        drawing.Settle();
        drawing.Click(220, 30);
        drawing.Settle();
        Assert.Equal(2400, drawing.Area, 1e-6);
        Assert.False(model.IsReviewOpen);
        Assert.True(model.IsContourMode);
    }

    [Fact]
    public void ThePointerShowsWhatAClickSelects()
    {
        using var drawing = new CadImportDrawing(First + Second);
        var (model, canvas) = (drawing.Model, drawing.Canvas);
        drawing.Move(70, 10);
        Assert.Equal(new Point(0, 0), canvas.HoveredArea!.Outline.MinBy(point => point.X + point.Y));
        Assert.Single(canvas.HoveredArea.Voids);
        drawing.Move(30, 30);
        Assert.NotNull(canvas.HoveredArea);
        drawing.Move(150, 30);
        Assert.Null(canvas.HoveredArea);
        drawing.Move(220, 30);
        Assert.Equal(200, canvas.HoveredArea!.Outline.Min(point => point.X), 1e-9);
        drawing.Leave();
        Assert.Null(canvas.HoveredArea);

        // What is selected already is not offered, and the other tools select nothing of the kind.
        drawing.Click(70, 10);
        drawing.Settle();
        drawing.Move(70, 10);
        Assert.Null(canvas.HoveredArea);
        drawing.Move(30, 30);
        Assert.Null(canvas.HoveredArea);
        drawing.Move(220, 30);
        Assert.NotNull(canvas.HoveredArea);
        drawing.Press("RailElementButton");
        Assert.Null(canvas.HoveredArea);
        drawing.Move(220, 31);
        Assert.Null(canvas.HoveredArea);
        drawing.Click(220, 30);
        Assert.Equal(8, model.SelectedEntities.Count);
        drawing.Click(200, 30);
        Assert.Equal(9, model.SelectedEntities.Count);
    }

    [Fact]
    public void ASelectionMadeByHandIsContinuedByHandOnTheLines()
    {
        using var drawing = new CadImportDrawing(First + Second);
        var model = drawing.Model;
        drawing.Press("RailElementButton");
        drawing.Click(200, 30);
        drawing.Press("RailContourButton");
        drawing.Click(20, 30);
        Assert.Equal(5, model.SelectedEntities.Count);
        Assert.Null(model.OutcomeTitle);
        // Its area starts anew with the whole profile.
        drawing.Click(70, 10);
        drawing.Settle();
        Assert.Equal(5600, drawing.Area, 1e-6);
    }

    [Fact]
    public void AClickFindsTheProfileAlsoInATurnedAndMirroredDrawing()
    {
        using var drawing = new CadImportDrawing(First + Second);
        drawing.Model.MirrorSidewaysCommand.Execute(null);
        drawing.Model.AngleText = "33";
        Assert.True(drawing.Model.ConfirmAngle());
        drawing.Canvas.Fit();
        drawing.Click(70, 10);
        drawing.Settle();
        Assert.Equal(5600, drawing.Area, 1e-6);
        Assert.True(drawing.Model.CanUndoEdit);
    }

    [Fact]
    public void OpeningAFileWithOneProfileSelectsItAndWithSeveralLeavesTheChoice()
    {
        using var drawing = new CadImportDrawing("0 0 1 0");
        var model = drawing.Model;
        Open(First);
        Assert.Equal(5600, drawing.Area, 1e-6);
        Assert.Single(drawing.Canvas.PickedAreas);
        Assert.False(model.CanUndoEdit);

        Open(First + Second);
        Assert.Empty(model.SelectedEntities);
        Assert.Null(model.Section);
        Assert.Equal("Profil in der Zeichnung anklicken sowie Einheit und Maßstab prüfen.", model.StatusText);

        // A contour that is not closed asks nothing before the user has selected it.
        Open(First.Replace("|0 60 0 0", "", StringComparison.Ordinal));
        Assert.Empty(model.SelectedEntities);
        Assert.False(model.IsReviewOpen);

        void Open(string lines)
        {
            var before = SynchronizationContext.Current;
            // As in the application: after the file was read, the work goes on in the thread of the window.
            SynchronizationContext.SetSynchronizationContext(new AvaloniaSynchronizationContext());
            try { drawing.Complete(model.OpenAsync("Profil.dxf", token => CadReaders.CreateDefault().Read(new MemoryStream(Dxf(lines)), CadFormat.Dxf, token))); }
            finally { SynchronizationContext.SetSynchronizationContext(before); }
            drawing.Settle();
        }
    }

    private static byte[] Dxf(string lines)
    {
        var text = new StringBuilder("0|SECTION|2|HEADER|9|$ACADVER|1|AC1015|0|ENDSEC|0|SECTION|2|ENTITIES|");
        foreach (var at in lines.Split('|').Select(line => line.Split(' ')))
            text.Append(CultureInfo.InvariantCulture, $"0|LINE|100|AcDbEntity|8|0|100|AcDbLine|10|{at[0]}|20|{at[1]}|30|0|11|{at[2]}|21|{at[3]}|31|0|");
        return Encoding.ASCII.GetBytes((text + "0|ENDSEC|0|EOF|").Replace('|', '\n'));
    }
}
