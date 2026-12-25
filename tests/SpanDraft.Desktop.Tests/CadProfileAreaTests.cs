using System.Diagnostics;
using System.Globalization;
using System.Text;
using Avalonia;
using SpanDraft.Desktop;
using SpanDraft.Desktop.ViewModels;
using SpanDraft.Import;
using Xunit;

namespace SpanDraft.Tests;

/// <summary>What lies under the pointer in a drawing: profiles with their voids, however other lines run through them.</summary>
public sealed class CadProfileAreaTests
{
    private const string Outline = "0 0 100 0|100 0 100 60|100 60 0 60|0 60 0 0";
    private const string Void = "|20 20 40 20|40 20 40 40|40 40 20 40|20 40 20 20";
    // A sheet of 420 x 297 around it, with a title block of six fields.
    private const string Sheet = "|-50 -100 370 -100|370 -100 370 197|370 197 -50 197|-50 197 -50 -100";
    private const string TitleBlock = "|200 -100 200 -40|200 -40 370 -40|200 -60 370 -60|200 -80 370 -80|280 -40 280 -100";

    [Fact]
    public void AClickOnTheMaterialFindsTheProfileWithItsVoids()
    {
        var areas = Find(Outline + Void, "70 30 10");
        foreach (var at in new Point[] { new(5, 5), new(50, 30), new(99.9, 59.9) })
        {
            var (area, inVoid) = areas.At(at)!.Value;
            Assert.False(inVoid || area.IsOpen || areas.IsPart(area));
            Assert.Equal(2, area.Voids.Length);
            Assert.Equal(Lines(0..9), Selected(areas, at));
        }
        // A void belongs to the profile around it.
        Assert.True(areas.At(new(30, 30))!.Value.InVoid);
        Assert.True(areas.At(new(70, 30))!.Value.InVoid);
        Assert.Equal(areas.At(new(5, 5))!.Value.Area.Id, areas.At(new(70, 30))!.Value.Area.Id);
        Assert.Null(areas.At(new(101, 30)));
    }

    [Theory]
    [InlineData("across", "-20 -10 120 70")]
    [InlineData("ending in the material", "-20 30 10 30")]
    [InlineData("a centre line over the edge", "-10 30 110 30")]
    [InlineData("an extension line on an edge", "-30 0 70 0|-30 60 50 60|-25 0 -25 60")]
    [InlineData("an extension line on a whole edge and beyond", "-30 0 110 0")]
    [InlineData("a cross in a void", "15 30 45 30|30 15 30 45")]
    public void LinesThatOnlyRunThroughDoNotDivideAProfile(string name, string through)
    {
        var areas = Find(Outline + Void + "|" + through);
        foreach (var at in new Point[] { new(5, 5), new(95, 5), new(5, 55), new(95, 55), new(50, 45) })
        {
            Assert.True(areas.At(at) is { InVoid: false }, name);
            Assert.Equal(Lines(0..8), Selected(areas, at));
        }
        Assert.Equal(Lines(0..8), areas.Elements([areas.Only()!]).Select(id => id.Entity.Value).Order());
    }

    [Theory]
    [InlineData("one line", "60 0 60 60")]
    [InlineData("a hatch", "50 0 100 50|60 0 100 40|80 0 100 20|0 50 10 60|0 40 20 60")]
    [InlineData("an axis that ends at the edges and at the void", "0 30 20 30|40 30 100 30")]
    [InlineData("an axis through the void", "0 30 100 30")]
    [InlineData("a hatch through corners of the void", "0 20 40 60|20 0 80 60")]
    [InlineData("a hatch from the edge to the void", "0 40 20 60|0 10 20 30|30 0 40 10|0 20 10 30|50 60 40 40|60 60 40 38|30 0 30 20|50 0 40 22")]
    public void LinesThatEndInTheMiddleOfAnEdgeDoNotDivideAProfile(string name, string dividing)
    {
        var areas = Find(Outline + Void + "|" + dividing);
        foreach (var at in new Point[] { new(5, 15), new(95, 5), new(45, 5), new(5, 55), new(98, 55) })
        {
            Assert.True(areas.At(at) is { InVoid: false } && !areas.IsPart(areas.At(at)!.Value.Area), name);
            Assert.Equal(Lines(0..8), Selected(areas, at));
        }
        // A side view looks the same, so it is not selected without being asked.
        Assert.Null(areas.Only());
    }

