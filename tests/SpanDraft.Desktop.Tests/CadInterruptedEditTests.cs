using SpanDraft.Desktop.ViewModels;
using SpanDraft.Import;
using Xunit;
using static SpanDraft.Tests.CadEditHistoryTests;

namespace SpanDraft.Tests;

/// <summary>
/// A correction is complete once the drawing contains it. If it does not get there, because the user stops it or it fails,
/// drawing, selection, decisions and history are again as they were before it.
/// </summary>
[Collection("Avalonia")]
public sealed class CadInterruptedEditTests
{
    // What the user does while the drawing cannot be placed yet, after the four corrections of Corrected.
    private static readonly Dictionary<string, Action<CadImportDrawing>> Changes = new()
    {
        ["undo the line"] = Undo,
        ["undo two corrections"] = drawing => { Undo(drawing); Undo(drawing); },
        ["undo all corrections"] = drawing => { for (int i = 0; i < 4; i++) Undo(drawing); },
        ["undo more than there is"] = drawing => { for (int i = 0; i < 7; i++) Undo(drawing); },
        ["reset"] = drawing => drawing.Press("ResetEditsMenuItem"),
        ["reset and undo an earlier step"] = drawing => { Undo(drawing); drawing.Press("ResetEditsMenuItem"); },
        ["reset and draw"] = drawing => { drawing.Press("ResetEditsMenuItem"); Draw(drawing, 70, 30, 90, 30); },
        ["remove the line"] = drawing => { var line = Last(drawing); drawing.Model.Click(line, line); },
        ["remove the line and draw another one"] = drawing =>
        {
            var line = Last(drawing);
            drawing.Model.Click(line, line);
            Draw(drawing, 70, 30, 90, 30);
        },
        ["undo and draw another line"] = drawing => { Undo(drawing); Draw(drawing, 70, 30, 90, 30); },
        ["draw two lines"] = drawing => { Draw(drawing, 70, 30, 90, 30); Draw(drawing, 70, 40, 90, 40); },
        ["draw and decide"] = drawing => { Draw(drawing, 70, 30, 90, 30); Small(drawing.Model).IsIncluded = true; },
        ["draw, undo and undo"] = drawing => { Draw(drawing, 70, 30, 90, 30); Undo(drawing); Undo(drawing); },
    };

    public static TheoryData<string, bool> Interruptions()
    {
        var data = new TheoryData<string, bool>();
        foreach (string change in Changes.Keys) { data.Add(change, false); data.Add(change, true); }
        return data;
    }

