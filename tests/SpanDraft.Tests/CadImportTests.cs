using System.Collections.Immutable;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using SpanDraft.Import;
using Xunit;

namespace SpanDraft.Tests;

public sealed class CadImportTests
{
    [Theory]
    [InlineData("01-transform.dxf", CadEncoding.DxfAscii)]
    [InlineData("06-transform-binary.dxf", CadEncoding.DxfBinary)]
    public void Dev79DxfRetainsIndependentRawValues(string file, CadEncoding encoding)
    {
        var document = ReadFixture(file).Document;
        Assert.NotNull(document);
        Assert.Equal(encoding, document.Encoding);
        Assert.Equal(RawField<string>.Stored("AC1032"), document.Version);
        Assert.Equal(RawField<int>.Stored(1), document.Header.InsertionUnits);

        var model = Assert.Single(document.Blocks.Where(b => b.Kind == RawBlockKind.ModelSpace));
        Assert.Contains(document.Layouts, layout => layout.Block == model.Id);
        var curves = Assert.Single(document.Blocks.Where(b => b.Name == "CURVES"));
        Assert.Equal(RawBlockKind.Definition, curves.Kind);
        Assert.Collection(Entities(document, curves).Select(e => e.Geometry),
            geometry => Assert.IsType<RawLine>(geometry),
            geometry => Assert.IsType<RawArc>(geometry),
            geometry => Assert.IsType<RawCircle>(geometry),
            geometry => Assert.IsType<RawEllipse>(geometry));

        var line = OnLayer<RawLine>(document, "OCS_LIN");
        Assert.Equal(new RawPoint(2, 3, 4), line.Start);
        Assert.Equal(new RawPoint(5, 8, 2), line.End);
        Assert.Equal(new RawVector(0, .6, .8), line.Normal);
        Assert.Equal(0, line.Thickness);
        var arc = OnLayer<RawArc>(document, "OCS_ARC");
        Assert.Equal(new RawPoint(2, 3, 4), arc.Center);
        Assert.Equal(new RawVector(0, .6, .8), arc.Normal);
        Assert.Equal(2, arc.Radius);
        Assert.Equal(new RawAngle(0), arc.Start);
        Assert.Equal(new RawAngle(Math.PI / 2), arc.End);
        Assert.Equal(new RawPoint(2, 3, 4), OnLayer<RawCircle>(document, "OCS_CIR").Center);

        var ellipse = OnLayer<RawEllipse>(document, "OCS_ELL");
        Assert.Equal(new RawPoint(2, 3, 4), ellipse.Center);
        Assert.Equal(new RawVector(2, 0, 0), ellipse.MajorAxis);
        Assert.Equal(.5, ellipse.Ratio);
        Assert.Equal(Math.PI, ellipse.EndParameter);

        var polyline = OnLayer<RawPolyline>(document, "OCS_LW");
        Assert.Equal(RawFrame.Object, polyline.Frame);
        Assert.Equal(2, polyline.Elevation.Value);
        Assert.Equal(new RawVector(0, .6, .8), polyline.Normal.Value);
        Assert.Equal(new double[] { 1, 0, -1 }, polyline.Vertices.Select(v => v.Bulge.Value));
        Assert.Equal(new RawPoint[] { new(0, 0, 0), new(4, 0, 0), new(4, 3, 0) },
            polyline.Vertices.Select(v => v.Point));
        var legacy = OnLayer<RawPolyline>(document, "LEGACY");
        Assert.Equal(RawPolylineKind.TwoDimensional, legacy.Kind);
        Assert.True(legacy.OrderReliable);
        Assert.Equal(new double[] { -1, 0, 0 }, legacy.Vertices.Select(v => v.Bulge.Value));
        Assert.Equal(3, legacy.Elevation.Value);
        var spatial = OnLayer<RawPolyline>(document, "POLY3D");
        Assert.Equal(RawPolylineKind.ThreeDimensional, spatial.Kind);
        Assert.Equal(RawFrame.Owner, spatial.Frame);
        Assert.Equal(new RawPoint(4, 3, 6), spatial.Vertices[1].Point);

        var instance = OnLayer<RawInsert>(document, "T_OCS");
        Assert.Equal(curves.Id, instance.Reference.Target);
        Assert.Equal(RawReferenceStatus.Resolved, instance.Reference.Status);
        Assert.Equal(new RawPoint(6, 8, 2), instance.InsertionPoint);
        Assert.Equal(new RawVector(0, .6, .8), instance.Normal);
        Assert.Equal(new RawAngle(Math.PI / 2), instance.Rotation);
        var nested = OnLayer<RawInsert>(document, "T_NEST");
        Assert.Equal(new RawPoint(1, 2, 0), document.Blocks.Single(b => b.Id == nested.Reference.Target).BasePoint.Value);

        var dimension = OnLayer<RawDimension>(document, "MEASUREMENT");
        Assert.Equal(RawDimensionKind.Linear, dimension.Kind);
        Assert.Equal(RawField<string>.Stored("override"), dimension.TextOverride);
        Assert.Equal(new RawPoint(1, 1, 0), dimension.ReferencePoints[0].Location.Point);
        Assert.Equal(new RawPoint(4, 5, 0), dimension.ReferencePoints[1].Location.Point);
        Assert.Equal(RawBlockKind.DimensionPicture, document.Blocks.Single(b => b.Id == dimension.Picture!.Target).Kind);
        Assert.Equal(document.Entities.Length, document.Entities.Select(e => e.Id).Distinct().Count());
    }

