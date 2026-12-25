using System.Text;
using SpanDraft.Core.Beams;
using SpanDraft.Core.Sections;
using SpanDraft.Import;
using Xunit;

namespace SpanDraft.Tests;

/// <summary>Several repairs of one side: gaps within a straight line or an arc go with it, so the side stays straight or round.</summary>
public sealed partial class CadShapeKeepingRepairTests
{
    [Theory]
    [MemberData(nameof(Heights))]
    public void ASideWithAGapInItsMiddleStaysStraight(double height, double gap, bool reversed)
    {
        // The tips at both ends of the lower side cannot be exact. It moves up by half of their gap, wherever it is divided.
        Part[] parts = Lines(FormattableString.Invariant($"0 0 50 0|{50 + gap} 0 100 0|100 0.009 50 {height}|50 {height} 0 0.009"));
        if (reversed) (parts[0], parts[1]) = (parts[1], parts[0]);
        using var file = new MemoryStream(Encoding.ASCII.GetBytes(Dxf(parts)));
        var section = Import(CadReaders.CreateDefault().Read(file, CadFormat.Dxf, Token).Document!);
        var properties = Verified(section).GeometryProperties;

        // The triangle between the raised ends and the top, calculated by hand.
        double h = height - .0045;
        AssertRelative(50 * h, properties.Area.SquareMillimeters, 1e-12);
        AssertRelative(100 * h * h * h / 36, properties.Iy.MetersToTheFourth * 1e12, 1e-10);
        AssertRelative(h * 100 * 100 * 100 / 48, properties.Iz.MetersToTheFourth * 1e12, 1e-12);
        Assert.InRange(Math.Abs(properties.Iyz.MetersToTheFourth * 1e12), 0, 1e-14 * h * 1e6);
        AssertRelative(50, properties.Centroid.Y.Meters * 1000, 1e-12);
        AssertRelative(.0045 + h / 3, properties.Centroid.Z.Meters * 1000, 1e-12);
        Assert.Equal([SectionAxisDesignation.Y, SectionAxisDesignation.Z], section.Section!.Axes.Select(axis => axis.AxisDesignation));
        Assert.Equal(4, section.Geometry.Snapshot!.Outer.Segments.Length);
        Assert.All(section.Geometry.Snapshot.Points.Where(point => point.Y * 1000 < height / 2), point => Assert.InRange(point.Y * 1000, .0045 - 1e-15, .0045 + 1e-15));

        // What is reported is what was done: the gap in the middle left its line together with the side.
        var applied = section.Geometry.Candidate!.AppliedConnections;
        Assert.Equal(3, applied.Length);
        var middle = Assert.Single(applied, repair => repair.DistanceMeters < gap / 1000 * 1.01 && Math.Abs(repair.Joint.X - 50) < 1);
        Assert.Equal(CadConnectionKind.Approximation, middle.Kind);
        AssertRelative(double.Hypot(.0045, gap / 2), middle.DisplacementBoundMeters * 1000, 1e-9);
        AssertRelative(double.Hypot(.0045, gap / 2), section.Geometry.Snapshot.Summary.RepairBoundMeters * 1000, 1e-9);
        Assert.All(applied, repair => Assert.True(repair.Unattended));
    }

    public static TheoryData<double, double, bool> Heights()
    {
        var data = new TheoryData<double, double, bool>();
        foreach (double height in new[] { 10, 1, .1 })
            foreach (double gap in new[] { 1e-6, 1e-4, .002, .009 })
                foreach (bool reversed in new[] { false, true })
                    data.Add(height, gap, reversed);
        return data;
    }

    public enum Contour { Corners, Arcs, Tips, FlatArcs }

