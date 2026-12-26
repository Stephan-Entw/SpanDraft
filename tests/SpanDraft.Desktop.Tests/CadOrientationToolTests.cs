using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using SpanDraft.Desktop;
using SpanDraft.Desktop.Controls;
using SpanDraft.Desktop.ViewModels;
using SpanDraft.Import;
using Xunit;

namespace SpanDraft.Tests;

/// <summary>Turning, mirroring and levelling the drawing in the import window, with everything that has to go on working there.</summary>
[Collection("Avalonia")]
public sealed class CadOrientationToolTests
{
    // An angle without any symmetry, 70 x 95, and apart from it a triangle.
    private const string Angle = "0 0 70 0|70 0 70 10|70 10 10 10|10 10 10 95|10 95 0 95|0 95 0 0";
    private const string Two = Angle + "|200 0 260 0|260 0 220 50|220 50 200 0";

    private static readonly Dictionary<string, Action<CadImportWorkspaceViewModel>> Steps = new()
    {
        ["left"] = model => model.TurnLeftCommand.Execute(null),
        ["right"] = model => model.TurnRightCommand.Execute(null),
        ["sideways"] = model => model.MirrorSidewaysCommand.Execute(null),
        ["upright"] = model => model.MirrorUprightCommand.Execute(null),
        ["30"] = model => Turn(model, "30"),
        ["-30"] = model => Turn(model, "-30"),
    };

    [Theory]
    [InlineData("left", 0, -1, 1, 0, "95 × 70 mm")]
    [InlineData("right", 0, 1, -1, 0, "95 × 70 mm")]
    [InlineData("sideways", -1, 0, 0, 1, "70 × 95 mm")]
    [InlineData("upright", 1, 0, 0, -1, "70 × 95 mm")]
    public void ACommandMovesTheWholeDrawingAboutTheMiddleOfTheSelectionAndPreparesNothing(string step, double xx, double xy, double yx, double yy, string extent)
    {
        foreach (bool prepared in new[] { false, true })
        {
            using var drawing = Opened(prepared);
            var (model, canvas) = (drawing.Model, drawing.Canvas);
            // A finished section follows its orientation (CadSectionViewTests), but never in a view the user has chosen.
            if (prepared) canvas.ZoomBy(false);
            var view = (canvas.Zoom, canvas.Offset);
            var middle = canvas.Screen(new(35, 47.5));
            var selected = model.SelectedEntities.ToArray();
            var (iy, iz, iyz) = prepared ? Moments(model) : default;
            using var gate = new CadWorkGate(model);
            Steps[step](model);
            Assert.Empty(gate.Started);

            Assert.Equal(view, (canvas.Zoom, canvas.Offset));
            // Also what is not selected, such as the triangle.
            foreach (var (x, y) in new[] { (35, 47.5), (0, 0), (70, 10), (0, 95), (220, 50) })
            {
                var at = canvas.Screen(new(x, y));
                Assert.Equal(middle.X + (xx * (x - 35) + xy * (y - 47.5)) * canvas.Zoom, at.X, 1e-9);
                Assert.Equal(middle.Y - (yx * (x - 35) + yy * (y - 47.5)) * canvas.Zoom, at.Y, 1e-9);
            }
            Assert.Equal(selected, model.SelectedEntities);
            Assert.Equal(extent, model.ExtentText);
            Assert.True(model.CanUndoEdit);
            if (!prepared) continue;
            Assert.True(model.CanApply);
            Assert.False(model.IsSectionOutdated);
            Assert.Equal(1500 + 50, drawing.Area, 1e-9);
            var after = Moments(model);
            bool exchanged = xx == 0;
            Assert.Equal(exchanged ? iz : iy, after.Iy, iy * 1e-12);
            Assert.Equal(exchanged ? iy : iz, after.Iz, iy * 1e-12);
            Assert.Equal(-iyz, after.Iyz, iy * 1e-12);
            Assert.Equal(extent == "70 × 95 mm" ? .07 : .095, model.SectionPreview!.Width, 1e-12);
        }
    }