    [Theory]
    [InlineData("01-transform.dxf")]
    [InlineData("06-transform-binary.dxf")]
    public void RawSplineDataSurvivesStreamDisposal(string file)
    {
        var source = new TrackedStream(File.ReadAllBytes(Fixture(file)));
        var result = CadReaders.CreateDefault().Read(source, CadFormat.Dxf, TestContext.Current.CancellationToken);
        Assert.Equal(1, source.Disposals);
        var document = Assert.IsType<RawCadDocument>(result.Document);

        var rational = OnLayer<RawSpline>(document, "RATIONAL");
        Assert.Equal(2, rational.Degree);
        Assert.True(rational.Weights.HasValue);
        Assert.Equal(new RawPoint[] { new(2, 0, 0), new(2, 2, 0), new(0, 2, 0) }, rational.ControlPoints);
        Assert.Equal(new double[] { 0, 0, 0, 1, 1, 1 }, rational.Knots);
        Assert.Equal(new[] { 1, Math.Sqrt(.5), 1 }, rational.Weights.Value);
        Assert.Equal(RawPresence.Missing, rational.StartTangent.Presence);
        Assert.Equal(RawPresence.Missing, rational.EndTangent.Presence);

        var fit = OnLayer<RawSpline>(document, "FIT_ONLY");
        Assert.Empty(fit.ControlPoints);
        Assert.Empty(fit.Knots);
        Assert.Equal(new RawPoint[] { new(10, 0, 0), new(12, 2, 0), new(14, 0, 0) }, fit.FitPoints);
        Assert.Equal(RawField<RawVector>.Stored(new(1, 0, 0)), fit.StartTangent);
        Assert.Equal(RawField<RawVector>.Stored(new(1, 0, 0)), fit.EndTangent);
        Assert.Equal(RawPresence.Missing, fit.KnotParameterization.Presence);
    }

    [Fact]
    public void R2000AndExactEndpointFixturesRetainNumericRepresentation()
    {
        var old = Assert.IsType<RawCadDocument>(ReadFixture("02-inch-R2000.dxf").Document);
        Assert.Equal(RawField<string>.Stored("AC1015"), old.Version);
        Assert.Equal(RawField<int>.Stored(1), old.Header.InsertionUnits);
        var insert = OnLayer<RawInsert>(old, "T_OLD");
        Assert.Equal(new RawVector(-2, 2, 1), insert.Scale);
        Assert.Equal(new RawPoint(1, 2, 0), old.Blocks.Single(b => b.Id == insert.Reference.Target).BasePoint.Value);

        var endpoints = Assert.IsType<RawCadDocument>(ReadFixture("10-endpoints.dxf").Document);
        Assert.Equal(new[] { 0, 1 + Math.ScaleB(1, -42), 20d }, endpoints.Entities.Select(e => e.Geometry).OfType<RawLine>()
            .Select(line => line.Start.X));
    }

