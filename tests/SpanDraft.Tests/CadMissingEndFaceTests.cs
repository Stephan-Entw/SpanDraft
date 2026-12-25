using System.Collections.Immutable;
using SpanDraft.Engineering;
using SpanDraft.Import;
using Xunit;
using static SpanDraft.Tests.CadPlacementDocument;

namespace SpanDraft.Tests;

/// <summary>
/// Gaps below the unattended limit that can still stand for a missing element: the preparation asks instead of joining their
/// ends, which would let a thin wall run out to a point. Lengths are in mm.
/// </summary>
public sealed class CadMissingEndFaceTests
{
    private const double Width = 40, Height = 30;
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(.009, .01, 1, 0, 0)]
    [InlineData(.009, .5, 1, 0, 0)]
    [InlineData(.004, .01, 1, 0, 0)]
    [InlineData(.00005, .0001, 1, 0, 0)]     // below the default tolerance, too
    [InlineData(.009, .01, 1000, 0, 0)]      // drawn in units of 1 m
    [InlineData(.009, .01, .02, 0, 0)]       // drawn 50 times as large
    [InlineData(.009, .01, 1, 90, 1)]
    [InlineData(.009, .01, 1, 33, 2)]
    [InlineData(.009, .01, 25.4, 211.7, 3)]
    public void TheMissingEndFacesOfAThinWallAreNeverReplacedByAPointUnnoticed(double wall, double connection, double unit, double degrees, int order)
    {
        var lines = Turn(Channel(wall), degrees, unit, order);
        double full = 100 * wall - 2 * wall * wall;
        var (session, pending) = Import(lines, connection, unit);
        Assert.Null(pending.Section);
        Assert.Equal(CadSectionImportStatus.DecisionRequired, pending.Status);
        var candidate = pending.Geometry.Candidate!;
        Assert.True(candidate.DecisionPending);
        Assert.Empty(candidate.AppliedConnections);
        Assert.Equal(4, candidate.OpenEnds.Length);
        Assert.All(candidate.OpenEnds, end => Assert.Equal(CadOpenEndReason.DecisionRequired, end.Reason));
        Assert.All(candidate.Preparation!.Connections.Items, item => Assert.True(item.MayReplaceElement));
        Assert.Equal([0, 1], candidate.Preparation.DecisionRequired.Order());

        // The user may still say that the legs end in a point.
        var pointed = CadSectionMeasurement.ImportAutomatic(session, All(session), Scale(unit), Limits(connection),
            new(candidate.Preparation, [0, 1]), cancellationToken: Token);
        Assert.Equal(CadSectionImportStatus.Verified, pointed.Status);
        // Each leg loses half of its area, up to its corner. Both sides give way alike, whatever the order of the elements.
        AssertRelative(full - wall * (Height - wall / 2), pointed.Section!.Area.SquareMillimeters);

        // A line across each end keeps the wall, and then nothing is left to repair.
        var (_, closed) = Import(Turn([.. Channel(wall), .. Faces(wall)], degrees, unit, order), connection, unit);
        Assert.Equal(CadSectionImportStatus.Verified, closed.Status);
        Assert.Empty(closed.Geometry.Candidate!.AppliedConnections);
        AssertRelative(full, closed.Section!.Area.SquareMillimeters);
    }

    public static TheoryData<string, double, string> OtherWalls() => new()
    {
        // A fin on a block: its sides are divided near the end, unequally and with a very short last piece.
        { "divided sides", .009, "0 0 20 0|20 0 20 10|20 10 10.009 10|10.009 10 10.009 14.98|10.009 14.98 10.009 15|10 15 10 14|10 14 10 10|10 10 0 10|0 10 0 0" },
        { "a slanted end", .0085, "0 0 20 0|20 0 20 10|20 10 10.006 10|10.006 10 10.006 15|10 15.006 10 10|10 10 0 10|0 10 0 0" },
        { "a wall three times as thick at its root", .003, "0 0 20 0|20 0 20 10|20 10 10.009 10|10.009 10 10.006 15|10.003 15 10 10|10 10 0 10|0 10 0 0" },
        // The space between two walls is material of nobody, and its missing end changes the section all the same.
        { "a slot", .009, "0 0 20 0|20 0 20 10|20 10 0 10|0 10 0 0|5 5 15 5|15 5 15 5.009|15 5.009 5 5.009" },
    };

    [Theory]
    [MemberData(nameof(OtherWalls))]
    public void SidesThatRunBesideEachOtherAreAsked(string name, double gap, string text)
    {
        var (_, section) = Import(Lines(text), .01, 1);
        Assert.True(section.Section is null, name);
        var item = Assert.Single(section.Geometry.Candidate!.Preparation!.Connections.Items);
        Assert.InRange(item.DistanceMeters * 1000, gap * .99, gap * 1.01);
        Assert.True(item.MayReplaceElement, name);
        Assert.False(item.Unattended, name);
    }

    [Theory]
    [InlineData(90)]
    [InlineData(270)]
    [InlineData(355)]
    public void ABentWallIsAskedLikeAStraightOne(double degrees)
    {
        // Two arcs about one centre, 0.009 apart, with an end face at one end only.
        const double inner = 10, wall = .009;
        double sweep = degrees * Math.PI / 180;
        var doc = new CadPlacementDocument();
        doc.Add(doc.Model, new RawArc(default, inner, new(0), new(sweep), new(0, 0, 1), 0));
        doc.Add(doc.Model, new RawArc(default, inner + wall, new(0), new(sweep), new(0, 0, 1), 0));
        doc.Add(doc.Model, Line(inner, 0, inner + wall, 0));
        var (_, section) = Import(doc, .01, 1);
        Assert.Null(section.Section);
        Assert.True(Assert.Single(section.Geometry.Candidate!.Preparation!.Connections.Items).MayReplaceElement);
    }

    public static TheoryData<string, string> OrdinaryJoints() => new()
    {
        { "a corner", "0 0 40 0|40 0.009 40 30|40 30 0 30|0 30 0 0" },
        { "a corner beside a thin wall", "0 0 40 0|40 0.0005 40 30|40 30 39.991 30|39.991 30 39.991 0.009|39.991 0.009 0 0.009|0 0.009 0 0" },
        { "a straight side in two parts", "0 0 20 0|20.009 0 40 0|40 0 40 30|40 30 0 30|0 30 0 0" },
        { "a short bevel", "0 0 39.9 0|39.905 0 40 0.1|40 0.1 40 30|40 30 0 30|0 30 0 0" },
        // Tips that are meant: 5.7, 1.1 and 0.57 degrees. The gap is lost in what lies between their sides.
        { "a tip of 1 in 10", "0 0 100 0|100 0.009 0 10|0 10 0 0" },
        { "a tip of 1 in 50", "0 0 100 0|100 0.005 0 2|0 2 0 0" },
        { "a tip of 1 in 100 with a rounding gap", "0 0 100 0|100 0.0001 0 1|0 1 0 0" },
    };

    [Theory]
    [MemberData(nameof(OrdinaryJoints))]
    public void OrdinaryJointsAndIntendedTipsAreStillClosedWithoutAQuestion(string name, string text)
    {
        foreach (double degrees in new[] { 0, 47.3 })
        {
            var (_, section) = Import(Turn(Lines(text), degrees, 1, 0), .01, 1);
            Assert.True(section.Status == CadSectionImportStatus.Verified, name + " " + string.Join(", ", section.Geometry.Findings));
            Assert.True(Assert.Single(section.Geometry.Candidate!.AppliedConnections).Unattended, name);
        }
    }

    [Fact]
    public void ALensBetweenTwoArcsIsClosedAtBothTipsWithoutAQuestion()
    {
        // The arcs separate and meet again, so what lies between them counts, not the distance at their far ends.
        var doc = new CadPlacementDocument();
        double half = Math.PI / 6;
        doc.Add(doc.Model, new RawArc(new(0, -10 * Math.Cos(half), 0), 10, new(Math.PI / 2 - half), new(Math.PI / 2 + half), new(0, 0, 1), 0));
        doc.Add(doc.Model, new RawArc(new(0, 10 * Math.Cos(half) + .002, 0), 10, new(3 * Math.PI / 2 - half), new(3 * Math.PI / 2 + half), new(0, 0, 1), 0));
        var (_, section) = Import(doc, .01, 1);
        Assert.Equal(CadSectionImportStatus.Verified, section.Status);
        Assert.Equal(2, section.Geometry.Candidate!.AppliedConnections.Length);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(1e-3)]
    public void ASmoothConnectionOfAnArcIsClosedWithoutAQuestion(double unit)
    {
        // A slot 40 x 10 whose round ends stop 0.005 short of the straight sides.
        var doc = new CadPlacementDocument();
        doc.Add(doc.Model, Line(-15 / unit, -5 / unit, 15 / unit, -5 / unit));
        doc.Add(doc.Model, Line(15 / unit, 5 / unit, -15 / unit, 5 / unit));
        doc.Add(doc.Model, new RawArc(new(15.005 / unit, 0, 0), 5 / unit, new(-Math.PI / 2), new(Math.PI / 2), new(0, 0, 1), 0));
        doc.Add(doc.Model, new RawArc(new(-15.005 / unit, 0, 0), 5 / unit, new(Math.PI / 2), new(3 * Math.PI / 2), new(0, 0, 1), 0));
        var (_, section) = Import(doc, .01, unit);
        Assert.Equal(CadSectionImportStatus.Verified, section.Status);
        Assert.Equal(4, section.Geometry.Candidate!.AppliedConnections.Length);
        Assert.Equal(300 + 25 * Math.PI, section.Section!.Area.SquareMillimeters, .2);
    }

    [Fact]
    public void ACornerArcOfAlmostAQuarterKeepsItsAngle()
    {
        // One corner arc runs 0.1 degrees too far, and the next side starts where it ends. Nobody may take that for a quarter:
        // it would shift both by 0.017, although the gap is only 0.00001.
        const double r = 10;
        double end = Math.PI / 2 + .1 * Math.PI / 180;
        var (_, section) = Import(Drawn(1e-5), .05, 1);
        Assert.Equal(CadSectionImportStatus.Verified, section.Status);
        Assert.InRange(section.Geometry.Snapshot!.Summary.RepairBoundMeters, 0, 2e-8);
        var (_, exact) = Import(Drawn(0), .05, 1);
        AssertRelative(exact.Section!.Area.SquareMillimeters, section.Section!.Area.SquareMillimeters);
        AssertRelative(exact.Section.GeometryProperties.Iz.MetersToTheFourth, section.Section.GeometryProperties.Iz.MetersToTheFourth);

        CadPlacementDocument Drawn(double gap)
        {
            var doc = new CadPlacementDocument();
            doc.Add(doc.Model, new RawArc(new(30, 20, 0), r, new(0), new(end), new(0, 0, 1), 0));
            doc.Add(doc.Model, Line(30 + r * Math.Cos(end) - gap, 20 + r * Math.Sin(end), 0, 30));
            doc.Add(doc.Model, Line(0, 30, 0, 0));
            doc.Add(doc.Model, Line(0, 0, 40, 0));
            doc.Add(doc.Model, Line(40, 0, 40, 20));
            return doc;
        }
    }

    // The channel 40 x 30, open at the top, without the end faces of its legs.
    private static (double, double, double, double)[] Channel(double wall) =>
    [
        (0, Height, 0, 0), (0, 0, Width, 0), (Width, 0, Width, Height),
        (Width - wall, Height, Width - wall, wall), (Width - wall, wall, wall, wall), (wall, wall, wall, Height),
    ];

    private static (double, double, double, double)[] Faces(double wall) =>
        [(0, Height, wall, Height), (Width, Height, Width - wall, Height)];

    private static (double, double, double, double)[] Lines(string text) => [.. text.Split('|').Select(line =>
        line.Split(' ').Select(value => double.Parse(value, System.Globalization.CultureInfo.InvariantCulture)).ToArray()).Select(v => (v[0], v[1], v[2], v[3]))];

    // The same drawing turned, in other units, with its elements in another order and drawn the other way round.
    private static (double, double, double, double)[] Turn((double X1, double Y1, double X2, double Y2)[] lines, double degrees, double unit, int order)
    {
        var (sin, cos) = Math.SinCos(degrees * Math.PI / 180);
        var turned = lines.Select((line, i) =>
        {
            var (a, b) = (At(line.X1, line.Y1), At(line.X2, line.Y2));
            return (order + i) % 2 == 0 ? (a.X, a.Y, b.X, b.Y) : (b.X, b.Y, a.X, a.Y);
        }).ToArray();
        return order switch { 0 => turned, 1 => [.. turned.Reverse()], _ => [.. turned.Skip(order), .. turned.Take(order)] };

        (double X, double Y) At(double x, double y) => ((x * cos - y * sin) / unit, (x * sin + y * cos) / unit);
    }

    private static (CadImportSession, CadMeasuredSection) Import((double X1, double Y1, double X2, double Y2)[] lines, double connection, double unit)
    {
        var doc = new CadPlacementDocument();
        foreach (var (x1, y1, x2, y2) in lines) doc.Add(doc.Model, Line(x1, y1, x2, y2));
        return Import(doc, connection, unit);
    }

    private static (CadImportSession, CadMeasuredSection) Import(CadPlacementDocument doc, double connection, double unit)
    {
        var session = CadImportSession.Create(doc.Build(), new CadImportParameters(5e-3), Token);
        return (session, CadSectionMeasurement.ImportAutomatic(session, All(session), Scale(unit), Limits(connection), cancellationToken: Token));
    }

    private static CadDrawingScale Scale(double unit) => new(CadDrawingUnit.Millimeter, 1, unit);
    private static CadPreparationTolerances Limits(double connection) => new(connection / 1000, 1e-7);
    private static CadImportDecisions All(CadImportSession session) => new()
    {
        Revision = session.Revision, SelectedElements = session.Placement.Entities.Select(entity => entity.Id).ToImmutableHashSet(),
    };

    private static void AssertRelative(double expected, double actual) => Assert.InRange(actual, expected * (1 - 1e-5), expected * (1 + 1e-5));
}
