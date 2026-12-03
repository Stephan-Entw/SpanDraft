using System.Globalization;
using System.Text.Json;
using SpanDraft.Import;
using Xunit;

namespace SpanDraft.Tests;

// Placement against the unchanged DEV-79 oracles, which were authored from explicit analytic formulas.
public sealed class CadPlacementOracleTests
{
    private static readonly double[] Fractions = [0, 0.25, 0.5, 0.75, 1];

    [Theory]
    [InlineData("01-transform.dxf")]
    [InlineData("02-inch-R2000.dxf")]
    [InlineData("06-transform-binary.dxf")]
    [InlineData("07-oda-transform-2018.dwg")]
    [InlineData("08-oda-inch-2000.dwg")]
    [InlineData("09-oda-R14.dwg")]
    public void PlacedCurvesMatchTheAnalyticOracle(string file)
    {
        var (document, result) = Place(file);
        using var oracle = Json("oracle.json");
        var cases = oracle.RootElement.GetProperty(file).GetProperty("geometry").EnumerateArray()
            .Where(c => c.GetProperty("kind").GetString() != "SPLINE")
            .GroupBy(c => c.GetProperty("layer").GetString()!).ToArray();
        var layers = document.Entities.ToDictionary(e => e.Id, e => e.LayerName);

        Assert.NotEmpty(cases);
        foreach (var layer in cases)
        {
            // Block content belongs to the layer of its model-space reference.
            var curves = result.Curves.Where(c =>
                layers[c.Id.Path.Length > 0 ? c.Id.Path[0].Insert : c.Id.Entity] == layer.Key).ToArray();
            Assert.True(layer.Count() == curves.Length, $"{layer.Key}: {layer.Count()} expected, {curves.Length} placed.");
            foreach (var (expected, curve) in layer.Zip(curves))
                AssertMatches(layer.Key, expected, curve);
        }
    }

    [Theory]
    [InlineData("01-transform.dxf")]
    [InlineData("07-oda-transform-2018.dwg")]
    public void SplinesRemainDeferredSourceGeometry(string file)
    {
        var (_, result) = Place(file);

        var splines = result.Entities.Where(e => e.Source.Geometry is RawSpline && e.Source.Role == RawEntityRole.Drawing)
            .ToArray();
        Assert.Equal(2, splines.Length);
        Assert.All(splines, s => Assert.Equal(PlacedEntityState.Deferred, s.State));
        Assert.DoesNotContain(result.Curves, c => c.Entity.Source.Geometry is RawSpline);
    }

    [Fact]
    public void EndpointGapsStayExactlyAsStored()
    {
        var (_, result) = Place("10-endpoints.dxf");
        using var oracle = Json("endpoint-oracle.json");

        Assert.Equal(CadPlacementStatus.Complete, result.Status);
        Assert.Equal(3, oracle.RootElement.GetArrayLength());
        foreach (var pair in oracle.RootElement.EnumerateArray())
        {
            var first = Endpoint(result, pair[0].GetString()!, pair[1].GetString()!);
            var second = Endpoint(result, pair[2].GetString()!, pair[3].GetString()!);
            double x = first.X - second.X, y = first.Y - second.Y, z = first.Z - second.Z;

            Assert.Equal(pair[5].GetDouble(), Math.Sqrt(x * x + y * y + z * z));
        }
    }

    private static PlacedPoint Endpoint(CadPlacementResult result, string handle, string end)
    {
        ulong value = ulong.Parse(handle, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        var curve = Assert.Single(result.Curves, c => c.Entity.Source.Origin.Handle.Value == value);
        bool start = end == "A";
        return curve switch
        {
            PlacedLine line => start ? line.Start : line.End,
            PlacedConic conic => (start ? conic.Start : conic.End)!.Value,
            _ => throw new InvalidOperationException(),
        };
    }

    private static void AssertMatches(string layer, JsonElement expected, PlacedCurve curve)
    {
        string kind = expected.GetProperty("kind").GetString()!;
        var points = expected.GetProperty("points").EnumerateArray()
            .Select(p => new PlacedPoint(p[0].GetDouble(), p[1].GetDouble(), p[2].GetDouble())).ToArray();
        double scale = Math.Max(1, points.Max(p => Math.Max(Math.Abs(p.X), Math.Max(Math.Abs(p.Y), Math.Abs(p.Z)))));
        double tolerance = 128 * (Math.BitIncrement(scale) - scale);
        PlacedPoint[] actual;
        if (kind == "LINE")
        {
            var line = Assert.IsType<PlacedLine>(curve);
            actual = [.. Fractions.Select(t => new PlacedPoint(line.Start.X + t * (line.End.X - line.Start.X),
                line.Start.Y + t * (line.End.Y - line.Start.Y), line.Start.Z + t * (line.End.Z - line.Start.Z)))];
        }
        else
        {
            var conic = Assert.IsType<PlacedConic>(curve);
            // The oracle samples follow the source parameter, which placement keeps in direction and start.
            actual = [.. Fractions.Select(t => conic.PointAt(conic.StartParameter + t * conic.Sweep))];
            Assert.Equal(expected.GetProperty("closed").GetBoolean(), conic.IsClosed);
            var circular = expected.GetProperty("circular");
            if (circular.ValueKind != JsonValueKind.Null)
                Assert.True(circular.GetBoolean() == conic.CircleRadius.HasValue, $"{layer} {kind}: circle classification.");
        }

        for (int i = 0; i < Fractions.Length; i++)
        {
            double x = actual[i].X - points[i].X, y = actual[i].Y - points[i].Y, z = actual[i].Z - points[i].Z;
            double error = Math.Sqrt(x * x + y * y + z * z);
            Assert.True(error <= tolerance, $"{layer} {kind} at {Fractions[i]}: {error:R} exceeds {tolerance:R}.");
        }
    }

    private static (RawCadDocument, CadPlacementResult) Place(string file)
    {
        string directory = Path.Combine(AppContext.BaseDirectory, "Fixtures", "CadImport");
        string path = Path.Combine(directory, file);
        if (!File.Exists(path))
            path = Path.Combine(directory, "DEV-79", file);
        var format = file.EndsWith(".dwg", StringComparison.Ordinal) ? CadFormat.Dwg : CadFormat.Dxf;
        var document = Assert.IsType<RawCadDocument>(CadReaders.CreateDefault()
            .Read(File.OpenRead(path), format, TestContext.Current.CancellationToken).Document);
        return (document, CadPlacement.Place(document, TestContext.Current.CancellationToken));
    }

    private static JsonDocument Json(string file) => JsonDocument.Parse(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "CadImport", "DEV-79", file)));
}
