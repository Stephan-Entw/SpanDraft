using SpanDraft.Import;
using Xunit;

namespace SpanDraft.Tests;

public sealed class CadImportDwgTests
{
    [Theory]
    [InlineData("08-oda-inch-2000.dwg", "AC1015", true)]
    [InlineData("09-oda-R14.dwg", "AC1014", false)]
    public void ReadsIndependentlyGeneratedHistoricalDwg(string fixture, string version, bool storesUnits)
    {
        var result = Read(fixture);
        var document = RequireDocument(result);
        Assert.Equal(CadEncoding.Dwg, document.Encoding);
        Assert.Equal(RawField<string>.Stored(version), document.Version);
        Assert.Equal(storesUnits ? RawField<int>.Stored(1) : default, document.Header.InsertionUnits);
        var model = Assert.Single(document.Blocks.Where(b => b.Kind == RawBlockKind.ModelSpace));
        Assert.Contains(document.Layouts, layout => layout.Block == model.Id);
        var instance = Assert.Single(document.Entities.Where(e => e.LayerName == "T_OLD" && e.Geometry is RawInsert));
        Assert.Equal(model.Id, instance.Block);
        var insert = Assert.IsType<RawInsert>(instance.Geometry);
        Assert.Equal(RawReferenceStatus.Resolved, insert.Reference.Status);
        Assert.Equal(new RawPoint(16, 24, 0), insert.InsertionPoint);
        Assert.Equal(new RawVector(-2, 2, 1), insert.Scale);
        Assert.Equal(new RawAngle(Math.PI / 2), insert.Rotation);

        var block = Assert.Single(document.Blocks.Where(b => b.Id == insert.Reference.Target));
        Assert.Equal("BASE", block.Name);
        Assert.Equal(new RawPoint(1, 2, 0), block.BasePoint.Value);
        Assert.Collection(block.Entities.Select(id => document.Entities.Single(e => e.Id == id && e.Block == block.Id)),
            entity =>
            {
                var line = Assert.IsType<RawLine>(entity.Geometry);
                Assert.Equal(new RawPoint(1, 2, 0), line.Start);
                Assert.Equal(new RawPoint(4, 6, 0), line.End);
                Assert.Equal(RawPresence.ReaderValue, entity.Origin.Handle.Presence);
            },
            entity =>
            {
                var arc = Assert.IsType<RawArc>(entity.Geometry);
                Assert.Equal(new RawPoint(2, 2, 0), arc.Center);
                Assert.Equal(2, arc.Radius);
                Assert.Equal(new RawAngle(Math.PI / 2), arc.End);
            },
            entity =>
            {
                var circle = Assert.IsType<RawCircle>(entity.Geometry);
                Assert.Equal(new RawPoint(4, 4, 0), circle.Center);
                Assert.Equal(2, circle.Radius);
            });

        var dimensionEntity = Assert.Single(document.Entities.Where(e => e.LayerName == "DWG_DIM" && e.Geometry is RawDimension));
        var dimension = Assert.IsType<RawDimension>(dimensionEntity.Geometry);
        Assert.Equal(new[] { new RawPoint(1, 1, 0), new RawPoint(4, 5, 0) },
            dimension.ReferencePoints.Select(p => p.Location.Point));
        Assert.Equal(storesUnits ? RawPresence.Unavailable : RawPresence.Missing, dimension.StoredMeasurement.Presence);
        Assert.Equal(storesUnits, result.Diagnostics.Any(d => d.Scope.Entity == dimensionEntity.Id &&
            d.Scope.Field == "StoredMeasurement" && d.Impact == CadImpact.OptionalInformation));
        Assert.Equal(RawBlockKind.DimensionPicture, document.Blocks.Single(b => b.Id == dimension.Picture!.Target).Kind);
    }