    [Theory]
    [MemberData(nameof(Interruptions))]
    public void AnInterruptedChangeLeavesEverythingAsItWasAndCanBeRepeated(string change, bool fails)
    {
        using var drawing = Corrected(out var earlier);
        var model = drawing.Model;
        string before = State(drawing), edits = model.EditsText;
        using (var gate = new CadWorkGate(model, CadImportWork.Place, passesOvertaken: true) { Fails = fails })
        {
            Changes[change](drawing);
            Assert.False(model.CanApply);
            gate.WaitUntil(() => gate.Started.Contains(CadImportWork.Place));
            if (!fails) Stop(drawing, gate);
            Assert.False(model.CanApply);
            gate.Open();
            drawing.Settle();
        }
        Assert.Equal(fails ? CadImportTone.Error : CadImportTone.Neutral, model.OutcomeTone);
        Assert.False(model.CanApply || model.IsBusy);
        Assert.Null(model.Section);
        Assert.Equal(edits, model.EditsText);
        Again(drawing);
        Assert.Equal(before, State(drawing));

        // The same change once more, this time without an interruption, gives what it gives in an untouched window.
        Changes[change](drawing);
        drawing.Settle();
        using (var other = Corrected(out _))
        {
            Changes[change](other);
            other.Settle();
            Assert.Equal(Places(State(other)), Places(State(drawing)));
            Assert.Equal(Steps(other), Steps(drawing));
        }

        // An untouched copy of the interrupted window leads back through every earlier state.
        using var copy = Corrected(out _);
        using (var gate = new CadWorkGate(copy.Model, CadImportWork.Place, passesOvertaken: true) { Fails = fails })
        {
            Changes[change](copy);
            gate.WaitUntil(() => gate.Started.Contains(CadImportWork.Place));
            if (!fails) Stop(copy, gate);
            gate.Open();
            copy.Settle();
        }
        foreach (string state in earlier.Reverse<string>())
        {
            Assert.True(copy.Model.CanUndoEdit, state);
            Undo(copy);
            copy.Settle();
            Again(copy);
            Assert.Equal(state, State(copy));
        }
        Assert.False(copy.Model.CanUndoEdit || copy.Model.CanResetEdits);
        Assert.Equal("Keine Änderung", copy.Model.EditsText);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void StoppingOnlyTheExaminationKeepsWhatIsInTheDrawingAlready(bool fails)
    {
        foreach (string change in new[] { "undo the line", "undo two corrections", "reset", "draw two lines", "decide" })
        {
            using var drawing = Corrected(out _);
            using var expected = Corrected(out _);
            foreach (var (window, interrupted) in new[] { (drawing, true), (expected, false) })
            {
                using var gate = new CadWorkGate(window.Model, CadImportWork.Prepare) { Fails = fails && interrupted };
                if (change == "decide") Small(window.Model).IsIncluded = true;
                else Changes[change](window);
                gate.WaitUntil(() => gate.Started.Contains(CadImportWork.Prepare));
                if (interrupted && !fails) Stop(window, gate);
                gate.Open();
                window.Settle();
                Assert.False(window.Model.IsBusy);
                if (interrupted) Assert.False(window.Model.CanApply);
            }
            Assert.Equal(expected.Model.EditsText, drawing.Model.EditsText);
            // The markings belong to the present state, not to the one before the change.
            Assert.Equal(Marks(expected), Marks(drawing));
            Again(drawing);
            Assert.Equal(State(expected), State(drawing));
            Assert.Equal(Steps(expected), Steps(drawing));
        }
    }

    [Fact]
    public void QuickStepsBackNeitherLoseNorRepeatOne()
    {
        using var drawing = Corrected(out var earlier);
        var model = drawing.Model;
        using (var gate = new CadWorkGate(model))
        {
            for (int i = 0; i < 4; i++) { Assert.True(model.CanUndoEdit); Undo(drawing); Assert.False(model.CanApply); }
            Assert.False(model.CanUndoEdit);
            gate.Open();
            drawing.Settle();
            Assert.Equal(1, gate.MostAtOnce);
        }
        Assert.Equal(earlier[0], State(drawing));
        Assert.False(model.CanUndoEdit || model.CanResetEdits);
    }

    [Fact]
    public void AStopAfterAPlacementTakesBackOnlyWhatCameLater()
    {
        using var drawing = Corrected(out _);
        var model = drawing.Model;
        Draw(drawing, 70, 30, 90, 30);
        drawing.Settle();
        string before = State(drawing);
        using (var gate = new CadWorkGate(model, CadImportWork.Place, passesOvertaken: true))
        {
            Undo(drawing);
            Draw(drawing, 70, 40, 90, 40);
            Undo(drawing);
            Undo(drawing);
            Undo(drawing);
            gate.WaitUntil(() => gate.Started.Contains(CadImportWork.Place));
            Stop(drawing, gate);
            gate.Open();
            drawing.Settle();
        }
        Again(drawing);
        Assert.Equal(before, State(drawing));
        Assert.Equal(5, Steps(drawing));
    }

    [Fact]
    public void WhatTheUserSelectsMeanwhileIsNoPartOfTheInterruptedChange()
    {
        using var drawing = Corrected(out _);
        var model = drawing.Model;
        using (var gate = new CadWorkGate(model, CadImportWork.Place, passesOvertaken: true))
        {
            Undo(drawing);
            model.ElementModeCommand.Execute(null);
            foreach (int line in new[] { 5, 6, 7, 8 }) model.Click(drawing.Entity(line), drawing.Entity(line));
            gate.WaitUntil(() => gate.Started.Contains(CadImportWork.Place));
            Stop(drawing, gate);
            gate.Open();
            drawing.Settle();
        }
        Assert.Equal(new[] { 0, 1, 2, 3 }.Select(drawing.Entity).Concat(model.AddedEntities).ToHashSet(), model.SelectedEntities);
        // The interrupted step had selected nothing that is not there, and the loose line is still taken out.
        Assert.Contains("Lose Elemente abgewählt: 1", model.EditsText);
        Assert.Equal(4, Steps(drawing));
    }

    [Fact]
    public void AnInterruptedStepBringsNeitherOldDecisionsNorAClearedSelectionBack()
    {
        using var drawing = Corrected(out _);
        var model = drawing.Model;
        Assert.Contains("Offen gelassen: 1", model.EditsText);
        using (var gate = new CadWorkGate(model, CadImportWork.Place, passesOvertaken: true))
        {
            drawing.Press("ResetEditsMenuItem");
            model.ScaleText = "1:2";
            model.CommitInputs();
            model.ClearSelection();
            gate.WaitUntil(() => gate.Started.Contains(CadImportWork.Place));
            model.PrepareCommand.Execute(null);
            Stop(drawing, gate);
            gate.Open();
            drawing.Settle();
        }
        Assert.Equal(2, model.AddedEntities.Count);
        Assert.Empty(model.SelectedEntities);
        Assert.Equal("Ergänzt: 2 Linien", model.EditsText);
        Assert.Equal(2, Steps(drawing));
        Assert.Empty(model.SelectedEntities);
    }

    // The missing side is drawn, the loose line taken out, the rounding gap refused, and a line drawn inside the plate.
    private static CadImportDrawing Corrected(out List<string> earlier)
    {
        var drawing = Prepared();
        var model = drawing.Model;
        var states = earlier = [];
        foreach (var step in new Action[]
        {
            () => Draw(drawing, 0, 0, 0, 40),
            () => { Visit(model, () => model.CanDeselect); drawing.Press("DeselectButton"); },
            () => Small(model).IsIncluded = false,
            () => Draw(drawing, 70, 50, 90, 50),
        })
        {
            states.Add(State(drawing));
            step();
            drawing.Settle();
        }
        model.ElementModeCommand.Execute(null);
        return drawing;
    }

    private static ImportEntityId Last(CadImportDrawing drawing) => drawing.Model.AddedEntities.MaxBy(id => id.Entity.Value);

    private static void Draw(CadImportDrawing drawing, double x1, double y1, double x2, double y2)
    {
        drawing.Press("RailLineButton");
        drawing.Click(x1, y1);
        drawing.Click(x2, y2);
        drawing.Press("RailElementButton");
    }

    private static void Stop(CadImportDrawing drawing, CadWorkGate gate)
    {
        // A step that has been overtaken by a later change ends by itself. The one that counts can be stopped.
        gate.WaitUntil(() =>
        {
            drawing.Model.Settle(); // what the timer does
            return drawing.Model.CancelRunCommand.CanExecute(null);
        });
        drawing.Press("CancelOperationButton");
    }

    private static void Again(CadImportDrawing drawing)
    {
        drawing.Complete(drawing.Window.PrepareAsync());
        drawing.Settle();
    }

    private static int Steps(CadImportDrawing drawing)
    {
        int steps = 0;
        for (; drawing.Model.CanUndoEdit; steps++) { Undo(drawing); drawing.Settle(); }
        return steps;
    }

    private static string Marks(CadImportDrawing drawing) => string.Join("\n", drawing.Model.OpenNodes.Select(node => $"{node} {drawing.Model.DecisionNodes.Contains(node)}").Order());

    // A line drawn again has another identity, so its number says nothing.
    private static string Places(string state) => System.Text.RegularExpressions.Regex.Replace(state, "[0-9]+", "#");
}
