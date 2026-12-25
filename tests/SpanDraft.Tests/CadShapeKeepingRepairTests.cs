using System.Collections.Immutable;
using System.Globalization;
using System.Text;
using SpanDraft.Core.Beams;
using SpanDraft.Core.Sections;
using SpanDraft.Engineering;
using SpanDraft.Import;
using Xunit;
using static SpanDraft.Tests.CadPlacementDocument;

namespace SpanDraft.Tests;

/// <summary>
/// Closing a gap keeps the shape that was drawn: the elements are lengthened or shortened, and only what cannot meet that way
/// is brought together in the middle. Neither the order, the direction nor the division of the elements matters. Lengths are in mm.
/// </summary>
public sealed partial class CadShapeKeepingRepairTests
{
    private const double Limit = .01;
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // A line, or an arc about (X1, Y1) with the radius X2 from the angle From to To in degrees.
    private readonly record struct Part(double X1, double Y1, double X2, double Y2, bool IsArc = false, double From = 0, double To = 0);

    // Square tube -------------------------------------------------------------------------------------------------------

    public static TheoryData<double, double, bool, double, double> Tubes()
    {
        var data = new TheoryData<double, double, bool, double, double>();
        foreach (double gap in new[] { 1e-6, 1e-4, .003, .0099 })
            foreach (double division in new[] { 0, 79.5, 79.999 })
                foreach (bool reversed in new[] { false, true })
                    foreach (var (degrees, shift) in new[] { (0d, 0d), (30, 123.4), (90, -57), (211.7, 2e5) })
                        data.Add(gap, division, reversed, degrees, shift);
        return data;
    }

    [Theory]
    [MemberData(nameof(Tubes))]
    public void AnOpenCornerOfASquareTubeIsClosedWhereItsSidesMeet(double gap, double division, bool reversed, double degrees, double shift)
    {
        Part[] parts = [.. Lines(FormattableString.Invariant($"80 {gap} 80 80|80 80 0 80|0 80 0 0")),
            .. Lines(division == 0 ? "0 0 80 0" : FormattableString.Invariant($"0 0 {division} 0|{division} 0 80 0")),
            .. Lines("1 1 79 1|79 1 79 79|79 79 1 79|1 79 1 1")];
        if (reversed) Array.Reverse(parts);
        var drawn = parts.Select(part => Moved(part, degrees, shift, -shift / 2)).ToArray();

        // Through a DXF file and its reader, as in the product.
        using var file = new MemoryStream(Encoding.ASCII.GetBytes(Dxf(drawn)));
        var section = Import(CadReaders.CreateDefault().Read(file, CadFormat.Dxf, Token).Document!, connection: Limit);
        var properties = Verified(section).GeometryProperties;
        Assert.Single(section.Geometry.Snapshot!.Holes);
        var repair = Assert.Single(section.Geometry.Candidate!.AppliedConnections);
        Assert.Equal((CadConnectionKind.Extension, true), (repair.Kind, repair.Unattended));

        // Within the resolution of coordinates that lie far from the origin.
        double accuracy = shift > 1e4 ? 1e-9 : 1e-12;
        const double inertia = (80d * 80 * 80 * 80 - 78d * 78 * 78 * 78) / 12;
        AssertRelative(316, properties.Area.SquareMillimeters, accuracy);
        AssertRelative(inertia, properties.Iy.MetersToTheFourth * 1e12, accuracy);
        AssertRelative(inertia, properties.Iz.MetersToTheFourth * 1e12, accuracy);
        Assert.InRange(Math.Abs(properties.Iyz.MetersToTheFourth * 1e12), 0, inertia * accuracy);
        Assert.Equal([SectionAxisDesignation.Y, SectionAxisDesignation.Z], section.Section!.Axes.Select(axis => axis.AxisDesignation));
        var installed = InstalledSectionTensor.For(section.Section, SectionInstallation.Zero);
        Assert.Equal(installed.I1, installed.I2);

        var (corners, directions) = Shape(section);
        var center = (X: corners.Average(p => p.X), Y: corners.Average(p => p.Y));
        if (division == 0)
        {
            Assert.InRange(Math.Abs(properties.Centroid.Y.Meters * 1000 - center.X), 0, 1e-9);
            Assert.InRange(Math.Abs(properties.Centroid.Z.Meters * 1000 - center.Y), 0, 1e-9);
        }
        // Every side keeps its direction, also next to a division point: no end lies beside it by more than the rounding.
        double turn = degrees * Math.PI / 180;
        Assert.All(directions, side => Assert.InRange(1000 * double.Hypot(side.X, side.Y) * Math.Abs(Math.Sin(2 * (Math.Atan2(side.Y, side.X) - turn))), 0, shift > 1e4 ? 1e-9 : 1e-12));
        if (degrees == 0) Assert.All(directions, side => Assert.True(side.X == 0 || side.Y == 0));
    }

