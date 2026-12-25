using System.Collections.Immutable;
using System.Globalization;
using SpanDraft.Engineering;
using SpanDraft.Import;
using Xunit;
using static SpanDraft.Tests.CadPlacementDocument;

namespace SpanDraft.Tests;

/// <summary>
/// Whether a gap closes without a question follows from the shape, not from the elements a CAD system divides it into.
/// Lengths are in mm.
/// </summary>
public sealed class CadDividedContourTests
{
    private readonly record struct Side(double X1, double Y1, double X2, double Y2);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // Every shape with its gap, and whether it closes by itself.
    private static readonly Dictionary<string, (string Lines, bool Closes)> Shapes = new()
    {
        ["a tip of 1 in 10"] = ("0 0 100 0|100 0.009 0 10|0 10 0 0", true),
        ["a tip of 1 in 100 with a rounding gap"] = ("0 0 100 0|100 0.0001 0 1|0 1 0 0", true),
        ["a corner"] = ("0 0 40 0|40 0.009 40 30|40 30 0 30|0 30 0 0", true),
        ["a corner beside a thin wall"] = ("0 0 40 0|40 0.0005 40 30|40 30 39.991 30|39.991 30 39.991 0.009|39.991 0.009 0 0.009|0 0.009 0 0", true),
        ["a straight side"] = ("0 0 20 0|20.009 0 40 0|40 0 40 30|40 30 0 30|0 30 0 0", true),
        ["a fin on a block"] = ("0 0 20 0|20 0 20 10|20 10 10.009 10|10.009 10 10.009 15|10 15 10 10|10 10 0 10|0 10 0 0", false),
        ["a tapered fin"] = ("0 0 20 0|20 0 20 10|20 10 10.009 10|10.009 10 10.006 15|10.003 15 10 10|10 10 0 10|0 10 0 0", false),
        ["a wall with a bend"] = ("0 0 10 0|10 0 20 10|20 10 20.009 9.99|20.009 9.99 10.009 -0.009|0 -0.009 0 0|0.009 -0.009 10.009 -0.009", false),
        ["a slot"] = ("0 0 20 0|20 0 20 10|20 10 0 10|0 10 0 0|5 5 15 5|15 5 15 5.009|15 5.009 5 5.009", false),
    };

    public static TheoryData<string> Names() => [.. Shapes.Keys];

    [Theory]
    [MemberData(nameof(Names))]
    public void DividingStraightSidesNeverChangesTheDecision(string name)
    {
        var (text, closes) = Shapes[name];
        var sides = Sides(text);
        double longest = sides.Max(side => Math.Max(Math.Abs(side.X2 - side.X1), Math.Abs(side.Y2 - side.Y1)));
        var (whole, _) = Import(sides, 1);
        Assert.Equal(closes, whole.Section is not null);
        double[][] divisions = [[.5], [.995], [.005], [.9999], [.0001], [.0001, .001, .01, .1, .9, .99, .999, .9999], [.. Enumerable.Range(1, 199).Select(i => i / 200d)]];
        foreach (var division in divisions)
            foreach (double degrees in new[] { 0, 33.3, 90, 211.7 })
                foreach (double unit in new[] { 1, 1000, .02 })
                    foreach (int order in new[] { 0, 1, 2 })
                    {
                        if (unit != 1 && order != 0) continue; // the units and the order have nothing in common
                        var (divided, _) = Import(Arrange(Divide(sides, division), degrees, unit, order), unit);
                        string at = FormattableString.Invariant($"{name}, {division.Length} from {division[0]}, {degrees}°, unit {unit}, order {order}");
                        Same(whole, divided, longest, at);
                    }
    }

    [Theory]
    [InlineData(6)]
    [InlineData(4)]
    public void DivisionPointsWithFewDecimalsAreNoCorners(int decimals)
    {
        // Many programs write rounded coordinates, so a divided side is straight only within the last digit.
        foreach (var (name, (text, _)) in Shapes.Where(shape => !shape.Key.Contains("rounding", StringComparison.Ordinal)))
            foreach (double degrees in new[] { 12.3, 47.3, 100 })
            {
                var sides = Arrange(Sides(text), degrees, 1, 0);
                var divided = Arrange(Divide(Sides(text), [.3, .995], shortest: 1), degrees, 1, 0);
                Same(Import(Rounded(sides), 1).Section, Import(Rounded(divided), 1).Section, 100, $"{name} {degrees}");
            }

        Side[] Rounded(Side[] sides) => [.. sides.Select(side => new Side(R(side.X1), R(side.Y1), R(side.X2), R(side.Y2)))];
        double R(double value) => Math.Round(value, decimals);
    }