    [Theory]
    [InlineData(Contour.Corners)]
    [InlineData(Contour.Arcs)]
    [InlineData(Contour.Tips)]
    [InlineData(Contour.FlatArcs)]
    public void ASideOfManyPartsEqualsAnUndividedOne(Contour shape)
    {
        // Every end of a side lies anywhere beside its corner. The sides consist of up to five parts with common points, gaps of
        // all sizes and overlaps between them, and some parts are very short. The undivided sides are the reference.
        int compared = 0;
        for (int seed = 0; seed < 150; seed++)
        {
            var random = new Random(seed);
            var (whole, parts) = DividedByGaps(shape, random);
            double turn = seed % 3 == 0 ? 0 : 360 * random.NextDouble();
            var reference = Import([.. whole.Select(part => Moved(part, turn, 3, 4))]);
            // Where even the undivided arcs meet too flat to stay arcs, there is nothing to compare.
            if (reference.Section is null || whole.Count(part => part.IsArc) > 0 && !reference.Geometry.Snapshot!.Outer.Segments.Any(segment => segment.Arc.HasValue)) continue;
            foreach (int order in new[] { 0, 2 })
            {
                var section = Import([.. Reordered(parts, order).Select(part => Moved(part, turn, 3, 4))]);
                // A division point so close to a tip that another end lies beside it leaves the partner open, for every order.
                if (section.Geometry.Candidate!.OpenEnds.Any(end => end.Reason == CadOpenEndReason.SeveralPartners)) continue;
                compared++;
                Same(reference.Section, section, 0, shape is Contour.Corners or Contour.Arcs ? 1e-13 : 1e-8, $"{shape} {seed}, order {order}");
                AssertRelative(reference.Section.Area.SquareMillimeters, section.Section!.Area.SquareMillimeters, 1e-11, $"{shape} {seed}, order {order}");
                Assert.All(section.Geometry.Candidate.MovedEnds, end => Assert.InRange(end.DisplacementBound, 0, Limit));
                double farthest = section.Geometry.Candidate.MovedEnds.Select(end => end.DisplacementBound).DefaultIfEmpty().Max();
                Assert.InRange(section.Geometry.Snapshot!.Summary.RepairBoundMeters * 1000, farthest, Limit);
            }
        }
        Assert.InRange(compared, 100, 300);
    }

    private static (Part[] Whole, Part[] Parts) DividedByGaps(Contour shape, Random random)
    {
        bool flat = shape is Contour.Tips or Contour.FlatArcs;
        int count = flat ? 3 : random.Next(3, 8);
        (double X, double Y)[] corners = flat ? [(0, 0), (60 + 50 * random.NextDouble(), 0), (100 * random.NextDouble(), .3 + 8 * random.NextDouble())]
            : [.. Enumerable.Range(0, count).Select(i => (Angle: (i + .3 * random.NextDouble()) / count * 2 * Math.PI, R: 20 + 25 * random.NextDouble())).Select(p => (p.R * Math.Cos(p.Angle), p.R * Math.Sin(p.Angle)))];
        var (whole, parts) = (new List<Part>(), new List<Part>());
        for (int i = 0; i < count; i++)
        {
            var (a, b) = (Near(corners[i]), Near(corners[(i + 1) % count]));
            double length = double.Hypot(b.X - a.X, b.Y - a.Y);
            var at = Enumerable.Range(0, random.Next(0, 5)).Select(_ => random.Next(4) == 0 ? .0006 + .001 * random.NextDouble() : .02 + .96 * random.NextDouble()).Order().ToArray();
            for (int k = 1; k < at.Length; k++) at[k] = Math.Max(at[k], at[k - 1] + .031 / length);
            double[] grid = [0, .. at, 1];
            Part side;
            if (shape is Contour.Arcs or Contour.FlatArcs && i % 2 == 0)
            {
                double sweep = (flat ? .5 + 8 * random.NextDouble() : 20 + 100 * random.NextDouble()) * Math.PI / 180, r = length / 2 / Math.Sin(sweep / 2), h = r * Math.Cos(sweep / 2);
                var (x, y) = ((a.X + b.X) / 2 - (b.Y - a.Y) / length * h, (a.Y + b.Y) / 2 + (b.X - a.X) / length * h);
                double from = Math.Atan2(a.Y - y, a.X - x) * 180 / Math.PI;
                side = Arc(x, y, r, from, from + sweep * 180 / Math.PI);
                length = r * sweep;
            }
            else side = new(a.X, a.Y, b.X, b.Y);
            whole.Add(side);
            for (int k = 1; k < grid.Length; k++)
                parts.Add(Cut(side, k == 1 ? 0 : grid[k - 1] + Gap() / 2 / length, k == grid.Length - 1 ? 1 : grid[k] - Gap() / 2 / length));
        }
        return ([.. whole], [.. parts]);

        (double X, double Y) Near((double X, double Y) corner) => (corner.X + .006 * (random.NextDouble() - .5), corner.Y + .006 * (random.NextDouble() - .5));
        double Gap() => random.Next(4) == 0 ? 0 : .004 * Math.Pow(10, -4 * random.NextDouble()) * (random.Next(5) == 0 ? -1 : 1);
    }