    [Fact]
    public void ASideWithADifferentGapAtEitherEndMovesAsAWhole()
    {
        // Its division points lie beside it by the last digit of the drawing. Beside the narrow gap on the left that looks like a
        // corner, beside the wide one of the tip it does not. Whichever end comes first, the whole side turns.
        var parts = Lines("0 0 30 0.000002|30 0.000002 99.995 0|99.995 0 100 0|100 0.009 0 10|0 10 0 0.000001");
        var whole = Verified(Import(Lines("0 0 100 0|100 0.009 0 10|0 10 0 0")));
        foreach (int order in new[] { 0, 1, 2 })
            Same(whole, Import(Reordered(parts, order)), 0, 1e-6, $"order {order}");
    }

    [Fact]
    public void AHalfCircleIsCompletedInEveryDirection()
    {
        // Exactly half a turn, the rounded ends lie on either side of the diameter by chance.
        var ideal = Verified(Import(Slot(0, 0)));
        for (int i = 0; i < 60; i++)
            foreach (var slot in new[] { Slot(0, .005), Slot(.005, 0), Slot(.003, -.004) })
                Same(ideal, Import([.. slot.Select(part => Moved(part, 6.1 * i, 3.3, -7.7))]), 6.1 * i, 1e-11, $"{6.1 * i} degrees");
    }

    // Any shape ---------------------------------------------------------------------------------------------------------

    private static readonly Dictionary<string, (Part[] Open, Part[]? Ideal)> Shapes = new()
    {
        ["both corners of a side"] = (Lines("80 .005 80 80|80 80 0 80|0 80 0 .003|0 0 80 0"), Lines("80 0 80 80|80 80 0 80|0 80 0 0|0 0 80 0")),
        ["three gaps along a side"] = (Lines("0 0 20 0|20.006 0 40.004 0|40 .005 40 30|40 30 0 30|0 30 0 -.004"), Lines("0 0 40 0|40 0 40 30|40 30 0 30|0 30 0 0")),
        ["sides that cross"] = (Lines("0 0 40.006 0|40 .004 40 30|40 30 0 30|0 30 0 0"), Lines("0 0 40 0|40 0 40 30|40 30 0 30|0 30 0 0")),
        ["89.9 degrees"] = (Corner(89.9, .004, .003), Corner(89.9, 0, 0)), ["60 degrees"] = (Corner(60, .005, .003), Corner(60, 0, 0)),
        ["6 degrees"] = (Corner(6, .008, .008), Corner(6, 0, 0)), ["5 degrees"] = (Corner(5, .008, .008), Corner(5, 0, 0)),
        ["1 degree"] = (Corner(1, .008, .007), Corner(1, 0, 0)), ["170 degrees"] = (Corner(170, .004, .004), Corner(170, 0, 0)),
        ["a gap within a side"] = (Lines("0 0 20 0|20.009 0 40 0|40 0 40 30|40 30 0 30|0 30 0 0"), Lines("0 0 40 0|40 0 40 30|40 30 0 30|0 30 0 0")),
        ["a short edge between two gaps"] = (Lines("0 0 40 0|40 .004 40 .034|39.996 .034 0 30|0 30 0 0"),
            Lines(FormattableString.Invariant($"0 0 40 0|40 0 40 {Edge:R}|40 {Edge:R} 0 30|0 30 0 0"))),
        ["a line short of a rounding"] = (Rounded(.005, 0), Rounded(0, 0)),
        ["a side sloped by 0.05 degrees"] = (Sloped(.05, .005), Sloped(.05, 0)),
        ["a line short of a half circle"] = (Slot(.005, 0), Slot(0, 0)), ["a half circle that ends early"] = (Slot(0, .005), Slot(0, 0)),
        ["a gap within a circle"] = ([Arc(0, 0, 10, 0, 150), Arc(0, 0, 10, 150, 360 - .009 / 10 * 180 / Math.PI)], [Arc(0, 0, 10, 0, 150), Arc(0, 0, 10, 150, 360)]),
        ["a corner of a line and an arc"] = (ArcCorner(5, 50, .008), ArcCorner(5, 50, 0)),
        // What cannot be exact is at least the same for every way to draw it.
        ["a tip of 1 in 10"] = (Lines("0 0 100 0|100 .009 0 10|0 10 0 0"), null),
        ["a side beside its continuation"] = (Lines("0 0 20 0|20.009 .0001 40 .0001|40 .0001 40 30|40 30 0 30|0 30 0 0"), null),
        ["a line beside a rounding"] = (Rounded(0, .005), null), ["a line beside a rounding and short"] = (Rounded(.005, -1e-6), null),
        ["a lens"] = ([Arc(0, -10 * Math.Cos(Math.PI / 6), 10, 60, 120), Arc(0, 10 * Math.Cos(Math.PI / 6) + .002, 10, 240, 300)], null),
        ["arcs beside each other"] = ([Arc(0, 0, 10, 0, 90), Arc(0, 5.0001, 5, 90, 180), .. Lines("-5 5.0001 -5 0|-5 0 10 0")], null),
    };
    private static double Edge => 30 - (30 - .034) / 39.996 * 40;