    [Fact]
    public void ALineBetweenCornersDividesAndThePartsTogetherAreTheProfileWithoutIt()
    {
        var areas = Find("0 0 60 0|60 0 100 0|100 0 100 60|100 60 60 60|60 60 0 60|0 60 0 0" + Void + "|60 0 60 60");
        var (first, second) = (areas.At(new(5, 5))!.Value.Area, areas.At(new(95, 5))!.Value.Area);
        Assert.NotEqual(first.Id, second.Id);
        Assert.True(areas.IsPart(first) && areas.IsPart(second) && areas.Adjoins(first, [second]));
        // One part has its own boundary, the line included.
        Assert.Equal([1, 2, 3, 10], areas.Elements([second]).Select(Index).Order());
        Assert.Equal(Lines(0..10), areas.Elements([first, second]).Select(id => id.Entity.Value).Order());
        Assert.Null(areas.Only());
    }

    [Fact]
    public void ALineFromAContourToAVoidDividesNothing()
    {
        var areas = Find(Outline + Void + "|0 30 20 30");
        Assert.False(areas.IsPart(areas.At(new(5, 5))!.Value.Area));
        Assert.Equal(Lines(0..8), Selected(areas, new(5, 5)));
        Assert.NotNull(areas.Only());
    }

    [Theory]
    [InlineData("a missing side", "0 0 100 0|100 0 100 60|0 60 0 0")]
    [InlineData("a gap", "0 0 100 0|100 0 100 60|100 60 0 60|0 59 0 0")]
    [InlineData("a gap in the middle", "0 0 40 0|41 0 100 0|100 0 100 60|100 60 0 60|0 60 0 0")]
    public void AProfileThatIsNotClosedIsFoundAndSaysSo(string name, string lines)
    {
        int count = lines.Split('|').Length;
        var areas = Find(lines + Void);
        var (area, _) = areas.At(new(5, 5))!.Value;
        Assert.True(area.IsOpen, name);
        Assert.Equal(Lines(0..(count + 4)), Selected(areas, new(5, 5)));
        // It is no profile to select without being asked.
        Assert.Null(areas.Only());
    }

    [Fact]
    public void AGapIsFoundAlsoIfSomethingElseEndsCloserToIt()
    {
        // The upper side is missing, and marks end freely close to both corners.
        var areas = Find("0 60 0 0|0 0 100 0|100 0 100 60|-30 80 -10 70|110 70 130 80");
        Assert.Equal(Lines(0..3), Selected(areas, new(5, 5)));
        Assert.True(areas.At(new(5, 5))!.Value.Area.IsOpen);
    }

    [Theory]
    [InlineData("|20 20 40 20|40 20 40 40|40 40 20 40")]
    [InlineData("|20 20 40 20|40 20 40 40|40 40 20 40|20 40 20 21")]
    [InlineData("|20 20 40 20|40 20 40 40")]
    public void AVoidThatIsNotClosedIsNeverLeftOutUnnoticed(string inner)
    {
        int count = 4 + inner.Split('|').Length - 1;
        var areas = Find(Outline + inner);
        Assert.True(areas.At(new(5, 5))!.Value.Area.IsOpen);
        Assert.Equal(Lines(0..count), Selected(areas, new(5, 5)));
        Assert.Null(areas.Only());
    }

    [Fact]
    public void AContourThatOvershootsAtACornerStaysAContour()
    {
        var areas = Find("-1 0 101 0|100 0 100 60|100 60 0 60|0 60 0 0");
        Assert.Equal(Lines(0..4), Selected(areas, new(5, 5)));
        Assert.True(areas.At(new(5, 5))!.Value.Area.IsOpen);
        // Also if all four do.
        areas = Find("-1 0 101 0|100 -1 100 61|101 60 -1 60|0 61 0 -1");
        Assert.Equal(Lines(0..4), Selected(areas, new(5, 5)));
    }

