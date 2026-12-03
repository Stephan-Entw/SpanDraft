using System.Text.Json;
using SpanDraft.Import;
using SpanDraft.Import.Curves;
using Xunit;
using Source = SpanDraft.Tests.CadPlacementDocument;

namespace SpanDraft.Tests;

public sealed partial class CadCurveDerivationTests
{
    [Fact]
    public void MidpointAcceptanceMissesTheLargeExcursionOfAnOpenEllipse()
    {
        const double tolerance = 3;
        double start = -Math.PI / 2 + .1, end = 3 * Math.PI / 2 - .1;
        var source = new Source();
        source.Add(source.Model, new RawEllipse(default, new(100, 0, 0), .01, start, end, Up, default));
        var placed = Place(source);
        var conic = Assert.IsType<PlacedConic>(Assert.Single(placed.Curves));

        PlacedPoint Point(double t) => new(100 * Math.Cos(start + (end - start) * t), Math.Sin(start + (end - start) * t), 0);
        Assert.True(Distance(Point(.5), conic.Start!.Value, conic.End!.Value) < tolerance);
        Assert.True(Distance(Point(.25), conic.Start.Value, conic.End.Value) > 20 * tolerance);

        var derived = Approximate(placed, tolerance);
        Assert.Equal(conic.Start, derived.SourceStart);
        Assert.Equal(conic.End, derived.SourceEnd);
        Assert.True(derived.Segments.Length > 1);
        CheckBounds(derived, tolerance, Point);
    }

    [Fact]
    public void AConicWrappingPastTheAngleRangeKeepsItsSourceInterval()
    {
        const double limit = 1 << 20;
        double start = limit - 1, end = limit - 5;
        var source = new Source();
        source.Add(source.Model, new RawEllipse(default, new(5, 0, 0), .4, start, end, Up, default));
        var placed = Place(source);
        var conic = Assert.IsType<PlacedConic>(Assert.Single(placed.Curves));
        Assert.True(conic.Shape.SweepBounds.Error > 0);
        var derived = Approximate(placed, .01);

        Assert.Equal(conic.Start, derived.SourceStart);
        Assert.Equal(conic.End, derived.SourceEnd);
        CheckBounds(derived, .01, t =>
        {
            double angle = start + (Math.Tau - 4) * t;
            return new(5 * Math.Cos(angle), 2 * Math.Sin(angle), 0);
        });
    }

    [Theory]
    [InlineData(1e-150)]
    [InlineData(1)]
    [InlineData(1e150)]
    public void ClosedConicBoundsAndSegmentCountsAreMonotoneAtDifferentScales(double scale)
    {
        var source = new Source();
        source.Add(source.Model, new RawEllipse(new(0, 0, scale), new(10 * scale, 0, 0), .02, 0, Math.Tau, Up, default));
        var placed = Place(source);
        int previousCount = 0;
        double previousBound = double.PositiveInfinity;
        foreach (double tolerance in new[] { scale, scale / 8, scale / 64 })
        {
            var derived = Approximate(placed, tolerance);
            Assert.True(derived.IsClosed);
            Assert.Null(derived.SourceStart);
            Assert.Null(derived.SourceEnd);
            Assert.Equal(derived.Nodes[0], derived.Nodes[^1]);
            Assert.True(derived.Segments.Length >= previousCount);
            Assert.True(derived.MaxDeviation <= previousBound);
            var repeat = Approximate(placed, tolerance);
            Assert.Equal(derived.Nodes.AsEnumerable(), repeat.Nodes.AsEnumerable());
            Assert.Equal(derived.Segments.AsEnumerable(), repeat.Segments.AsEnumerable());
            CheckBounds(derived, tolerance, t =>
                new(10 * scale * Math.Cos(t * Math.Tau), .2 * scale * Math.Sin(t * Math.Tau), scale), scale);
            (previousCount, previousBound) = (derived.Segments.Length, derived.MaxDeviation);
        }
    }