    [Fact]
    public void IdsUseStructuralPathsAndSourceEndpointRoles()
    {
        var leaf = new RawEntityId(17);
        var parent = new ImportInstance(new(3), 0, 1);
        var child = new ImportInstance(new(8), 0, 0);
        var path = ImmutableArray.Create(parent, child);
        var first = new ImportEntityId(leaf, path, 4);
        var second = new ImportEntityId(leaf, ImmutableArray.Create(parent, child), 4);
        Assert.Equal(first, second);
        Assert.Equal(first.GetHashCode(), second.GetHashCode());
        Assert.NotEqual(first, new ImportEntityId(leaf, [child, parent], 4));
        Assert.NotEqual(first, new ImportEntityId(leaf, [parent, child with { Column = 1 }], 4));
        Assert.NotEqual(first, new ImportEntityId(leaf, path, 5));
        Assert.NotEqual(new ImportEndpointId(first, ImportEndpoint.Start), new(first, ImportEndpoint.End));
        Assert.Equal(new ImportEntityId(leaf), new ImportEntityId(leaf, []));
    }

    [Fact]
    public void NeutralRawDocumentCanBeConstructedWithoutTheReader()
    {
        RawEntity[] input =
        [
            new(new(1), new(1), null, RawEntityRole.Drawing, new("LINE"), RawSupport.Extracted, null, null,
                default, new(RawLineTypeMode.ByLayer, null, null, 1),
                new RawLine(new(0, 0, 0), new(1, 0, 0), new(0, 0, 1), 0)),
        ];
        var document = new RawCadDocument(CadEncoding.DxfAscii, default, new(default, default, default, default, default, default),
            [], [], [], [], [.. input], []);
        input[0] = input[0] with { Id = new(97) };
        Assert.Equal(new RawEntityId(1), document.Entities[0].Id);
    }

    [Fact]
    public void ImportAssemblyExposesNeutralContractsAndUsesNoReaderGeometryOperations()
    {
        var assembly = typeof(ICadReader).Assembly;
        foreach (var reference in assembly.GetReferencedAssemblies())
            Assert.DoesNotContain(new[] { "SpanDraft.Core", "SpanDraft.Desktop", "Avalonia", "SpanDraft.Reporting", "SpanDraft.Solver" }, name => reference.Name!.StartsWith(name, StringComparison.Ordinal));
        var exported = assembly.GetExportedTypes();
        Assert.DoesNotContain(exported, type => type.Namespace != "SpanDraft.Import");
        foreach (var type in exported)
        {
            foreach (var field in type.GetFields())
                AssertNeutral(field.FieldType);
            foreach (var constructor in type.GetConstructors())
                foreach (var parameter in constructor.GetParameters())
                    AssertNeutral(parameter.ParameterType);
            foreach (var method in type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly))
            {
                AssertNeutral(method.ReturnType);
                foreach (var parameter in method.GetParameters())
                    AssertNeutral(parameter.ParameterType);
            }
        }

