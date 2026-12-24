using SpanDraft.Import;
using Xunit;
using Source = SpanDraft.Tests.CadPlacementDocument;

namespace SpanDraft.Tests;

public sealed partial class CadCurveDerivationTests
{
    private static readonly RawVector Up = new(0, 0, 1);

    [Fact]
    public void LinesAndCircularArcsBulgesAndCirclesRemainTheSameAnalyticObjects()
    {
        var source = new Source();
        var part = source.Block();
        source.Add(part, new RawLine(default, new(3, 0, 0), Up, 2));
        source.Add(part, new RawArc(default, 4, new(0), new(Math.PI / 2), Up, 1));
        source.Add(part, new RawCircle(default, 2, Up, 0));
        source.Add(part, Bulge());
        source.Add(source.Model, Source.Insert(part, scale: new(2, 2, 3)));

        var placed = Place(source);
        var derived = CadCurveDerivation.Derive(placed, double.Epsilon, TestContext.Current.CancellationToken);

        Assert.Equal(CadCurveDerivationStatus.Complete, derived.Status);
        Assert.Empty(derived.Approximations);
        Assert.Equal(4, derived.ExactCurves.Length);
        Assert.All(placed.Curves.Zip(derived.ExactCurves), pair => Assert.Same(pair.First, pair.Second));
        Assert.Equal(2, Assert.IsType<RawLine>(derived.ExactCurves[0].Entity.Source.Geometry).Thickness);
        Assert.Equal(0, derived.ExactCurves[^1].Id.SourceSegment);
    }

    private static RawPolyline Bulge(double bulge = 1) =>
        new(RawPolylineKind.Lightweight, RawFrame.Object, 0, RawField<double>.Stored(0),
            RawField<RawVector>.Stored(Up), RawField<double>.Stored(1), default, default, default, default,
            [Vertex(default, bulge), Vertex(new(2, 0, 0), 0)], [], null);

    private static RawVertex Vertex(RawPoint point, double bulge) =>
        new(point, null, 0, default, RawField<double>.Stored(bulge), default, default, default);

    private static CadPlacementResult Place(Source source) => CadPlacement.Place(source.Build(), TestContext.Current.CancellationToken);
}