    [Fact]
    public void AnisotropyAndShearPreserveIdentityAndTheDirectedBulgeEndpoints()
    {
        var source = new Source();
        var leaf = source.Block();
        var middle = source.Block();
        double angle = Math.PI / 6;
        source.Add(leaf, new RawCircle(default, 1, Up, 0));
        source.Add(leaf, Bulge(-1));
        source.Add(middle, Source.Insert(leaf, rotation: angle));
        source.Add(source.Model, Source.Insert(middle, at: new(4, 5, 6), scale: new(3, 1, 2)));
        var placed = Place(source);
        var derived = CadCurveDerivation.Derive(placed, .01, TestContext.Current.CancellationToken);

        Assert.Equal(CadCurveDerivationStatus.Complete, derived.Status);
        Assert.Empty(derived.ExactCurves);
        Assert.Equal(2, derived.Approximations.Length);
        var circle = derived.Approximations[0];
        var bulge = derived.Approximations[1];
        Assert.Equal(placed.Curves.Select(c => c.Id), derived.Approximations.Select(a => a.Id));
        Assert.Same(placed.Curves[1].Entity, bulge.Entity);
        Assert.Equal(source.Model, bulge.Entity.Space);
        Assert.Equal(0, bulge.Id.SourceSegment);
        Assert.Equal(2, bulge.Id.Path.Length);
        Assert.Equal(1, Assert.IsType<RawPolyline>(bulge.Entity.Source.Geometry).Thickness.Value);
        Assert.Equal(Assert.IsType<PlacedConic>(placed.Curves[1]).Start, bulge.SourceStart);
        Assert.Equal(Assert.IsType<PlacedConic>(placed.Curves[1]).End, bulge.SourceEnd);
        CheckBounds(circle, .01, t => Transform(Math.Cos(Math.Tau * t), Math.Sin(Math.Tau * t)));
        CheckBounds(bulge, .01, t => Transform(1 - Math.Cos(Math.PI * t), Math.Sin(Math.PI * t)));

        PlacedPoint Transform(double x, double y) => new(4 + 3 * (Math.Cos(angle) * x - Math.Sin(angle) * y),
            5 + Math.Sin(angle) * x + Math.Cos(angle) * y, 6);
    }

    [Theory]
    [InlineData(false, 1e-150)]
    [InlineData(false, 1)]
    [InlineData(true, 1)]
    [InlineData(true, 1e150)]
    public void SplineBoundsWorkAcrossRepeatedKnotsAndScales(bool rational, double scale)
    {
        var source = new Source();
        RawPoint[] points = [new(0, 0, 0), new(scale, 3 * scale, 0), new(2 * scale, 0, scale),
            new(3 * scale, 2 * scale, 0), new(4 * scale, 0, 0)];
        double[] knots = [0, 0, 0, 1, 1, 2, 2, 2];
        double[]? weights = rational ? [1, 3, 2, .5, 1] : null;
        source.Add(source.Model, CadSplineEvaluationTests.Raw(2, points, knots, weights));
        var placed = Place(source);
        double previousBound = double.PositiveInfinity;
        int previousCount = 0;

        foreach (double tolerance in new[] { .5 * scale, .1 * scale, .01 * scale })
        {
            var derived = Approximate(placed, tolerance);
            Assert.Equal(new PlacedPoint(0, 0, 0), derived.SourceStart);
            Assert.Equal(new PlacedPoint(4 * scale, 0, 0), derived.SourceEnd);
            Assert.Contains(derived.Segments, s => s.EndParameter == 1);
            Assert.True(derived.Segments.Length >= previousCount);
            Assert.True(derived.MaxDeviation <= previousBound);
            CheckBounds(derived, tolerance, t => CadSplineEvaluationTests.Reference(2, points, knots, weights, t),
                scale, domainEnd: 2);
            (previousCount, previousBound) = (derived.Segments.Length, derived.MaxDeviation);
        }
    }

    [Fact]
    public void TheSplineProofUsesTheFiniteChordEvenForCollinearControls()
    {
        var source = new Source();
        source.Add(source.Model, CadSplineEvaluationTests.Raw(2, [default, new(4, 0, 0), new(1, 0, 0)],
            [0, 0, 0, 1, 1, 1]));
        var derived = Approximate(Place(source), .125);

        Assert.True(derived.Segments.Length > 1);
        const double turn = 4.0 / 7, maximum = 16.0 / 7;
        int i = Enumerable.Range(0, derived.Segments.Length).First(i => derived.Segments[i].EndParameter >= turn);
        double overshoot = maximum - Math.Max(derived.Nodes[i].X, derived.Nodes[i + 1].X);
        Assert.True(overshoot > 0);
        Assert.InRange(overshoot, 0, derived.Segments[i].MaxDeviation);
        Assert.InRange(derived.MaxDeviation, double.Epsilon, .125);
    }

    [Fact]
    public void AnExactFullTurnArcHasNoSourceEndpoints()
    {
        var source = new Source();
        source.Add(source.Model, new RawArc(default, 1, new(0), new(Math.Tau), Up, 0));
        var result = CadCurveDerivation.Derive(Place(source), .001, TestContext.Current.CancellationToken);

        var circle = Assert.IsType<PlacedConic>(Assert.Single(result.ExactCurves));
        Assert.True(circle.IsClosed);
        Assert.Null(circle.Start);
        Assert.Null(circle.End);
    }

