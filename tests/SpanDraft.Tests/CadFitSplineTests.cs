using SpanDraft.Import;
using SpanDraft.Import.Curves;
using Xunit;
using Source = SpanDraft.Tests.CadPlacementDocument;

namespace SpanDraft.Tests;

public sealed class CadFitSplineTests
{
    private static readonly RawPoint[] ReferencePoints = [new(0, 0, 1), new(2, 0, 2), new(4, 3, 1), new(9, 4, 0), new(10, 9, 2)];

    [Fact]
    public void Dev79DwgTangentsAndFullCubicPiecesMatchTheAnalyticalReference()
    {
        var entity = ReadFit("07-oda-transform-2018.dwg", CadFormat.Dwg);
        var fit = FitSpline.Reconstruct(entity, TestContext.Current.CancellationToken);

        // Equal chord lengths h. The central derivative in each local parameter is 3 - h/2 in X and zero in Y.
        double h = 2 * Math.Sqrt(2), center = 3 - h / 2;
        Assert.Equal(2, fit.SpanCount);
        AssertControls(fit, 0, [new(10, 0, 0), new(10 + h / 3, 0, 0), new(12 - center / 3, 2, 0), new(12, 2, 0)]);
        AssertControls(fit, 1, [new(12, 2, 0), new(12 + center / 3, 2, 0), new(14 - h / 3, 0, 0), new(14, 0, 0)]);
    }

