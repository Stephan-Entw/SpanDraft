using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using SpanDraft.Desktop.ViewModels;
using Xunit;

namespace SpanDraft.Tests;

/// <summary>Corrections of a CAD drawing are taken back in the order in which they were made, one by one or all together.</summary>
[Collection("Avalonia")]
public sealed class CadEditHistoryTests
{
    // A plate: its lower right corner has a rounding gap, the upper right and the upper left one a gap of 0.05 mm each, the
    // left side is missing. A loose line leaves the lower left corner. The opening is complete.
    internal const string Damaged = "0 0 100 0|100 0.005 100 60|100 60.05 0.05 60.05|0 60 0 40" + "|0 0 -30 -20" + "|20 20 40 20|40 20 40 40|40 40 20 40|20 40 20 20";

    [Fact]
    public void EveryKindOfCorrectionIsTakenBackInItsOrderAndTheEarlierStateIsExaminedAgain()
    {
        using var drawing = Prepared();
        var model = drawing.Model;
        model.OuterModeCommand.Execute(null);
        model.Click(drawing.Entity(0), drawing.Entity(0));
        model.ElementModeCommand.Execute(null);
        drawing.Settle();
        Assert.False(model.CanUndoEdit);
        var states = new List<string> { State(drawing) };
        var steps = new (string Name, Action Do)[]
        {
            ("draw the missing side", () => { drawing.Press("RailLineButton"); drawing.Click(0, 0); drawing.Click(0, 40); drawing.Press("RailElementButton"); }),
            ("deselect the loose line", () => { Visit(model, () => model.CanDeselect); drawing.Press("DeselectButton"); }),
            ("merge one gap", () => { Visit(model, () => model.CanCloseGap); drawing.Press("CloseGapButton"); }),
            ("refuse the small repair", () => Small(model).IsIncluded = false),
            ("connect the other gap with a line", () => { Visit(model, () => model.CanBridge && model.CurrentProblem!.NeedsDecision); drawing.Press("BridgeButton"); }),
            ("allow the small repair again", () => Small(model).IsIncluded = true),
            ("remove the first line", () => { model.ElementModeCommand.Execute(null); var line = model.AddedEntities.OrderBy(id => id.Entity.Value).First(); model.Click(line, line); }),
        };
        foreach (var (name, step) in steps)
        {
            step();
            Assert.False(model.CanApply, name);
            drawing.Settle();
            Assert.True(State(drawing) != states[^1], name);
            states.Add(State(drawing));
        }
        // Complete after the last but one step, and open again without the line.
        Assert.Contains("Fläche", states[^2]);
        Assert.DoesNotContain("Fläche", states[^1]);

        for (int i = steps.Length - 1; i >= 0; i--)
        {
            Undo(drawing);
            Assert.False(model.CanApply);
            drawing.Settle();
            Assert.True(states[i] == State(drawing), $"{steps[i].Name}\n{states[i]}\n--\n{State(drawing)}");
        }
        Assert.False(model.CanUndoEdit || model.CanResetEdits);
        Assert.Equal("Keine Änderung", model.EditsText);
        Assert.False(model.Undo());

        // And forward again through every state, each step once.
        for (int i = 0; i < steps.Length; i++)
        {
            Assert.True(model.CanRedoEdit, steps[i].Name);
            Redo(drawing);
            Assert.False(model.CanApply);
            drawing.Settle();
            Assert.True(states[i + 1] == State(drawing), $"{steps[i].Name}\n{states[i + 1]}\n--\n{State(drawing)}");
        }
        Assert.False(model.CanRedoEdit || model.Redo());
    }

    [Fact]
    public void RepairsConfirmedTogetherAreOneStep()
    {
        using var drawing = Prepared(withoutLoose: true);
        var model = drawing.Model;
        drawing.Press("RailLineButton");
        drawing.Click(0, 0);
        drawing.Click(0, 40);
        drawing.Settle();
        string before = State(drawing);
        Assert.Equal(2, model.Repairs.Count(repair => !repair.IsIncluded));
        drawing.Press("ApproveRepairsButton");
        drawing.Settle();
        Assert.NotNull(model.Section);
        Assert.Contains("Endpunkte vereint: 2", model.EditsText);
        drawing.Press("UndoEditButton");
        drawing.Settle();
        Assert.Equal(before, State(drawing));
        Assert.True(model.CanUndoEdit); // the line
    }

    [Fact]
    public void SelectingViewingAndWalkingThroughThePlacesAreNoSteps()
    {
        using var drawing = Prepared();
        var model = drawing.Model;
        model.ElementModeCommand.Execute(null);
        model.Click(drawing.Entity(6), drawing.Entity(6));
        model.Click(drawing.Entity(6), drawing.Entity(6));
        model.SelectArea([drawing.Entity(5)]);
        drawing.Canvas.ZoomBy(true);
        drawing.Press("NextProblemButton");
        drawing.Press("RailArcButton");
        drawing.Click(3, 3);
        drawing.Key(Key.Escape, KeyModifiers.None);
        drawing.Key(Key.Escape, KeyModifiers.None);
        drawing.Settle();
        string state = State(drawing);
        Assert.False(model.CanUndoEdit || model.CanResetEdits || drawing.Named<Grid>("EditsRow").IsVisible);
        Undo(drawing);
        Assert.Equal(state, State(drawing));
    }

