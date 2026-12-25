using System.Diagnostics;
using System.Globalization;
using System.Text;
using Avalonia;
using SpanDraft.Desktop;
using SpanDraft.Import;
using Xunit;

namespace SpanDraft.Tests;

/// <summary>
/// What a click finds depends on the contours there and on nothing else: not on elements far away, on the length of an axis, on
/// the position of the drawing or on how its elements are divided. No void is too narrow to be found.
/// </summary>
[Collection("Avalonia")]
public sealed class CadDistantElementTests
{
    private const string Plate = "0 0 100 0|100 0 100 60|100 60 0 60|0 60 0 0";
    private const string Notched = "0 0 100 0|100 0 100 60|100 60 50.05 60|50.05 60 50.05 40|50.05 40 50 40|50 40 50 60|50 60 0 60|0 60 0 0";
    // From 1 m to 1000 km, at the other side, an axis through the void, and lines that start at the profile itself.
    private static readonly string[] Others =
    [
        "1000 0 1000 10", "10000 0 10000 10", "100000 0 100000 10", "500000 0 500000 10", "1000000000 0 1000000000 10", "-500000 -500000 -499990 -500000",
        "-500000 30.02 500000 30.02", "-500000 60 0 60", "100 0 500000 0", "50 -500000 50 -1",
    ];

