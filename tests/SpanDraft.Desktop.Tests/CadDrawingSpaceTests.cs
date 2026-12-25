using Avalonia.Controls;
using SpanDraft.Desktop.ViewModels;
using SpanDraft.Import;
using Xunit;

namespace SpanDraft.Tests;

/// <summary>A drawing with model and paper space: selection, markings, places and connections belong to the active space alone.</summary>
[Collection("Avalonia")]
public sealed class CadDrawingSpaceTests
{
    // Both spaces use the same coordinates. Model space: a plate 100 x 60 with a rounding gap at its corner and an opening.
    // Paper space: a triangle with a gap of 0.05 mm at its tip, and an open chain.
    private const string Model = "0 0 100 0|100 0 100 60|100 60 0 60|0 60 0 0.00005|20 20 40 20|40 20 40 40|40 40 20 40|20 40 20 20";
    private const string Paper = "0 0 100 0|100 0 50 80|50.05 80 0 0|200 0 210 0|210 0 210 10";
    private static readonly int[][] Contours = [[0, 1, 2, 3], [4, 5, 6, 7], [8, 9, 10], [11, 12]];

    [Theory]
    [InlineData("nothing")]
    [InlineData("contour")]
    [InlineData("outer")]
    [InlineData("prepared")]
    [InlineData("drawn")]
    public void TheContourToolsWorkRightAfterEveryChangeOfTheSpace(string before)
    {
        using var drawing = Open(out var lines);
        var model = drawing.Model;
        for (int round = 0; round < 5; round++)
        {
            int space = round % 2;
            var (first, second) = (Contours[2 * space], Contours[2 * space + 1]);
            drawing.Named<ComboBox>("SpaceSelector").SelectedIndex = space;
            Assert.Empty(model.SelectedEntities);
            Assert.Null(model.OuterBoundary);
            Assert.Empty(model.OpenNodes);
            Assert.Empty(model.Problems);
            // Each tool is tried first in turn, so that nothing one of them has prepared helps the other.
            foreach (bool outer in round < 2 ? new[] { true, false } : [false, true])
            {
                (outer ? model.OuterModeCommand : model.ContourModeCommand).Execute(null);
                foreach (var contour in new[] { first, second })
                {
                    model.ClearSelection();
                    model.Click(lines[contour[1]], lines[contour[1]]);
                    Assert.Equal(contour.Select(line => lines[line]).ToHashSet(), model.SelectedEntities);
                    Assert.Equal(outer ? lines[contour[1]] : null, model.OuterBoundary);
                }
            }
            Assert.Equal(space == 0 ? 0 : 2, model.OpenNodes.Count); // the opening is closed, the chain is not
            Assert.Equal(space == 0 ? 1 : 0, model.ContourCount);
            model.ClearSelection();
            switch (before)
            {
                case "contour":
                    model.ContourModeCommand.Execute(null);
                    model.Click(lines[first[0]], lines[first[0]]);
                    break;
                case "outer":
                    model.OuterModeCommand.Execute(null);
                    model.Click(lines[second[0]], lines[second[0]]);
                    break;
                case "prepared":
                    model.SetSelection(first.Select(line => lines[line]));
                    drawing.Complete(drawing.Window.PrepareAsync());
                    Assert.Equal(space == 0, model.CanApply);
                    Assert.Equal(space == 1, model.HasProblems);
                    break;
                case "drawn":
                    drawing.Press("RailLineButton");
                    drawing.Click(-50, -50 - round);
                    drawing.Click(-20, -50 - round);
                    drawing.Settle();
                    break;
            }
        }
    }

