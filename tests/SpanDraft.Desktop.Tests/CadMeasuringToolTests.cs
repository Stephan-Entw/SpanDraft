using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using SpanDraft.Desktop;
using SpanDraft.Import;
using Xunit;

namespace SpanDraft.Tests;

/// <summary>docs/CAD_IMPORT.md#measuring: distances and radii at the elements of the drawing. Units are millimetres.</summary>
[Collection("Avalonia")]
public sealed class CadMeasuringToolTests
{
    // A rectangle, and a short level line right of it at half its height.
    private const string Shape = "0 0 100 0|100 0 100 60|100 60 0 60|0 60 0 0|120 30 150 30";
    private const string Quarter = "0|ARC|5|300|100|AcDbEntity|8|0|100|AcDbCircle|10|0|20|100|30|0|40|12.5|100|AcDbArc|50|0|51|90|";
    private const string Ellipse = "0|ELLIPSE|5|301|100|AcDbEntity|8|0|100|AcDbEllipse|10|50|20|120|30|0|11|40|21|0|31|0|40|0.5|41|0|42|6.283185307179586|";

    private static string Lines(params (double X, double Y)[] points) => string.Join("|", points.Zip(points.Skip(1)).Select(pair =>
        string.Create(CultureInfo.InvariantCulture, $"{pair.First.X:R} {pair.First.Y:R} {pair.Second.X:R} {pair.Second.Y:R}")));

    private static string Text(CadImportDrawing drawing, string part) => drawing.Named<TextBlock>($"Sketch{part}Text").Text ?? "";
    // The entries know their commands once the menu is open.
    private static void Choose(CadImportDrawing drawing, string name)
    {
        var button = drawing.Named<Button>("RailMeasureButton");
        var menu = Assert.IsType<MenuFlyout>(button.Flyout);
        menu.ShowAt(button);
        Dispatcher.UIThread.RunJobs();
        var item = menu.Items.OfType<MenuItem>().Single(item => item.Name == name);
        Assert.True(item.Command!.CanExecute(null));
        item.Command.Execute(null);
        menu.Hide();
        Dispatcher.UIThread.RunJobs();
    }

    private static bool HasLabel(CadImportDrawing drawing) => drawing.Named<Border>("SketchLabel").IsVisible;

    [Theory]
    [InlineData(0, false)]
    [InlineData(0, true)]
    [InlineData(4_500_000, false)]     // national grid coordinates
    [InlineData(4_500_000, true)]
    public void ADistanceRunsBetweenAnyTwoPointsOfTheContour(double origin, bool turned)
    {
        using var drawing = new CadImportDrawing(Shape, origin);
        var model = drawing.Model;
        if (turned) { model.AngleText = "33"; Assert.True(model.ConfirmAngle()); model.MirrorSidewaysCommand.Execute(null); drawing.Relayout(); }
        Choose(drawing, "MeasurePointsItem");
        Assert.True(model.IsMeasuring);
        drawing.Move(30, 0);
        Assert.Equal("Punkt auf der Kontur wählen", Text(drawing, "Step"));
        drawing.Click(30, 0);
        Assert.Equal("Zweiten Punkt auf der Kontur wählen", Text(drawing, "Step"));
        // Live at the pointer, and the same after the click.
        drawing.Move(100, 25);
        Assert.Equal("74,33 mm", Text(drawing, "Measure"));
        Assert.Equal("", Text(drawing, "Step"));
        drawing.Click(100, 25);
        var measure = Assert.Single(model.Measures, shown => shown.Length is not null);
        Assert.Equal(Math.Sqrt(70 * 70 + 25 * 25), measure.Length!.Value, 6);
        drawing.Leave();
        Assert.True(HasLabel(drawing));
        Assert.Equal("74,33 mm", Text(drawing, "Measure"));
    }

