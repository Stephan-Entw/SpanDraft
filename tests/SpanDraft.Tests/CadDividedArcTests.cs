using System.Collections.Immutable;
using SpanDraft.Core.Sections;
using SpanDraft.Engineering;
using SpanDraft.Import;
using Xunit;
using static SpanDraft.Tests.CadPlacementDocument;

namespace SpanDraft.Tests;

/// <summary>
/// A drawing may divide one arc into any number of pieces and may join arcs of different circles. Its coordinates are
/// rounded, so a joint of two arcs lies on neither circle exactly. The arcs stay arcs, so that the division neither changes
/// the section nor adds a product moment, while every real contact and crossing is still refused.
/// </summary>
public sealed class CadDividedArcTests
{
    private const double Tolerance = 1e-5;
    private static readonly double Quarter = Math.Tan(Math.PI / 8);
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // Fractions of the sweep at which the four corner arcs are divided, going round: outer contour, then hole.
    public static TheoryData<string, double[][]> Divisions() => new()
    {
        { "one uneven corner", [[1 / 3.0], [], [], [], [], [], [], []] },
        { "alternating", [[1 / 3.0], [], [1 / 3.0], [], [], [.25], [], [.25]] },
        { "different corners", [[.3], [.5], [.1, .7], [.2, .4, .9], [.6], [.15, .3], [.5], [.8]] },
        { "different contours", [[.3], [.3], [.3], [.3], [.45], [.45], [.45], [.45]] },
    };

    [Theory]
    [MemberData(nameof(Divisions))]
    public void DivisionOfTheArcsChangesNeitherTheSectionNorItsAxes(string name, double[][] cuts)
    {
        Assert.NotEmpty(name);
        var whole = Import(Tube(60, 4, 8));
        foreach (var (turn, x, y, reverse) in new[] { (0.0, 0.0, 0.0, false), (0, 0, 0, true), (.3, 0, 0, false), (1.1, 12.5, 7.25, true) })
        {
            var section = Import(Divide(Tube(60, 4, 8), cuts, reverse), turn, x, y);
            Assert.Equal(cuts.Sum(c => c.Length) + 8, Segments(section).Count(s => s.Arc.HasValue));
            Assert.Equal(8, Segments(section).Count(s => s.Arc is null));
            Assert.Equal(0, section.Geometry.Snapshot!.Summary.ApproximationSegmentCount);
            var (p, q) = (whole.Section!.GeometryProperties, section.Section!.GeometryProperties);
            Close(p.Area.SquareMeters, q.Area.SquareMeters);
            Close(p.Iy.MetersToTheFourth, q.Iy.MetersToTheFourth);
            Close(p.Iz.MetersToTheFourth, q.Iz.MetersToTheFourth);
            // The unchanged axis rule finds no coupling, because the import adds none.
            Assert.Equal([SectionAxisDesignation.Y, SectionAxisDesignation.Z], section.Section.Axes.Select(a => a.AxisDesignation));
        }
    }

    [Fact]
    public void TheContourToleranceHasNoInfluenceOnLinesAndArcs()
    {
        var loops = Divide(Tube(60, 4, 8), [[.3], [.5], [.1, .7], [], [.6], [.15, .3], [], [.8]], false);
        var coarse = Import(loops, tolerance: 1e-5).Geometry.Snapshot!;
        var fine = Import(loops, tolerance: 1e-8).Geometry.Snapshot!;
        Assert.Equal(coarse.Points.ToArray(), fine.Points.ToArray());
        Assert.Equal(coarse.Outer.Segments.ToArray(), fine.Outer.Segments.ToArray());
        Assert.Equal(coarse.Summary.TotalBoundMeters, fine.Summary.TotalBoundMeters);
        Assert.InRange(coarse.Summary.TotalBoundMeters, double.Epsilon, 1e-14);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(.7, 0)]
    [InlineData(.7, 40)]
    public void TangentArcsOfDifferentCirclesStayAnalytic(double turn, double offset)
    {
        // A flat dome on two smaller corner arcs, tangent at both joints and at the straight sides.
        const double half = 30, small = 5, height = 20, large = 60;
        double sine = (half - small) / (large - small), angle = Math.Asin(sine), top = height + small * Math.Cos(angle);
        double side = Math.Tan((Math.PI / 2 - angle) / 4), dome = Math.Tan(angle / 2);
        var loop = Loop((-half, 0, 0), (half, 0, 0), (half, height, side), (half - small + small * sine, top, dome),
            (-(half - small + small * sine), top, side), (-half, height, 0));
        var section = Import([loop], turn, offset, -offset);
        Assert.Equal(3, Segments(section).Count(s => s.Arc.HasValue));
        Close(Area(loop), section.Section!.Area.SquareMillimeters);
    }

