using System.Collections.Immutable;
using SpanDraft.Import;
using SpanDraft.Import.Curves;
using Xunit;
using Source = SpanDraft.Tests.CadPlacementDocument;

namespace SpanDraft.Tests;

public sealed class CadSplineEvaluationTests
{
    [Theory]
    [InlineData(1, true, false)]
    [InlineData(2, false, false)]
    [InlineData(2, true, true)]
    [InlineData(3, false, false)]
    [InlineData(3, true, false)]
    public void EvaluationMatchesIndependentCoxBasis(int degree, bool clamped, bool rational)
    {
        double[] knots = (degree, clamped) switch
        {
            (1, _) => [0, 0, 1, 2, 2],
            (2, false) => [-2, -1, 0, 1, 2, 3, 4, 5],
            (2, true) => [0, 0, 0, 1, 1, 2, 2, 2],
            (3, false) => [-3, -2, -1, 0, 1, 1, 2, 3, 4, 5],
            _ => [0, 0, 0, 0, 1, 1, 2, 2, 2, 2],
        };
        RawPoint[] points = Enumerable.Range(0, knots.Length - degree - 1)
            .Select(i => new RawPoint(i, i % 2 == 0 ? i * i : -i, 5 - i)).ToArray();
        double[]? weights = rational ? [1, 2, .5, 3, 1] : null;
        var spline = SplineDefinition.Create(Raw(degree, points, knots, weights));
        double end = knots[points.Length];

        foreach (double parameter in new[] { 0, .5, Math.BitDecrement(1), 1, Math.BitIncrement(1), 1.75, end })
        {
            var actual = spline.Evaluate(parameter, AffinePlacement.Identity);
            var expected = Reference(degree, points, knots, weights, parameter);
            AssertPoint(expected, actual.Point);
        }

        Assert.Throws<ArgumentOutOfRangeException>(() => spline.Evaluate(Math.BitIncrement(end), AffinePlacement.Identity));
    }

    [Fact]
    public void EvaluationUsesTheFullComposedPlacement()
    {
        var raw = Raw(2, [new(0, 1, 0), new(1, 2, 3), new(4, 1, 2)], [0, 0, 0, 1, 1, 1]);
        var source = new Source();
        var leaf = source.Block();
        var middle = source.Block();
        source.Add(leaf, raw);
        double angle = Math.PI / 6;
        source.Add(middle, Source.Insert(leaf, rotation: angle, scale: new(1, 2, 3)));
        source.Add(source.Model, Source.Insert(middle, at: new(3, 4, 5), scale: new(2, 1, .5)));
        var entity = Assert.Single(CadPlacement.Place(source.Build(), TestContext.Current.CancellationToken).Entities, e => e.Source.Geometry is RawSpline);
        var definition = SplineDefinition.Create(raw);
        foreach (double t in new[] { 0d, .33, .71, 1 })
        {
            var p = Reference(raw.Degree, [.. raw.ControlPoints], [.. raw.Knots], null, t);
            double c = Math.Cos(angle), s = Math.Sin(angle);
            AssertPoint(new(3 + 2 * (c * p.X - 2 * s * p.Y), 4 + s * p.X + 2 * c * p.Y, 5 + 1.5 * p.Z),
                definition.Evaluate(t, entity.Placement).Point);
        }
    }

    [Fact]
    public void WeightPresenceRespectsTheRawContract()
    {
        var raw = Raw(1, [default, new(2, 4, 6)], [0, 0, 1, 1]);
        var expected = new PlacedPoint(1, 2, 3);
        Assert.Equal(expected, SplineDefinition.Create(raw).Evaluate(.5, AffinePlacement.Identity).Point);
        var defaults = raw with { Flags = RawField<int>.Stored(4), Weights = RawField<ImmutableArray<double>>.Default([1, 1]) };
        Assert.Equal(expected, SplineDefinition.Create(defaults).Evaluate(.5, AffinePlacement.Identity).Point);
        Assert.Throws<CurveRefusal>(() => SplineDefinition.Create(raw with { Flags = RawField<int>.Stored(4) }));
    }

