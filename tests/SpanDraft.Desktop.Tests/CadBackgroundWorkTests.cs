using System.Collections.Concurrent;
using Avalonia.Controls;
using Avalonia.Threading;
using SpanDraft.Desktop.ViewModels;
using Xunit;

namespace SpanDraft.Tests;

/// <summary>Which result is valid while steps in the background are held, fail, are cancelled or overtaken by further changes.</summary>
[Collection("Avalonia")]
public sealed class CadBackgroundWorkTests
{
    private const string Square = "0 0 100 0|100 0 100 60|100 60 0 60|0 60 0 0", OpenRight = "100 0 0 0|0 0 0 60|0 60 100 60";

    [Theory]
    [InlineData("line")]
    [InlineData("arc")]
    [InlineData("remove")]
    [InlineData("undo")]
    [InlineData("exclude")]
    [InlineData("select")]
    public void AFinishedChangeWithdrawsTheResultBeforeAnythingIsCalculated(string change)
    {
        using var drawing = new CadImportDrawing(OpenRight + "|20 20 40 20|100 60 100 0.005");
        var model = drawing.Model;
        drawing.Tolerances("0,01", "0,01");
        model.SetSelection(new[] { 0, 1, 2, 4 }.Select(drawing.Entity));
        drawing.Complete(drawing.Window.PrepareAsync());
        if (change is "remove" or "undo")
        {
            // A result with an added line, which is drawn over an existing side and later replaces it.
            model.ElementModeCommand.Execute(null);
            model.Click(drawing.Entity(1), drawing.Entity(1));
            drawing.Press("RailLineButton");
            drawing.Click(0, 0);
            drawing.Click(0, 60);
            drawing.Settle();
            drawing.Press("RailElementButton");
        }
        Assert.True(model.CanApply);
        var shown = model.SectionPreview;
        var (apply, save) = (drawing.Named<Button>("ApplyButton"), drawing.Named<Button>("ResultSaveButton"));
        Assert.True(apply.IsEffectivelyEnabled && save.IsEnabled);

        using var gate = new Gate(model);
        switch (change)
        {
            case "line":
                drawing.Press("RailLineButton");
                drawing.Click(20, 40);
                drawing.Move(50, 45);
                // What is only being drawn is no change yet.
                Assert.True(model.CanApply && model.Section is not null);
                drawing.Click(60, 45);
                break;
            case "arc":
                drawing.Press("RailArcButton");
                drawing.Click(20, 40);
                drawing.Click(60, 40);
                drawing.Move(40, 50);
                Assert.True(model.CanApply);
                drawing.Click(40, 50);
                break;
            case "remove":
                var added = Assert.Single(model.AddedEntities);
                model.Click(added, added);
                break;
            case "undo":
                Assert.True(model.Undo());
                break;
            case "exclude":
                model.Repairs[0].IsIncluded = false;
                break;
            default:
                model.ElementModeCommand.Execute(null);
                model.Click(drawing.Entity(3), drawing.Entity(3));
                break;
        }
        Assert.False(model.CanApply);
        Assert.Null(model.Section);
        Assert.False(model.ApplyCommand.CanExecute(null));
        Assert.False(apply.IsEffectivelyEnabled || save.IsEnabled);
        // The preview stays without a notice that nobody could read in this short time.
        Assert.Same(shown, model.SectionPreview);
        Assert.True(model.IsSectionOutdated);
        Assert.False(model.ShowsOutdated);

        gate.Open();
        drawing.Settle();
        Assert.False(model.CanApply); // every one of these changes leaves an open contour or a loose element
        Assert.True(model.HasProblems);
        Assert.Equal(1, gate.MostAtOnce);
    }

    [Fact]
    public void ManyQuickChangesNeedOneMoreRunAndOnlyTheLastOneCounts()
    {
        using var drawing = new CadImportDrawing(OpenRight);
        var model = drawing.Model;
        drawing.Prepare();
        using var gate = new Gate(model);
        drawing.Press("RailLineButton");
        // Five attempts to close the right side, four of them in the wrong place and taken back at once.
        for (int i = 0; i < 4; i++)
        {
            drawing.Click(100, 0);
            drawing.Click(100, 40 + i);
            Assert.True(model.Undo());
        }
        drawing.Click(100, 0);
        drawing.Click(100, 60);
        Assert.False(model.CanApply);
        gate.Open();
        drawing.Settle();
        Assert.Equal(6000, drawing.Area, 6);
        Assert.Single(model.AddedEntities);
        Assert.Equal(4, model.Geometry!.Strokes.Count);
        Assert.Equal(1, gate.MostAtOnce);
        // The step that was held, the last placement and its preparation.
        Assert.Equal([CadImportWork.Place, CadImportWork.Place, CadImportWork.Prepare], gate.Started);
    }

