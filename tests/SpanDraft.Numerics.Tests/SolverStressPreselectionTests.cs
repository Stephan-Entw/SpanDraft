using SpanDraft.Core.Beams;
using SpanDraft.Core.Materials;
using SpanDraft.Core.Sections;
using SpanDraft.Core.Supports;
using SpanDraft.Core.Units;
using SpanDraft.Solver;
using SpanDraft.Solver.Kernel;
using Xunit;

namespace SpanDraft.Tests;

/// <summary>
/// The binary64 preselection of contour candidates (docs/NUMERICS.md#preselection-of-candidates): every candidate it leaves
/// out is evaluated exactly and must lie below the maximum, and bounds, witnesses and ties must be those of the
/// exhaustive evaluation.
/// </summary>
public sealed class SolverStressPreselectionTests
{
    private static CandidateFraction F(double value) => CandidateFraction.From(value);

    private static ExactPoint G(double y, double z) => new(F(y), F(z));

    private static ContourSupport Shape(params StressElement[] elements) =>
        new(new([.. elements], new(new(0, 0), 0, 0, 0, 0, 0), 0, 0));

    private static ContourSupport Polygon(params (double Y, double Z)[] points) => Shape([.. points.Select((p, i) =>
    {
        var next = points[(i + 1) % points.Length];
        return new StressLine(new(p.Y, p.Z), new(next.Y, next.Z));
    })]);

    private static ContourSupport Slotted(int columns, int rows)
    {
        var steel = new Material("S", Pressure.FromPascals(210e9), Pressure.FromPascals(235e6), MaterialStrengthType.Re);
        var beam = new BeamModel(Length.FromMeters(1), [new BeamSegment(default, Length.FromMeters(1), steel,
            new SlottedProfile(columns, rows), new SegmentBending.InstalledGeometry(SectionInstallation.FromRadians(0)))],
            [new Support(default, SupportType.Fixed)], []);
        return new(InstalledBeamModelAdapter.AdaptStressGeometry(beam)[0]!);
    }

    /// <summary>A convex contour of shallow arcs through points of a circle: every arc and corner is extreme somewhere.</summary>
    private static ContourSupport Bulged(int count) => Shape([.. Enumerable.Range(0, count).Select(i =>
    {
        (double Y, double Z) At(int k) => (Math.Cos(2 * Math.PI * (k % count) / count), Math.Sin(2 * Math.PI * (k % count) / count));
        var (start, end) = (At(i), At(i + 1));
        // The centre lies between the origin and the chord, so the arc bulges beyond the circle of the corners.
        StressPoint center = new(0.125 * (start.Y + end.Y), 0.125 * (start.Z + end.Z)), anchor = new(start.Y, start.Z);
        return new StressArc(anchor, new(end.Y, end.Z), center, anchor, true);
    })]);

    private static ContourSupport Contour(string name) => name switch
    {
        "slotted 2 x 2" => Slotted(2, 2),
        "slotted 3 x 2" => Slotted(3, 2),
        "bulged" => Bulged(48),
        "polygon" => Polygon([.. Enumerable.Range(0, 64).Select(i =>
            (3 + Math.Cos(2 * Math.PI * i / 64), -5 + Math.Sin(2 * Math.PI * i / 64)))]),
        _ => throw new ArgumentOutOfRangeException(nameof(name))
    };

    /// <summary>Directions all around, the axes and almost the axes, where whole edges are nearly equally stressed.</summary>
    private static IEnumerable<(double Y, double Z)> Directions()
    {
        for (int i = 0; i < 24; i++)
            yield return (Math.Cos(0.1 + i * Math.PI / 12), Math.Sin(0.1 + i * Math.PI / 12));
        foreach (double tilt in new[] { 0, Math.ScaleB(1, -60), -Math.ScaleB(1, -48), Math.ScaleB(1, -40), Math.ScaleB(1, -30) })
            foreach (var (y, z) in new[] { (1d, tilt), (tilt, 1d), (-1d, tilt), (tilt, -1d) })
                yield return (y, z);
    }

    private static ExactVector Box(double y, double z, double halfWidth)
    {
        CandidateFraction w = F(halfWidth);
        return new(new(F(y) - w, F(y) + w), new(F(z) - w, F(z) + w));
    }

    private static ExactPoint[] Corners(ExactVector box) => [.. (from y in new[] { box.Y.Low, box.Y.High }
        from z in new[] { box.Z.Low, box.Z.High } select new ExactPoint(y, z)).Distinct()];

    private static bool Less(CandidateFraction left, CandidateFraction right) => CandidateFraction.Compare(left, right) < 0;