    [Theory]
    [InlineData(200)]
    [InlineData(1e5)]
    public void SmallCornersKeepTheirArcsWhereverTheDrawingLies(double offset)
    {
        // The section starts in one of its own points. An arc close to that point has small coordinates that still carry the
        // rounding of the drawing coordinates, so its stored centre no longer fits its stored ends exactly enough.
        for (int i = 1; i <= 40; i++)
        {
            double size = 60 + 3.7 * i, turn = .157 * i;
            var section = Import(Divide(Tube(size, 1, 1.5), [[.3], [], [.6], [.45], [], [.2], [], [.5]], i % 2 == 0), turn, offset, -offset / 3);
            Assert.Equal(13, Segments(section).Count(s => s.Arc.HasValue));
            Assert.Equal(0, section.Geometry.Snapshot!.Summary.RepairBoundMeters);
            Assert.InRange(section.Geometry.Snapshot.Summary.TotalBoundMeters, double.Epsilon, offset * 1e-3 * 1e-12);
            double area = Area(Rounded(size, 1.5)) - Area(Rounded(size - 2, .5));
            Assert.Equal(area, section.Section!.Area.SquareMillimeters, offset * 1e-15 * 8 * size + area * 1e-13);
        }
    }

    [Fact]
    public void ARealAsymmetryStaysCoupledWithDividedArcs()
    {
        var loops = Tube(60, 4, 8);
        loops[1] = loops[1].Select(v => (v.X + .01, v.Y + .02, v.Bulge)).ToArray();
        var section = Import(Divide(loops, [[1 / 3.0], [], [.4], [], [], [.25], [], [.7]], false));
        Assert.Equal(0, section.Geometry.Snapshot!.Summary.ApproximationSegmentCount);
        Assert.Equal([SectionAxisDesignation.U, SectionAxisDesignation.V], section.Section!.Axes.Select(a => a.AxisDesignation));
    }

    [Theory]
    [InlineData(1e-3, true)]
    [InlineData(1e-9, true)]
    [InlineData(0, false)]
    [InlineData(-1e-9, false)]
    [InlineData(-1e-3, false)]
    public void AHoleMayComeCloseButNeverTouchesOrCrossesADividedCorner(double wall, bool accepted)
    {
        // The corner arcs are concentric. Shifting the hole along the diagonal leaves exactly this wall in one corner.
        double shift = (3 - wall) / Math.Sqrt(2);
        var outer = Rounded(60, 9);
        var hole = Rounded(54, 6).Select(v => (v.X + shift, v.Y + shift, v.Bulge)).ToArray();
        var section = Measure(Divide([outer, hole], [[.3], [.3], [.3], [.3], [.3], [.3], [.3], [.3]], false));
        if (accepted)
            Assert.NotNull(section.Section);
        else if (wall == 0)
            Assert.Null(section.Section); // The last bit of the coordinates decides whether the import or the Core sees the contact.
        else
            Refused(section);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(1e-3)]
    [InlineData(1e-6)]
    [InlineData(1e-9)]
    public void NeighboringArcsThatCrossAgainAreRefused(double depth)
    {
        // A figure of eight whose only crossing is that of the two arcs. Both leave the joint in the origin to the same
        // side with sagittas of twice and once this depth, but the flatter one ends above the other.
        const double x = 20;
        Refused(Measure([Loop((0, 0, -.2 * depth), (x, 0, 0), (x + 5, 0, 0), (x - 1e-3, depth / 50, .1 * depth))]));
        // Ending below, the same arcs bound a crescent.
        if (depth >= 1e-3)
            Import([Loop((0, 0, -.2 * depth), (x, 0, 0), (x + 5, -5, 0), (x, -5, 0), (x - 1e-3, -depth / 50, .1 * depth))]);
    }

    [Theory]
    [InlineData(1e-3)]
    [InlineData(1e-5)]
    [InlineData(1e-6)]
    public void AnAlmostClosedArcThatReturnsAcrossItsNeighborIsRefused(double distance)
    {
        // The circle passes through the end of the line and once more through the line this far before it. The arc leaves
        // the joint to the other side and comes to that crossing after almost a full turn. The closeness of the two points
        // is no rounding of a tangent joint.
        const double r = 10;
        double rest = Math.Asin(distance / 2 / r), depth = r - Math.Sqrt(r * r - distance * distance / 4);
        Refused(Measure([Loop((-40, 0, 0), (0, 0, 1 / Math.Tan(rest / 4)), (-distance / 2, -depth, 0), (-20, -20, 0))]));
    }