    [Fact]
    public void InverseCommandsLeadBackToThePlaceAndTheSectionTheyStartedFrom()
    {
        string[][] ways = [["left", "left", "left", "left"], ["left", "right"], ["30", "-30"], ["sideways", "sideways"], ["upright", "upright"],
            ["30", "sideways", "30", "sideways"], ["left", "sideways", "upright", "left"]];
        foreach (bool selected in new[] { true, false })
        {
            using var drawing = Opened(prepared: true);
            var model = drawing.Model;
            if (!selected) { model.ClearSelection(); drawing.Canvas.ZoomBy(true); }
            // Another reference point first: what follows does not start from the drawing of the file.
            foreach (string[] first in new string[][] { [], ["30"] })
            {
                foreach (string step in first) Steps[step](model);
                var before = Positions(drawing);
                var (section, extent) = (model.Section, model.ExtentText);
                var moments = selected ? Moments(model) : default;
                foreach (var way in ways)
                {
                    for (int i = 0; i < (first.Length == 0 && selected ? 100 : 5); i++)
                        foreach (string step in way) Steps[step](model);
                    // Not only close: the very same positions, however often it was repeated.
                    Assert.Equal(before, Positions(drawing));
                    Assert.Equal(extent, model.ExtentText);
                    if (selected && first.Length == 0) Assert.Same(section, model.Section);
                    else if (selected) Assert.Equal(moments, Moments(model));
                }
            }
        }
    }