    [Fact]
    public void ATextFieldKeepsItsOwnUndoAndTheKeyIsLeftToIt()
    {
        using var drawing = Prepared();
        var model = drawing.Model;
        Visit(model, () => model.CanCloseGap);
        drawing.Press("CloseGapButton");
        drawing.Settle();
        string state = State(drawing);
        var gesture = Application.Current!.PlatformSettings!.HotkeyConfiguration.Undo[0];
        var input = drawing.Named<TextBox>("ScaleInput");
        input.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = gesture.Key, KeyModifiers = gesture.KeyModifiers });
        drawing.Settle();
        Assert.Equal(state, State(drawing));
        Assert.True(model.CanUndoEdit);
    }

    [Fact]
    public void ACorrectionTheUserHasReversedByHandIsSkipped()
    {
        using var drawing = Prepared();
        var model = drawing.Model;
        string before = State(drawing);
        drawing.Press("RailLineButton");
        drawing.Click(0, 0);
        drawing.Click(0, 40);
        drawing.Press("RailElementButton");
        drawing.Settle();
        Visit(model, () => model.CanDeselect);
        var loose = model.CurrentProblem!.Elements.Single();
        drawing.Press("DeselectButton");
        drawing.Settle();
        Assert.Contains("Lose Elemente abgewählt: 1", model.EditsText);
        model.Click(loose, loose);
        drawing.Settle();
        Assert.DoesNotContain("abgewählt", model.EditsText);
        // The line is the last correction that still makes a difference.
        Undo(drawing);
        drawing.Settle();
        Assert.Equal(before, State(drawing));
        Assert.Contains(loose, model.SelectedEntities);
        Assert.False(model.CanUndoEdit);
    }

    [Fact]
    public void DecisionsOfAnotherScaleNeverComeBackButElementsDo()
    {
        using var drawing = Prepared(withoutLoose: true);
        var model = drawing.Model;
        Visit(model, () => model.CanCloseGap);
        drawing.Press("CloseGapButton");
        drawing.Settle();
        drawing.Press("RailLineButton");
        drawing.Click(0, 0);
        drawing.Click(0, 40);
        drawing.Settle();
        model.ScaleText = "1:2";
        model.CommitInputs();
        drawing.Settle();
        Assert.DoesNotContain("vereint", model.EditsText);
        Assert.Contains("Ergänzt: 1 Linie", model.EditsText);
        Assert.All(model.Repairs, repair => Assert.False(repair.IsIncluded));
        Undo(drawing);
        drawing.Settle();
        Assert.Empty(model.AddedEntities);
        Assert.All(model.Repairs, repair => Assert.False(repair.IsIncluded));
        Assert.False(model.CanUndoEdit || model.CanResetEdits);
    }

    [Fact]
    public void ResettingLeadsBackToTheDrawingAsItWasReadAndIsOneStepItself()
    {
        using var drawing = Prepared();
        var model = drawing.Model;
        string original = State(drawing);
        var file = model.Geometry!.Strokes.Select(stroke => stroke.Points).ToArray();
        Assert.False(drawing.Named<Button>("ResetEditsButton").IsVisible);

        drawing.Press("RailLineButton");
        drawing.Click(0, 0);
        drawing.Click(0, 40);
        drawing.Press("RailElementButton");
        drawing.Settle();
        Visit(model, () => model.CanDeselect);
        drawing.Press("DeselectButton");
        drawing.Settle();
        drawing.Press("ApproveRepairsButton");
        drawing.Settle();
        Assert.NotNull(model.Section);
        Small(model).IsIncluded = false;
        drawing.Settle();
        string edited = State(drawing);
        Assert.Equal("Ergänzt: 1 Linie\nEndpunkte vereint: 2\nOffen gelassen: 1\nLose Elemente abgewählt: 1", model.EditsText);

        var steps = new List<CadImportWork>();
        model.WorkStarting = (kind, _) => { lock (steps) steps.Add(kind); };
        drawing.Press("ResetEditsButton");
        Assert.False(model.CanApply);
        drawing.Settle();
        Assert.Equal(original, State(drawing));
        Assert.Equal(file, model.Geometry.Strokes.Select(stroke => stroke.Points));
        Assert.DoesNotContain(CadImportWork.Read, steps);
        Assert.Contains(CadImportWork.Prepare, steps);
        Assert.False(model.CanResetEdits);
        Assert.Equal(("0,1", "0,1", "1:1"), (model.ConnectionToleranceText, model.ContourToleranceText, model.ScaleText));

        // One step back brings everything back, and the steps before are still there.
        Undo(drawing);
        drawing.Settle();
        Assert.Equal(edited, State(drawing));
        for (int i = 0; i < 4; i++) { Assert.True(model.CanUndoEdit); Undo(drawing); drawing.Settle(); }
        Assert.Equal(original, State(drawing));
        Assert.False(model.CanUndoEdit);
    }

    [Fact]
    public void ResettingIsNotClearingTheSelection()
    {
        using var drawing = Prepared();
        var model = drawing.Model;
        drawing.Press("RailLineButton");
        drawing.Click(0, 0);
        drawing.Click(0, 40);
        drawing.Press("RailElementButton");
        drawing.Settle();
        Visit(model, () => model.CanDeselect);
        drawing.Press("DeselectButton");
        drawing.Settle();
        // An ordinary choice of the user stays: the opening is not part of the section any more.
        foreach (int line in new[] { 5, 6, 7, 8 }) model.Click(drawing.Entity(line), drawing.Entity(line));
        drawing.Settle();
        drawing.Press("ResetEditsButton");
        drawing.Settle();
        Assert.Equal(Enumerable.Range(0, 5).Select(drawing.Entity).ToHashSet(), model.SelectedEntities);

        // Clearing leaves the added elements in the drawing. What had been taken out of that selection is no longer restored.
        Undo(drawing);
        drawing.Settle();
        model.ClearSelection();
        Assert.Single(model.AddedEntities);
        Assert.True(model.CanResetEdits);
        drawing.Press("ResetEditsButton");
        drawing.Settle();
        Assert.Empty(model.SelectedEntities);
        Assert.Empty(model.AddedEntities);
        Assert.Equal(9, model.Geometry!.Strokes.Count);
    }

    [Fact]
    public void TheHistoryEndsWithTheFile()
    {
        using var drawing = Prepared();
        var model = drawing.Model;
        drawing.Press("RailLineButton");
        drawing.Click(0, 0);
        drawing.Click(0, 40);
        Small(model).IsIncluded = false;
        drawing.Load(Damaged);
        Assert.False(model.CanUndoEdit || model.CanResetEdits || model.ShowsEdits);
        Undo(drawing);
        drawing.Settle();
        Assert.Equal(9, model.Geometry!.Strokes.Count);
        Assert.Empty(model.AddedEntities);
        // A refusal of the first file means nothing for the same place of the second one.
        drawing.Prepare();
        Assert.True(Small(model).IsIncluded);
    }

    internal static CadImportDrawing Prepared(bool withoutLoose = false)
    {
        var drawing = new CadImportDrawing(withoutLoose ? Damaged.Replace("|0 0 -30 -20", "", StringComparison.Ordinal) : Damaged);
        drawing.Tolerances("0,1", "0,1");
        drawing.Prepare();
        return drawing;
    }

    internal static CadRepairProposalItem Small(CadImportWorkspaceViewModel model) => Assert.Single(model.Repairs, repair => repair.Proposal.Unattended);

    internal static void Visit(CadImportWorkspaceViewModel model, Func<bool> found)
    {
        if (!model.IsReviewOpen) model.ShowProblemCommand.Execute(null);
        for (int i = 0; i < model.Problems.Count && !found(); i++) model.NextProblemCommand.Execute(null);
        Assert.True(found(), string.Join(", ", model.Problems.Select(place => $"{place.Title} {place.IsSolved}")));
    }

    internal static void Undo(CadImportDrawing drawing)
    {
        var gesture = Application.Current!.PlatformSettings!.HotkeyConfiguration.Undo[0];
        drawing.Key(gesture.Key, gesture.KeyModifiers);
    }

    internal static void Redo(CadImportDrawing drawing)
    {
        var gesture = Application.Current!.PlatformSettings!.HotkeyConfiguration.Redo[0];
        drawing.Key(gesture.Key, gesture.KeyModifiers);
    }

    // Everything the user can see of the current state, without the solved places of the round.
    internal static string State(CadImportDrawing drawing)
    {
        var model = drawing.Model;
        return string.Join("\n",
            "Elemente " + string.Join(' ', model.Geometry!.Strokes.Select(stroke => stroke.Entity.Entity.Value)),
            "Ergänzt " + string.Join(' ', model.AddedEntities.Select(id => id.Entity.Value).Order()),
            "Auswahl " + string.Join(' ', model.SelectedEntities.Select(id => id.Entity.Value).Order()),
            "Außen " + model.OuterBoundary?.Entity.Value,
            "Reparaturen " + string.Join(' ', model.Repairs.Select(repair => $"{repair.Proposal.First}-{repair.Proposal.Second}:{repair.IsIncluded}")),
            "Stellen " + string.Join(' ', model.Problems.Where(place => !place.IsSolved).Select(place => $"{place.Kind}:{string.Join(',', place.Ends)}").Order()),
            "Offen " + model.OpenNodes.Count + "/" + model.DecisionNodes.Count,
            model.OutcomeTitle + (model.Section is null ? "" : " Fläche " + drawing.Area.ToString("F6", CultureInfo.InvariantCulture)));
    }
}