    private static Part Cut(Part side, double from, double to)
    {
        return side.IsArc ? side with { From = On(side.From, side.To, from), To = On(side.From, side.To, to) }
            : new(On(side.X1, side.X2, from), On(side.Y1, side.Y2, from), On(side.X1, side.X2, to), On(side.Y1, side.Y2, to));

        static double On(double a, double b, double share) => share == 1 ? b : a + (b - a) * share;
    }

    [Fact]
    public void StepsWithinASideAreSpreadOverItsWholeLength()
    {
        // The parts lie up to 0.004 beside each other. No reference exists for that, but the side has to become straight, and
        // neither the order nor the side from which it is seen may matter.
        for (int seed = 0; seed < 100; seed++)
        {
            var random = new Random(seed);
            bool tips = seed % 2 == 0;
            double left = tips ? .009 * random.NextDouble() : 0, right = tips ? .009 * random.NextDouble() : 0, x = 0, y = 0;
            var parts = new List<Part>();
            var at = Enumerable.Range(0, random.Next(1, 6)).Select(_ => 1 + 98 * random.NextDouble()).Order().ToArray();
            for (int i = 1; i < at.Length; i++) at[i] = Math.Max(at[i], at[i - 1] + .05);
            for (int i = 0; i <= at.Length; i++)
            {
                double end = i == at.Length ? 100 : at[i];
                parts.Add(new(x, y, end, y));
                (x, y) = (end + .004 * random.NextDouble(), i == at.Length - 1 ? 0 : .004 * (random.NextDouble() - .5));
            }
            parts.AddRange([new(100, right, 50, 8), new(50, 8, 0, left)]);
            var section = Import([.. parts]);
            var expected = Verified(section);
            var low = section.Geometry.Snapshot!.Points.Select(point => (X: point.X * 1000, Y: point.Y * 1000)).Where(point => point.Y < 4).OrderBy(point => point.X).ToArray();
            Assert.Equal(at.Length + 2, low.Length);
            Assert.All(low, point => Assert.InRange(Math.Abs(point.Y - low[0].Y - (low[^1].Y - low[0].Y) * (point.X - low[0].X) / (low[^1].X - low[0].X)), 0, 1e-14));
            foreach (int order in new[] { 1, 2 })
                Same(expected, Import([.. Reordered([.. parts], order).Select(part => Moved(part, 33.3, 5, 7))]), 33.3, 1e-11, $"seed {seed}, order {order}");
            var mirrored = Verified(Import([.. parts.Select(part => new Part(-part.X1, part.Y1, -part.X2, part.Y2))]));
            AssertRelative(expected.Area.SquareMillimeters, mirrored.Area.SquareMillimeters, 1e-13, $"seed {seed}, mirrored");
            Assert.InRange(Math.Abs(expected.GeometryProperties.Iyz.MetersToTheFourth + mirrored.GeometryProperties.Iyz.MetersToTheFourth), 0, 1e-12 * expected.GeometryProperties.I1.MetersToTheFourth);
        }
    }

    [Fact]
    public void WhatWasDrawnBesideASideKeepsItsDistance()
    {
        // A flat bend of 0.006 at a common point is no gap, so it is neither removed nor made symmetrical when the side moves up.
        var parts = Lines("0 0 30 -0.006|30.000001 -0.006 100 0|100 0.009 50 10|50 10 0 0.009");
        foreach (int order in new[] { 0, 1, 2 })
        {
            var section = Import(Reordered(parts, order));
            // The triangle above the raised line, and the flat one that hangs below it.
            AssertRelative(50 * (10 - .0045) + 50 * .006, Verified(section).Area.SquareMillimeters, 1e-9, $"order {order}");
            Assert.True(Math.Abs(section.Section!.GeometryProperties.Iyz.MetersToTheFourth * 1e12) > .1);
        }
    }