    public static TheoryData<string> Names() => [.. Shapes.Keys];

    [Theory]
    [MemberData(nameof(Names))]
    public void TheOrderDirectionDivisionAndPositionOfTheElementsDoNotMatter(string name)
    {
        var (open, ideal) = Shapes[name];
        var first = Import(open);
        var reference = Verified(ideal is null ? first : Import(ideal));
        Same(reference, first, 0, 1e-12, name);
        Assert.Equal(open.Count(part => part.IsArc), first.Geometry.Snapshot!.Outer.Segments.Count(segment => segment.Arc.HasValue));
        Assert.Equal(ideal is not null || name == "a lens", first.Geometry.Candidate!.AppliedConnections.All(repair => repair.Kind == CadConnectionKind.Extension));

        double[][] divisions = [[.5], [.999], [.0001, .9999], [.00005, .99995], [.. Enumerable.Range(1, 19).Select(i => i / 20d)]];
        foreach (var division in divisions)
            foreach (int order in new[] { 0, 1, 2 })
                Same(reference, Import(Reordered(Divided(open, division), order)), 0, 1e-11, $"{name}, {division[0]}, order {order}");
        foreach (double degrees in new[] { 30, 90, 211.7 })
            Same(reference, Import([.. Reordered(open, 1).Select(part => Moved(part, degrees, 12.3, -45.6))]), degrees, 1e-11, $"{name}, {degrees} degrees");
        Same(reference, Import([.. open.Select(part => Moved(part, 0, 1e5, -2e5))]), 0, 1e-8, name + ", far away");
        foreach (double unit in new[] { 1000, .02 })
            Same(reference, Import([.. open.Select(part => Scaled(part, 1 / unit))], unit: unit), 0, 1e-11, $"{name}, unit {unit}");
    }

    [Theory]
    [InlineData("laid flat", 0, -1, 0)]
    [InlineData("inclined", .6, 0, .8)]
    public void AContourInAnotherPlaneIsClosedTheSameWay(string name, double x, double y, double z)
    {
        foreach (string shape in new[] { "both corners of a side", "5 degrees", "a line short of a rounding", "a side beside its continuation" })
        {
            var doc = new CadPlacementDocument();
            var block = doc.Block();
            foreach (var part in Shapes[shape].Open) doc.Add(block, Raw(part));
            doc.Add(doc.Model, Insert(block, normal: new(x, y, z)));
            var section = Import(doc.Build());
            var flat = Verified(Import(Shapes[shape].Open));
            AssertRelative(flat.Area.SquareMillimeters, Verified(section).Area.SquareMillimeters, 1e-9, $"{name}, {shape}");
            AssertRelative(flat.GeometryProperties.I1.MetersToTheFourth, section.Section!.GeometryProperties.I1.MetersToTheFourth, 1e-9, $"{name}, {shape}");
        }
    }