    [Fact]
    public void ReadsIndependentlyGeneratedModernDwgWithCompleteFitInputs()
    {
        var result = Read("07-oda-transform-2018.dwg");
        var document = RequireDocument(result);
        Assert.Equal(RawField<string>.Stored("AC1032"), document.Version);
        Assert.Equal(RawField<int>.Stored(1), document.Header.InsertionUnits);
        Assert.Equal(10, document.Blocks.Length);
        Assert.Equal(2, document.Layouts.Length);

        var normal = new RawVector(0, .6, .8);
        var arc = OnLayer<RawArc>(document, "OCS_ARC");
        // ODA's OCS round trip changes these saved coordinates. LibreDWG's native values are exact.
        var ocsCenter = new RawPoint(2, Math.BitIncrement(3), Math.BitDecrement(4));
        Assert.Equal(ocsCenter, arc.Center);
        Assert.Equal(normal, arc.Normal);
        Assert.Equal(new RawAngle(Math.PI / 2), arc.End);
        Assert.Equal(ocsCenter, OnLayer<RawCircle>(document, "OCS_CIR").Center);
        var ellipse = OnLayer<RawEllipse>(document, "OCS_ELL");
        Assert.Equal(new RawVector(2, 0, 0), ellipse.MajorAxis);
        Assert.Equal(Math.PI, ellipse.EndParameter);
        var instance = OnLayer<RawInsert>(document, "T_OCS");
        Assert.Equal(new RawPoint(6, 8, Math.BitIncrement(Math.BitIncrement(2))), instance.InsertionPoint);
        Assert.Equal(normal, instance.Normal);
        Assert.Equal("CURVES", document.Blocks.Single(b => b.Id == instance.Reference.Target).Name);

        var lightweight = OnLayer<RawPolyline>(document, "OCS_LW");
        Assert.Equal(2, lightweight.Elevation.Value);
        Assert.Equal(new double[] { 1, 0, -1 }, lightweight.Vertices.Select(v => v.Bulge.Value));
        var legacy = OnLayer<RawPolyline>(document, "LEGACY");
        Assert.Equal(3, legacy.Elevation.Value);
        Assert.Equal(new RawPoint[] { new(0, 0, 0), new(4, 0, 0), new(4, 3, 0) }, legacy.Vertices.Select(v => v.Point));
        Assert.Equal(new double[] { -1, 0, 0 }, legacy.Vertices.Select(v => v.Bulge.Value));

        var rational = OnLayer<RawSpline>(document, "RATIONAL");
        Assert.Equal(RawField<int>.Stored(15), rational.KnotParameterization);
        Assert.Equal(new double[] { 0, 0, 0, 1, 1, 1 }, rational.Knots);
        Assert.Equal(new[] { 1, Math.Sqrt(.5), 1 }, rational.Weights.Value);
        Assert.Equal(new RawPoint[] { new(2, 0, 0), new(2, 2, 0), new(0, 2, 0) }, rational.ControlPoints);
        var fit = OnLayer<RawSpline>(document, "FIT_ONLY");
        Assert.Equal(3, fit.Degree);
        Assert.Equal(RawField<int>.Stored(9), fit.AdditionalFlags);
        Assert.Equal(RawField<int>.Stored(0), fit.KnotParameterization);
        Assert.Equal(RawField<double>.Stored(1e-10), fit.FitTolerance);
        Assert.Empty(fit.ControlPoints);
        Assert.Equal(new RawPoint[] { new(10, 0, 0), new(12, 2, 0), new(14, 0, 0) }, fit.FitPoints);
        Assert.Equal(RawField<RawVector>.Stored(new(1, 0, 0)), fit.StartTangent);
        Assert.Equal(RawField<RawVector>.Stored(new(1, 0, 0)), fit.EndTangent);
        Assert.Equal(RawPresence.Missing, fit.ControlPointTolerance.Presence);
        Assert.Equal(RawPresence.Unavailable, OnLayer<RawDimension>(document, "MEASUREMENT").StoredMeasurement.Presence);
        Assert.Equal(CadReadStatus.Partial, result.Status);
    }

    [Fact]
    public void ReplacedDwgEllipseRatiosAreNotReportedAsCompleteGeometry()
    {
        // The probe was written by ACadSharp 3.8.60 with two nonpositive ratios, so it is evidence for the reader behavior only.
        // The reader substitutes its minimum for such a ratio and no longer rejects the ellipse.
        var result = Read("10-acadsharp-ellipse-ratio-2000.dwg");
        var document = RequireDocument(result);
        var ellipses = document.Entities.Where(e => e.Geometry is RawEllipse).ToArray();
        Assert.Equal(new[] { 0.5, 1e-12, 1e-12 }, ellipses.Select(e => ((RawEllipse)e.Geometry).Ratio).ToArray());
        Assert.Equal(RawSupport.Extracted, ellipses[0].Support);
        Assert.All(ellipses.Skip(1), entity => Assert.Equal(RawSupport.Incomplete, entity.Support));
        Assert.Equal(2, result.Diagnostics.Count(d => d.Code == CadDiagnosticCode.FieldUnavailable &&
            d.Impact == CadImpact.GeometryUnavailable && d.Scope.Field == "Ratio"));
        Assert.Equal(CadReadStatus.Partial, result.Status);
    }

    [Fact]
    public void DwgEllipseRatiosAtTheLowerReplacementValueAreMatchedExactly()
    {
        // The reader returns 1e-12 for the stored 0 and -0.5 as well as for a stored 1e-12. Both neighbors are ordinary ratios.
        const double sentinel = 1e-12;
        var (result, ellipses) = ReadRatioBounds();
        Assert.Equal(new[] { Math.BitDecrement(sentinel), sentinel, Math.BitIncrement(sentinel), sentinel, sentinel },
            ellipses[1..6].Select(e => ((RawEllipse)e.Geometry).Ratio).ToArray());
        AssertUnverifiedRatios(result, ellipses[2], ellipses[4], ellipses[5]);
        AssertExtractedWithoutDiagnostics(result, ellipses[1], ellipses[3]);
    }