    [Fact]
    public void ASideThatCannotMoveAsAWholeStaysStraightBetweenItsGaps()
    {
        // The middle part lies 0.008 below the others, while both ends move up by 0.0045. Straight, it would have to move by 0.0125.
        // So the gaps divide the side: each keeps its middle, and the points at 15 and 85 follow their own part of the side.
        var parts = Lines("0 0 15 0|15 0 30 0|30 -0.008 70 -0.008|70 0 85 0|85 0 100 0|100 0.009 50 10|50 10 0 0.009");
        foreach (int order in new[] { 0, 1, 2 })
        {
            var section = Import(Reordered(parts, order));
            var low = Verified(section).GeometryProperties.Area.SquareMillimeters;
            var points = section.Geometry.Snapshot!.Points.Select(point => (X: point.X * 1000, Y: point.Y * 1000)).Where(point => point.Y < 5).OrderBy(point => point.X).ToArray();
            Assert.Equal([.0045, .00025, -.004, -.004, .00025, .0045], points.Select(point => Math.Round(point.Y, 12)));
            AssertRelative(50 * (10 - .0045) + 70 * .0085, low, 1e-12, $"order {order}");
            Assert.All(section.Geometry.Candidate!.MovedEnds, end => Assert.InRange(end.DisplacementBound, 0, Limit));
        }
    }

    [Fact]
    public void BothEndsAtAGapStayWithinTheLimitTogether()
    {
        // The first part would have to be pushed towards the corner by 0.0093. One end of the gap behind it could still do that,
        // the other one not. So neither goes, and the part gets a little longer instead.
        var parts = Lines("0.0093 0 0.0253 0|0.0272 0 40 0|40 0 40 30|40 30 0 30|0 30 0 0");
        for (int first = 0; first < parts.Length; first++)
            foreach (int order in new[] { 0, 1 })
            {
                var section = Import(Reordered([.. parts.Skip(first), .. parts.Take(first)], order));
                AssertRelative(1200, Verified(section).Area.SquareMillimeters, 1e-13, $"{first}, order {order}");
                Assert.All(section.Geometry.Candidate!.MovedEnds, end => Assert.InRange(end.DisplacementBound, 0, Limit));
            }
    }

    [Fact]
    public void AnExcludedGapWithinASideStaysOpen()
    {
        foreach (bool reversed in new[] { false, true })
        {
            Part[] parts = Lines("0 0 50 0|50.0005 0 100 0|100 0.009 50 10|50 10 0 0.009");
            if (reversed) (parts[0], parts[1]) = (parts[1], parts[0]);
            var (session, automatic) = Run(Document(parts));
            var plan = automatic.Geometry.Candidate!.Preparation!;
            int middle = plan.Connections.Items.Select((item, i) => (item, i)).Single(entry => entry.item.DistanceMeters < 1e-6).i;
            Assert.Equal(CadConnectionKind.Extension, plan.Connections.Items[middle].Kind);
            var section = Measure(session, Limit, 1, new(plan, [.. Enumerable.Range(0, 3).Where(i => i != middle)]));
            Assert.Null(section.Section);
            var candidate = section.Geometry.Candidate!;
            Assert.Equal(2, candidate.AppliedConnections.Length);
            Assert.Equal([CadOpenEndReason.Excluded, CadOpenEndReason.Excluded], candidate.OpenEnds.Select(end => end.Reason));
            Assert.InRange(ConnectionDistance(candidate.OpenEnds[0].Point, candidate.OpenEnds[1].Point), .00049, .00051);
            // With all three of them, whether confirmed or not, the result is the same.
            Same(Verified(automatic), Measure(session, Limit, 1, new(plan, [0, 1, 2])), 0, 1e-15, "confirmed");
        }

        static double ConnectionDistance(PlacedPoint a, PlacedPoint b) => double.Hypot(a.X - b.X, a.Y - b.Y);
    }