    [Fact]
    public void WithoutASelectionTheMiddleOfTheVisibleAreaStaysInPlace()
    {
        using var drawing = Opened(prepared: false);
        var (model, canvas) = (drawing.Model, drawing.Canvas);
        model.ClearSelection();
        canvas.ZoomBy(true);
        drawing.Pointer(20, 20, press: true, button: MouseButton.Middle);
        drawing.Move(60, 45);
        drawing.Pointer(60, 45, press: false, button: MouseButton.Middle);
        foreach (string step in Steps.Keys)
        {
            var centre = new Point(canvas.Bounds.Width / 2, canvas.Bounds.Height / 2);
            var there = canvas.Pose.ToDrawing(canvas.VisibleCentre);
            Assert.True(Point.Distance(centre, canvas.Screen(there)) < 1e-9);
            Steps[step](model);
            Assert.True(Point.Distance(centre, canvas.Screen(there)) < 1e-9, step);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnObliqueEdgeIsPickedAndLevelledTheShorterWay(bool upright)
    {
        // A rectangle 60 x 40 drawn at 30 degrees, with an arc beside it.
        string Turned(double x1, double y1, double x2, double y2) => string.Join(' ', new[] { (x1, y1), (x2, y2) }.SelectMany(p =>
            new[] { p.Item1 * Math.Cos(Math.PI / 6) - p.Item2 * .5, p.Item1 * .5 + p.Item2 * Math.Cos(Math.PI / 6) }).Select(v => v.ToString("R", CultureInfo.InvariantCulture)));
        using var drawing = new CadImportDrawing(string.Join('|', Turned(0, 0, 60, 0), Turned(60, 0, 60, 40), Turned(60, 40, 0, 40), Turned(0, 40, 0, 0)), circle: "120 20 15");
        var (model, canvas) = (drawing.Model, drawing.Canvas);
        model.SetSelection(Enumerable.Range(0, 4).Select(drawing.Entity));
        drawing.Complete(drawing.Window.PrepareAsync());
        drawing.Press("RailLineButton");
        var middle = new Point(30 * Math.Cos(Math.PI / 6), 15);
        var command = upright ? model.UprightModeCommand : model.LevelModeCommand;

        // Escape and a click beside every straight edge change nothing.
        command.Execute(null);
        Assert.True(model.IsAligning && canvas.IsAligning && !canvas.IsDrawing);
        drawing.Click(135, 20);
        Assert.Null(canvas.Edge); // the arc is not offered
        drawing.Click(-20, 60);
        Assert.Null(canvas.Edge);
        Assert.True(model.IsAligning);
        drawing.Move(middle.X, middle.Y);
        Assert.Equal(drawing.Entity(0), canvas.Edge!.Entity);
        Assert.Equal(StandardCursorType.Hand.ToString(), canvas.Cursor?.ToString());
        Assert.True(drawing.Named<Border>("SketchLabel").IsVisible);
        Assert.Equal("Gerade Kante wählen", drawing.Named<TextBlock>("SketchStepText").Text);
        drawing.Key(Key.Escape, KeyModifiers.None);
        Assert.False(model.IsAligning || canvas.IsAligning || model.CanUndoEdit);
        Assert.Null(canvas.Edge);
        Assert.True(model.IsLineMode && canvas.IsDrawing);
        Assert.Equal(StandardCursorType.Cross.ToString(), canvas.Cursor?.ToString());
        Assert.Equal(4, model.SelectedEntities.Count);

        // Without a hover first, with a slightly missed click.
        command.Execute(null);
        drawing.Click(middle.X, middle.Y, 2, 2);
        Assert.True(model.IsLineMode);
        Assert.Equal(upright ? "Gedreht: 60°" : "Gedreht: −30°", model.EditsText);
        Assert.Equal(upright ? "40 × 60 mm" : "60 × 40 mm", model.ExtentText);
        var (iy, iz, iyz) = Moments(model);
        Assert.Equal((upright ? 40 * 216000 : 60 * 64000) / 12.0, iy, 1e-6);
        Assert.Equal((upright ? 60 * 64000 : 40 * 216000) / 12.0, iz, 1e-6);
        Assert.Equal(0, iyz, 1e-6);
        Assert.Equal(Core.Sections.SectionAxisDesignation.Y, model.Section!.Axes[0].AxisDesignation);

        // The edge is in place now: picking it again is no step.
        command.Execute(null);
        drawing.Click(middle.X, middle.Y);
        Assert.False(model.IsAligning);
        Undo(drawing);
        Assert.False(model.CanUndoEdit);
        Assert.Equal("Keine Änderung", model.EditsText);
    }

    [Theory]
    [InlineData("37,5", false)]
    [InlineData("90", false)]
    [InlineData("-120", true)]
    public void EveryCorrectionWorksAtTheShownPositionsAsInTheDrawingOfTheFile(string degrees, bool mirrored)
    {
        using var plain = CadEditHistoryTests.Prepared();
        using var turned = CadEditHistoryTests.Prepared();
        if (mirrored) turned.Model.MirrorSidewaysCommand.Execute(null);
        Turn(turned.Model, degrees);
        turned.Canvas.Fit();
        foreach (var drawing in new[] { plain, turned }) drawing.Model.CloseReview();
        Same("turned");
        Both("a click selects", drawing => { drawing.Press("RailElementButton"); drawing.Click(30, 20); });
        Both("and deselects", drawing => drawing.Click(30, 20));
        Both("the contour tool", drawing => { drawing.Press("RailContourButton"); drawing.Click(40, 30); });
        Both("and back", drawing => drawing.Click(40, 30));
        Both("the missing side between two end points", drawing => { drawing.Press("RailLineButton"); drawing.Click(0, 0, 4, 3); drawing.Click(0, 40, -3, 4); drawing.Press("RailElementButton"); });
        Both("the loose line", drawing => { CadEditHistoryTests.Visit(drawing.Model, () => drawing.Model.CanDeselect); drawing.Press("DeselectButton"); });
        // The note and the ring stand at the place that is meant.
        foreach (var place in turned.Model.Problems.Where(place => place.Points.Length > 0))
        {
            var ring = turned.Canvas.ScreenOf(place, turned.Model.BoundsOf(place))!.Value;
            Assert.All(place.Points, point => Assert.True(ring.Contains(turned.Canvas.Screen(new(point.X, point.Y)))));
        }
        Both("a gap", drawing => { CadEditHistoryTests.Visit(drawing.Model, () => drawing.Model.CanCloseGap); drawing.Press("CloseGapButton"); });
        Both("all gaps", drawing => { if (drawing.Model.HasPendingRepairs) { CadEditHistoryTests.Visit(drawing.Model, () => drawing.Model.CanCloseGap); drawing.Press("CloseGapButton"); } });
        Assert.NotNull(turned.Model.Section);
        Assert.Equal(plain.Model.Section!.GeometryProperties.I1.MetersToTheFourth, turned.Model.Section!.GeometryProperties.I1.MetersToTheFourth, 1e-18);
        Assert.Equal(plain.Model.Repairs.Select(repair => repair.Label), turned.Model.Repairs.Select(repair => repair.Label));

        void Both(string name, Action<CadImportDrawing> action)
        {
            foreach (var drawing in new[] { plain, turned }) { action(drawing); drawing.Settle(); }
            Same(name);
        }

        void Same(string name) => Assert.True(CadEditHistoryTests.State(plain) == CadEditHistoryTests.State(turned),
            $"{name}\n{CadEditHistoryTests.State(plain)}\n--\n{CadEditHistoryTests.State(turned)}");
    }

    [Fact]
    public void AStraightLineIsLevelOnTheScreenAndAnArcBendsTowardsThePointer()
    {
        using var drawing = Opened(prepared: false);
        var (model, canvas) = (drawing.Model, drawing.Canvas);
        model.MirrorSidewaysCommand.Execute(null);
        Turn(model, "25");
        drawing.Press("RailLineButton");
        drawing.Click(100, 20);
        // Far enough beside every point that could be taken over, and rather to the side than up on the screen.
        var to = canvas.Pose.ToDrawing(canvas.Pose.ToShown(new(100, 20)) + new Vector(40, 9));
        drawing.Move(to.X, to.Y, modifiers: KeyModifiers.Shift);
        var line = model.Sketch!.Points;
        Assert.Equal(canvas.Screen(line[0]).Y, canvas.Screen(line[1]).Y, 1e-9);
        Assert.Equal(canvas.Screen(line[0]).X + 40 * canvas.Zoom, canvas.Screen(line[1]).X, 1e-6);
        // Turning goes on with the line that is being drawn.
        model.TurnLeftCommand.Execute(null);
        Assert.Equal("Endpunkt ·", model.SketchStep);
        drawing.Key(Key.Escape, KeyModifiers.None);

        drawing.Press("RailArcButton");
        drawing.Click(100, 20);
        drawing.Click(140, 20);
        drawing.Click(120, 32);
        drawing.Settle();
        var arc = model.Geometry!.Strokes.Single(stroke => model.AddedEntities.Contains(stroke.Entity));
        Assert.InRange(arc.Points.Min(point => Point.Distance(point, new(120, 32))), 0, .5);
    }

    [Fact]
    public void AllKindsOfCorrectionsFormOneHistoryThatGoesBackAndForwardStepByStep()
    {
        using var drawing = CadEditHistoryTests.Prepared();
        var model = drawing.Model;
        model.CloseReview();
        var states = new List<string> { Seen(drawing) };
        (string Name, Action Do)[] steps =
        [
            ("turn", () => model.TurnLeftCommand.Execute(null)),
            ("draw", () => { drawing.Press("RailLineButton"); drawing.Click(0, 0); drawing.Click(0, 40); drawing.Press("RailElementButton"); }),
            ("mirror", () => model.MirrorUprightCommand.Execute(null)),
            ("deselect", () => { CadEditHistoryTests.Visit(model, () => model.CanDeselect); drawing.Press("DeselectButton"); }),
            ("free angle", () => Turn(model, "-12,25")),
            ("repair", () => { CadEditHistoryTests.Visit(model, () => model.CanCloseGap); drawing.Press("CloseGapButton"); }),
            ("mirror again", () => model.MirrorSidewaysCommand.Execute(null)),
            ("last repair", () => { CadEditHistoryTests.Visit(model, () => model.CanCloseGap); drawing.Press("CloseGapButton"); }),
            ("level", () => { model.LevelModeCommand.Execute(null); drawing.Click(50, 0); }),
            ("reset", () => drawing.Press("ResetEditsMenuItem")),
        ];
        foreach (var (name, step) in steps)
        {
            step();
            drawing.Settle();
            Assert.True(Seen(drawing) != states[^1], name);
            states.Add(Seen(drawing));
        }
        Assert.Contains("Fläche", states[^2]);
        // The reset leads to the drawing of the file.
        Assert.Equal(states[0], states[^1]);
        for (int round = 0; round < 2; round++)
        {
            for (int i = steps.Length - 1; i >= 0; i--)
            {
                Undo(drawing);
                drawing.Settle();
                Assert.True(states[i] == Seen(drawing), $"back: {steps[i].Name}\n{states[i]}\n--\n{Seen(drawing)}");
            }
            Assert.False(model.CanUndoEdit || model.CanResetEdits);
            for (int i = 0; i < steps.Length; i++)
            {
                if (i % 2 == 0) drawing.Press("RedoMenuItem"); else CadEditHistoryTests.Redo(drawing);
                drawing.Settle();
                Assert.True(states[i + 1] == Seen(drawing), $"forward: {steps[i].Name}\n{states[i + 1]}\n--\n{Seen(drawing)}");
            }
            Assert.False(model.CanRedoEdit);
        }
        // Without waiting for anything in between the last state is the same one.
        for (int i = 0; i < steps.Length; i++) Undo(drawing);
        for (int i = 0; i < steps.Length - 1; i++) CadEditHistoryTests.Redo(drawing);
        drawing.Settle();
        Assert.Equal(states[^2], Seen(drawing));
    }

    [Fact]
    public void ANewCorrectionEndsTheWayForwardAndCommandsWithoutEffectAreNoSteps()
    {
        using var drawing = Opened(prepared: true);
        var model = drawing.Model;
        foreach (string nothing in new[] { "0", "360", "-360", "0,0" }) Turn(model, nothing);
        model.LevelModeCommand.Execute(null);
        drawing.Click(35, 0);
        Assert.False(model.IsAligning || model.CanUndoEdit || model.CanRedoEdit || model.CanResetEdits);

        model.TurnLeftCommand.Execute(null);
        model.MirrorSidewaysCommand.Execute(null);
        Undo(drawing);
        // Selecting, zooming and what has no effect keep the way forward.
        model.Click(drawing.Entity(7), drawing.Entity(7));
        drawing.Canvas.ZoomBy(true);
        Turn(model, "0");
        Assert.True(model.CanRedoEdit && model.RedoCommand.CanExecute(null));
        model.TurnRightCommand.Execute(null);
        Assert.False(model.CanRedoEdit || model.RedoCommand.CanExecute(null));
        Undo(drawing);
        Undo(drawing);
        Assert.True(model.Pose.IsOriginal);
        Assert.False(model.CanUndoEdit);
        // Another file starts anew.
        model.TurnLeftCommand.Execute(null);
        drawing.Load(Two);
        Assert.True(model.Pose.IsOriginal && drawing.Canvas.Pose.IsOriginal);
        Assert.False(model.CanUndoEdit || model.CanRedoEdit);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnInterruptionInTheBackgroundLeavesAConsistentDrawing(bool fails)
    {
        using var drawing = CadEditHistoryTests.Prepared();
        var model = drawing.Model;
        model.CloseReview();
        model.TurnLeftCommand.Execute(null);
        model.MirrorSidewaysCommand.Execute(null);
        Undo(drawing);
        string before = Seen(drawing);
        // The line does not get into the drawing, so what was done after it is taken back too, and the way forward is still there.
        using (var gate = new CadWorkGate(model, CadImportWork.Place) { Fails = fails })
        {
            drawing.Press("RailLineButton");
            drawing.Click(0, 0);
            drawing.Click(0, 40);
            drawing.Press("RailElementButton");
            gate.WaitUntil(() => gate.Started.Contains(CadImportWork.Place));
            Turn(model, "30");
            if (!fails) { model.Settle(); drawing.Press("CancelOperationButton"); }
            gate.Open();
            drawing.Settle();
        }
        Assert.True(model.CanRedoEdit);
        drawing.Complete(drawing.Window.PrepareAsync());
        model.CloseReview();
        Assert.Equal(before, Seen(drawing));

        // A result that was calculated meanwhile appears as the drawing is shown by then, and stopping it takes back no turn.
        foreach (bool stop in new[] { false, true })
        {
            using var other = Opened(prepared: false);
            using (var gate = new CadWorkGate(other.Model, CadImportWork.Prepare) { Fails = fails && stop })
            {
                var run = other.Window.PrepareAsync();
                gate.WaitUntil(() => gate.Started.Contains(CadImportWork.Prepare));
                other.Model.TurnLeftCommand.Execute(null);
                if (stop && !fails) other.Press("CancelOperationButton");
                gate.Open();
                other.Complete(run);
                other.Settle();
                Assert.Single(gate.Started);
            }
            Assert.Equal("Gedreht: 90°", other.Model.EditsText);
            Assert.Equal("95 × 70 mm", other.Model.ExtentText);
            Assert.Equal(!stop, other.Model.CanApply);
            if (!stop) Assert.Equal(.095, other.Model.SectionPreview!.Width, 1e-12);
        }
    }

    [Fact]
    public void EachDrawingSpaceHasItsOwnOrientationAndAStepBackShowsTheSpaceItBelongsTo()
    {
        using var drawing = new CadImportDrawing(Angle, paper: "0 0 100 0|100 0 50 80|50 80 0 0");
        var model = drawing.Model;
        model.TurnLeftCommand.Execute(null);
        model.SelectedSpaceIndex = 1;
        Assert.True(model.Pose.IsOriginal && drawing.Canvas.Pose.IsOriginal);
        model.MirrorUprightCommand.Execute(null);
        Turn(model, "10");
        string[] lines = model.EditsText.Split('\n');
        Assert.Equal(["Modellbereich: Gedreht: 90°"], lines[..1]);
        Assert.EndsWith(": Gespiegelt: Links ↔ rechts · Gedreht: −170°", lines[1]);
        model.SelectedSpaceIndex = 0;
        Assert.Equal((90m, false), (model.Pose.Orientation.Degrees, model.Pose.Orientation.IsMirrored));

        Undo(drawing);
        Assert.Equal(1, model.SelectedSpaceIndex);
        Assert.Equal((180m, true), (drawing.Canvas.Pose.Orientation.Degrees, drawing.Canvas.Pose.Orientation.IsMirrored));
        Undo(drawing);
        Assert.True(model.Pose.IsOriginal);
        Undo(drawing);
        Assert.Equal(0, model.SelectedSpaceIndex);
        Assert.True(model.Pose.IsOriginal);
        Assert.False(model.CanUndoEdit);
        for (int i = 0; i < 3; i++) CadEditHistoryTests.Redo(drawing);
        Assert.Equal(1, model.SelectedSpaceIndex);
        Assert.Equal(lines, model.EditsText.Split('\n'));

        // The section on display belongs to the space it was found in.
        model.SelectedSpaceIndex = 0;
        drawing.Press("ResetEditsMenuItem");
        model.SetSelection(Enumerable.Range(0, 6).Select(drawing.Entity));
        drawing.Complete(drawing.Window.PrepareAsync());
        var shown = model.SectionPreview;
        Assert.NotNull(shown);
        model.SelectedSpaceIndex = 1;
        model.TurnLeftCommand.Execute(null);
        Assert.Same(shown, model.SectionPreview);
    }

    [Fact]
    public void TheIndicativeExtentOfACurveIsExactInEveryDirection()
    {
        using var drawing = new CadImportDrawing("0 0 10 0", circle: "50 50 25");
        var model = drawing.Model;
        model.SetSelection([drawing.Entity(1)]);
        foreach (string degrees in new[] { "0", "1,875", "43", "17" })
        {
            Turn(model, degrees);
            Assert.Equal("50 × 50 mm", model.ExtentText);
            // The points it is drawn with would give up to 0.03 less.
            var bounds = model.SelectionBounds!.Value;
            Assert.Equal((50, 50), (bounds.MaxX - bounds.MinX, bounds.MaxY - bounds.MinY), (one, other) => Math.Abs(one.Item1 - other.Item1) + Math.Abs(one.Item2 - other.Item2) < 1e-9);
        }
        Assert.Equal("Gedreht: 61,875°", model.EditsText);
    }

    [Fact]
    public void ASectionThatCannotBeRepresentedInOneOrientationIsRefusedThereAndComesBackInAnother()
    {
        // The opening leaves a wall of 1e-13 mm, which the coordinates can only express along the axes.
        using var drawing = new CadImportDrawing("0 0 60 0|60 0 60 40|60 40 0 40|0 40 0 0|1e-13 10 20 10|20 10 20 30|20 30 1e-13 30|1e-13 30 1e-13 10");
        var model = drawing.Model;
        drawing.Prepare();
        Assert.Equal(2000, drawing.Area, 1e-6);
        var works = new List<CadImportWork>();
        model.WorkStarting = (kind, _) => { lock (works) works.Add(kind); };
        Turn(model, "30");
        Assert.False(model.CanApply);
        Assert.Null(model.Section);
        Assert.True(model.IsError && model.IsSectionOutdated);
        Assert.Contains("in dieser Ausrichtung", model.DiagnosticsText);
        Turn(model, "60");
        Assert.True(model.CanApply && model.IsSuccess && !model.IsSectionOutdated);
        Assert.Equal(.04, model.SectionPreview!.Width, 1e-12);
        // Prepared while it is turned, it is refused as well.
        Turn(model, "1");
        drawing.Complete(drawing.Window.PrepareAsync());
        Assert.Null(model.Section);
        Undo(drawing);
        Assert.Equal(2000, drawing.Area, 1e-6);
        Assert.Equal([CadImportWork.Prepare], works);
    }

    [Fact]
    public void AVerySmallTurnIsNamed()
    {
        using var drawing = new CadImportDrawing("0 0 100 0.0001|0 0 0 50");
        drawing.Model.LevelModeCommand.Execute(null);
        drawing.Click(50, 0);
        Assert.Equal("Gedreht: < 0,001°", drawing.Model.EditsText);
        Turn(drawing.Model, "180");
        Assert.Equal("Gedreht: 180°", drawing.Model.EditsText);
    }

    [Theory]
    [InlineData("de-DE", 1300, 800)]
    [InlineData("de-DE", 1100, 650)]
    [InlineData("en-US", 1300, 800)]
    [InlineData("en-US", 1100, 650)]
    public void TheGroupsAndTheAngleOpenBesideTheirButtonWithoutCutOffText(string language, double width, double height)
    {
        using var drawing = new CadImportDrawing(Two, language: language);
        var (model, window) = (drawing.Model, drawing.Window);
        DesktopControlEnvironment.ArrangeSection(window, width, height);
        foreach (var (name, texts) in new[]
        {
            ("RailRotateButton", language == "de-DE" ? new[] { "90° nach links", "90° nach rechts", "Freier Winkel", "-", "Kante horizontal", "Kante vertikal" }
                : ["90° left", "90° right", "Custom angle", "-", "Edge horizontal", "Edge vertical"]),
            ("RailMirrorButton", language == "de-DE" ? ["Links ↔ rechts", "Oben ↕ unten"] : ["Left ↔ right", "Top ↕ bottom"]),
            ("RailMeasureButton", language == "de-DE" ? ["Punkt zu Punkt", "Punkt zu Linie", "Radius"] : ["Point to point", "Point to line", "Radius"]),
        })
        {
            var button = drawing.Named<Button>(name);
            var menu = Assert.IsType<MenuFlyout>(button.Flyout);
            Assert.Equal(texts, menu.Items.Select(item => item is MenuItem command ? (string?)command.Header : "-"));
            Assert.Equal(PlacementMode.RightEdgeAlignedTop, menu.Placement);
            menu.ShowAt(button);
            Dispatcher.UIThread.RunJobs();
            DesktopControlEnvironment.ArrangeSection(window, width, height);
            foreach (var item in menu.Items.OfType<MenuItem>())
            {
                Assert.True(item.IsEffectivelyEnabled, item.Name);
                Assert.IsType<Image>(item.Icon);
                foreach (var text in item.GetVisualDescendants().OfType<TextBlock>().Where(text => text.Bounds.Width > 0)) Fits(text);
            }
            menu.Hide();
        }

        // Any angle: the entry stands beside the button, takes the conventions of the language and says what is wrong.
        var free = ((MenuFlyout)drawing.Named<Button>("RailRotateButton").Flyout!).Items.OfType<MenuItem>().Single(item => item.Name == "FreeAngleItem");
        free.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        Dispatcher.UIThread.RunJobs();
        DesktopControlEnvironment.ArrangeSection(window, width, height);
        var popup = drawing.Named<Popup>("AnglePopup");
        var editor = drawing.Named<CadAngleFlyout>("AngleEditor");
        var input = editor.GetVisualDescendants().OfType<TextBox>().Single();
        Assert.True(popup.IsOpen && input.Text == "0" && drawing.Named<Button>("RailRotateButton").Classes.Contains("selected"));
        input.Text = "abc";
        Enter(Key.Enter);
        Assert.True(popup.IsOpen && model.HasAngleError && !model.CanUndoEdit);
        DesktopControlEnvironment.ArrangeSection(window, width, height);
        foreach (var text in editor.GetVisualDescendants().OfType<TextBlock>().Where(text => text.IsEffectivelyVisible && text.Bounds.Width > 0)) Fits(text);
        input.Text = language == "de-DE" ? "22,5" : "22.5";
        Enter(Key.Escape);
        Assert.False(popup.IsOpen || model.CanUndoEdit || drawing.Named<Button>("RailRotateButton").Classes.Contains("selected"));
        free.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("0", input.Text);
        input.Text = language == "de-DE" ? "-22,5" : "-22.5";
        Enter(Key.Enter);
        Assert.False(popup.IsOpen);
        // Clockwise.
        Assert.Equal(337.5m, model.Pose.Orientation.Degrees);

        void Enter(Key key) => input.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = key });

        static void Fits(TextBlock text)
        {
            var layout = text.TextLayout;
            Assert.True(layout.TextLines.Count == 1 && layout.WidthIncludingTrailingWhitespace <= text.Bounds.Width + .6 && layout.Height <= text.Bounds.Height + .6, text.Text);
        }
    }

    private static CadImportDrawing Opened(bool prepared)
    {
        var drawing = new CadImportDrawing(Two);
        drawing.Model.SetSelection(Enumerable.Range(0, 6).Select(drawing.Entity));
        if (prepared) drawing.Complete(drawing.Window.PrepareAsync());
        // The result column has changed the size of the drawing by now.
        drawing.Settle();
        return drawing;
    }

    private static void Turn(CadImportWorkspaceViewModel model, string degrees)
    {
        model.AngleText = degrees;
        Assert.True(model.ConfirmAngle(), degrees);
    }

    private static void Undo(CadImportDrawing drawing) => CadEditHistoryTests.Undo(drawing);

    private static Point[] Positions(CadImportDrawing drawing) => [.. drawing.Model.Geometry!.Strokes.SelectMany(stroke => stroke.Points).Select(drawing.Canvas.Screen)];

    private static (double Iy, double Iz, double Iyz) Moments(CadImportWorkspaceViewModel model)
    {
        var properties = model.Section!.GeometryProperties;
        return (properties.Iy.MetersToTheFourth * 1e12, properties.Iz.MetersToTheFourth * 1e12, properties.Iyz.MetersToTheFourth * 1e12);
    }

    // What the user sees, with the orientation and the numbers that follow from it.
    private static string Seen(CadImportDrawing drawing) => string.Join("\n", CadEditHistoryTests.State(drawing), drawing.Model.EditsText, drawing.Model.ExtentText,
        "Lage " + string.Join(' ', new[] { new Point(0, 0), new Point(100, 0), new Point(0, 60) }.Select(point => drawing.Model.Pose.ToShown(point)).Select(point => FormattableString.Invariant($"{point.X:F9}/{point.Y:F9}"))),
        drawing.Model.Section is null ? "" : FormattableString.Invariant($"{Moments(drawing.Model).Iy:F3} {Moments(drawing.Model).Iz:F3} {Moments(drawing.Model).Iyz:F3}"));
}