    [Fact]
    public void TheSheetIsNoProfileAndTheOnlyProfileOnItIsFound()
    {
        var areas = Find(Outline + Void + Sheet + TitleBlock);
        Assert.Null(areas.At(new(-20, 100)));
        Assert.Null(areas.At(new(300, -50)));
        Assert.Equal(Lines(0..8), Selected(areas, new(5, 5)));
        Assert.Equal(areas.At(new(5, 5))!.Value.Area, areas.Only());
        // Two profiles leave the choice to the user. A symbol does not count.
        Assert.Null(Find(Outline + Void + Sheet + TitleBlock + "|150 0 200 0|200 0 200 60|200 60 150 60|150 60 150 0").Only());
        Assert.NotNull(Find(Outline + Void + Sheet + TitleBlock + "|150 0 153 0|153 0 150 3|150 3 150 0").Only());
    }

    [Fact]
    public void AFrameWithoutATitleBlockIsNotTakenForTheProfileInIt()
    {
        var areas = Find(Outline + Void + Sheet);
        Assert.Equal(Lines(0..8), Selected(areas, new(5, 5)));
        Assert.True(areas.At(new(30, 30))!.Value.InVoid);
        Assert.Equal(areas.At(new(5, 5))!.Value.Area, areas.Only());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1e6)]
    [InlineData(3e7)]
    public void ArcsAndTangentsAreExactAlsoFarFromTheOrigin(double origin)
    {
        // A slot: two straight sides with half circles, an extension line on the tangent, a line through the end of an arc.
        var areas = Find("0 0 100 0|100 40 0 40|-50 0 0 0|-50 40 30 40|-45 0 -45 40", "50 20 10", origin,
            Arc(100, 20, 20, 270, 90, origin) + Arc(0, 20, 20, 90, 270, origin));
        foreach (var at in new Point[] { new(-19.9, 20), new(119.9, 20), new(50, 5), new(0, 39.9), new(114, 34) })
        {
            var (area, inVoid) = areas.At(at + new Vector(origin, origin))!.Value;
            Assert.False(inVoid || area.IsOpen || areas.IsPart(area));
            Assert.Equal([0, 1, 5, 6, 7], areas.Elements([area]).Select(Index).Order());
        }
        Assert.Null(areas.At(new(origin + 115, origin + 36)));
    }

    [Fact]
    public void CurvesAreCutExactlyWhereTheyMeetAndNotAtTheirChords()
    {
        // The line meets the circle halfway between two of the points it is drawn with, where the chord lies farthest inside.
        double angle = Math.PI / 96;
        var strokes = Strokes(string.Create(CultureInfo.InvariantCulture, $"0 0 {80 * Math.Cos(angle):R} {80 * Math.Sin(angle):R}"), "0 0 50");
        var graph = CadCurveGraph.Create(strokes, TestContext.Current.CancellationToken)!;
        var crossing = Assert.Single(graph.Nodes, node => Point.Distance(node + graph.Origin, new(50 * Math.Cos(angle), 50 * Math.Sin(angle))) < 1);
        Assert.InRange(Point.Distance(crossing + graph.Origin, new(0, 0)), 50 - graph.Tolerance, 50 + graph.Tolerance);
    }

    [Fact]
    public void WhatLacksMostOfItsContourIsNoProfile()
    {
        // Two sides of a rectangle, far apart.
        var areas = Find("0 0 100 0|100 0 100 5|0 60 100 60|0 60 0 55");
        Assert.Null(areas.At(new(50, 30)));
        Assert.Null(areas.Only());
    }

    [Fact]
    public void ALineBesideThePointerMeansTheProfileItBelongsTo()
    {
        var strokes = Strokes("0 0 60 0|100 0 100 60|100 60 60 60|0 60 0 0|60 0 100 0|60 60 0 60|60 0 60 60" + Void);
        var areas = CadProfileAreas.Find(strokes, TestContext.Current.CancellationToken)!;
        Assert.Equal(areas.At(new(95, 5))!.Value.Area, areas.Beside(strokes[1].Curve, new(101, 30)));
        // Below the first part, not below the longer whole edge.
        Assert.Equal(areas.At(new(5, 5))!.Value.Area, areas.Beside(strokes[0].Curve, new(5, -1)));
        Assert.Null(areas.Beside(new(new(99999)), new(5, -1)));
    }

    [Fact]
    public void ALargeDrawingIsArrangedInTime()
    {
        // 6000 squares with a line through each row.
        var lines = new StringBuilder();
        for (int row = 0; row < 60; row++)
        {
            for (int i = 0; i < 100; i++)
            {
                (int x, int y) = (i * 10, row * 10);
                lines.Append(CultureInfo.InvariantCulture, $"{x} {y} {x + 6} {y}|{x + 6} {y} {x + 6} {y + 6}|{x + 6} {y + 6} {x} {y + 6}|{x} {y + 6} {x} {y}|");
            }
            lines.Append(CultureInfo.InvariantCulture, $"-5 {row * 10 + 3} 1005 {row * 10 + 3}|");
        }
        var strokes = Strokes(lines.ToString().TrimEnd('|'));
        var clock = Stopwatch.StartNew();
        var areas = CadProfileAreas.Find(strokes, TestContext.Current.CancellationToken)!;
        Assert.InRange(clock.Elapsed.TotalSeconds, 0, 20);
        Assert.Equal(4, areas.Elements([areas.At(new(501, 301))!.Value.Area]).Count);
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        Assert.Throws<OperationCanceledException>(() => CadProfileAreas.Find(strokes, cancelled.Token));
    }

    private static CadProfileAreas Find(string lines, string? circle = null, double origin = 0, string raw = "") =>
        CadProfileAreas.Find(Strokes(lines, circle, origin, raw), TestContext.Current.CancellationToken)!;

    private static IReadOnlyList<CadPreviewCanvas.Stroke> Strokes(string lines, string? circle = null, double origin = 0, string raw = "")
    {
        var text = new StringBuilder("0|SECTION|2|HEADER|9|$ACADVER|1|AC1015|0|ENDSEC|0|SECTION|2|ENTITIES|");
        string At(string value) => (double.Parse(value, CultureInfo.InvariantCulture) + origin).ToString("R", CultureInfo.InvariantCulture);
        foreach (string line in lines.Split('|'))
            if (line.Split(' ') is [var x1, var y1, var x2, var y2])
                text.Append(CultureInfo.InvariantCulture, $"0|LINE|100|AcDbEntity|8|0|100|AcDbLine|10|{At(x1)}|20|{At(y1)}|30|0|11|{At(x2)}|21|{At(y2)}|31|0|");
        text.Append(raw);
        if (circle?.Split(' ') is [var x, var y, var radius])
            text.Append(CultureInfo.InvariantCulture, $"0|CIRCLE|100|AcDbEntity|8|0|100|AcDbCircle|10|{At(x)}|20|{At(y)}|30|0|40|{radius}|");
        using var stream = new MemoryStream(Encoding.ASCII.GetBytes((text + "0|ENDSEC|0|EOF|").Replace('|', '\n')));
        var token = TestContext.Current.CancellationToken;
        var placement = CadImportSession.Create(CadReaders.CreateDefault().Read(stream, CadFormat.Dxf, token).Document!, token).Placement;
        first = placement.Curves.Min(curve => curve.Entity.Id.Entity.Value);
        return CadPreviewCanvas.PrepareGeometry(placement, CadCurveDerivation.Derive(placement, .01, token), token).Strokes;
    }

    private static string Arc(double x, double y, double radius, double from, double to, double origin) => string.Create(CultureInfo.InvariantCulture,
        $"0|ARC|100|AcDbEntity|8|0|100|AcDbCircle|10|{x + origin:R}|20|{y + origin:R}|30|0|40|{radius}|100|AcDbArc|50|{from}|51|{to}|");

    [ThreadStatic] private static int first;
    private static int Index(ImportEntityId id) => id.Entity.Value - first;
    private static IEnumerable<int> Lines(Range range) => Enumerable.Range(first + range.Start.Value, range.End.Value - range.Start.Value);
    private static IEnumerable<int> Selected(CadProfileAreas areas, Point at) => areas.Elements([areas.At(at)!.Value.Area]).Select(id => id.Entity.Value).Order();
}