    [Fact]
    public void AConfirmedRepairTakesTheGapsOfItsSideAlong()
    {
        ContourSectionDefinition? expected = null;
        foreach (string text in new[] { "0 0 100 0", "0 0 50 0|50.002 0 100 0", "50.002 0 100 0|0 0 50 0", "0 0 20 0|50.002 0 100 0|20.00001 0 50 0" })
        {
            var (session, pending) = Run(Document(Lines(text + "|100 0.05 50 3|50 3 0 0.05")), .1);
            Assert.Null(pending.Section);
            var plan = pending.Geometry.Candidate!.Preparation!;
            Assert.Equal(2, plan.DecisionRequired.Count);
            var section = Measure(session, .1, 1, new(plan, [.. Enumerable.Range(0, plan.Connections.Items.Length)]));
            AssertRelative(50 * 2.975, Verified(section).Area.SquareMillimeters, 1e-12, text);
            Same(expected ??= section.Section!, section, 0, 1e-12, text);
            Assert.InRange(section.Geometry.Snapshot!.Summary.RepairBoundMeters * 1000, .025, .0251);
            Assert.All(section.Geometry.Candidate!.AppliedConnections, repair => Assert.InRange(repair.DisplacementBoundMeters * 1000, .025 - 1e-12, .0251));
        }
    }

    [Theory]
    [InlineData("0 0 0.03 0|0.035 0 40 0")] // beside the corner
    [InlineData("0 0 20 0|20.009 0 20.03 0|20.039 0 40 0")] // between two gaps
    public void AShortPartOfASideIsNoDetailOfItsOwn(string side)
    {
        // The undivided side closes without a question. The same gap beside a real edge of that size still needs one.
        const string rest = "|40 0 40 30|40 30 0 30|0 30 0 0.006";
        var whole = Verified(Import(Lines("0 0 40 0" + rest)));
        var (session, section) = Run(Document(Lines(side + rest)));
        Same(whole, section, 0, 1e-13, side);
        Assert.All(Outlook(session).Connections, connection => Assert.True(connection.Unattended));
        var edge = Import(Lines("0 0 0.03 0|0.03 0 0.03 -20|0.03 -20 40 0" + rest));
        Assert.Equal(CadSectionImportIssue.PreparationApprovalRequired, Assert.Single(edge.Geometry.Findings).Issue);
    }

    [Theory]
    [InlineData(768)]
    [InlineData(1087)]
    [InlineData(3911)]
    public void ACornerOfALineAndAnArcIsNotMissedForTheRoundingOfItsCrossing(int seed)
    {
        var random = new Random(seed);
        double r = 2 + 40 * random.NextDouble(), t = 6.28 * random.NextDouble(), cx = 60 * (random.NextDouble() - .5), cy = 60 * (random.NextDouble() - .5), turn = 20 + 60 * random.NextDouble();
        double gap = .003 * random.NextDouble(), x = cx + r * Math.Cos(t), y = cy + r * Math.Sin(t), direction = t + Math.PI / 2 + turn * Math.PI / 180, length = 10 + 40 * random.NextDouble();
        double last = t * 180 / Math.PI - gap / r * 57.3, first = last - 50, ex = x + length * Math.Cos(direction), ey = y + length * Math.Sin(direction);
        var section = Import([Arc(cx, cy, r, first, last), new(x + gap * Math.Cos(direction), y + gap * Math.Sin(direction), ex, ey),
            new(ex, ey, cx + r * Math.Cos(first * Math.PI / 180), cy + r * Math.Sin(first * Math.PI / 180))]);
        Assert.Equal(CadConnectionKind.Extension, section.Geometry.Candidate!.AppliedConnections.MaxBy(repair => repair.DistanceMeters)!.Kind);
    }

    [Theory]
    [InlineData(1e-6)]
    [InlineData(2.3e-13)] // hardly more than the last digit
    public void AChainOfManyGapsIsPassedOnlyOnce(double gap)
    {
        // The work is limited by the budget of the analysis. A search that starts anew at every gap would exceed it.
        const int count = 4000;
        var side = Enumerable.Range(0, count).Select(i => new Part(i * 1000d / count + (i == 0 ? 0 : gap), 0, (i + 1) * 1000d / count, 0));
        var section = Import([.. side, new(1000, .009, 500, 40), new(500, 40, 0, .009)]);
        AssertRelative(500 * (40 - .0045), Verified(section).Area.SquareMillimeters, 1e-12);
    }
}