    [Fact]
    public void DwgEllipseRatiosOfExactlyOneAreNotVerifiedGeometry()
    {
        // The reader returns 1 for the stored neighbor above 1 and for 2 as well as for a stored 1.
        var (result, ellipses) = ReadRatioBounds();
        Assert.Equal(new[] { 0.5, Math.BitDecrement(1.0), 1, 1, 1 },
            ellipses[..1].Concat(ellipses[6..]).Select(e => ((RawEllipse)e.Geometry).Ratio).ToArray());
        AssertUnverifiedRatios(result, ellipses[7], ellipses[8], ellipses[9]);
        AssertExtractedWithoutDiagnostics(result, ellipses[0], ellipses[6]);
    }

    [Theory]
    [InlineData("12-acadsharp-zero-scale-x-R14.dwg", 0, 2, 3)]
    [InlineData("13-acadsharp-zero-scale-y-R14.dwg", 2, 0, 3)]
    [InlineData("14-acadsharp-zero-scale-z-R14.dwg", 2, 3, 0)]
    public void ZeroDwgInsertScalesAreNotVerifiedGeometry(string fixture, double x, double y, double z)
    {
        // R14 is the only encoding in which the ACadSharp 3.8.60 writer keeps a zero. The probes are evidence for this rule only.
        var result = Read(fixture);
        var document = RequireDocument(result);
        var entity = Assert.Single(document.Entities.Where(e => e.Geometry is RawInsert));
        Assert.Equal(new RawVector(x, y, z), ((RawInsert)entity.Geometry).Scale);
        Assert.Equal(RawSupport.Incomplete, entity.Support);
        var diagnostic = Assert.Single(result.Diagnostics.Where(d => d.Scope.Entity == entity.Id && d.Scope.Field == "Scale"));
        Assert.Equal((CadDiagnosticCode.InvalidField, CadImpact.GeometryUnavailable), (diagnostic.Code, diagnostic.Impact));
        Assert.Equal(CadReadStatus.Partial, result.Status);
    }

    [Theory]
    [InlineData("07-oda-transform-2018.dwg")]
    [InlineData("08-oda-inch-2000.dwg")]
    [InlineData("09-oda-R14.dwg")]
    public void IndependentDwgRatiosAndNonzeroScalesStayExtracted(string fixture)
    {
        var result = Read(fixture);
        var document = RequireDocument(result);
        var entities = document.Entities.Where(e => e.Geometry is RawEllipse or RawInsert).ToArray();
        Assert.Contains(entities, e => e.Geometry is RawInsert);
        Assert.All(entities, entity => Assert.Equal(RawSupport.Extracted, entity.Support));
        Assert.DoesNotContain(result.Diagnostics, d => d.Scope.Field is "Ratio" or "Scale");
    }

    private static (CadReadResult Result, RawEntity[] Ellipses) ReadRatioBounds()
    {
        // Written by ACadSharp 3.8.60, so it is evidence for the reader behavior only. The stored ratios are 0.5, the neighbor
        // below 1e-12, 1e-12, the neighbor above it, 0, -0.5, the neighbor below 1, 1, the neighbor above 1, and 2.
        var result = Read("11-acadsharp-ellipse-ratio-bounds-2000.dwg");
        var document = RequireDocument(result);
        var ellipses = document.Entities.Where(e => e.Geometry is RawEllipse).ToArray();
        Assert.Equal(10, ellipses.Length);
        Assert.Equal(RawSupport.Extracted, Assert.Single(document.Entities.Where(e => e.Geometry is RawLine)).Support);
        Assert.Equal(CadReadStatus.Partial, result.Status);
        return (result, ellipses);
    }

    private static void AssertUnverifiedRatios(CadReadResult result, params RawEntity[] entities) => Assert.All(entities, entity =>
    {
        Assert.Equal(RawSupport.Incomplete, entity.Support);
        var diagnostic = Assert.Single(result.Diagnostics.Where(d => d.Scope.Entity == entity.Id));
        Assert.Equal((CadDiagnosticCode.FieldUnavailable, CadImpact.GeometryUnavailable, "Ratio"),
            (diagnostic.Code, diagnostic.Impact, diagnostic.Scope.Field));
    });

    private static void AssertExtractedWithoutDiagnostics(CadReadResult result, params RawEntity[] entities) => Assert.All(entities, entity =>
    {
        Assert.Equal(RawSupport.Extracted, entity.Support);
        Assert.DoesNotContain(result.Diagnostics, d => d.Scope.Entity == entity.Id);
    });

    private static CadReadResult Read(string fixture) => CadReaders.CreateDefault().Read(File.OpenRead(
        Path.Combine(AppContext.BaseDirectory, "Fixtures", "CadImport", fixture)), CadFormat.Dwg,
        TestContext.Current.CancellationToken);

    private static RawCadDocument RequireDocument(CadReadResult result)
    {
        Assert.True(result.Document is not null, string.Join("\n", result.Diagnostics.Select(d => d.ReaderMessage ?? d.Description)));
        return result.Document;
    }

    private static T OnLayer<T>(RawCadDocument document, string layer) where T : RawGeometry =>
        Assert.IsType<T>(Assert.Single(document.Entities.Where(e => e.LayerName == layer && e.Geometry is T)).Geometry);
}