    [Fact]
    public void TheReportedPairClosesTheSameWay()
    {
        var (whole, _) = Import(Sides("0 0 100 0|100 0.009 0 10|0 10 0 0"), 1);
        var (divided, _) = Import(Sides("0 0 99.5 0|99.5 0 100 0|100 0.009 0 10|0 10 0 0"), 1);
        foreach (var section in new[] { whole, divided })
        {
            Assert.Equal(CadSectionImportStatus.Verified, section.Status);
            Assert.True(Assert.Single(section.Geometry.Candidate!.AppliedConnections).Unattended);
        }
        // The one side or the other gives way by the gap, so nothing but the triangle it covers can differ.
        Assert.Equal(whole.Section!.Area.SquareMillimeters, divided.Section!.Area.SquareMillimeters, .009 * 100 / 2);
    }

    [Theory]
    [InlineData(1, 0)]
    [InlineData(1, 63.4)]
    [InlineData(1000, 12)]
    public void DividingArcsNeverChangesTheDecision(double unit, double degrees)
    {
        double half = Math.PI / 6;
        (string Name, (double X, double Y, double R, double From, double To)[] Arcs, Side[] Lines, bool Closes)[] shapes =
        [
            ("lens", [(0, -10 * Math.Cos(half), 10, 90 - 30, 90 + 30), (0, 10 * Math.Cos(half) + .002, 10, 270 - 30, 270 + 30)], [], true),
            ("bent wall", [(0, 0, 10, 0, 270), (0, 0, 10.009, 0, 270)], [new(10, 0, 10.009, 0)], false),
            ("open circle", [(0, 0, 10, 0, 150), (0, 0, 10, 150, 359.95)], [], true),
            ("round end", [(15.005, 0, 5, -90, 90), (-15.005, 0, 5, 90, 270)], [new(-15, -5, 15, -5), new(15, 5, -15, 5)], true),
        ];
        foreach (var (name, arcs, lines, closes) in shapes)
        {
            var whole = Bent(arcs, lines, []);
            Assert.True(closes == whole.Section is not null, $"{name} {string.Join(", ", whole.Geometry.Findings)}");
            foreach (double[] division in new double[][] { [.5], [.999], [.001], [.0005, .01, .4, .6, .99, .9995], [.. Enumerable.Range(1, 99).Select(i => i / 100d)] })
                Same(whole, Bent(arcs, lines, division), 30, $"{name} {division.Length} from {division[0]}");
        }

        CadMeasuredSection Bent((double X, double Y, double R, double From, double To)[] arcs, Side[] lines, double[] division)
        {
            var doc = new CadPlacementDocument();
            double turn = degrees * Math.PI / 180;
            foreach (var arc in arcs)
            {
                double[] at = [0, .. division, 1];
                var (sin, cos) = Math.SinCos(turn);
                for (int i = 1; i < at.Length; i++)
                    doc.Add(doc.Model, new RawArc(new((arc.X * cos - arc.Y * sin) / unit, (arc.X * sin + arc.Y * cos) / unit, 0), arc.R / unit, new(Angle(at[i - 1])), new(Angle(at[i])), new(0, 0, 1), 0));
                double Angle(double share) => turn + (arc.From + (arc.To - arc.From) * share) * Math.PI / 180;
            }
            foreach (var side in Arrange(Divide(lines, division), degrees, unit, 0)) doc.Add(doc.Model, Line(side.X1, side.Y1, side.X2, side.Y2));
            return Import(doc, unit).Section;
        }
    }

    public static TheoryData<string, string> RealCorners() => new()
    {
        // The last piece of the lower side is short beside the gap and has a direction of its own.
        { "a bend", "0 0.05 99.95 0.05|99.95 0.05 100 0|100 0.009 0 10|0 10 0 0.05" },
        { "a small bend", "0 0 99.95 0|99.95 0 100 0.003|100 0.012 0 10|0 10 0 0" },
        { "a right angle", "0 0 99.95 0|99.95 0 99.95 0.05|99.95 0.059 0 10|0 10 0 0" },
        { "a side that turns back", "0 0 100 0|100 0 99.96 0|99.96 0.009 0 10|0 10 0 0" },
    };