    [Theory]
    [InlineData("degree")]
    [InlineData("count")]
    [InlineData("missing controls")]
    [InlineData("missing knots")]
    [InlineData("missing stored weights")]
    [InlineData("point")]
    [InlineData("order")]
    [InlineData("domain")]
    [InlineData("finite knot")]
    [InlineData("interior multiplicity")]
    [InlineData("weight count")]
    [InlineData("negative weight")]
    [InlineData("zero weight")]
    [InlineData("infinite weight")]
    [InlineData("nonrational weight")]
    public void InvalidDefinitionsAreRefused(string defect)
    {
        var raw = Raw(2, [default, new(1, 2, 0), new(2, 3, 0), new(3, 1, 0)], [0, 0, 0, 1, 2, 2, 2]);
        raw = defect switch
        {
            "degree" => raw with { Degree = 12 },
            "count" => raw with { Knots = [0, 0, 0, 1, 2, 2] },
            "missing controls" => raw with { ControlPoints = default },
            "missing knots" => raw with { Knots = default },
            "missing stored weights" => Weighted(default),
            "point" => raw with { ControlPoints = raw.ControlPoints.SetItem(0, new(double.NaN, 0, 0)) },
            "order" => raw with { Knots = [0, 0, 0, 2, 1, 2, 2] },
            "domain" => raw with { Knots = [0, 0, 0, 0, 0, 2, 2] },
            "finite knot" => raw with { Knots = raw.Knots.SetItem(3, double.NaN) },
            "interior multiplicity" => raw with
            {
                ControlPoints = [.. raw.ControlPoints, new(4, 0, 0), new(5, 0, 0)],
                Knots = [0, 0, 0, 1, 1, 1, 2, 2, 2],
            },
            "weight count" => Weighted([1, 1]),
            "negative weight" => Weighted([1, -1, 1, 1]),
            "zero weight" => Weighted([1, 0, 1, 1]),
            "infinite weight" => Weighted([1, double.PositiveInfinity, 1, 1]),
            _ => Weighted([1, 2, 1, 1]) with { Flags = RawField<int>.Stored(0) },
        };
        Assert.Throws<CurveRefusal>(() => SplineDefinition.Create(raw));

        RawSpline Weighted(ImmutableArray<double> weights) =>
            raw with { Flags = RawField<int>.Stored(4), Weights = RawField<ImmutableArray<double>>.Stored(weights) };
    }

    internal static RawSpline Raw(int degree, RawPoint[] points, double[] knots, double[]? weights = null, int flags = 0) =>
        new(degree, RawField<int>.Stored(flags | (weights is null ? 0 : 4)), default, default, default,
            [.. points], [], [.. knots], weights is null ? default :
                RawField<ImmutableArray<double>>.Stored([.. weights]),
            default, default, default, default, default);

    internal static PlacedPoint Reference(int degree, RawPoint[] points, double[] knots, double[]? weights, double t)
    {
        double x = 0, y = 0, z = 0, sum = 0;
        for (int i = 0; i < points.Length; i++)
        {
            double b = Basis(i, degree) * (weights?[i] ?? 1);
            sum += b;
            x += b * points[i].X;
            y += b * points[i].Y;
            z += b * points[i].Z;
        }

        return new(x / sum, y / sum, z / sum);

        double Basis(int i, int p)
        {
            if (p == 0)
                return (t == knots[points.Length] ? knots[i] < t && t <= knots[i + 1] : knots[i] <= t && t < knots[i + 1]) ? 1 : 0;
            double left = knots[i + p] - knots[i], right = knots[i + p + 1] - knots[i + 1];
            return (left == 0 ? 0 : (t - knots[i]) / left * Basis(i, p - 1)) +
                (right == 0 ? 0 : (knots[i + p + 1] - t) / right * Basis(i + 1, p - 1));
        }
    }

    internal static void AssertPoint(PlacedPoint expected, PlacedPoint actual)
    {
        Assert.Equal(expected.X, actual.X, 12);
        Assert.Equal(expected.Y, actual.Y, 12);
        Assert.Equal(expected.Z, actual.Z, 12);
    }
}