    [Fact]
    public void NaturalBoundaryConditionsDetermineTheFullSymmetricCubicPieces()
    {
        RawPoint[] points = [new(10, 0, 0), new(12, 2, 0), new(14, 0, 0)];
        var fit = FitSpline.Reconstruct(Place(Raw(points)), TestContext.Current.CancellationToken);

        // X is linear. The left cubic is y(u) = 3u - u^3; the right cubic is its mirror.
        AssertControls(fit, 0, [new(10, 0, 0), new(10 + 2.0 / 3, 1, 0), new(12 - 2.0 / 3, 2, 0), new(12, 2, 0)]);
        AssertControls(fit, 1, [new(12, 2, 0), new(12 + 2.0 / 3, 2, 0), new(14 - 2.0 / 3, 1, 0), new(14, 0, 0)]);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void ReconstructingInSourceSpaceMatchesAllIndependentCubicControls(bool clamped, bool anisotropic)
    {
        var raw = Raw(ReferencePoints);
        if (clamped)
            raw = raw with { StartTangent = RawField<RawVector>.Stored(new(3, 1, 1)), EndTangent = RawField<RawVector>.Stored(new(2, 4, .5)) };
        var fit = FitSpline.Reconstruct(Place(raw, anisotropic), TestContext.Current.CancellationToken);
        var expected = clamped ? Clamped : Natural;
        Assert.Equal(ReferencePoints.Length - 1, fit.SpanCount);
        for (int i = 0; i < fit.SpanCount; i++)
            AssertControls(fit, i, [Map(ReferencePoints[i]), Map(expected[i * 2]), Map(expected[i * 2 + 1]), Map(ReferencePoints[i + 1])]);

        PlacedPoint Map(RawPoint p)
        {
            if (!anisotropic)
                return new(p.X, p.Y, p.Z);
            double c = Math.Cos(Math.PI / 6), s = Math.Sin(Math.PI / 6);
            return new(1 + 4 * (c * p.X - s * p.Y), 2 + s * p.X + c * p.Y, 3 + .5 * p.Z);
        }
    }

    [Fact]
    public void DxfWithoutTheFitParameterizationIsRefusedAndDwgRemainsUnqualified()
    {
        var token = TestContext.Current.CancellationToken;
        foreach (var (file, format, issue) in new[]
        {
            ("01-transform.dxf", CadFormat.Dxf, CadCurveIssue.UnsupportedFitOnly),
            ("07-oda-transform-2018.dwg", CadFormat.Dwg, CadCurveIssue.FitOnlyUnqualified),
        })
        {
            var placed = Read(file, format);
            var fit = Assert.Single(placed.Entities, e => e.Source.LayerName == "FIT_ONLY");
            var result = CadCurveDerivation.Derive(placed, .02, token);
            Assert.Equal(CadCurveDerivationStatus.Partial, result.Status);
            Assert.Equal(issue, Assert.Single(result.Diagnostics, d => d.Subject == fit.Id).Issue);
            Assert.DoesNotContain(result.Approximations, c => c.Id == fit.Id);
            Assert.Contains(result.Approximations, a => a.Entity.Source.LayerName == "RATIONAL");
        }
    }

    [Theory]
    [InlineData("one tangent")]
    [InlineData("zero tangents")]
    [InlineData("unknown tangent")]
    [InlineData("closed")]
    [InlineData("periodic")]
    [InlineData("noncubic")]
    [InlineData("centripetal")]
    [InlineData("uniform")]
    [InlineData("custom")]
    [InlineData("missing mode")]
    [InlineData("duplicates")]
    public void UnprovedFitOnlyDefinitionsAreExplicitlyRefused(string variant)
    {
        var raw = Raw(ReferencePoints);
        raw = variant switch
        {
            "one tangent" => raw with { StartTangent = RawField<RawVector>.Stored(new(1, 0, 0)) },
            "zero tangents" => raw with { StartTangent = RawField<RawVector>.Stored(default), EndTangent = RawField<RawVector>.Stored(default) },
            "unknown tangent" => raw with { StartTangent = RawField<RawVector>.Read(new(1, 0, 0)) },
            "closed" => raw with { Flags = RawField<int>.Stored(1) },
            "periodic" => raw with { Flags = RawField<int>.Stored(3) },
            "noncubic" => raw with { Degree = 2 },
            "centripetal" => raw with { KnotParameterization = RawField<int>.Stored(1) },
            "uniform" => raw with { KnotParameterization = RawField<int>.Stored(2) },
            "custom" => raw with { KnotParameterization = RawField<int>.Stored(15) },
            "missing mode" => raw with { KnotParameterization = default },
            _ => raw with { FitPoints = raw.FitPoints.SetItem(1, raw.FitPoints[0]) },
        };

        var refusal = Assert.Throws<CurveRefusal>(() => FitSpline.Reconstruct(Place(raw), TestContext.Current.CancellationToken));
        Assert.Equal(variant == "duplicates" ? CadCurveIssue.InvalidSpline : CadCurveIssue.UnsupportedFitOnly, refusal.Issue);
    }

    private static RawSpline Raw(RawPoint[] points) => CadSplineEvaluationTests.Raw(3, [], []) with
    {
        FitPoints = [.. points],
        KnotParameterization = RawField<int>.Stored(0),
        AdditionalFlags = RawField<int>.Stored(9),
        FitTolerance = RawField<double>.Stored(0),
    };

    private static PlacedEntity Place(RawSpline raw, bool anisotropic = false)
    {
        var source = new Source();
        if (anisotropic)
        {
            var leaf = source.Block();
            var middle = source.Block();
            source.Add(leaf, raw);
            source.Add(middle, Source.Insert(leaf, rotation: Math.PI / 6));
            source.Add(source.Model, Source.Insert(middle, at: new(1, 2, 3), scale: new(4, 1, .5)));
        }
        else
            source.Add(source.Model, raw);

        return Assert.Single(CadPlacement.Place(source.Build(), TestContext.Current.CancellationToken).Entities,
            e => e.Source.Geometry is RawSpline);
    }

    private static PlacedEntity ReadFit(string file, CadFormat format) =>
        Assert.Single(Read(file, format).Entities, e => e.Source.LayerName == "FIT_ONLY");

    private static CadPlacementResult Read(string file, CadFormat format)
    {
        string directory = Path.Combine(AppContext.BaseDirectory, "Fixtures", "CadImport");
        string path = Path.Combine(format == CadFormat.Dwg ? directory : Path.Combine(directory, "DEV-79"), file);
        var token = TestContext.Current.CancellationToken;
        var read = CadReaders.CreateDefault().Read(File.OpenRead(path), format, token);
        return CadPlacement.Place(Assert.IsType<RawCadDocument>(read.Document), token);
    }

    private static void AssertControls(FitSpline fit, int span, PlacedPoint[] expected)
    {
        var actual = fit.PlacedBezier(span);
        Assert.Equal(4, actual.Length);
        for (int i = 0; i < actual.Length; i++)
            CadSplineEvaluationTests.AssertPoint(expected[i], actual[i].Point);
    }

    // ezdxf 1.4.3 fit_points_to_cad_cv with the inputs above. Recover the two interior Bézier controls
    // of each span by solving the cubic Bernstein equations at local 1/3 and 2/3 using ezdxf's evaluations.
    // The span endpoints are the given fit points. All four controls then determine the complete cubic.
    private static readonly RawPoint[] Natural =
    [
        new(.7415068587268645, -.1467610202929708, 1.4384319457961752),
        new(1.483013717453729, -.2935220405859418, 1.8768638915923528),
        new(2.8650835137458333, .4911563165299404, 2.20604611945529),
        new(3.1015094141860007, 2.2151052035208347, 1.529263894222702),
        new(5.247760965704519, 4.090007068180947, .2649952729670959),
        new(7.7723609674871454, 3.368981247517846, -.18550981568959285),
        new(10.294045162422046, 4.665152168040548, .1955445152990508),
        new(10.147022581211024, 6.832576084020273, 1.097772257649525),
    ];

    private static readonly RawPoint[] Clamped =
    [
        new(.6741998624632421, .22473328748774746, 1.2247332874877475),
        new(1.4648455043643813, -.17254492113987283, 1.8028560993028988),
        new(2.8954847490366524, .28872287659841195, 2.329884842376536),
        new(3.0755942885298446, 2.1729505165458045, 1.5930287336225257),
        new(5.283750082035429, 4.148548552932603, .17644311800440507),
        new(8.002928495740708, 3.258253518342618, -.36973239766618693),
        new(10.051005647836543, 4.7818694428178805, .3897321671267587),
        new(9.188559174066414, 7.377118348132841, 1.797139793516604),
    ];
}