    [Theory]
    [InlineData(.5)]
    [InlineData(.999)]
    public void AnArcThatRunsBackOverItsOwnCircleIsRefused(double back)
    {
        // The second arc returns on the circle of the first one instead of continuing it.
        static (double X, double Y) On(double angle) => (10 * Math.Cos(angle), 10 * Math.Sin(angle));
        var (a, b, c) = (On(0), On(1.2), On(1.2 * (1 - back)));
        Refused(Measure([Loop((a.X, a.Y, Math.Tan(.3)), (b.X, b.Y, -Math.Tan(.3 * back)), (c.X, c.Y, 0), (0, 0, 0))]));
        // Returning all the way, it encloses nothing.
        Refused(Measure([Loop((a.X, a.Y, Math.Tan(.3)), (b.X, b.Y, -Math.Tan(.3)))]));
    }

    [Fact]
    public void ARepairedArcKeepsItsSweepAndItsDisplacementCountsAsRepair()
    {
        // Two quarter arcs of different circles that miss each other by 1e-5 mm, as from rounded angles.
        const double gap = 1e-5;
        var doc = new CadPlacementDocument();
        doc.Add(doc.Model, new RawArc(default, 20, new(0), new(Math.PI / 4), new(0, 0, 1), 0));
        double x = 20 * Math.Sqrt(.5), inner = 8 * Math.Sqrt(.5);
        doc.Add(doc.Model, new RawArc(new(x - inner + gap, x - inner, 0), 8, new(Math.PI / 4), new(Math.PI * 3 / 4), new(0, 0, 1), 0));
        var left = (X: x - 2 * inner + gap, Y: x);
        doc.Add(doc.Model, new RawPolyline(RawPolylineKind.Lightweight, RawFrame.Object, 0, RawField<double>.Stored(0),
            RawField<RawVector>.Stored(new(0, 0, 1)), default, default, default, default, default,
            [Vertex((left.X, left.Y, 0)), Vertex((0, 0, 0)), Vertex((20, 0, 0))], [], null));
        var session = CadImportSession.Create(doc.Build(), new CadImportParameters(Tolerance), Token);
        var decisions = Decisions(session);
        var limits = new CadPreparationTolerances(1e-7, 1e-7);
        var proposed = CadSectionMeasurement.ImportAutomatic(session, decisions, Millimeters, limits, cancellationToken: Token);
        Assert.Null(proposed.Section);
        var plan = proposed.Geometry.Candidate!.Preparation!;
        Assert.Contains(plan.Connections.Items, item => item.Kind == CadConnectionKind.Approximation);
        var section = CadSectionMeasurement.ImportAutomatic(session, decisions, Millimeters, limits,
            new(plan, Enumerable.Range(0, plan.Connections.Items.Length).ToImmutableHashSet()), cancellationToken: Token);
        Assert.True(section.Status == CadSectionImportStatus.Verified, section.CoreRefusal ?? string.Join(", ", section.Geometry.Findings));

        var summary = section.Geometry.Snapshot!.Summary;
        Assert.Equal(0, summary.ApproximationSegmentCount);
        Assert.Equal([8, 20], Segments(section).Where(s => s.Arc.HasValue).Select(s => Math.Round(s.Arc!.Value.Radius * 1000, 4)).Order());
        Assert.InRange(summary.RepairBoundMeters, gap * 1e-3 * (1 - 1e-9), gap * 1.1e-3);
        // The displacement of the whole arc is certified, but it does not enter the rounding used for comparisons.
        // A quarter arc moves in its middle by up to 1 / cos(90 degrees / 4) of the displacement of its end.
        Assert.InRange(summary.TotalBoundMeters, gap * 1e-3 / Math.Cos(Math.PI / 8) * (1 - 1e-6), gap * 1.5e-3);
        Assert.InRange(summary.ConversionBoundMeters, double.Epsilon, 1e-14);
        double area = Area([(20, 0, Math.Tan(Math.PI / 16)), (x, x, Math.Tan(Math.PI / 8)), (left.X, left.Y, 0), (0, 0, 0)]);
        Assert.Equal(area, section.Section!.Area.SquareMillimeters, summary.TotalBoundMeters * 1000 * 80);
    }

    /// <summary>The signed area of lines and bulge arcs from the elementary formula, independent of the import and the Core.</summary>
    internal static double Area((double X, double Y, double Bulge)[] loop)
    {
        double area = 0;
        for (int i = 0; i < loop.Length; i++)
        {
            var (x, y, bulge) = loop[i];
            var next = loop[(i + 1) % loop.Length];
            area += (x * next.Y - next.X * y) / 2;
            if (bulge == 0)
                continue;
            double sweep = 4 * Math.Atan(bulge), chord = double.Hypot(next.X - x, next.Y - y), radius = chord / (2 * Math.Sin(sweep / 2));
            area += radius * radius * (sweep - Math.Sin(sweep)) / 2;
        }
        return area;
    }