        using var pe = new PEReader(File.OpenRead(assembly.Location));
        var metadata = pe.GetMetadataReader();
        foreach (var handle in metadata.MemberReferences)
        {
            var name = metadata.GetString(metadata.GetMemberReference(handle).Name);
            Assert.DoesNotContain(name, new[] { "Explode", "ApplyTransform", "GetTransform", "PointOnSpline", "UpdateFromFitPoints" });
        }
    }

    [Theory]
    [InlineData("04-invalid.dxf", CadFormat.Dxf, CadDiagnosticCode.UnsupportedVersion)]
    [InlineData("00-invalid.dwg", CadFormat.Dwg, CadDiagnosticCode.ReaderFailed)]
    [InlineData("00-invalid.dwg", CadFormat.Dxf, CadDiagnosticCode.FormatMismatch)]
    [InlineData("01-transform.dxf", CadFormat.Dwg, CadDiagnosticCode.FormatMismatch)]
    public void InvalidInputReturnsAQualifiedFailureAndReleasesTheSource(string file, CadFormat format, CadDiagnosticCode code)
    {
        var source = new TrackedStream(File.ReadAllBytes(Fixture(file)));
        var result = CadReaders.CreateDefault().Read(source, format, TestContext.Current.CancellationToken);
        Assert.Equal(CadReadStatus.Failed, result.Status);
        Assert.Null(result.Document);
        Assert.Contains(result.Diagnostics, diagnostic => diagnostic.Code == code);
        Assert.Equal(1, source.Disposals);
    }

    [Fact]
    public void ProxyLeavesAdjacentLineAndStructuredLoss()
    {
        var result = ReadFixture("05-proxy.dxf");
        Assert.Equal(CadReadStatus.Partial, result.Status);
        var document = Assert.IsType<RawCadDocument>(result.Document);
        Assert.Contains(document.Entities, e => e.Geometry is RawLine);
        Assert.Contains(document.Entities, e => e.Geometry is RawUnsupported && e.Origin.SourceType == "ACAD_PROXY_ENTITY");
        Assert.Contains(result.Diagnostics, d => d.Impact == CadImpact.GeometryUnavailable && d.Scope.Entity is not null);
    }

    [Fact]
    public void HandlesSourceFailuresCancellationAndLimits()
    {
        var reader = CadReaders.CreateDefault();
        var input = File.ReadAllBytes(Fixture("02-inch-R2000.dxf"));
        using var stop = new CancellationTokenSource();
        var cancelling = new TrackedStream(input) { OnRead = stop.Cancel };
        Assert.Equal(CadReadStatus.Cancelled, reader.Read(cancelling, CadFormat.Dxf, stop.Token).Status);
        Assert.Equal(1, cancelling.Disposals);

        var tooLarge = new TrackedStream(input) { ReportedLength = 64 * 1024 * 1024 + 1 };
        var limit = reader.Read(tooLarge, CadFormat.Dxf, TestContext.Current.CancellationToken);
        Assert.Contains(limit.Diagnostics, d => d.Code == CadDiagnosticCode.ResourceLimit);
        Assert.Equal(0, tooLarge.BytesRead);
        Assert.Equal(1, tooLarge.Disposals);

        var failed = new TrackedStream(input) { OnRead = () => throw new IOException("test transport failure") };
        Assert.Contains(reader.Read(failed, CadFormat.Dxf, TestContext.Current.CancellationToken).Diagnostics, d => d.Code == CadDiagnosticCode.SourceReadFailed);
        Assert.Equal(1, failed.Disposals);

        var unexpected = new TrackedStream(input) { OnRead = () => throw new InvalidOperationException("test programming failure") };
        Assert.Throws<InvalidOperationException>(() => reader.Read(unexpected, CadFormat.Dxf, TestContext.Current.CancellationToken));
        Assert.Equal(1, unexpected.Disposals);

        var valid = new TrackedStream(input);
        Assert.NotNull(reader.Read(valid, CadFormat.Dxf, TestContext.Current.CancellationToken).Document);
        Assert.Equal(input.Length, valid.BytesRead);
        Assert.Equal(1, valid.Disposals);
    }

    private static void AssertNeutral(Type type)
    {
        Assert.DoesNotContain("ACadSharp", type.Assembly.GetName().Name!, StringComparison.Ordinal);
        Assert.DoesNotContain("CSMath", type.FullName ?? type.Name, StringComparison.Ordinal);
        foreach (var argument in type.GetGenericArguments())
            AssertNeutral(argument);
    }

    private static CadReadResult ReadFixture(string file) =>
        CadReaders.CreateDefault().Read(File.OpenRead(Fixture(file)), CadFormat.Dxf, TestContext.Current.CancellationToken);

    private static string Fixture(string file) => Path.Combine(AppContext.BaseDirectory, "Fixtures", "CadImport", "DEV-79", file);

    private static IEnumerable<RawEntity> Entities(RawCadDocument document, RawBlock block) =>
        block.Entities.Select(id => document.Entities.Single(e => e.Id == id));

    private static T OnLayer<T>(RawCadDocument document, string layer) where T : RawGeometry =>
        Assert.IsType<T>(Assert.Single(document.Entities.Where(e => e.LayerName == layer && e.Geometry is T)).Geometry);

    private sealed class TrackedStream(byte[] content) : MemoryStream(content, writable: false)
    {
        public long? ReportedLength { get; init; }
        public Action? OnRead { get; init; }
        public int BytesRead { get; private set; }
        public int Disposals { get; private set; }
        public override long Length => ReportedLength ?? base.Length;

        public override int Read(Span<byte> buffer)
        {
            OnRead?.Invoke();
            int read = base.Read(buffer);
            BytesRead += read;
            return read;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                Disposals++;
            base.Dispose(disposing);
        }
    }
}