    [Theory]
    [MemberData(nameof(RealCorners))]
    public void ARealCornerEndsTheSideWhereItIs(string name, string text)
    {
        foreach (double degrees in new[] { 0, 47.3, 90, 180 })
        {
            var (section, _) = Import(Arrange(Sides(text), degrees, 1, 0), 1);
            Assert.True(section.Section is null, name);
            Assert.True(section.Geometry.Candidate!.Preparation!.Connections.Items.Any(item => item.MayReplaceElement), $"{name} {degrees}");
        }
    }

    [Theory]
    [InlineData(1)]        // one arc
    [InlineData(5)]        // chords instead of it
    [InlineData(400)]
    [InlineData(20000)]    // each much shorter than the gap
    public void ARoundedRootDoesNotContinueTheSideOfAWall(int chords)
    {
        // A fin of 0.009 x 5 on a block, rounded with a radius of 2. The sides separate at the root, not at the end of the fin.
        const double wall = .009, r = 2;
        var doc = new CadPlacementDocument();
        foreach (var side in Sides("0 0 20 0|20 0 20 10|20 10 12.009 10|8 10 0 10|0 10 0 0|10.009 12 10.009 17|10 12 10 17")) doc.Add(doc.Model, Line(side.X1, side.Y1, side.X2, side.Y2));
        if (chords == 1)
        {
            doc.Add(doc.Model, new RawArc(new(10 + wall + r, 12, 0), r, new(Math.PI), new(1.5 * Math.PI), new(0, 0, 1), 0));
            doc.Add(doc.Model, new RawArc(new(10 - r, 12, 0), r, new(1.5 * Math.PI), new(2 * Math.PI), new(0, 0, 1), 0));
        }
        else
            foreach (int hand in new[] { 1, -1 })
            {
                (double X, double Y) At(int i)
                {
                    if (i == 0) return (hand > 0 ? 10 + wall : 10, 12);
                    if (i == chords) return (hand > 0 ? 12.009 : 8, 10);
                    var (sin, cos) = Math.SinCos(Math.PI / 2 * i / chords);
                    return ((hand > 0 ? 10 + wall : 10) + hand * r * (1 - cos), 12 - r * sin);
                }
                for (int i = 0; i < chords; i++) doc.Add(doc.Model, Line(At(i).X, At(i).Y, At(i + 1).X, At(i + 1).Y));
            }
        var session = CadImportSession.Create(doc.Build(), new CadImportParameters(5e-3), Token);
        var outlook = new CadConnectionOutlook(session, CadSourceTopology.Analyze(session, new(doc.Model), Token)).Examine(null, .001, 1e-5);
        var tip = outlook.Connections.Where(gap => gap.First.Segment.Entity.Value is 6 or 7 && gap.Second.Segment.Entity.Value is 6 or 7).ToArray();
        Assert.True(Assert.Single(tip).MayReplaceElement);
    }

    [Fact]
    public void ABranchEndsTheSideAndTheAnswerIsTheSameBeforeAndInThePreparation()
    {
        // The tip whose lower side is divided at 99.95, once alone and once with another element that starts there.
        const string tip = "0 0 99.95 0|99.95 0 100 0|100 0.009 0 10|0 10 0 0";
        Assert.True(Assert.Single(Outlook(tip).Connections).Unattended);
        var gap = Assert.Single(Outlook(tip + "|99.95 0 99.95 -20").Connections);
        Assert.True(gap.MayReplaceElement);
        Assert.False(gap.Unattended);

        static CadExpectedConnections Outlook(string text)
        {
            var doc = new CadPlacementDocument();
            foreach (var side in Sides(text)) doc.Add(doc.Model, Line(side.X1, side.Y1, side.X2, side.Y2));
            var session = CadImportSession.Create(doc.Build(), new CadImportParameters(5e-3), Token);
            return new CadConnectionOutlook(session, CadSourceTopology.Analyze(session, new(doc.Model), Token)).Examine(null, .001, 1e-5);
        }
    }