    private static readonly CadDrawingScale Millimeters = new(CadDrawingUnit.Millimeter, 1, 1);

    private static (double X, double Y, double Bulge)[] Loop(params (double X, double Y, double Bulge)[] vertices) => vertices;

    private static (double X, double Y, double Bulge)[] Rounded(double size, double r)
    {
        double a = size / 2, b = a - r;
        return [(-b, -a, 0), (b, -a, Quarter), (a, -b, 0), (a, b, Quarter), (b, a, 0), (-b, a, Quarter), (-a, b, 0), (-a, -b, Quarter)];
    }

    private static (double X, double Y, double Bulge)[][] Tube(double size, double wall, double r) =>
        [Rounded(size, r), Rounded(size - 2 * wall, r - wall)];

    private static (double X, double Y, double Bulge)[][] Divide((double X, double Y, double Bulge)[][] loops, double[][] cuts, bool reverse)
    {
        int corner = 0;
        return [.. loops.Select(loop =>
        {
            var output = new List<(double X, double Y, double Bulge)>();
            for (int i = 0; i < loop.Length; i++)
            {
                var (x, y, bulge) = loop[i];
                var next = loop[(i + 1) % loop.Length];
                if (bulge == 0)
                {
                    output.Add(loop[i]);
                    continue;
                }
                double sweep = 4 * Math.Atan(bulge), k = (1 - bulge * bulge) / (4 * bulge), dx = next.X - x, dy = next.Y - y;
                double cx = (x + next.X) / 2 - dy * k, cy = (y + next.Y) / 2 + dx * k, r = double.Hypot(x - cx, y - cy), start = Math.Atan2(y - cy, x - cx);
                double last = 0;
                foreach (double cut in cuts[corner++].Append(1))
                {
                    output.Add((x, y, Math.Tan(sweep * (cut - last) / 4)));
                    (x, y, last) = (cx + r * Math.Cos(start + sweep * cut), cy + r * Math.Sin(start + sweep * cut), cut);
                }
            }
            if (!reverse)
                return output.ToArray();
            return Enumerable.Range(1, output.Count).Select(i => (output[^i].X, output[^i].Y, -output[(2 * output.Count - i - 1) % output.Count].Bulge)).ToArray();
        })];
    }

    private static RawVertex Vertex((double X, double Y, double Bulge) v) =>
        new(new(v.X, v.Y, 0), null, 0, default, RawField<double>.Stored(v.Bulge), default, default, default);

    private static CadImportDecisions Decisions(CadImportSession session) => new()
    {
        Revision = session.Revision, SelectedElements = session.Placement.Entities.Select(entity => entity.Id).ToImmutableHashSet(),
    };

    private static CadMeasuredSection Measure((double X, double Y, double Bulge)[][] loops, double turn = 0, double x = 0, double y = 0,
        double tolerance = Tolerance)
    {
        var (sine, cosine) = Math.SinCos(turn);
        var doc = new CadPlacementDocument();
        foreach (var loop in loops)
            doc.Add(doc.Model, new RawPolyline(RawPolylineKind.Lightweight, RawFrame.Object, 1, RawField<double>.Stored(0),
                RawField<RawVector>.Stored(new(0, 0, 1)), default, default, default, default, default,
                [.. loop.Select(v => Vertex((v.X * cosine - v.Y * sine + x, v.X * sine + v.Y * cosine + y, v.Bulge)))], [], null));
        var session = CadImportSession.Create(doc.Build(), new CadImportParameters(tolerance), Token);
        return CadSectionMeasurement.ImportAutomatic(session, Decisions(session), Millimeters, new(1e-7, 1e-7), cancellationToken: Token);
    }

    private static CadMeasuredSection Import((double X, double Y, double Bulge)[][] loops, double turn = 0, double x = 0, double y = 0,
        double tolerance = Tolerance)
    {
        var section = Measure(loops, turn, x, y, tolerance);
        Assert.True(section.Status == CadSectionImportStatus.Verified,
            section.CoreRefusal ?? string.Join(", ", section.Geometry.Findings.Select(finding => finding.Issue)));
        return section;
    }

    private static IEnumerable<CadMeterSegment> Segments(CadMeasuredSection section) =>
        section.Geometry.Snapshot!.Holes.Prepend(section.Geometry.Snapshot.Outer).SelectMany(ring => ring.Segments);

    // The topology proof of the import refuses these outlines itself; the check of the Core never sees them.
    private static void Refused(CadMeasuredSection section)
    {
        Assert.Null(section.Section);
        Assert.Null(section.Geometry.Snapshot);
        Assert.Equal(CadSectionImportStatus.Blocked, section.Geometry.Status);
    }

    private static void Close(double expected, double actual) => Assert.InRange(actual / expected, 1 - 1e-13, 1 + 1e-13);
}
