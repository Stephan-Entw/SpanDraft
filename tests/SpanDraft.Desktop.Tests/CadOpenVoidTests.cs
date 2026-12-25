using System.Globalization;
using SpanDraft.Desktop.ViewModels;
using Xunit;

namespace SpanDraft.Tests;

/// <summary>
/// A void whose contour is not closed. However it is drawn and into however many elements it is divided, a click on the material
/// takes it along, so that the import asks about it instead of calculating a section without it.
/// </summary>
[Collection("Avalonia")]
public sealed class CadOpenVoidTests
{
    private const string Plate = "0 0 100 0|100 0 100 60|100 60 0 60|0 60 0 0";
    private const double Full = 6000;

    [Theory]
    [InlineData("arc")]
    [InlineData("ellipse")]
    [InlineData("spline")]
    public void AnOpenVoidIsNeverLeftOutHoweverItIsDivided(string kind)
    {
        // From a rounding gap to one that lacks more than half of the contour.
        foreach (double missing in new[] { .03, 3, 30, 90, 200 })
            foreach (int parts in new[] { 1, 2, 3 })
            {
                using var drawing = new CadImportDrawing(Plate, raw: Divided(kind, 20 + missing, 380, parts));
                drawing.Settle();
                // It is no finished profile that could be selected without being asked.
                Assert.Empty(drawing.Model.SelectedEntities);
                drawing.Click(5, 5);
                drawing.Settle();
                string name = $"{kind} {missing} {parts}";
                Assert.True(drawing.Model.SelectedEntities.Count == 4 + parts, name);
                Assert.True(drawing.Model.Section is null && !drawing.Model.CanApply && drawing.Model.HasProblems, name);
            }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void ABoreWithASmallGapIsCutOutOnceTheGapMayBeClosed(int parts)
    {
        // 0.005 mm of a bore with a diameter of 20 mm.
        double gap = 2 * Math.Asin(.005 / 20) * 180 / Math.PI;
        using var drawing = new CadImportDrawing(Plate, raw: Divided("arc", gap, 360, parts));
        drawing.Click(5, 5);
        drawing.Settle();
        Assert.Equal(double.NaN, drawing.Area);
        drawing.Tolerances("0,01", "0,01");
        drawing.Model.CommitInputs();
        drawing.Settle();
        if (drawing.Model.CanBridge && double.IsNaN(drawing.Area)) drawing.Press("BridgeButton");
        drawing.Settle();
        Assert.Equal(Full - Math.PI * 100, drawing.Area, .1);
        Assert.True(drawing.Model.CanApply);
        Assert.Equal(1, drawing.Model.HoleCount);
    }

    [Fact]
    public void AnOuterContourOfOneElementIsFoundAsWell()
    {
        foreach (int parts in new[] { 1, 2 })
        {
            using var drawing = new CadImportDrawing("", raw: Divided("arc", 1, 360, parts, radius: 30), circle: "50 30 10");
            drawing.Click(25, 30);
            drawing.Settle();
            Assert.Equal(parts + 1, drawing.Model.SelectedEntities.Count);
            Assert.True(drawing.Model.HasProblems);
        }
    }

    [Theory]
    [InlineData("a notch on an edge that goes on", "|40 60 40 40|40 40 60 40|60 40 60 60", 7)]
    [InlineData("the same with a divided side", "|40 60 40 50|40 50 40 40|40 40 60 40|60 40 60 60", 8)]
    [InlineData("a notch that reaches beyond the edge", "|40 62 40 40|40 40 60 40|60 40 60 62", 7)]
    public void ANotchOnAContinuousEdgeIsNotTakenForLinesRunningThrough(string name, string notch, int count)
    {
        using var drawing = new CadImportDrawing(Plate + notch);
        drawing.Click(5, 5);
        drawing.Settle();
        Assert.True(drawing.Model.SelectedEntities.Count == count && drawing.Model.HasProblems, name);
        // Selected by a drag, the same place is shown.
        drawing.Model.ClearSelection();
        drawing.Model.SelectArea(drawing.Model.Geometry!.Strokes.Select(stroke => stroke.Entity));
        drawing.Settle();
        Assert.True(drawing.Model.HasProblems, name);
    }

    [Fact]
    public void ARoundContourThatMeetsAnotherOneIsNotTakenForALineRunningThrough()
    {
        foreach (int parts in new[] { 1, 2 })
            foreach (var (name, lines, y, from) in new[]
            {
                ("touches the edge", "", 10d, 1d), ("reaches beyond the edge", "", 60d, 170d), ("overlaps a slot", "|45 15 55 15|55 15 55 25|55 25 45 25|45 25 45 15", 30d, 1d),
            })
            {
                using var drawing = new CadImportDrawing(Plate + lines, raw: Divided("arc", from, from == 1 ? 360 : 370, parts, y: y));
                drawing.Click(5, 30);
                drawing.Settle();
                Assert.True(Enumerable.Range(0, parts).All(i => drawing.Model.SelectedEntities.Contains(drawing.Model.Geometry!.Strokes[^(i + 1)].Entity)), $"{name} {parts}");
                Assert.True(drawing.Model.HasProblems, $"{name} {parts}");
            }
    }

    [Theory]
    [InlineData("across the plate", "|-10 30 110 30|50 -10 50 70")]
    [InlineData("in the bore only", "|30 30 70 30|50 10 50 50")]
    public void AxesThroughAnOpenBoreAreNoPartOfIt(string name, string axes)
    {
        foreach (int parts in new[] { 1, 2 })
        {
            // The horizontal axis runs exactly through one end of the gap.
            using var drawing = new CadImportDrawing(Plate + axes, raw: Divided("arc", 1, 360, parts));
            drawing.Click(5, 5);
            drawing.Settle();
            Assert.True(drawing.Model.SelectedEntities.Count == 4 + parts, $"{name} {parts}");
            Assert.True(Enumerable.Range(4, 2).All(i => !drawing.Model.SelectedEntities.Contains(drawing.Entity(i))), $"{name} {parts}");
            Assert.Single(drawing.Model.Problems);
        }
    }

    [Fact]
    public void TheArcOfAThreadIsAskedAboutAndTheBoreInItStays()
    {
        foreach (int parts in new[] { 1, 3 })
        {
            using var drawing = new CadImportDrawing(Plate, raw: Divided("arc", 0, 270, parts), circle: "50 30 8.5");
            drawing.Click(5, 5);
            drawing.Settle();
            Assert.Equal(5 + parts, drawing.Model.SelectedEntities.Count);
            Assert.True(drawing.Model.HasProblems);
            // Without the arc the section is finished.
            drawing.Model.ElementModeCommand.Execute(null);
            foreach (var arc in drawing.Model.Geometry!.Strokes.Skip(4).Where(stroke => stroke.Points[0] != stroke.Points[^1] && Avalonia.Point.Distance(stroke.Points[0], new(50, 30)) > 9).ToArray())
                drawing.Model.Click(arc.Entity, arc.Curve);
            drawing.Settle();
            Assert.Equal(Full - Math.PI * 8.5 * 8.5, drawing.Area, .1);
        }
    }

    [Theory]
    [InlineData("a line", "|40 30 60 30", 6)]
    [InlineData("a divided line", "|40 30 50 30|50 30 60 30", 6)]
    [InlineData("a leader with a landing outside", "|20 20 60 80|60 80 90 80", 6)]
    public void StraightLinesInTheMaterialStillDivideAndAskNothing(string name, string lines, int area)
    {
        using var drawing = new CadImportDrawing(Plate + lines);
        drawing.Click(5, 5);
        drawing.Settle();
        Assert.True(Math.Abs(drawing.Area - area * 1000) < 1e-6 && drawing.Model.SelectedEntities.Count == 4, name);
    }

    internal static string Divided(string kind, double from, double to, int parts, double radius = 10, double y = 30) => string.Concat(Enumerable.Range(0, parts)
        .Select(i => Curve(kind, from + (to - from) * i / parts, from + (to - from) * (i + 1) / parts, radius, y)));

    private static string Curve(string kind, double from, double to, double radius, double y)
    {
        const double rad = Math.PI / 180, x = 50;
        if (kind == "arc")
            return FormattableString.Invariant($"0|ARC|100|AcDbEntity|8|0|100|AcDbCircle|10|{x:R}|20|{y:R}|30|0|40|{radius:R}|100|AcDbArc|50|{from:R}|51|{to:R}|");
        if (kind == "ellipse")
            return FormattableString.Invariant($"0|ELLIPSE|100|AcDbEntity|8|0|100|AcDbEllipse|10|{x:R}|20|{y:R}|30|0|11|{radius:R}|21|0|31|0|210|0|220|0|230|1|40|0.6|41|{from * rad:R}|42|{to * rad:R}|");
        // Cubic Bézier curves of at most 45 degrees, joined to one spline.
        int count = Math.Max(2, (int)Math.Ceiling((to - from) / 45));
        double step = (to - from) / count * rad, handle = 4d / 3 * Math.Tan(step / 4) * radius;
        var points = new List<(double X, double Y)> { At(from * rad) };
        for (int i = 0; i < count; i++)
        {
            double a = from * rad + i * step, b = a + step;
            points.Add((At(a).X - handle * Math.Sin(a), At(a).Y + handle * Math.Cos(a)));
            points.Add((At(b).X + handle * Math.Sin(b), At(b).Y - handle * Math.Cos(b)));
            points.Add(At(b));
        }
        int[] knots = [0, .. Enumerable.Range(0, count + 1).SelectMany(i => new[] { i, i, i }), count];
        return string.Create(CultureInfo.InvariantCulture, $"0|SPLINE|100|AcDbEntity|8|0|100|AcDbSpline|70|8|71|3|72|{knots.Length}|73|{points.Count}|74|0|")
            + string.Concat(knots.Select(knot => FormattableString.Invariant($"40|{knot}|"))) + string.Concat(points.Select(p => FormattableString.Invariant($"10|{p.X:R}|20|{p.Y:R}|30|0|")));

        (double X, double Y) At(double angle) => (x + radius * Math.Cos(angle), y + radius * Math.Sin(angle));
    }
}
