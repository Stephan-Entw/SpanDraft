using System.Globalization;
using System.Text;
using Avalonia;
using Avalonia.Threading;
using SpanDraft.Desktop;
using SpanDraft.Import;
using Xunit;

namespace SpanDraft.Tests;

/// <summary>Choosing the material in the import window by clicking areas: profiles, their parts and their voids.</summary>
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
        Assert.False(model.IsReviewOpen);
        Assert.Single(model.PickedAreas);
        var room = new Rect(drawing.Canvas.Bounds.Size);
        Assert.True(room.Contains(drawing.Canvas.Screen(new(0, 0))) && room.Contains(drawing.Canvas.Screen(new(100, 60))));

        // One on another profile replaces it.
        drawing.Click(220, 30);
        drawing.Settle();
        Assert.Equal(2400, drawing.Area, 1e-6);
        // On its material again it is empty.
        drawing.Click(220, 30);
        drawing.Settle();
        Assert.Empty(model.SelectedEntities);
        Assert.Empty(drawing.Canvas.Material);
        Assert.Null(model.Section);
        Assert.Equal("Profil in der Zeichnung anklicken sowie Einheit und Maßstab prüfen.", model.StatusText);
    }

    [Fact]
    public void AClickFillsAVoidAndEmptiesItAgainInTheSameView()
    {
        using var drawing = new CadImportDrawing(First + "|60 20 80 20|80 20 80 40|80 40 60 40|60 40 60 20" + Second);
        var (model, canvas) = (drawing.Model, drawing.Canvas);
        // Also a click just outside the line means the profile.
        drawing.Click(0, 30, dx: -4);
        drawing.Settle();
        Assert.Equal(5200, drawing.Area, 1e-6);
        canvas.ZoomBy(true);
        var view = (canvas.Zoom, canvas.Offset);
        foreach (var (x, area) in new[] { (30, 5600d), (70, 6000d), (30, 5600d), (70, 5200d), (70, 5600d) })
        {
            drawing.Click(x, 30);
            drawing.Settle();
            Assert.Equal(area, drawing.Area, 1e-6);
            Assert.Equal(area, Filled(canvas), 1e-6);
            Assert.Equal(view, (canvas.Zoom, canvas.Offset));
        }
        Assert.Equal(8, model.SelectedEntities.Count);
        Assert.False(model.IsReviewOpen);
    }

    [Fact]
    public void AShortCalculationAfterAClickLeavesTheWindowQuiet()
    {
        using var drawing = new CadImportDrawing(First + Second);
        var model = drawing.Model;
        drawing.Click(70, 10);
        drawing.Settle();
        var seen = new List<string>();
        model.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(model.StatusText) or nameof(model.IsBusy) or nameof(model.OutcomeTitle)) seen.Add($"{e.PropertyName} {model.StatusText} {model.IsBusy}");
        };
        foreach (var step in new Action[] { () => drawing.Click(30, 30), () => CadEditHistoryTests.Undo(drawing), () => CadEditHistoryTests.Redo(drawing), () => drawing.Click(220, 30) })
        {
            step();
            // The earlier section stays as it is until the new one replaces it. It can no longer be applied.
            Assert.True(model.IsSectionOutdated);
            Assert.False(model.ShowsOutdated || model.CanApply || model.IsBusy);
            drawing.Settle();
            Assert.True(model.CanApply);
        }
        Assert.All(seen, change => Assert.Contains("Querschnitt bereit False", change));

        // One that takes longer says what is going on.
        using var gate = new CadWorkGate(model);
        drawing.Click(70, 10);
        model.Settle();
        Assert.True(model.IsBusy && model.ShowsOutdated);
        Assert.Equal("Querschnitt wird berechnet …", model.StatusText);
        gate.Open();
        drawing.Settle();
        Assert.True(model.CanApply);
    }

    [Fact]
    public void TheNoticeThatItTakesLongerNeverWithdrawsAResultThatIsThere()
    {
        using var drawing = new CadImportDrawing(First + Second);
        var model = drawing.Model;
        drawing.Click(70, 10);
        drawing.Settle();
        // The time for silence ends in the moment in which the result is shown, before the run is closed.
        model.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(model.SectionPreview)) model.Settle(); };
        foreach (double area in new[] { 6000d, 5600 })
        {
            drawing.Click(30, 30);
            drawing.Settle();
            Assert.Equal(area, drawing.Area, 1e-6);
            Assert.True(model.CanApply);
            Assert.False(model.IsBusy);
            Assert.Equal("Querschnitt bereit", model.StatusText);
        }
    }

    [Fact]
    public void AVoidAloneIsMaterialUntilTheOneAroundItIsAdded()
    {
        using var drawing = new CadImportDrawing(First + Second);
        drawing.Click(30, 30);
        drawing.Settle();
        Assert.Equal(400, drawing.Area, 1e-6);
        drawing.Click(70, 10);
        drawing.Settle();
        Assert.Equal(6000, drawing.Area, 1e-6);
        drawing.Click(30, 30);
        drawing.Settle();
        Assert.Equal(5600, drawing.Area, 1e-6);
    }

    [Fact]
    public void AreasThatAreNotConnectedAreNoErrorAndGiveNoSection()
    {
        using var drawing = new CadImportDrawing(First + "|60 20 80 20|80 20 80 40|80 40 60 40|60 40 60 20" + Second);
        var model = drawing.Model;
        foreach (int x in new[] { 50, 30, 70 }) { drawing.Click(x, 30); drawing.Settle(); }
        Assert.Equal(6000, drawing.Area, 1e-6);
        // Without the material around them, the two filled voids are apart.
        drawing.Click(50, 30);
        drawing.Settle();
        Assert.Null(model.Section);
        Assert.False(model.CanApply || model.IsReviewOpen || model.HasProblems);
        Assert.Null(model.OutcomeTitle);
        Assert.Empty(model.OpenNodes);
        Assert.Equal("Die gewählten Flächen hängen nicht zusammen. Verbindende Fläche dazuklicken oder einzelne leeren.", model.StatusText);
        Assert.Equal(800, Filled(drawing.Canvas), 1e-6);
        // A further click on one of them completes the choice as well as the area between them.
        drawing.Click(30, 30);
        drawing.Settle();
        Assert.Equal(400, drawing.Area, 1e-6);
        CadEditHistoryTests.Undo(drawing);
        drawing.Settle();
        Assert.Null(model.Section);
        Assert.StartsWith("Die gewählten Flächen hängen nicht zusammen.", model.StatusText);
        drawing.Click(50, 30);
        drawing.Settle();
        Assert.Equal(6000, drawing.Area, 1e-6);
    }

    [Fact]
    public void EveryChoiceIsAStepThatLeadsBackAndForthAlsoBetweenCorrections()
    {
        using var drawing = new CadImportDrawing(First + Second);
        var model = drawing.Model;
        var states = new List<string> { State() };
        var steps = new Action[]
        {
            () => drawing.Click(70, 10),
            () => drawing.Click(30, 30),
            () => model.TurnLeftCommand.Execute(null),
            () => { drawing.Canvas.Fit(); drawing.Click(220, 30); },
            () => { drawing.Press("RailLineButton"); drawing.Click(200, 0); drawing.Click(240, 60); drawing.Press("RailContourButton"); },
            () => drawing.Press("RailClearButton"),
            () => { drawing.Canvas.Fit(); drawing.Click(70, 10); },
        };
        foreach (var step in steps)
        {
            step();
            drawing.Settle();
            Assert.NotEqual(states[^1], State());
            states.Add(State());
        }
        for (int round = 0; round < 2; round++)
        {
            for (int i = steps.Length - 1; i >= 0; i--)
            {
                CadEditHistoryTests.Undo(drawing);
                drawing.Settle();
                Assert.Equal(states[i], State());
            }
            Assert.False(model.CanUndoEdit || model.CanResetEdits);
            for (int i = 1; i <= steps.Length; i++)
            {
                CadEditHistoryTests.Redo(drawing);
                drawing.Settle();
                Assert.Equal(states[i], State());
            }
            Assert.False(model.CanRedoEdit);
        }

        string State() => $"{CadEditHistoryTests.State(drawing)}\n{model.Pose.Orientation}\n{Filled(drawing.Canvas):F6}";
    }

    [Fact]
    public void ASectionSelectedByADragComesBackCompletelyAfterAChoiceOfAreas()
    {
        using var drawing = new CadImportDrawing(First + Second);
        var model = drawing.Model;
        model.ElementModeCommand.Execute(null);
        model.SelectArea(Enumerable.Range(0, 8).Select(drawing.Entity));
        string dragged = State(drawing);
        Assert.Equal((5600, true), (Math.Round(drawing.Area, 6), model.CanApply));
        model.ContourModeCommand.Execute(null);
        // Filling the void, taking another profile, emptying the area and clearing the selection.
        foreach (var step in new Action[] { () => drawing.Click(30, 30), () => drawing.Click(220, 30), () => drawing.Click(5, 5), model.ClearSelection })
        {
            step();
            string chosen = State(drawing);
            Assert.NotEqual(dragged, chosen);
            for (int i = 0; i < 2; i++)
            {
                CadEditHistoryTests.Undo(drawing);
                Assert.Equal(dragged, State(drawing));
                CadEditHistoryTests.Redo(drawing);
                Assert.Equal(chosen, State(drawing));
            }
            CadEditHistoryTests.Undo(drawing);
        }
        // Also what the calculation had to ask about.
        model.SelectArea([drawing.Entity(8)]);
        string asked = State(drawing);
        Assert.Contains("1 ", model.StatusText);
        Assert.True(model.HasProblems);
        model.CloseReview();
        model.ContourModeCommand.Execute(null);
        model.ClearSelection();
        CadEditHistoryTests.Undo(drawing);
        Assert.Equal(asked, State(drawing));
        Assert.True(model.HasProblems);
    }

    [Fact]
    public void EveryStepOfAnyOrderLeadsBackAndForthToTheSameState()
    {
        for (int seed = 0; seed < 12; seed++)
        {
            var random = new Random(seed);
            using var drawing = new CadImportDrawing(First + "|60 20 80 20|80 20 80 40|80 40 60 40|60 40 60 20" + Second + "|-10 50 5 50");
            var model = drawing.Model;
            ImportEntityId[] all = [.. model.Geometry!.Strokes.Select(stroke => stroke.Entity)];
            var done = new List<string>();
            for (int i = 0; i < 10; i++)
            {
                model.CloseReview();
                string before = State(drawing);
                bool isStep = Go(random.Next(8));
                string after = State(drawing);
                if (!isStep || before == after) continue;
                CadEditHistoryTests.Undo(drawing);
                Assert.True(before == State(drawing), $"{seed}: {string.Join(", ", done)}\n{before}\n{State(drawing)}");
                CadEditHistoryTests.Redo(drawing);
                Assert.True(after == State(drawing), $"{seed}: {string.Join(", ", done)}\n{after}\n{State(drawing)}");
            }

            bool Go(int kind)
            {
                done.Add(kind.ToString(CultureInfo.InvariantCulture));
                switch (kind)
                {
                    case < 4:
                        model.ContourModeCommand.Execute(null);
                        return model.PickArea(new Point[] { new(5, 5), new(30, 30), new(70, 30), new(220, 30) }[kind], null);
                    case 4: model.ClearSelection(); return true;
                    case 5: model.TurnLeftCommand.Execute(null); return true;
                    case 6: model.SelectArea(all.Take(random.Next(2) == 0 ? 8 : 4)); return false;
                    default:
                        model.ElementModeCommand.Execute(null);
                        model.Click(all[random.Next(all.Length)], default);
                        return false;
                }
            }
        }
    }

    // Everything the window says about the section, without the tool and the view.
    private static string State(CadImportDrawing drawing)
    {
        drawing.Settle();
        var model = drawing.Model;
        return FormattableString.Invariant($"{string.Join(' ', model.SelectedEntities.Select(id => id.Entity.Value).Order())} | {drawing.Area:F6} {model.CanApply} {model.ExtentText} | {model.StatusText}")
            + $" | {model.PickedAreas.Count} {model.OpenEndCount} {model.HoleCount} {model.Problems.Count(place => !place.IsSolved)} {model.OutcomeDetail}";
    }

    [Fact]
    public void ResettingTheCorrectionsKeepsTheChosenAreas()
    {
        // The loose lines in the material are part of the choice until they are taken out.
        using var drawing = new CadImportDrawing(First + "|60 20 80 20|80 20 80 40" + Second);
        var model = drawing.Model;
        drawing.Click(70, 10);
        drawing.Settle();
        Assert.True(model.IsReviewOpen);
        drawing.Click(70, 20);
        drawing.Settle();
        // The profile stays filled meanwhile.
        Assert.Equal(5600, Filled(drawing.Canvas), 1e-6);
        drawing.Click(80, 30);
        drawing.Settle();
        Assert.Equal(5600, drawing.Area, 1e-6);
        Assert.Equal(5600, Filled(drawing.Canvas), 1e-6);
        // They stay out when another area changes.
        model.CloseReview();
        drawing.Click(30, 30);
        drawing.Settle();
        Assert.Equal(6000, drawing.Area, 1e-6);
        Assert.False(model.CanResetEdits);
        model.TurnLeftCommand.Execute(null);
        Assert.True(model.CanResetEdits);
        model.ResetEditsCommand.Execute(null);
        drawing.Settle();
        Assert.Equal(6000, drawing.Area, 1e-6);
        Assert.True(model.Pose.IsOriginal);
    }

    [Fact]
    public void AnOpenSlotIsFilledAfterALineHasClosedIt()
    {
        // A channel that is open at the top.
        using var drawing = new CadImportDrawing("0 0 100 0|100 0 100 60|100 60 80 60|80 60 80 20|80 20 20 20|20 20 20 60|20 60 0 60|0 60 0 0");
        var model = drawing.Model;
        drawing.Click(50, 10);
        drawing.Settle();
        Assert.Equal(3600, drawing.Area, 1e-6);
        drawing.Press("RailLineButton");
        drawing.Click(20, 60);
        drawing.Click(80, 60);
        drawing.Press("RailContourButton");
        drawing.Settle();
        // The line only offers another area. The finished section is not in question.
        Assert.Equal(3600, drawing.Area, 1e-6);
        Assert.False(model.HasProblems);
        drawing.Click(50, 40);
        drawing.Settle();
        Assert.Equal(6000, drawing.Area, 1e-6);
        Assert.Equal(6000, Filled(drawing.Canvas), 1e-6);
        CadEditHistoryTests.Undo(drawing);
        CadEditHistoryTests.Undo(drawing);
        drawing.Settle();
        Assert.Equal(3600, drawing.Area, 1e-6);
        Assert.False(model.HasAdditions);
    }

    [Fact]
    public void TheMaterialShownIsTheCalculatedSectionHoweverItWasSelected()
    {
        using var drawing = new CadImportDrawing(First + Second);
        var model = drawing.Model;
        drawing.Click(70, 10);
        drawing.Settle();
        // The void is taken out line by line.
        drawing.Press("RailElementButton");
        foreach (var (x, y) in new[] { (30, 20), (40, 30), (30, 40), (20, 30) }) drawing.Click(x, y);
        drawing.Settle();
        Assert.Equal(6000, drawing.Area, 1e-6);
        Assert.Equal(6000, Filled(drawing.Canvas), 1e-6);
        Assert.Equal(2, model.PickedAreas.Count);
        // The area tool goes on from there.
        drawing.Press("RailContourButton");
        drawing.Click(30, 30);
        drawing.Settle();
        Assert.Equal(5600, drawing.Area, 1e-6);
        Assert.Equal(5600, Filled(drawing.Canvas), 1e-6);
    }

    [Fact]
    public void OfTwoSectionsSelectedTogetherOneClickTakesTheOtherOut()
    {
        using var drawing = new CadImportDrawing("0 0 100 0|100 0 100 60|100 60 0 60|0 60 0 0" + Second);
        var model = drawing.Model;
        drawing.Prepare();
        Assert.True(model.IsReviewOpen && model.IsContourMode);
        Assert.Equal(2, model.PickedAreas.Count);
        Assert.Contains("„Fläche“", model.ProblemDetail);
        drawing.Canvas.Fit();
        drawing.Click(220, 30);
        drawing.Settle();
        Assert.Equal(6000, drawing.Area, 1e-6);
        Assert.False(model.IsReviewOpen || model.HasProblems);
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
        Assert.Equal(3, drawing.Model.PickedAreas.Count);
        // Shown is the calculated section as one piece, not its three parts.
        Assert.Equal(5600, Filled(drawing.Canvas), 1e-6);
        Assert.Single(drawing.Canvas.Material);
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
        Assert.Single(drawing.Model.PickedAreas);
        drawing.Click(80, 30);
        drawing.Settle();
        Assert.Equal(6000, drawing.Area, 1e-6);
        // Back at the first part, its elements alone would not tell which side is meant.
        CadEditHistoryTests.Undo(drawing);
        drawing.Settle();
        Assert.Equal(3000, Filled(drawing.Canvas), 1e-6);
        Assert.Equal("Teil eines Profils ausgewählt. Angrenzende Teile dazuklicken.", model.StatusText);
        CadEditHistoryTests.Redo(drawing);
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
        Assert.False(Assert.Single(drawing.Model.PickedAreas).IsOpen);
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
        Assert.Equal(20, canvas.HoveredArea!.Outline.Min(point => point.X), 1e-9);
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
        Assert.NotNull(canvas.HoveredArea);
        drawing.Click(30, 30);
        Assert.Null(canvas.HoveredArea);
        // Just emptied, it looks empty until the pointer comes back.
        drawing.Click(30, 30);
        Assert.Null(canvas.HoveredArea);
        drawing.Move(31, 30);
        Assert.Null(canvas.HoveredArea);
        drawing.Move(70, 10);
        drawing.Move(30, 30);
        Assert.NotNull(canvas.HoveredArea);
        drawing.Settle();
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
        Assert.Single(drawing.Model.PickedAreas);
        Assert.False(model.CanUndoEdit);

        Open(First + Second);
        Assert.Empty(model.SelectedEntities);
        Assert.Null(model.Section);
        Assert.Equal("Profil in der Zeichnung anklicken sowie Einheit und Maßstab prüfen.", model.StatusText);

        // A contour that is not closed asks nothing before the user has selected it.
        Open(First.Replace("|0 60 0 0", "", StringComparison.Ordinal));
        Assert.Empty(model.SelectedEntities);
        Assert.False(model.IsReviewOpen);

        // The sheet around a profile without a void is not chosen in its place, and a click gives the profile.
        Open("0 0 100 0|100 0 100 60|100 60 0 60|0 60 0 0|-50 -100 370 -100|370 -100 370 197|370 197 -50 197|-50 197 -50 -100",
            "0|TEXT|8|0|10|200|20|-90|30|0|40|5|1|S235|");
        Assert.Empty(model.SelectedEntities);
        Assert.False(model.ApplyCommand.CanExecute(null));
        Assert.True(model.PickArea(new(5, 5), null));
        drawing.Settle();
        Assert.Equal(6000, drawing.Area, 1e-6);

        void Open(string lines, string raw = "")
        {
            var before = SynchronizationContext.Current;
            // As in the application: after the file was read, the work goes on in the thread of the window.
            SynchronizationContext.SetSynchronizationContext(new AvaloniaSynchronizationContext());
            try { drawing.Complete(model.OpenAsync("Profil.dxf", token => CadReaders.CreateDefault().Read(new MemoryStream(Dxf(lines, raw)), CadFormat.Dxf, token))); }
            finally { SynchronizationContext.SetSynchronizationContext(before); }
            drawing.Settle();
        }
    }

    // The material as the canvas fills it.
    private static double Filled(CadPreviewCanvas canvas) => canvas.Material.Sum(area => Math.Abs(Size(area.Outline)) - area.Voids.Sum(inner => Math.Abs(Size(inner))));

    private static double Size(Point[] line) => line.Select((point, i) => (point, next: line[(i + 1) % line.Length])).Sum(side => side.point.X * side.next.Y - side.next.X * side.point.Y) / 2;

    internal static byte[] Dxf(string lines, string raw = "")
    {
        var text = new StringBuilder("0|SECTION|2|HEADER|9|$ACADVER|1|AC1015|0|ENDSEC|0|SECTION|2|ENTITIES|");
        foreach (var at in lines.Split('|').Select(line => line.Split(' ')))
            text.Append(CultureInfo.InvariantCulture, $"0|LINE|100|AcDbEntity|8|0|100|AcDbLine|10|{at[0]}|20|{at[1]}|30|0|11|{at[2]}|21|{at[3]}|31|0|");
        return Encoding.ASCII.GetBytes((text + raw + "0|ENDSEC|0|EOF|").Replace('|', '\n'));
    }
}