    [Fact]
    public void ASelectionDuringAPlacementNeitherRepeatsNorLosesIt()
    {
        foreach (bool round in new[] { false, true })
        {
            using var drawing = new CadImportDrawing(OpenRight);
            var model = drawing.Model;
            if (round) drawing.Prepare();
            else model.SetSelection(Enumerable.Range(0, 2).Select(drawing.Entity));
            using var gate = new Gate(model);
            drawing.Press("RailLineButton");
            drawing.Click(100, 0);
            drawing.Click(100, 60);
            drawing.Press("RailElementButton");
            model.Click(drawing.Entity(2), drawing.Entity(2));
            gate.Open();
            drawing.Settle();
            Assert.Single(gate.Started, CadImportWork.Place);
            Assert.Equal(4, model.Geometry!.Strokes.Count);
            Assert.Contains(Assert.Single(model.AddedEntities), model.SelectedEntities);
            Assert.Equal(round ? 3 : 4, model.SelectedEntities.Count);
            Assert.False(model.CanApply);
            // Before the first round nothing is prepared unasked.
            Assert.Equal(round, gate.Started.Contains(CadImportWork.Prepare));
        }
    }

    [Fact]
    public void APreparationAskedForDuringAPlacementContainsTheNewLine()
    {
        using var drawing = new CadImportDrawing(OpenRight);
        var model = drawing.Model;
        model.SetSelection(Enumerable.Range(0, 3).Select(drawing.Entity));
        using var gate = new Gate(model);
        drawing.Press("RailLineButton");
        drawing.Click(100, 0);
        drawing.Click(100, 60);
        var prepared = drawing.Window.PrepareAsync();
        Assert.True(model.IsBusy);
        gate.Open();
        drawing.Complete(prepared);
        Assert.Equal(6000, drawing.Area, 6);
        Assert.Equal([CadImportWork.Place, CadImportWork.Prepare], gate.Started);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AFailedStepNeverReleasesAResult(bool placement)
    {
        using var drawing = new CadImportDrawing(Square);
        var model = drawing.Model;
        drawing.Prepare();
        Assert.True(model.CanApply);
        model.WorkStarting = (kind, _) =>
        {
            if (kind == (placement ? CadImportWork.Place : CadImportWork.Prepare)) throw new InvalidOperationException("held back");
        };
        drawing.Press("RailLineButton");
        drawing.Click(20, 20);
        drawing.Click(60, 40);
        drawing.Settle();
        Assert.False(model.CanApply);
        Assert.Null(model.Section);
        Assert.Equal(CadImportTone.Error, model.OutcomeTone);
        Assert.Contains("held back", model.DiagnosticsText);
        // What could not be placed is gone from the list as well, so that drawing and list agree.
        Assert.Equal(placement ? 0 : 1, model.AddedEntities.Count);
        Assert.Equal(placement ? 4 : 5, model.Geometry!.Strokes.Count);
        model.WorkStarting = null;
        if (!placement) Assert.True(model.Undo());
        drawing.Complete(drawing.Window.PrepareAsync());
        drawing.Settle();
        Assert.Equal(6000, drawing.Area, 6);
    }

    [Fact]
    public void StoppingALongPlacementLeavesTheDrawingAndTheListAsTheyWere()
    {
        using var drawing = new CadImportDrawing(Square);
        var model = drawing.Model;
        drawing.Prepare();
        using var gate = new Gate(model);
        drawing.Press("RailLineButton");
        drawing.Click(20, 20);
        drawing.Click(60, 40);
        Assert.False(model.IsBusy);
        // What takes longer than a moment says so and can be stopped.
        gate.WaitUntil(() => gate.Started.Length > 0);
        model.Settle(); // what the timer does
        Assert.True(model.IsBusy);
        Assert.True(model.ShowsOutdated);
        Assert.Equal("Wird geprüft …", model.OutcomeTitle);
        drawing.Press("CancelOperationButton");
        gate.Open();
        drawing.Settle();
        Assert.Equal("Aufbereitung abgebrochen.", model.OutcomeTitle);
        Assert.False(model.IsBusy || model.CanApply);
        Assert.Empty(model.AddedEntities);
        Assert.Equal([CadImportWork.Place], gate.Started);
        drawing.Complete(drawing.Window.PrepareAsync());
        Assert.Equal(6000, drawing.Area, 6);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AnotherFileOrAClosedWindowNeverShowsWhatWasStillCalculated(bool file)
    {
        foreach (var held in new[] { CadImportWork.Place, CadImportWork.Prepare })
        {
            using var drawing = new CadImportDrawing(OpenRight);
            var model = drawing.Model;
            drawing.Prepare();
            using var gate = new Gate(model, held);
            drawing.Press("RailLineButton");
            drawing.Click(100, 0);
            drawing.Click(100, 60);
            gate.WaitUntil(() => gate.Started.Contains(held));
            var running = model.Running;
            if (!file)
            {
                drawing.Window.Close();
                gate.Open();
                drawing.Complete(running);
                Assert.Null(model.Section);
                Assert.False(model.CanApply);
                Assert.Equal(1, gate.MostAtOnce);
                continue;
            }
            // The reader waits for the running step instead of being refused.
            var stopped = new List<string?>();
            model.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(model.Geometry)) stopped.Add($"{model.Geometry?.Strokes.Count}"); };
            var next = drawing.Open("0 0 10 0|10 0 10 10|10 10 0 10|0 10 0 0|50 50 60 60");
            Assert.True(model.IsBusy);
            Assert.False(model.HasDrawing || model.ShowsAdditions || model.CanApply);
            gate.Open();
            drawing.Complete(next);
            Assert.Equal(5, model.Geometry!.Strokes.Count);
            Assert.DoesNotContain("4", stopped);
            Assert.Null(model.Section);
            Assert.Empty(model.AddedEntities);
            Assert.False(model.Undo());
            model.SetSelection(Enumerable.Range(0, 4).Select(drawing.Entity));
            drawing.Complete(drawing.Window.PrepareAsync());
            Assert.Equal(100, drawing.Area, 6);
            Assert.Equal(1, gate.MostAtOnce);
        }
    }