    [Theory]
    [InlineData("a bore of 1 mm", 5, 1)]
    [InlineData("a bore of 0.1 mm", 5, 1)]
    [InlineData("a slot of 0.05 mm", 8, 1)]
    [InlineData("a notch of 0.05 mm", 8, 0)]
    public void NothingElseInTheDrawingChangesASection(string name, int elements, int holes)
    {
        var (lines, radius, area) = name switch
        {
            "a bore of 1 mm" => (Plate, .5, 6000 - Math.PI / 4),
            "a bore of 0.1 mm" => (Plate, .05, 6000 - Math.PI / 400),
            "a slot of 0.05 mm" => (Plate + Box(10, 30, 90, 30.05), 0, 5996),
            _ => (Notched, 0d, 5999d),
        };
        foreach (string other in Others.Prepend(""))
        {
            using var drawing = new CadImportDrawing(lines + (other.Length > 0 ? "|" + other : ""), raw: radius > 0 ? Circle(50, 30, radius) : "");
            Check(drawing, other, 0);
        }
        foreach (double origin in new[] { -1e5, 1e6, 3e7 })
        {
            using var drawing = new CadImportDrawing(lines, origin, raw: radius > 0 ? Circle(50 + origin, 30 + origin, radius) : "");
            Check(drawing, origin.ToString(CultureInfo.InvariantCulture), origin);
        }

        void Check(CadImportDrawing drawing, string other, double origin)
        {
            Assert.True(drawing.Model.PickArea(new(5 + origin, 5 + origin), null), other);
            drawing.Settle();
            Assert.True(drawing.Model.SelectedEntities.Count == elements, $"{other}: {drawing.Model.SelectedEntities.Count} elements");
            Assert.True(Math.Abs(drawing.Area - area) < 1e-4 && drawing.Model.HoleCount == holes && drawing.Model.CanApply, $"{other}: {drawing.Area} mm²");
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(5)]
    public void AnOpenBoreIsAskedAboutHoweverLongTheAxisThroughItIs(double gap)
    {
        foreach (double y in new[] { 30.02, 30.5 })
            foreach (double half in new[] { 150, 1e4, 1e6, 1e7 })
            {
                using var drawing = new CadImportDrawing(Plate + Line(-half, y, half, y), raw: Arc(50, 30, 1, gap, 360));
                drawing.Model.PickArea(new(5, 5), null);
                drawing.Settle();
                string name = $"{y} {half}";
                Assert.True(drawing.Model.SelectedEntities.Count == 5 && !drawing.Model.SelectedEntities.Contains(drawing.Entity(4)), name);
                Assert.True(drawing.Model.Section is null && !drawing.Model.CanApply && drawing.Model.Problems.Count == 1, name);
            }
    }

    [Fact]
    public void NoVoidIsTooNarrowToBeFound()
    {
        foreach (double width in new[] { 1e-2, 1e-4, 1e-5, 1e-6 })
            foreach (string other in new[] { "", "|500000 0 500000 10" })
            {
                using var slot = new CadImportDrawing(Plate + Box(10, 30, 90, 30 + width) + other);
                Assert.Single(Material(slot).Voids);
                Assert.Equal(8, Elements(slot));
                // Without corners there is no short element that shows the width.
                using var rhombus = new CadImportDrawing(Plate + Line(10, 30, 50, 30 + width / 2) + Line(50, 30 + width / 2, 90, 30) + Line(90, 30, 50, 30 - width / 2) + Line(50, 30 - width / 2, 10, 30) + other);
                Assert.Single(Material(rhombus).Voids);
                Assert.Equal(8, Elements(rhombus));
                // If a side is missing, the import asks.
                using var open = new CadImportDrawing(Plate + Line(10, 30, 90, 30) + Line(90, 30, 90, 30 + width) + Line(90, 30 + width, 10, 30 + width) + other);
                open.Model.PickArea(new(5, 5), null);
                open.Settle();
                Assert.True(open.Model.SelectedEntities.Count == 7 && open.Model.Section is null && open.Model.HasProblems, $"{width}{other}");
            }
    }

    [Theory]
    [InlineData("a notch on an edge that goes on")]
    [InlineData("a slot that lacks a side, with lines that end on it")]
    public void LinesThatLeadBackBesideThemselvesAreNoSingleLine(string name)
    {
        foreach (double width in new[] { 1e-2, 1e-4, 1e-5, 1e-6 })
        {
            using var drawing = new CadImportDrawing(Plate + (name.StartsWith("a notch", StringComparison.Ordinal)
                ? Line(50, 60, 50, 40) + Line(50, 40, 50 + width, 40) + Line(50 + width, 40, 50 + width, 60)
                : Line(10, 30, 90, 30) + Line(90, 30, 90, 30 + width) + Line(90, 30 + width, 10, 30 + width) + Line(30, 30, 30, 39) + Line(50, 30, 50, 39) + Line(70, 30 + width, 70, 21)));
            drawing.Model.PickArea(new(5, 5), null);
            drawing.Settle();
            Assert.True(Enumerable.Range(4, 3).All(i => drawing.Model.SelectedEntities.Contains(drawing.Entity(i))), $"{width}");
            Assert.True(drawing.Model.Section is null && !drawing.Model.CanApply, $"{width}");
        }
    }

    [Fact]
    public void SeparateContoursStaySeparate()
    {
        foreach (double between in new[] { 1e-3, 1e-5, 1e-6 })
            foreach (string other in new[] { "", "|500000 0 500000 10" })
            {
                using var drawing = new CadImportDrawing(Plate + Box(100 + between, 0, 150, 60) + Box(between, 20, 10, 40) + other);
                var areas = Areas(drawing);
                var (first, second) = (areas.At(new(50, 5))!.Value.Area, areas.At(new(125, 5))!.Value.Area);
                Assert.False(areas.Adjoins(first, [second]) || areas.IsPart(first) || areas.IsPart(second) || first.IsOpen || second.IsOpen);
                // The void beside the edge is a void and no notch.
                Assert.Single(first.Voids);
                Assert.Equal((8, 4), (areas.Elements([first]).Count, areas.Elements([second]).Count));
            }
    }

    [Fact]
    public void RoundedCoordinatesAreNoGapsHoweverTheContourIsDivided()
    {
        foreach (int decimals in new[] { 4, 5, 6 })
            foreach (int parts in new[] { 1, 7, 40 })
                foreach (string other in new[] { "", "|500000 0 500000 10" })
                {
                    var (lines, arcs) = Rounded(decimals, parts);
                    var areas = CadProfileAreas.Find(Strokes(lines + other, arcs), TestContext.Current.CancellationToken)!;
                    double angle = 17.3 * Math.PI / 180;
                    var (area, inVoid) = areas.At(new(10 * Math.Cos(angle) - 10 * Math.Sin(angle), 10 * Math.Sin(angle) + 10 * Math.Cos(angle)))!.Value;
                    string name = $"{decimals} {parts}{other}";
                    Assert.True(!inVoid && !area.IsOpen && !areas.IsPart(area) && area.Voids.Length == 2, name);
                    Assert.True(areas.Elements([area]).Count == 10 * parts + 6, name);
                    Assert.Equal(area, areas.Only());
                }
    }

    [Theory]
    [InlineData("a notch on an edge that goes on")]
    [InlineData("hatch lines from edge to edge")]
    [InlineData("lines that end on the edge and on the void")]
    [InlineData("axes that end on a bore of two arcs")]
    public void LinesThatEndOnAnotherOneStillDoWithRoundedCoordinates(string name)
    {
        // The same drawing in many directions, once as exact as numbers are and once as it is saved.
        for (int turned = 0; turned < 60; turned++)
        {
            string exact = Found(13);
            foreach (int decimals in new[] { 4, 5, 6 }) Assert.True(exact == Found(decimals), $"{turned} {decimals}: {exact} / {Found(decimals)}");

            string Found(int decimals)
            {
                var (sine, cosine) = Math.SinCos(turned * 6.1 * Math.PI / 180);
                Point At(double x, double y) => new(Math.Round(x * cosine - y * sine, decimals), Math.Round(x * sine + y * cosine, decimals));
                string Turned(params double[] at) => string.Concat(at.Chunk(4).Select(line => Line(At(line[0], line[1]).X, At(line[0], line[1]).Y, At(line[2], line[3]).X, At(line[2], line[3]).Y)));
                string Round(double x, double y, double radius, double from, double to) => Arc(At(x, y).X, At(x, y).Y, radius, Math.Round(from + turned * 6.1, decimals), Math.Round(to + turned * 6.1, decimals));
                var arcs = Round(76, -26, 4, 270, 360) + Round(76, 26, 4, 0, 90) + Round(-76, 26, 4, 90, 180) + Round(-76, -26, 4, 180, 270);
                var lines = Turned(-76, -30, 76, -30, 80, -26, 80, 26, 76, 30, -76, 30, -80, 26, -80, -26);
                lines += name switch
                {
                    "a notch on an edge that goes on" => Turned(10, 30, 10, 22, 10, 22, 15, 22, 15, 22, 15, 30),
                    "hatch lines from edge to edge" => Turned([.. Enumerable.Range(0, 5).SelectMany(i => new double[] { -40 + i * 9, -30, -30 + i * 9, 30 })]),
                    "lines that end on the edge and on the void" => Turned(-20, -10, 0, -10, 0, -10, 0, 5, 0, 5, -20, 5, -20, 5, -20, -10, -10, 30, -10, 5, 0, -3, 80, -3),
                    _ => Turned(18, 0, 80, 0, -80, 0, 2, 0),
                };
                if (name.StartsWith("axes", StringComparison.Ordinal)) arcs += Round(10, 0, 8, 0, 200) + Round(10, 0, 8, 200, 360);
                var strokes = Strokes(lines, arcs);
                var areas = CadProfileAreas.Find(strokes, TestContext.Current.CancellationToken)!;
                int first = strokes.Min(stroke => stroke.Entity.Entity.Value);
                return string.Join("; ", new[] { At(-60, -20), At(-10, 0), At(10, 0) }.Select(at => areas.At(at) is not { } found ? "nothing"
                    : $"{found.InVoid} {found.Area.IsOpen} {areas.IsPart(found.Area)} {found.Area.Voids.Length} {string.Join(',', areas.Elements([found.Area]).Select(id => id.Entity.Value - first).Order())}")) + (areas.Only() is null);
            }
        }
    }

    [Fact]
    public void AVoidThatNarrowsToNothingStaysAVoid()
    {
        foreach (string other in new[] { "", "|500000 0 500000 10" })
        {
            // Two lines that meet at one end, and at the other end nearly do.
            foreach (double width in new[] { 1e-4, 1e-5, 1e-7 })
                Check($"{width}", Strokes(Plate + Line(10, 30, 90, 30 + width / 2) + Line(90, 30 + width / 2, 10, 30 + width) + other, ""), 6);
            // An arc with its chord, both between two of the points the arc is drawn with.
            foreach (double radius in new[] { 100, 1e4 })
            {
                double half = .6 / radius;
                var (sine, cosine) = Math.SinCos(half);
                string segment = Line(50 + radius * sine, 30 + radius * (cosine - 1), 50 - radius * sine, 30 + radius * (cosine - 1));
                Check($"{radius}", Strokes(Plate + segment + other, Arc(50, 30 - radius, radius, 90 - half * 180 / Math.PI, 90 + half * 180 / Math.PI)), 6);
            }
            // A slot with one side of a spline, which is drawn less exactly than the slot is wide.
            foreach (double width in new[] { .03, .003 })
                Check($"spline {width}", Strokes(Plate + Line(90, 30, 90, 30 - width) + Line(90, 30 - width, 10, 30 - width) + Line(10, 30 - width, 10, 30) + other,
                    "0|SPLINE|100|AcDbEntity|8|0|100|AcDbSpline|70|8|71|2|72|8|73|5|74|0|40|0|40|0|40|0|40|1|40|2|40|3|40|3|40|3|10|10|20|30|30|0|10|30|20|30.0001|30|0|10|50|20|30|30|0|10|70|20|30.0001|30|0|10|90|20|30|30|0|"), 8);
        }

        // A crescent that is narrower than the difference between its arcs and the points they are drawn with.
        const double rise = 20 - .0005, inner = (400 + rise * rise) / (2 * rise);
        double end = Math.Asin((inner - rise) / inner) * 180 / Math.PI;
        Check("crescent", Strokes(Plate, Arc(50, 30, 20, 0, 180) + Arc(50, 30 + rise - inner, inner, end, 90) + Arc(50, 30 + rise - inner, inner, 90, 180 - end)), 7);

        static void Check(string name, IReadOnlyList<CadPreviewCanvas.Stroke> strokes, int elements)
        {
            var areas = CadProfileAreas.Find(strokes, TestContext.Current.CancellationToken)!;
            var area = areas.At(new(5, 5))!.Value.Area;
            Assert.True(areas.Elements([area]).Count == elements && area.Voids.Length == 1, $"{name}: {areas.Elements([area]).Count} elements, {area.Voids.Length} voids");
        }
    }

    [Theory]
    [InlineData(100, .02)]
    [InlineData(500, .2)]
    public void TheVoidOfAThinTubeIsFoundWhereverItsArcsBegin(double radius, double wall)
    {
        // The points a curve is drawn with lie farther inside than the wall is thick.
        foreach (double from in new[] { 0, 1, 1.9 })
        {
            double inner = radius - wall;
            using var drawing = new CadImportDrawing("", raw: Circle(0, 0, radius) + Arc(0, 0, inner, from, from + 180) + Arc(0, 0, inner, from + 180, from + 360));
            drawing.Model.PickArea(new(radius - wall / 2, 0), null);
            drawing.Settle();
            Assert.Equal(3, drawing.Model.SelectedEntities.Count);
            Assert.Equal(Math.PI * (radius * radius - inner * inner), drawing.Area, 1e-3);
        }
    }

    [Theory]
    [InlineData("-20 10 120 50")]
    [InlineData("-10 30 110 30")]
    [InlineData("30 -10 70 70")]
    public void AnAxisInSeveralPartsRunsThroughLikeOneLine(string axis)
    {
        var at = axis.Split(' ').Select(value => double.Parse(value, CultureInfo.InvariantCulture)).ToArray();
        foreach (int parts in new[] { 1, 2, 3, 5 })
        {
            string divided = string.Concat(Enumerable.Range(0, parts).Select(i => Line(At(0, i), At(1, i), At(0, i + 1), At(1, i + 1))));
            using var drawing = new CadImportDrawing(Plate + divided, circle: "50 30 10");
            drawing.Model.PickArea(new(3, 57), null);
            drawing.Settle();
            Assert.True(drawing.Model.SelectedEntities.Count == 5 && Math.Abs(drawing.Area - 6000 + Math.PI * 100) < 1e-2, $"{parts}: {drawing.Area}");

            double At(int axis, int i) => at[axis] + (at[axis + 2] - at[axis]) * i / parts;
        }
    }

    [Fact]
    public void ADistantElementDoesNotSlowDownALargeDrawing()
    {
        // 3600 squares, each with a bore and a line through it.
        var lines = string.Concat(Enumerable.Range(0, 3600).Select(i => Box(i % 60 * 10, i / 60 * 10, i % 60 * 10 + 6, i / 60 * 10 + 6) + Line(i % 60 * 10 - 1, i / 60 * 10 + 3, i % 60 * 10 + 7, i / 60 * 10 + 3)));
        var bores = string.Concat(Enumerable.Range(0, 3600).Select(i => Circle(i % 60 * 10 + 1.5, i / 60 * 10 + 1.5, 1)));
        using var near = new CadImportDrawing(lines[1..], raw: bores);
        using var far = new CadImportDrawing(lines[1..] + "|1000000 0 1000000 5", raw: bores);
        var (alone, both) = (Time(near), Time(far));
        Assert.True(both < 4 * alone + TimeSpan.FromSeconds(1), $"{alone} {both}");
        Assert.Single(Areas(far).At(new(5, 5))!.Value.Area.Voids);

        static TimeSpan Time(CadImportDrawing drawing) => Enumerable.Range(0, 2).Min(_ =>
        {
            var clock = Stopwatch.StartNew();
            Areas(drawing);
            return clock.Elapsed;
        });
    }

    // The elements as the window shows them, without the window.
    private static IReadOnlyList<CadPreviewCanvas.Stroke> Strokes(string lines, string raw)
    {
        var token = TestContext.Current.CancellationToken;
        string text = "0|SECTION|2|HEADER|9|$ACADVER|1|AC1015|0|ENDSEC|0|SECTION|2|ENTITIES|" + string.Concat(lines.Split('|', StringSplitOptions.RemoveEmptyEntries).Select(line => line.Split(' '))
            .Select(at => $"0|LINE|100|AcDbEntity|8|0|100|AcDbLine|10|{at[0]}|20|{at[1]}|30|0|11|{at[2]}|21|{at[3]}|31|0|")) + raw + "0|ENDSEC|0|EOF|";
        using var stream = new MemoryStream(Encoding.ASCII.GetBytes(text.Replace('|', '\n')));
        var placement = CadImportSession.Create(CadReaders.CreateDefault().Read(stream, CadFormat.Dxf, token).Document!, token).Placement;
        return CadPreviewCanvas.PrepareGeometry(placement, CadCurveDerivation.Derive(placement, .01, token), token).Strokes;
    }

    private static CadProfileAreas Areas(CadImportDrawing drawing) => CadProfileAreas.Find(drawing.Model.Geometry!.Strokes, TestContext.Current.CancellationToken)!;
    private static CadProfileArea Material(CadImportDrawing drawing) => Areas(drawing).At(new(5, 5))!.Value.Area;
    private static int Elements(CadImportDrawing drawing)
    {
        var areas = Areas(drawing);
        return areas.Elements([areas.At(new(5, 5))!.Value.Area]).Count;
    }

    private static string Line(double x1, double y1, double x2, double y2) => FormattableString.Invariant($"|{x1:R} {y1:R} {x2:R} {y2:R}");
    private static string Box(double left, double bottom, double right, double top) =>
        Line(left, bottom, right, bottom) + Line(right, bottom, right, top) + Line(right, top, left, top) + Line(left, top, left, bottom);
    private static string Circle(double x, double y, double radius) => FormattableString.Invariant($"0|CIRCLE|100|AcDbEntity|8|0|100|AcDbCircle|10|{x:R}|20|{y:R}|30|0|40|{radius:R}|");
    private static string Arc(double x, double y, double radius, double from, double to) =>
        FormattableString.Invariant($"0|ARC|100|AcDbEntity|8|0|100|AcDbCircle|10|{x:R}|20|{y:R}|30|0|40|{radius:R}|100|AcDbArc|50|{from:R}|51|{to:R}|");

    // A turned plate with rounded corners, a slot with round ends and a square void, saved with few decimals.
    private static (string Lines, string Arcs) Rounded(int decimals, int parts)
    {
        const double turned = 17.3;
        var (sine, cosine) = Math.SinCos(turned * Math.PI / 180);
        var (lines, arcs) = ("", "");
        foreach (var (x1, y1, x2, y2) in new (double, double, double, double)[]
        {
            (3, 0, 97, 0), (100, 3, 100, 57), (97, 60, 3, 60), (0, 57, 0, 3), (20, 25, 40, 25), (40, 35, 20, 35), (60, 20, 80, 20), (80, 20, 80, 40), (80, 40, 60, 40), (60, 40, 60, 20),
        })
            for (int i = 0; i < parts; i++)
            {
                var (a, b) = (At(x1 + (x2 - x1) * i / parts, y1 + (y2 - y1) * i / parts), At(x1 + (x2 - x1) * (i + 1) / parts, y1 + (y2 - y1) * (i + 1) / parts));
                lines += Line(a.X, a.Y, b.X, b.Y);
            }
        foreach (var (x, y, radius, from, to) in new (double, double, double, double, double)[] { (97, 3, 3, 270, 360), (97, 57, 3, 0, 90), (3, 57, 3, 90, 180), (3, 3, 3, 180, 270), (40, 30, 5, -90, 90), (20, 30, 5, 90, 270) })
            arcs += Arc(At(x, y).X, At(x, y).Y, radius, from + turned, to + turned);
        return (lines, arcs);

        Point At(double x, double y) => new(Math.Round(x * cosine - y * sine, decimals), Math.Round(x * sine + y * cosine, decimals));
    }
}