    [Fact]
    public void InvalidControlDataKeepsAnIndependentExactCurve()
    {
        var source = new Source();
        source.Add(source.Model, new RawLine(default, new(1, 0, 0), Up, 0));
        source.Add(source.Model, CadSplineEvaluationTests.Raw(1, [default, new(2, 0, 0)], [0, 0, 1, 1], [1, 0]));
        var placed = Place(source);
        var result = CadCurveDerivation.Derive(placed, .01, TestContext.Current.CancellationToken);

        Assert.Equal(CadCurveDerivationStatus.Partial, result.Status);
        Assert.Single(result.ExactCurves);
        Assert.Empty(result.Approximations);
        var diagnostic = Assert.Single(result.Diagnostics);
        Assert.Equal(CadCurveIssue.UnsupportedSpline, diagnostic.Issue);
        Assert.Equal(placed.Entities[1].Id, diagnostic.Subject);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ClosedSplineHasOneInternalSeam(bool periodic)
    {
        var source = new Source();
        RawPoint[] points = periodic
            ? [default, new(2, 0, 0), new(1, 3, 0), default, new(2, 0, 0)]
            : [default, new(2, 0, 0), new(1, 3, 0), default];
        double[] knots = periodic ? [0, 1, 2, 3, 4, 5, 6, 7] : [0, 0, 0, 1, 2, 2, 2];
        source.Add(source.Model, CadSplineEvaluationTests.Raw(2, points, knots, flags: periodic ? 3 : 1));
        var derived = Approximate(Place(source), .01);

        Assert.True(derived.IsClosed);
        Assert.Null(derived.SourceStart);
        Assert.Null(derived.SourceEnd);
        Assert.Equal(derived.Nodes[0], derived.Nodes[^1]);
        Assert.Null(derived.Id.SourceSegment);
        double start = knots[2];
        double end = knots[points.Length];
        CheckBounds(derived, .01, t => CadSplineEvaluationTests.Reference(2, points, knots, null, t),
            domainStart: start, domainEnd: end);
    }

    [Fact]
    public void ADeclaredSplineGapIsNotRepaired()
    {
        var source = new Source();
        source.Add(source.Model, CadSplineEvaluationTests.Raw(1, [default, new(.0001, 0, 0)], [0, 0, 1, 1], flags: 1));
        var result = CadCurveDerivation.Derive(Place(source), 1, TestContext.Current.CancellationToken);

        Assert.Equal(CadCurveDerivationStatus.Partial, result.Status);
        Assert.Equal(CadCurveIssue.InvalidSpline, Assert.Single(result.Diagnostics).Issue);
        Assert.Empty(result.Approximations);
    }

    [Fact]
    public void AdjacentParametersFailAtomicallyForThatCurve()
    {
        var source = new Source();
        source.Add(source.Model, new RawLine(default, new(1, 0, 0), Up, 0));
        double end = Math.BitIncrement(1);
        source.Add(source.Model, CadSplineEvaluationTests.Raw(2, [default, new(1, 3, 0), new(2, 0, 0)],
            [1, 1, 1, end, end, end]));
        var placed = Place(source);
        var result = CadCurveDerivation.Derive(placed, .1, TestContext.Current.CancellationToken);

        Assert.Equal(CadCurveDerivationStatus.Partial, result.Status);
        Assert.Single(result.ExactCurves);
        Assert.Empty(result.Approximations);
        var diagnostic = Assert.Single(result.Diagnostics);
        Assert.Equal(CadCurveIssue.InsufficientPrecision, diagnostic.Issue);
        Assert.Equal(placed.Entities[1].Id, diagnostic.Subject);
    }

    [Fact]
    public void GlobalExhaustionAndMidRunCancellationDiscardCompletedGeometry()
    {
        var source = new Source();
        source.Add(source.Model, new RawLine(default, new(1, 0, 0), Up, 0));
        source.Add(source.Model, new RawEllipse(default, new(4, 0, 0), .5, 0, Math.PI, Up, default));
        var placed = Place(source);

        var failed = CadCurveDerivation.Derive(placed, .0001, new CurveDerivationLimits(600), TestContext.Current.CancellationToken);
        Assert.Equal(CadCurveDerivationStatus.Failed, failed.Status);
        Assert.Equal(CadCurveIssue.ResourceLimit, Assert.Single(failed.Diagnostics).Issue);
        Assert.Empty(failed.ExactCurves);
        Assert.Empty(failed.Approximations);

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        int checkpoints = 0;
        var cancelled = CadCurveDerivation.Derive(placed, .0001,
            CurveDerivationLimits.Default with { Checkpoint = () => { if (++checkpoints == 12) cts.Cancel(); } }, cts.Token);
        Assert.Equal(CadCurveDerivationStatus.Cancelled, cancelled.Status);
        Assert.Equal(CadCurveIssue.Cancelled, Assert.Single(cancelled.Diagnostics).Issue);
        Assert.Empty(cancelled.ExactCurves);
        Assert.Empty(cancelled.Approximations);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void InvalidToleranceIsRejected(double tolerance)
    {
        var placed = Place(new Source());
        Assert.Throws<ArgumentOutOfRangeException>(() => CadCurveDerivation.Derive(placed, tolerance, TestContext.Current.CancellationToken));
    }

    [Fact]
    public void Dev79RationalQuarterCircleDerivesThroughTheReaderAndPlacement()
    {
        const string fixture = "01-transform.dxf";
        string directory = Path.Combine(AppContext.BaseDirectory, "Fixtures", "CadImport", "DEV-79");
        var token = TestContext.Current.CancellationToken;
        var read = CadReaders.CreateDefault().Read(File.OpenRead(Path.Combine(directory, fixture)), CadFormat.Dxf, token);
        var placed = CadPlacement.Place(Assert.IsType<RawCadDocument>(read.Document), token);
        var result = CadCurveDerivation.Derive(placed, .002, token);
        var derived = Assert.Single(result.Approximations, a => a.Entity.Source.LayerName == "RATIONAL");
        CheckBounds(derived, .002, Point);

        using var oracle = JsonDocument.Parse(File.ReadAllText(Path.Combine(directory, "oracle.json")));
        var reference = Assert.Single(oracle.RootElement.GetProperty(fixture).GetProperty("geometry").EnumerateArray(),
            c => c.GetProperty("layer").GetString() == "RATIONAL");
        double[] parameters = [0, .25, .5, .75, 1];
        foreach (var (point, parameter) in reference.GetProperty("points").EnumerateArray().Zip(parameters))
        {
            var expected = new PlacedPoint(point[0].GetDouble(), point[1].GetDouble(), point[2].GetDouble());
            var i = Enumerable.Range(0, derived.Segments.Length).First(i => derived.Segments[i].EndParameter >= parameter);
            Assert.True(Distance(expected, derived.Nodes[i], derived.Nodes[i + 1]) <= derived.Segments[i].MaxDeviation);
        }

        static PlacedPoint Point(double t)
        {
            double a = (1 - t) * (1 - t), b = Math.Sqrt(2) * (1 - t) * t, c = t * t;
            return new(2 * (a + b) / (a + b + c), 2 * (b + c) / (a + b + c), 0);
        }
    }

    private static CadCurveApproximation Approximate(CadPlacementResult placed, double tolerance)
    {
        var result = CadCurveDerivation.Derive(placed, tolerance, TestContext.Current.CancellationToken);
        Assert.True(result.Status == CadCurveDerivationStatus.Complete, string.Join("; ", result.Diagnostics));
        return Assert.Single(result.Approximations);
    }

    private static void CheckBounds(CadCurveApproximation curve, double tolerance, Func<double, PlacedPoint> independent,
        double scale = 1, double domainStart = 0, double domainEnd = 1)
    {
        Assert.Equal(curve.Nodes.Length - 1, curve.Segments.Length);
        Assert.Equal(curve.Segments.Max(s => s.MaxDeviation), curve.MaxDeviation);
        Assert.InRange(curve.MaxDeviation, double.Epsilon, tolerance);
        double previous = domainStart;
        for (int i = 0; i < curve.Segments.Length; i++)
        {
            var s = curve.Segments[i];
            Assert.Equal(previous, s.StartParameter);
            Assert.True(s.EndParameter > s.StartParameter);
            Assert.InRange(s.MaxDeviation, 0, tolerance);
            Assert.NotEqual(curve.Nodes[i], curve.Nodes[i + 1]);
            foreach (double f in new[] { .17, .37, .5, .73 })
            {
                double t = s.StartParameter + f * (s.EndParameter - s.StartParameter);
                double error = Distance(independent(t), curve.Nodes[i], curve.Nodes[i + 1], scale);
                Assert.True(error <= s.MaxDeviation / scale,
                    $"Segment {i} at {t:R}: scaled deviation {error:R} exceeds {s.MaxDeviation / scale:R}.");
            }

            previous = s.EndParameter;
        }

        Assert.Equal(domainEnd, previous);
    }

    private static double Distance(PlacedPoint p, PlacedPoint a, PlacedPoint b, double scale = 1)
    {
        double x = p.X / scale - a.X / scale, y = p.Y / scale - a.Y / scale, z = p.Z / scale - a.Z / scale;
        double dx = b.X / scale - a.X / scale, dy = b.Y / scale - a.Y / scale, dz = b.Z / scale - a.Z / scale;
        double squared = dx * dx + dy * dy + dz * dz;
        double t = squared == 0 ? 0 : Math.Clamp((x * dx + y * dy + z * dz) / squared, 0, 1);
        x -= t * dx;
        y -= t * dy;
        z -= t * dz;
        return Math.Sqrt(x * x + y * y + z * z);
    }
}