    [Fact]
    public void ASecondClickOnTheSameActionAddsNoSecondLine()
    {
        using var drawing = new CadImportDrawing(OpenRight);
        var model = drawing.Model;
        drawing.Prepare();
        using var gate = new Gate(model);
        drawing.Press("BridgeButton");
        drawing.Press("BridgeButton");
        gate.Open();
        drawing.Settle();
        Assert.Single(model.AddedEntities);
        Assert.Equal(6000, drawing.Area, 6);
    }

    /// <summary>Holds the steps in the background until it is opened and records them.</summary>
    private sealed class Gate : IDisposable
    {
        private readonly ManualResetEventSlim open = new();
        private readonly ConcurrentQueue<CadImportWork> started = new();
        private readonly CadImportWorkspaceViewModel model;
        private int most;

        internal Gate(CadImportWorkspaceViewModel model, CadImportWork? held = null)
        {
            this.model = model;
            int inside = 0;
            model.WorkStarting = (kind, _) =>
            {
                most = Math.Max(most, Interlocked.Increment(ref inside));
                started.Enqueue(kind);
                // Deliberately without the cancellation: a step in progress can only stop between two parts of its work.
                bool released = held is { } only && only != kind || open.Wait(TimeSpan.FromSeconds(20));
                Interlocked.Decrement(ref inside);
                if (!released) throw new TimeoutException("The gate was never opened.");
            };
        }

        internal CadImportWork[] Started => [.. started];
        internal int MostAtOnce => most;
        internal void Open() => open.Set();

        internal void WaitUntil(Func<bool> done)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            while (!done() && clock.Elapsed < TimeSpan.FromSeconds(5))
            {
                Dispatcher.UIThread.RunJobs();
                Thread.Yield();
            }
            Assert.True(done(), "The expected state did not occur.");
        }

        public void Dispose()
        {
            open.Set();
            model.WorkStarting = null;
        }
    }
}