    [Fact]
    public void APointLiesOnTheContourAndCornersAreTakenExactly()
    {
        using var drawing = new CadImportDrawing(Shape, raw: Ellipse);
        var model = drawing.Model;
        Choose(drawing, "MeasurePointsItem");
        // Beside the line, and beside a corner: the pointer is never quite on them.
        drawing.Click(30, 60, 0, 6);
        Assert.Equal([new Point(30, 60)], model.Measures.Single().Points.Take(1), new Near(1e-9));
        drawing.Move(100, 0, 6, 5);
        Assert.Equal(CadSnapKind.Endpoint, model.Measures.Single().Snap);
        Assert.Equal(new Point(100, 0), model.Measures.Single().Points[1]);
        drawing.Click(100, 0, 6, 5);
        Assert.Equal("92,195 mm", Text(drawing, "Measure"));

        // On the curve itself, not on the lines it is drawn with.
        foreach (double angle in new[] { .3, 1.234, 4 })
        {
            drawing.Click(50 + 40 * Math.Cos(angle), 120 + 20 * Math.Sin(angle), 3, -2);
            var on = model.Measures[^1].Points[0];
            Assert.Equal(1, Math.Pow((on.X - 50) / 40, 2) + Math.Pow((on.Y - 120) / 20, 2), 12);
            drawing.Key(Key.Escape, KeyModifiers.None);
        }
    }