    [Fact]
    public void ARoundingGapAtADivisionPointDividesNoLessThanACommonPoint()
    {
        // The parts of the lower side miss each other by a hundred-thousandth of a millimetre and are joined themselves.
        var (section, _) = Import(Sides("0 0 99.95 0|99.95001 0 100 0|100 0.009 0 10|0 10 0 0"), 1);
        Assert.Equal(CadSectionImportStatus.Verified, section.Status);
        Assert.Equal(2, section.Geometry.Candidate!.AppliedConnections.Length);
    }

    private static void Same(CadMeasuredSection whole, CadMeasuredSection divided, double longest, string at)
    {
        Assert.True(whole.Status == divided.Status, $"{at}: {whole.Status} {divided.Status} {string.Join(", ", divided.Geometry.Findings)}");
        // The repairs that were found and those that were applied, each with the answer whether the user is asked.
        Assert.True(Repairs(whole).SequenceEqual(Repairs(divided)), at);
        if (whole.Section is not { } expected) return;
        double gaps = whole.Geometry.Candidate!.AppliedConnections.Sum(gap => gap.DistanceMeters * 1000);
        Assert.True(Math.Abs(expected.Area.SquareMillimeters - divided.Section!.Area.SquareMillimeters) <= gaps * longest / 2 + 1e-6 * expected.Area.SquareMillimeters, at);

        static bool[] Repairs(CadMeasuredSection section) => [.. (section.Geometry.Candidate!.Preparation?.Connections.Items ?? []).Select(item => item.MayReplaceElement).Order()];
    }

    private static Side[] Sides(string text) => [.. text.Split('|').Select(line => line.Split(' ').Select(value => double.Parse(value, CultureInfo.InvariantCulture)).ToArray())
        .Select(v => new Side(v[0], v[1], v[2], v[3]))];

    private static Side[] Divide(Side[] sides, double[] division, double shortest = 0) => [.. sides.SelectMany(side =>
    {
        if (Math.Max(Math.Abs(side.X2 - side.X1), Math.Abs(side.Y2 - side.Y1)) < shortest) return [side];
        (double X, double Y)[] points = [(side.X1, side.Y1), .. division.Select(share => (side.X1 + (side.X2 - side.X1) * share, side.Y1 + (side.Y2 - side.Y1) * share)), (side.X2, side.Y2)];
        return points.Skip(1).Select((point, i) => new Side(points[i].X, points[i].Y, point.X, point.Y));
    })];

    // The same drawing turned, in other units, with its elements in another order and drawn the other way round.
    private static Side[] Arrange(Side[] sides, double degrees, double unit, int order)
    {
        var (sin, cos) = Math.SinCos(degrees * Math.PI / 180);
        var turned = sides.Select((side, i) =>
        {
            var (a, b) = (At(side.X1, side.Y1), At(side.X2, side.Y2));
            return order == 0 || (order + i) % 2 == 0 ? new Side(a.X, a.Y, b.X, b.Y) : new Side(b.X, b.Y, a.X, a.Y);
        }).ToArray();
        if (order == 1) Array.Reverse(turned);
        if (order == 2) new Random(7).Shuffle(turned);
        return turned;

        (double X, double Y) At(double x, double y) => ((x * cos - y * sin) / unit, (x * sin + y * cos) / unit);
    }

    private static (CadMeasuredSection Section, CadImportSession Session) Import(Side[] sides, double unit)
    {
        var doc = new CadPlacementDocument();
        foreach (var side in sides) doc.Add(doc.Model, Line(side.X1, side.Y1, side.X2, side.Y2));
        return Import(doc, unit);
    }

    private static (CadMeasuredSection Section, CadImportSession Session) Import(CadPlacementDocument doc, double unit)
    {
        var session = CadImportSession.Create(doc.Build(), new CadImportParameters(1e-5), Token);
        return (CadSectionMeasurement.ImportAutomatic(session, new()
        {
            Revision = session.Revision, SelectedElements = session.Placement.Entities.Select(entity => entity.Id).ToImmutableHashSet(),
        }, new CadDrawingScale(CadDrawingUnit.Millimeter, 1, unit), new(1e-5, 1e-7), cancellationToken: Token), session);
    }
}