    // Angles and smooth transitions -------------------------------------------------------------------------------------

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(20)]
    public void ATipIsRestoredHoweverAcuteItIs(double degrees)
    {
        // The gap is far narrower than the way to the tip. Only the way counts, so 5 and 6 degrees are treated alike.
        var ideal = Verified(Import(Corner(degrees, 0, 0)));
        var section = Import(Corner(degrees, .008, .008));
        var repair = Assert.Single(section.Geometry.Candidate!.AppliedConnections);
        Assert.Equal(CadConnectionKind.Extension, repair.Kind);
        Assert.InRange(repair.DisplacementBoundMeters * 1000, .008 * (1 - 1e-9), .008 * (1 + 1e-9));
        Same(ideal, section, 0, 1e-12, "tip");
    }

    [Theory]
    [InlineData(9)]
    [InlineData(6)]
    [InlineData(4)]
    public void ASmoothTransitionWithRoundedCoordinatesGetsNoBend(int decimals)
    {
        // The rounded line and circle often cross at a shallow angle, far beside the place where they touch. Meeting there would
        // move the ends by up to 0.01 and leave a bend of up to 0.2 degrees.
        double resolution = Math.Pow(10, -decimals);
        for (int seed = 0; seed < 40; seed++)
        {
            var random = new Random(seed);
            double r = 2 + 20 * random.NextDouble(), degrees = 360 * random.NextDouble();
            Part[] parts = [new(r, 0, 60 - r, 0), Arc(60 - r, r, r, 270, 360), new(60, r, 60, 60 - r), Arc(60 - r, 60 - r, r, 0, 90),
                new(60 - r, 60, r, 60), Arc(r, 60 - r, r, 90, 180), new(0, 60 - r, 0, r), Arc(r, r, r, 180, 270)];
            var section = Import([.. parts.Select(part => Rounded(Moved(part, degrees, 5, 7), decimals))]);
            Verified(section);
            Assert.InRange(section.Geometry.Snapshot!.Summary.RepairBoundMeters * 1000, 0, 4 * resolution);
            Assert.InRange(LargestBend(section), 0, 2 * resolution);
        }
    }

    [Fact]
    public void AClosedContourIsNotAlignedToRightAngles()
    {
        // The lower side slopes by 0.1 degrees, so two corners are arcs of 90.1 and 89.9 degrees. Their ends meet within the last digit.
        const double t = Math.PI / 1800;
        var section = Import(Sloped(.1, 0));
        double area = 50 * 30 - 1250 * Math.Tan(t) + 5 * (110 - 50 * Math.Tan(t) + 50 / Math.Cos(t)) + 25 * Math.PI;
        AssertRelative(area, Verified(section).Area.SquareMillimeters, 1e-12);
        Assert.InRange(section.Geometry.Snapshot!.Summary.RepairBoundMeters, 0, 1e-15);
    }

    // Limits ------------------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(.006, .01, true)]
    [InlineData(.015, .01, false)] // The sides would have to go 0.015, although the gap is only 0.0078.
    [InlineData(.006, .005, false)] // A stricter tolerance holds for the way as well.
    public void NoEndGoesFartherThanTheLimitAllows(double way, double connection, bool exact)
    {
        var section = Import(Corner(30, way, way), connection);
        var repair = Assert.Single(section.Geometry.Candidate!.AppliedConnections);
        Assert.Equal(exact ? CadConnectionKind.Extension : CadConnectionKind.Approximation, repair.Kind);
        double gap = 2 * way * Math.Sin(15 * Math.PI / 180);
        Assert.InRange(repair.DisplacementBoundMeters * 1000, 0, exact ? way * (1 + 1e-9) : gap / 2 * (1 + 1e-9));
        Assert.InRange(section.Geometry.Snapshot!.Summary.RepairBoundMeters * 1000, 0, connection);
    }

    [Theory]
    [InlineData(200)]
    [InlineData(230)]
    [InlineData(290)] // The middle of the arc would move by more than its ends may.
    public void TheLimitHoldsForEveryDivisionPoint(double degrees)
    {
        double sweep = degrees * Math.PI / 180, first = (Math.PI - sweep) / 2, last = first + sweep;
        foreach (double[] division in new double[][] { [], [.5], [.001, .3, .7, .999] })
        {
            // A large arc between two small ones that lie outside its circle. It also runs too far at either end, so that the
            // ends move apart. The similar arc through them would be larger, most of all in its middle.
            const double off = .0068;
            var doc = new CadPlacementDocument();
            double[] at = [0, .. division, 1];
            double from = first - off / 20, all = sweep + 2 * off / 20;
            for (int i = 1; i < at.Length; i++)
                doc.Add(doc.Model, new RawArc(default, 20, new(from + all * at[i - 1]), new(from + all * at[i]), new(0, 0, 1), 0));
            var (left, right) = (Center(last), Center(first));
            doc.Add(doc.Model, new RawArc(new(right.X, right.Y, 0), 3, new(-Math.PI / 2), new(first), new(0, 0, 1), 0));
            doc.Add(doc.Model, new RawArc(new(left.X, left.Y, 0), 3, new(last), new(Math.PI * 3 / 2), new(0, 0, 1), 0));
            doc.Add(doc.Model, Line(left.X, left.Y - 3, right.X, right.Y - 3));
            var section = Import(doc.Build());
            Verified(section);
            var candidate = section.Geometry.Candidate!;
            Assert.All(candidate.MovedEnds, end => Assert.InRange(end.DisplacementBound, 0, Limit));
            Assert.InRange(section.Geometry.Snapshot!.Summary.RepairBoundMeters * 1000, .0047, Limit);
            Assert.InRange(section.Geometry.Snapshot.Summary.TotalBoundMeters * 1000, section.Geometry.Snapshot.Summary.RepairBoundMeters * 1000, Limit);

            (double X, double Y) Center(double angle) => ((17 + off) * Math.Cos(angle), (17 + off) * Math.Sin(angle));
        }
    }

    [Fact]
    public void TwoRepairsMayNotUseUpTheSideBetweenThem()
    {
        // A short edge between two acute corners, in the shape of a Z. All three lines run 0.009 too far, so each corner cuts as
        // much from the edge. If that is more than there is, nothing may turn it around, and the announcement says so before.
        const double over = .009;
        var (sin, cos) = Math.SinCos(Math.PI / 6);
        foreach (var (length, closes) in new[] { (.016, false), (.2, true) })
        {
            double upper = length - 2 * over;
            var (session, section) = Run(Document([new(40, -over, 40, upper + over), new(40 - 40 * sin, 40 * cos, 40 + over * sin, -over * cos),
                new(40 + 40 * sin, upper - 40 * cos, 40 - over * sin, upper + over * cos), new(40 + 40 * sin, upper - 40 * cos, 60, -60),
                new(60, -60, 0, -60), new(0, -60, 0, 40 * cos), new(0, 40 * cos, 40 - 40 * sin, 40 * cos)]));
            Assert.Equal(closes, section.Section is not null);
            var outlook = Outlook(session);
            Assert.Equal(closes ? 2 : 0, outlook.Connections.Length);
            var refused = closes ? [] : Enumerable.Repeat(CadOpenEndReason.ElementWouldCollapse, 4);
            Assert.Equal(refused, outlook.Open.Values);
            Assert.Equal(refused, section.Geometry.Candidate!.OpenEnds.Select(end => end.Reason));
        }
    }

    [Fact]
    public void AFullCircleOfManyPartsEndsTheSearch()
    {
        // Every part lies on the same circle, and rounding separates each of them from the next one. There is one real gap.
        foreach (int count in new[] { 2, 3, 40 })
            foreach (double gap in new[] { 0, .009 })
            {
                double all = 360 - gap / 10 * 180 / Math.PI;
                var section = Import([.. Enumerable.Range(0, count).Select(i => Moved(Arc(0, 0, 10, all * i / count, all * (i + 1) / count), 17.3, 1.1, 2.7))]);
                AssertRelative(100 * Math.PI, Verified(section).Area.SquareMillimeters, 1e-12, $"{count}, {gap}");
            }
    }

    // Decisions of the user -----------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("0 0 40 0|40 .05 40 30|40 30 0 30|0 30 0 0", CadConnectionKind.Extension, 1200)] // a corner beyond the limit
    [InlineData("0 0 40 0|40 1 0 1|0 1 0 0", CadConnectionKind.Approximation, 20)] // a wall without its end face
    public void AConfirmedRepairFollowsTheSameRule(string text, CadConnectionKind kind, double area)
    {
        ContourSectionDefinition? expected = null;
        foreach (int order in new[] { 0, 1, 2 })
        {
            var document = Document(Reordered(Lines(text), order));
            var (session, pending) = Run(document, connection: 2);
            Assert.Null(pending.Section);
            Assert.Equal(CadSectionImportIssue.PreparationApprovalRequired, Assert.Single(pending.Geometry.Findings).Issue);
            var plan = pending.Geometry.Candidate!.Preparation!;
            Assert.Equal(kind, Assert.Single(plan.Connections.Items).Kind);
            var section = Measure(session, 2, 1, new(plan, [0]));
            AssertRelative(area, Verified(section).Area.SquareMillimeters, 1e-12);
            expected ??= section.Section!;
            Same(expected, section, 0, 1e-12, $"order {order}");
        }
    }

    [Fact]
    public void ManyOpenContoursCloseAsTheyWereMeant()
    {
        // Contours of right and of other angles. The ends of all sides are too short or too long, the arcs keep their circles.
        for (int seed = 0; seed < 150; seed++)
        {
            var random = new Random(seed);
            int count = random.Next(3, 9);
            (double X, double Y)[] corners = seed % 2 == 0 ? [(0, 0), (60, 0), (60, 12), (14, 12), (14, 50), (0, 50)]
                : [.. Enumerable.Range(0, count).Select(i => At((i + .25 * random.NextDouble()) / count * 2 * Math.PI, 30 + 15 * random.NextDouble()))];
            double turn = 360 * random.NextDouble();
            var open = corners.Select((corner, i) =>
            {
                var next = corners[(i + 1) % corners.Length];
                double length = double.Hypot(next.X - corner.X, next.Y - corner.Y), a = Way() / length, b = Way() / length;
                return new Part(corner.X + (next.X - corner.X) * a, corner.Y + (next.Y - corner.Y) * a, next.X + (next.X - corner.X) * b, next.Y + (next.Y - corner.Y) * b);
            }).ToArray();
            var ideal = Verified(Import([.. corners.Select((corner, i) => new Part(corner.X, corner.Y, corners[(i + 1) % corners.Length].X, corners[(i + 1) % corners.Length].Y))]));
            var section = Import([.. Reordered(Divided(open, seed % 3 == 0 ? [] : [.0002, .998]), 2).Select(part => Moved(part, turn, 3, 4))]);
            Same(ideal, section, turn, 1e-10, $"seed {seed}");

            double Way() => (random.NextDouble() - .5) * .008;
        }

        static (double X, double Y) At(double angle, double r) => (r * Math.Cos(angle), r * Math.Sin(angle));
    }

    // Helpers -------------------------------------------------------------------------------------------------------------

    private static Part[] Lines(string text) => [.. text.Split('|').Select(line => line.Split(' ').Select(v => double.Parse(v, CultureInfo.InvariantCulture)).ToArray())
        .Select(v => new Part(v[0], v[1], v[2], v[3]))];
    private static Part Arc(double x, double y, double r, double from, double to) => new(x, y, r, 0, true, from, to);

    // A triangle whose sides end the given distances before the corner at the origin.
    private static Part[] Corner(double degrees, double first, double second)
    {
        var (sin, cos) = Math.SinCos(degrees * Math.PI / 180);
        return [new(-50, 0, -first, 0), new(-second * cos, second * sin, -50 * cos, 50 * sin), new(-50 * cos, 50 * sin, -50, 0)];
    }

    // The same with an arc as one of the sides, bent away from the other one.
    private static Part[] ArcCorner(double degrees, double r, double way)
    {
        var (sin, cos) = Math.SinCos(degrees * Math.PI / 180);
        double x = r * sin, y = r * cos, start = Math.Atan2(-y, -x), end = start - 30 / r;
        return [new(-60, 0, -way, 0), Arc(x, y, r, end * 180 / Math.PI, (start - way / r) * 180 / Math.PI), new(x + r * Math.Cos(end), y + r * Math.Sin(end), -60, 0)];
    }

    private static Part[] Rounded(double shorter, double beside) => [new(5, 0, 55 - shorter, beside), Arc(55, 5, 5, 270, 360), new(60, 5, 60, 35), Arc(55, 35, 5, 0, 90),
        new(55, 40, 5, 40), Arc(5, 35, 5, 90, 180), new(0, 35, 0, 5), Arc(5, 5, 5, 180, 270)];

    private static Part[] Sloped(double degrees, double gap)
    {
        var (sin, cos) = Math.SinCos(degrees * Math.PI / 180);
        double y = 5 + 50 * sin / cos;
        return [new(5 + 5 * sin, 5 - 5 * cos, 55 + 5 * sin - gap * cos, y - 5 * cos - gap * sin), Arc(55, y, 5, 270 + degrees, 360), new(60, y, 60, 35), Arc(55, 35, 5, 0, 90),
            new(55, 40, 5, 40), Arc(5, 35, 5, 90, 180), new(0, 35, 0, 5), Arc(5, 5, 5, 180, 270 + degrees)];
    }

    private static Part[] Slot(double lineShort, double arcShort) => [new(0, 0, 30 - lineShort, 0), Arc(30, 5, 5, 270 + arcShort / 5 * 180 / Math.PI, 450),
        new(30, 10, 0, 10), Arc(0, 5, 5, 90, 270)];

    private static Part Moved(Part part, double degrees, double dx, double dy)
    {
        // The sine and cosine of a right angle are exact, so that horizontal sides stay so.
        var (sin, cos) = degrees % 90 == 0 ? (Math.Round(Math.Sin(degrees * Math.PI / 180)), Math.Round(Math.Cos(degrees * Math.PI / 180))) : Math.SinCos(degrees * Math.PI / 180);
        var (x1, y1) = At(part.X1, part.Y1);
        if (part.IsArc) return part with { X1 = x1, Y1 = y1, From = part.From + degrees, To = part.To + degrees };
        var (x2, y2) = At(part.X2, part.Y2);
        return new(x1, y1, x2, y2);

        (double X, double Y) At(double x, double y) => (x * cos - y * sin + dx, x * sin + y * cos + dy);
    }

    private static Part Scaled(Part part, double factor) => part with { X1 = part.X1 * factor, Y1 = part.Y1 * factor, X2 = part.X2 * factor, Y2 = part.Y2 * factor };

    private static Part Rounded(Part part, int decimals)
    {
        return new(R(part.X1), R(part.Y1), R(part.X2), R(part.Y2), part.IsArc, R(part.From), R(part.To));
        double R(double value) => Math.Round(value, decimals);
    }

    private static Part[] Divided(Part[] parts, double[] division) => [.. parts.SelectMany(part =>
    {
        double[] at = [0, .. division, 1];
        return Enumerable.Range(1, at.Length - 1).Select(i => part.IsArc
            ? part with { From = On(part.From, part.To, at[i - 1]), To = On(part.From, part.To, at[i]) }
            : new Part(On(part.X1, part.X2, at[i - 1]), On(part.Y1, part.Y2, at[i - 1]), On(part.X1, part.X2, at[i]), On(part.Y1, part.Y2, at[i])));

        static double On(double from, double to, double share) => share == 1 ? to : from + (to - from) * share;
    })];

    private static Part[] Reordered(Part[] parts, int order)
    {
        var result = parts.Select((part, i) => !part.IsArc && order > 0 && (order + i) % 2 == 0 ? new Part(part.X2, part.Y2, part.X1, part.Y1) : part).ToArray();
        if (order == 1) Array.Reverse(result);
        if (order == 2) new Random(7).Shuffle(result);
        return result;
    }

    private static RawGeometry Raw(Part part) => part.IsArc
        ? new RawArc(new(part.X1, part.Y1, 0), part.X2, new(part.From * Math.PI / 180), new(part.To * Math.PI / 180), new(0, 0, 1), 0)
        : Line(part.X1, part.Y1, part.X2, part.Y2);

    private static RawCadDocument Document(Part[] parts)
    {
        var doc = new CadPlacementDocument();
        foreach (var part in parts) doc.Add(doc.Model, Raw(part));
        return doc.Build();
    }

    private static string Dxf(Part[] parts)
    {
        var text = new StringBuilder("0\nSECTION\n2\nHEADER\n9\n$ACADVER\n1\nAC1015\n0\nENDSEC\n0\nSECTION\n2\nENTITIES\n");
        foreach (var part in parts)
            text.Append(CultureInfo.InvariantCulture, $"0\nLINE\n8\n0\n100\nAcDbEntity\n100\nAcDbLine\n10\n{part.X1:R}\n20\n{part.Y1:R}\n30\n0\n11\n{part.X2:R}\n21\n{part.Y2:R}\n31\n0\n");
        return text.Append("0\nENDSEC\n0\nEOF\n").ToString();
    }

    private static CadMeasuredSection Import(Part[] parts, double connection = Limit, double unit = 1) => Import(Document(parts), connection, unit);
    private static CadMeasuredSection Import(RawCadDocument document, double connection = Limit, double unit = 1) => Run(document, connection, unit).Section;

    private static (CadImportSession Session, CadMeasuredSection Section) Run(RawCadDocument document, double connection = Limit, double unit = 1)
    {
        var session = CadImportSession.Create(document, new CadImportParameters(Math.Max(Limit, connection) / 1000), Token);
        return (session, Measure(session, connection, unit, null));
    }

    private static CadMeasuredSection Measure(CadImportSession session, double connection, double unit, CadPreparationApproval? approval) =>
        CadSectionMeasurement.ImportAutomatic(session, new()
        {
            Revision = session.Revision,
            SelectedElements = session.Placement.Entities.Where(entity => entity.State == PlacedEntityState.Curves).Select(entity => entity.Id).ToImmutableHashSet(),
        }, new CadDrawingScale(CadDrawingUnit.Millimeter, 1, unit), new(connection / 1000, 1e-7), approval, cancellationToken: Token);

    private static CadExpectedConnections Outlook(CadImportSession session) =>
        new CadConnectionOutlook(session, CadSourceTopology.Analyze(session, new(), Token)).Examine(null, .001, Limit / 1000);

    private static ContourSectionDefinition Verified(CadMeasuredSection section)
    {
        Assert.True(section.Status == CadSectionImportStatus.Verified, section.CoreRefusal ?? string.Join(", ", section.Geometry.Findings));
        return section.Section!;
    }

    private static ((double X, double Y)[] Corners, (double X, double Y)[] Directions) Shape(CadMeasuredSection section)
    {
        var snapshot = section.Geometry.Snapshot!;
        var segments = snapshot.Holes.Prepend(snapshot.Outer).SelectMany(ring => ring.Segments).ToArray();
        return ([.. segments.Select(segment => snapshot.Points[segment.Start.Value]).Select(p => (p.X * 1000, p.Y * 1000))],
            [.. segments.Select(segment => (snapshot.Points[segment.End.Value].X - snapshot.Points[segment.Start.Value].X,
                snapshot.Points[segment.End.Value].Y - snapshot.Points[segment.Start.Value].Y))]);
    }

    // The largest change of direction from one element to the next, in radians.
    private static double LargestBend(CadMeasuredSection section)
    {
        var snapshot = section.Geometry.Snapshot!;
        var segments = snapshot.Outer.Segments;
        return Enumerable.Range(0, segments.Length).Max(i =>
        {
            var (a, b) = (Direction(segments[i], true), Direction(segments[(i + 1) % segments.Length], false));
            return Math.Abs(Math.Atan2(a.X * b.Y - a.Y * b.X, a.X * b.X + a.Y * b.Y));
        });

        (double X, double Y) Direction(CadMeterSegment segment, bool atEnd)
        {
            var (start, end) = (snapshot.Points[segment.Start.Value], snapshot.Points[segment.End.Value]);
            if (segment.Arc is not { } arc) return (end.X - start.X, end.Y - start.Y);
            var (point, side) = (atEnd ? end : start, arc.Counterclockwise ? 1 : -1);
            return ((arc.Center.Y - point.Y) * side, (point.X - arc.Center.X) * side);
        }
    }

    // Area, centroid distance to the extreme fibers, principal moments and their direction agree.
    private static void Same(ContourSectionDefinition expected, CadMeasuredSection actual, double degrees, double accuracy, string at)
    {
        Assert.True(actual.Section is not null, $"{at}: {actual.CoreRefusal ?? string.Join(", ", actual.Geometry.Findings)} {string.Join(", ", actual.Geometry.Candidate?.OpenEnds.Select(end => end.Reason) ?? [])}");
        var (a, b) = (expected.GeometryProperties, actual.Section!.GeometryProperties);
        AssertRelative(a.Area.SquareMillimeters, b.Area.SquareMillimeters, accuracy, at);
        AssertRelative(a.I1.MetersToTheFourth, b.I1.MetersToTheFourth, accuracy, at);
        AssertRelative(a.I2.MetersToTheFourth, b.I2.MetersToTheFourth, accuracy, at);
        double turn = 2 * degrees * Math.PI / 180, difference = (a.Iy.MetersToTheFourth - a.Iz.MetersToTheFourth) / 2, product = a.Iyz.MetersToTheFourth;
        // The deviator of the tensor turns by twice the angle.
        AssertNear(difference * Math.Cos(turn) + product * Math.Sin(turn), (b.Iy.MetersToTheFourth - b.Iz.MetersToTheFourth) / 2);
        AssertNear(product * Math.Cos(turn) - difference * Math.Sin(turn), b.Iyz.MetersToTheFourth);

        void AssertNear(double first, double second) =>
            Assert.True(Math.Abs(first - second) <= a.I1.MetersToTheFourth * Math.Max(accuracy, 1e-12), $"{at}: {first:R} {second:R}");
    }

    private static void AssertRelative(double expected, double actual, double accuracy, string at = "") =>
        Assert.True(Math.Abs(actual - expected) <= Math.Abs(expected) * accuracy, FormattableString.Invariant($"{at}: expected {expected:R}, actual {actual:R}"));
}