    [Fact]
    public void EachSpaceGivesItsOwnSection()
    {
        using var drawing = Open(out var lines);
        var model = drawing.Model;
        for (int round = 0; round < 4; round++)
        {
            int space = round % 2;
            model.SelectedSpaceIndex = space;
            Assert.False(model.CanApply);
            Assert.Null(model.Section);
            model.ContourModeCommand.Execute(null);
            foreach (var contour in space == 0 ? Contours[..2] : [Contours[2]])
                model.Click(lines[contour[0]], lines[contour[0]]);
            drawing.Complete(drawing.Window.PrepareAsync());
            // The decision made in the first round is still known when the user comes back.
            if (round == 1) { Assert.False(model.CanApply); drawing.Press("ApproveRepairsButton"); drawing.Settle(); }
            Assert.True(model.CanApply);
            Assert.Equal(space == 0 ? 5600 : 4000, drawing.Area, space == 0 ? .01 : 2.5);
        }
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void WhatWasStillCalculatedForTheOtherSpaceIsNeverShown(bool placement, bool visible)
    {
        var held = placement ? CadImportWork.Place : CadImportWork.Prepare;
        using var drawing = Open(out var lines);
        var model = drawing.Model;
        model.SelectedSpaceIndex = 1;
        model.SetSelection(Contours[2].Select(line => lines[line]));
        drawing.Complete(drawing.Window.PrepareAsync());
        Assert.True(model.HasProblems);
        using var gate = new CadWorkGate(model, held);
        if (placement)
        {
            drawing.Press("RailLineButton");
            drawing.Click(-50, -50);
            drawing.Click(-20, -50);
        }
        else drawing.Press("ApproveRepairsButton");
        gate.WaitUntil(() => gate.Started.Contains(held));
        if (visible) model.Settle();
        model.SelectedSpaceIndex = 0;
        Nothing();
        gate.Open();
        drawing.Settle();
        Nothing();
        Assert.False(model.IsBusy);
        // The line belongs to the paper space, and it is still there.
        Assert.Equal(placement ? 1 : 0, model.AddedEntities.Count);
        Assert.Equal(placement ? 14 : 13, model.Geometry!.Strokes.Count);
        Assert.True(model.CanUndoEdit);
        model.ContourModeCommand.Execute(null);
        model.Click(lines[0], lines[0]);
        Assert.Equal(Contours[0].Select(line => lines[line]).ToHashSet(), model.SelectedEntities);

        void Nothing()
        {
            Assert.False(model.CanApply || model.HasProblems || model.HasPendingRepairs || model.HasRepairs || model.IsReviewOpen);
            Assert.Null(model.Section);
            Assert.Null(model.OutcomeTitle);
            Assert.Null(model.Focus);
            Assert.Empty(model.SelectedEntities);
            Assert.Empty(model.OpenNodes);
            Assert.Equal(0, model.ContourCount);
        }
    }

    [Fact]
    public void AdditionsAndTheirHistoryStayWithTheirSpace()
    {
        using var drawing = Open(out var lines);
        var model = drawing.Model;
        drawing.Press("RailLineButton");
        drawing.Click(100, 0);
        drawing.Click(130, -30);
        drawing.Settle();
        var line = Assert.Single(model.AddedEntities);
        model.SelectedSpaceIndex = 1;
        Assert.Equal([line], model.AddedEntities);
        Assert.Empty(model.SelectedEntities);
        // The line leaves the corner of the plate, which is a branch in the model space alone.
        model.ContourModeCommand.Execute(null);
        model.Click(lines[8], lines[8]);
        Assert.Equal(3, model.SelectedEntities.Count);
        model.SelectedSpaceIndex = 0;
        model.Click(lines[0], lines[0]);
        Assert.Single(model.SelectedEntities);
        model.SelectedSpaceIndex = 1;
        Assert.True(model.Undo());
        drawing.Settle();
        Assert.Empty(model.AddedEntities);
        Assert.Empty(model.SelectedEntities);
        model.SelectedSpaceIndex = 0;
        model.Click(lines[0], lines[0]);
        Assert.Equal(4, model.SelectedEntities.Count);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnInterruptedStepBackSelectsNothingInTheOtherSpace(bool fails)
    {
        using var drawing = Open(out var lines);
        var model = drawing.Model;
        model.SelectedSpaceIndex = 1;
        model.SetSelection(Contours[2].Select(line => lines[line]));
        drawing.Press("RailLineButton");
        drawing.Click(-50, -50);
        drawing.Click(-20, -50);
        drawing.Settle();
        using (var gate = new CadWorkGate(model, CadImportWork.Place) { Fails = fails })
        {
            Assert.True(model.Undo());
            gate.WaitUntil(() => gate.Started.Contains(CadImportWork.Place));
            if (!fails) model.Settle();
            model.SelectedSpaceIndex = 0;
            if (!fails) drawing.Press("CancelOperationButton");
            gate.Open();
            drawing.Settle();
        }
        Assert.Empty(model.SelectedEntities);
        Assert.Single(model.AddedEntities);
        Assert.Equal(14, model.Geometry!.Strokes.Count);
        Assert.True(model.Undo());
        drawing.Settle();
        Assert.Empty(model.AddedEntities);
        Assert.False(model.CanUndoEdit);
    }

    // The elements are named by their place in the lists above, because additions move the later ones in the drawing.
    private static CadImportDrawing Open(out ImportEntityId[] lines)
    {
        var drawing = new CadImportDrawing(Model, paper: Paper);
        Assert.Equal(2, drawing.Model.SpaceNames.Count);
        Assert.Equal(13, drawing.Model.Geometry!.Strokes.Count);
        lines = [.. drawing.Model.Geometry.Strokes.Select(stroke => stroke.Entity)];
        drawing.Tolerances("0,1", "0,1");
        return drawing;
    }
}