    /// <summary>Checks one gradient set and returns the number of candidates left out.</summary>
    private static int CheckOmissions(ContourSupport contour, ExactPoint gradient, ExactPoint[] corners)
    {
        StressFiber[] all = [.. contour.Candidates(gradient)], relevant = [.. contour.Relevant(gradient, corners)];
        CandidateFraction Smallest(StressFiber fibre, bool high) => corners
            .Select(g => high ? fibre.At(g).High : fibre.At(g).Low).Aggregate(EngineeringAccuracy.Min);
        CandidateFraction reached = all.Select(f => Smallest(f, high: false)).Aggregate(EngineeringAccuracy.Max);
        var kept = relevant.ToHashSet();
        Assert.All(all.Where(f => !kept.Contains(f)), f => Assert.True(Less(Smallest(f, high: true), reached),
            $"element {f.Element} was left out but is not below the maximum"));
        Assert.Equal(all.Where(kept.Contains), relevant);
        return all.Length - relevant.Length;
    }

    [Theory]
    [InlineData("slotted 2 x 2")]
    [InlineData("slotted 3 x 2")]
    [InlineData("bulged")]
    [InlineData("polygon")]
    public void EveryOmittedCandidateIsExactlyBelowTheMaximum(string name)
    {
        ContourSupport contour = Contour(name);
        int omitted = 0, total = 0;
        foreach (var (y, z) in Directions())
        {
            ExactPoint g = G(y, z);
            omitted += CheckOmissions(contour, g, [g]);
            total += contour.Candidates(g).Count();
            CheckOmissions(contour, g, Corners(Box(y, z, Math.ScaleB(1, -8))));
        }
        // Without this the preselection could be switched off without any other test noticing.
        Assert.True(omitted > 0.7 * total, $"{omitted} of {total} candidates left out");
    }

    [Theory]
    [InlineData("slotted 2 x 2")]
    [InlineData("bulged")]
    public void BoundsAndWitnessesAreThoseOfAllCandidates(string name)
    {
        ContourSupport contour = Contour(name);
        foreach (var (y, z) in Directions())
            foreach (double width in new[] { 0, Math.ScaleB(1, -100), Math.ScaleB(1, -6) })
            {
                ExactVector box = Box(y, z, width);
                ExactPoint[] corners = Corners(box);
                CandidateFraction upper = corners.SelectMany(g => contour.Candidates(g).Select(f => f.At(g).High))
                    .Aggregate(EngineeringAccuracy.Max);
                Assert.Equal(upper, contour.Upper(box));
                var expected = contour.Candidates(new(box.Y.Midpoint, box.Z.Midpoint))
                    .Select(f => (Lower: corners.Select(g => f.At(g).Low).Aggregate(EngineeringAccuracy.Min), Fiber: f))
                    .Aggregate((first, next) => Less(first.Lower, next.Lower) ? next : first);
                Assert.Equal(expected, contour.Witness(box));
            }
    }

    [Fact]
    public void ValuesWithinTheReserveAreLeftToTheExactComparison()
    {
        // Both points round to the same value in this direction; only the second one is the exact maximum.
        ExactPoint g = G(1, Math.ScaleB(1, -60));
        ContourSupport tie = Polygon((1, 0), (1, 1), (0, 0));
        Assert.Equal([G(1, 0), G(1, 1)], tie.Relevant(g, [g]).Select(f => f.Point));
        Assert.Equal(G(1, 1).Dot(g), tie.Upper(g));

        // The reserve is relative: 2^-44 is kept, 2^-36 is left out.
        ExactPoint axis = G(1, 0);
        ContourSupport steps = Polygon((1, 0), (1 - Math.ScaleB(1, -44), 1), (1 - Math.ScaleB(1, -36), 1), (0, 0));
        Assert.Equal(2, steps.Relevant(axis, [axis]).Count());
    }

    [Fact]
    public void AnArcIsJudgedByItsFullCircle()
    {
        // The arc peaks at 1 between endpoints at 0; a corner reaches 7/8. Judged by its endpoints it would be left out.
        ContourSupport contour = Shape(new StressArc(new(1, 0), new(-1, 0), new(0, 0), new(1, 0), true),
            new StressLine(new(-1, 0), new(2, 0.875)), new StressLine(new(2, 0.875), new(1, 0)));
        ExactPoint up = G(0, 1);
        Assert.Contains(contour.Relevant(up, [up]), f => f.IsRadial && f.Direction == up);
        Assert.Equal(CandidateFraction.Units(1, 0), contour.Upper(up));
    }

    [Theory]
    [InlineData(-300, 0)]
    [InlineData(300, 0)]
    [InlineData(0, -300)]
    [InlineData(0, 300)]
    [InlineData(-540, 0)]
    public void OutsideTheProvenRangeEveryCandidateIsKept(int section, int gradient)
    {
        double s = Math.ScaleB(1, section), t = Math.ScaleB(1, gradient);
        ContourSupport contour = Shape(new StressArc(new(s, 0), new(0, s), new(0, 0), new(s, 0), true),
            new StressLine(new(0, s), new(-s, -s)), new StressLine(new(-s, -s), new(s, 0)));
        ExactPoint g = G(3 * t, 4 * t);
        Assert.Equal(contour.Candidates(g), contour.Relevant(g, [g]));
        Assert.Equal(F(5) * F(s) * F(t), contour.Upper(g));
        ExactPoint zero = G(0, 0);
        Assert.Equal(contour.Candidates(zero), contour.Relevant(zero, [zero]));
    }
}