    [Fact]
    public void AClickBesideTheContourMeansNothing()
    {
        using var drawing = new CadImportDrawing(Shape);
        var model = drawing.Model;
        foreach (string tool in new[] { "MeasurePointsItem", "MeasureLineItem", "MeasureRadiusItem" })
        {
            Choose(drawing, tool);
            drawing.Click(50, 30);
            Assert.Empty(model.Measures);
        }
        Choose(drawing, "MeasurePointsItem");
        drawing.Click(30, 0);
        drawing.Click(50, 30);
        Assert.Equal(new Point(30, 0), Assert.Single(model.Measures).Points.Single(), new Near(1e-9));
        // Neither does the same point again, but the one picked first stays.
        drawing.Click(30, 0);
        Assert.All(model.Measures, shown => Assert.Null(shown.Length));
        drawing.Click(100, 60);
        Assert.Equal("92,195 mm", Text(drawing, "Measure"));
        // And a finished one stays until the next point is picked.
        drawing.Click(50, 30);
        Assert.Equal("92,195 mm", Text(drawing, "Measure"));
        drawing.Click(0, 20);
        Assert.Equal("", Text(drawing, "Measure"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheDistanceToALineIsPerpendicularToIt(bool turned)
    {
        using var drawing = new CadImportDrawing(Shape);
        var model = drawing.Model;
        if (turned) { model.AngleText = "-21.7".Replace('.', ','); Assert.True(model.ConfirmAngle()); drawing.Relayout(); }
        Choose(drawing, "MeasureLineItem");
        drawing.Click(35, 0);
        Assert.Equal("Gerade Linie wählen", Text(drawing, "Step"));
        // The line of the point itself has no distance from it, wherever it is hit.
        drawing.Click(70, 0);
        Assert.All(model.Measures, shown => Assert.Null(shown.Length));
        // The opposite line may be hit anywhere.
        drawing.Move(80, 60);
        Assert.Equal("60 mm", Text(drawing, "Measure"));
        // The line a click would take is marked, but only until the click.
        Assert.Equal(drawing.Entity(2), model.Measures.Single().Element!.Entity);
        drawing.Click(80, 60);
        drawing.Leave();
        var measure = Assert.Single(model.Measures);
        Assert.Equal([new(35, 0), new(35, 60)], measure.Points, new Near(1e-9));
        Assert.Null(measure.Element);
        Assert.Null(measure.Extension);

        // Where the perpendicular misses the line, it meets the extension, which is shown.
        drawing.Click(100, 45);
        drawing.Click(135, 30);
        measure = model.Measures.Single(shown => shown.Length is not null);
        Assert.Equal("15 mm", Text(drawing, "Measure"));
        Assert.Equal((new Point(120, 30), new Point(100, 30)), measure.Extension!.Value);
    }

    [Fact]
    public void ARadiusBelongsToAnArcOrACircle()
    {
        using var drawing = new CadImportDrawing(Shape, circle: "50 30 8", raw: Quarter + Ellipse);
        var model = drawing.Model;
        Choose(drawing, "MeasureRadiusItem");
        drawing.Move(50, 45);
        Assert.Equal("Bogen oder Kreis wählen", Text(drawing, "Step"));
        // Marked and measured before the click, and afterwards also without the pointer.
        drawing.Move(58, 30, 2);
        Assert.Equal("R 8 mm", Text(drawing, "Measure"));
        Assert.Equal(drawing.Entity(5), model.Measures.Single().Element!.Entity);
        drawing.Click(58, 30, 2);
        drawing.Leave();
        Assert.Equal((true, "R 8 mm"), (HasLabel(drawing), Text(drawing, "Measure")));
        Assert.Equal(new Point(50, 30), model.Measures.Single().Points[0]);
        // The circle stays marked.
        Assert.Equal(drawing.Entity(5), model.Measures.Single().Element!.Entity);
        double half = 12.5 * Math.Sqrt(.5);
        drawing.Click(half, 100 + half);
        Assert.Equal("R 12,5 mm", Text(drawing, "Measure"));
        // A click on a line changes nothing.
        drawing.Click(50, 0);
        drawing.Leave();
        Assert.Equal(("", "R 12,5 mm"), (Text(drawing, "Step"), Text(drawing, "Measure")));
        drawing.Click(10, 120);
        drawing.Leave();
        Assert.Equal(("Kein einheitlicher Radius", ""), (Text(drawing, "Step"), Text(drawing, "Measure")));
        // The message goes with the next click.
        drawing.Click(50, 0);
        drawing.Leave();
        Assert.Empty(model.Measures);
        Assert.False(HasLabel(drawing));
    }

    [Fact]
    public void ACurveOfShortLinesSaysThatItHasNoRadius()
    {
        // A side with a fillet in twelve lines, a side divided into equal parts and a corner in one oblique line.
        var fillet = Enumerable.Range(0, 13).Select(i => Math.PI / 24 * i).Select(t => (X: 60 + 20 * Math.Sin(t), Y: 20 - 20 * Math.Cos(t))).ToArray();
        string contour = Lines([(0, 0), .. fillet, (80, 60), (76, 64), (60, 64), (40, 64.0005), (20, 64), (0, 64), (0, 0)]);
        using var drawing = new CadImportDrawing(contour);
        var model = drawing.Model;
        Choose(drawing, "MeasureRadiusItem");
        foreach (int piece in new[] { 0, 1, 5, 11 })
        {
            Click(fillet[piece], fillet[piece + 1]);
            Assert.Equal("Rundung aus kurzen Linien, kein Radius vorhanden", Text(drawing, "Step"));
            Assert.Equal("", Text(drawing, "Measure"));
            drawing.Key(Key.Escape, KeyModifiers.None);
        }
        foreach (var (from, to) in new[] { ((0d, 0d), fillet[0]), (fillet[12], (80d, 60d)), ((80, 60), (76, 64)), ((60, 64), (40, 64)), ((40, 64), (20, 64)), ((0, 64), (0, 0)) })
        {
            Click(from, to);
            Assert.Empty(model.Measures);
        }

        void Click((double X, double Y) from, (double X, double Y) to) => drawing.Click((from.X + to.X) / 2, (from.Y + to.Y) / 2);
    }

    [Fact]
    public void AMeasurementFollowsUnitAndScaleAndIsNotRoundedLikeAResult()
    {
        using var drawing = new CadImportDrawing("0 0 1234.5678 0|1234.5678 0 1234.5678 60|0 60 0 0");
        var model = drawing.Model;
        Choose(drawing, "MeasurePointsItem");
        drawing.Click(0, 0);
        drawing.Click(1234.5678, 0);
        Assert.Equal("1234,568 mm", Text(drawing, "Measure"));
        model.ScaleText = "2:1";
        Assert.Equal("617,284 mm", Text(drawing, "Measure"));
        model.ScaleText = "1:1";
        model.UnitIndex = 3;
        Assert.Equal("31358,022 mm", Text(drawing, "Measure"));
        model.ScaleText = "x";
        Assert.Equal("—", Text(drawing, "Measure"));
    }

    [Fact]
    public void MeasuringChangesNothingAndEndsStepByStep()
    {
        using var drawing = new CadImportDrawing("0 0 100 0|100 0 100 60|100 60 0 60|0 60 0 0", circle: "50 30 8");
        var model = drawing.Model;
        drawing.Prepare();
        drawing.Press("RailElementButton");
        var before = (model.Section, model.SelectedEntities.Count, model.EditsText, model.CanUndoEdit, model.CanApply, drawing.Canvas.Zoom, drawing.Canvas.Offset);
        Assert.True(model.CanApply);
        var button = drawing.Named<Button>("RailMeasureButton");
        foreach (string tool in new[] { "MeasurePointsItem", "MeasureLineItem", "MeasureRadiusItem" })
        {
            Choose(drawing, tool);
            Assert.True(button.Classes.Contains("selected") && !model.IsElementMode && !model.IsDrawing);
            drawing.Click(30, 0);
            drawing.Click(70, 60);
            drawing.Click(58, 30);
            // Pulling a frame selects nothing either.
            drawing.Pointer(-5, -5, press: true);
            drawing.Pointer(110, 70, press: false);
            Assert.Equal(before, (model.Section, model.SelectedEntities.Count, model.EditsText, model.CanUndoEdit, model.CanApply, drawing.Canvas.Zoom, drawing.Canvas.Offset));
        }
        // First the measurement goes, then the tool. The one before is active again, and the selection stays.
        Assert.NotEmpty(model.Measures);
        drawing.Leave();
        drawing.Key(Key.Escape, KeyModifiers.None);
        Assert.True(model.IsMeasuring && model.Measures.Count == 0);
        drawing.Key(Key.Escape, KeyModifiers.None);
        Assert.True(model.IsElementMode && !model.IsMeasuring && !button.Classes.Contains("selected"));
        Assert.Equal(before.Count, model.SelectedEntities.Count);

        // Another tool or another drawing ends it at once.
        Choose(drawing, "MeasurePointsItem");
        drawing.Click(30, 0);
        drawing.Press("RailLineButton");
        Assert.True(model.IsLineMode && model.Measures.Count == 0);
        Choose(drawing, "MeasurePointsItem");
        drawing.Click(30, 0);
        drawing.Load(Shape);
        Assert.True(!model.IsMeasuring && model.Measures.Count == 0 && !HasLabel(drawing));
    }

    [Fact]
    public void TheLabelStaysAtItsMeasurementWhenTheDrawingMoves()
    {
        using var drawing = new CadImportDrawing(Shape);
        Choose(drawing, "MeasurePointsItem");
        drawing.Click(30, 0);
        drawing.Click(100, 25);
        drawing.Leave();
        var label = drawing.Named<Border>("SketchLabel");
        foreach (var change in new Action[] { () => drawing.Canvas.ZoomBy(false), () => drawing.Model.TurnLeftCommand.Execute(null), () => { } })
        {
            change();
            var middle = drawing.Canvas.Screen(new(65, 12.5));
            var place = new Rect(new Point(Canvas.GetLeft(label), Canvas.GetTop(label)), label.DesiredSize);
            Assert.InRange(Point.Distance(middle, place.Center), 5, label.DesiredSize.Width);
            Assert.True(new Rect(drawing.Canvas.Bounds.Size).Contains(place));
        }
        // Out of sight it has nothing to say.
        for (int i = 0; i < 12; i++) drawing.Canvas.ZoomBy(true);
        Assert.False(new Rect(drawing.Canvas.Bounds.Size).Contains(drawing.Canvas.Screen(new(65, 12.5))));
        Assert.False(label.IsVisible);
    }

    [Fact]
    public void ALabelCoversNeitherItsDimensionLineNorItsArrows()
    {
        Size label = new(64, 22);
        Point centre = new(200, 150);
        foreach (bool radius in new[] { false, true })
            foreach (double length in new[] { 3d, 12, 25, 27, 43, 45, 60, 180 })
                for (int degrees = 0; degrees < 360; degrees += 15)
                {
                    var way = new Vector(Math.Cos(degrees * Math.PI / 180), Math.Sin(degrees * Math.PI / 180)) * length;
                    var line = CadDimensionLine.Of(centre - way / 2, centre + way / 2, radius)!;
                    // The tips are exact, and each arrow has its full length beside or between them.
                    Assert.Equal(radius ? [centre + way / 2] : [centre - way / 2, centre + way / 2], line.Tips, new Near(1e-9));
                    Assert.All(line.Tips.Zip(line.Tails), arrow => Assert.True(Point.Distance(arrow.First, arrow.Second) > CadDimensionLine.ArrowLength));
                    Assert.Equal(length < (radius ? 26 : 44), line.IsOutside);
                    if (radius) Assert.InRange(Point.Distance(line.Tips[0], line.Tails[0]), 0, 40 + 1e-9);
                    var ends = line.Tips.Concat(line.Tails).ToArray();
                    var places = line.Labels(label).ToArray();
                    Assert.Equal(radius ? 2 : 4, places.Length);
                    foreach (var place in places)
                        foreach (var from in ends)
                            foreach (var to in ends)
                                for (int i = 0; i <= 40; i++)
                                    Assert.False(place.Contains(from + (to - from) * (i / 40d)), $"{radius} {length} {degrees}");
                }
    }

    [Fact]
    public void ALabelStandsInTheMiddleWhateverItsText()
    {
        using var drawing = new CadImportDrawing(Shape);
        Choose(drawing, "MeasureLineItem");
        // Without the pointer nothing else places the label.
        drawing.Model.Measure(new(0, 20), 1);
        drawing.Model.Measure(new(100, 40), 1);
        foreach (var (unit, text) in new[] { (0, "100 mm"), (3, "2540 mm"), (2, "100000 mm") })
        {
            drawing.Model.UnitIndex = unit;
            // The window keeps its size: another one would place the label anyway.
            for (int i = 0; i < 2; i++) DesktopControlEnvironment.ArrangeSection(drawing.Window, 1300, 800);
            Assert.Equal(text, Text(drawing, "Measure"));
            var label = drawing.Named<Border>("SketchLabel");
            Assert.Equal(drawing.Canvas.Screen(new(50, 20)).X, Canvas.GetLeft(label) + label.Bounds.Width / 2, 1d);
        }
    }

    [Fact]
    public void ALabelLeavesTheContourFreeWhereItCan()
    {
        // A thin wall: beside its thickness the label would cover both sides.
        using var drawing = new CadImportDrawing("0 0 80 0|80 0 80 6|80 6 6 6|6 6 6 60|6 60 0 60|0 60 0 0");
        Choose(drawing, "MeasureLineItem");
        foreach (var (from, to) in new[] { (new Point(0, 35), new Point(6, 30)), (new Point(45, 0), new Point(50, 6)) })
        {
            drawing.Click(from.X, from.Y);
            drawing.Click(to.X, to.Y);
            drawing.Leave();
            Assert.Equal("6 mm", Text(drawing, "Measure"));
            var label = drawing.Named<Border>("SketchLabel");
            var place = new Rect(new Point(Canvas.GetLeft(label), Canvas.GetTop(label)), label.DesiredSize);
            foreach (var stroke in drawing.Model.Geometry!.Strokes)
                for (int i = 0; i <= 400; i++)
                    Assert.False(place.Contains(drawing.Canvas.Screen(stroke.Points[0] + (stroke.Points[1] - stroke.Points[0]) * (i / 400d))));
        }
    }

    private sealed class Near(double tolerance) : IEqualityComparer<Point>
    {
        public bool Equals(Point x, Point y) => Point.Distance(x, y) <= tolerance;
        public int GetHashCode(Point obj) => 0;
    }
}
