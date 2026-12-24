using SpanDraft.Import;
using Xunit;

namespace SpanDraft.Tests;

public sealed class CadImportStructureTests
{
    [Theory]
    [InlineData(false, "absent")]
    [InlineData(true, "absent")]
    [InlineData(false, "wrong target type")]
    [InlineData(true, "wrong target type")]
    [InlineData(false, "missing target")]
    [InlineData(true, "missing target")]
    [InlineData(false, "missing filter dictionary")]
    [InlineData(true, "missing filter dictionary")]
    public void InsertFilterDeclarationsCannotSilentlyChangeTheSelectedSection(bool binary, string declaration)
    {
        string drawing = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "CadImport", "clip-dependency.dxf"))
            .Replace("\r\n", "\n", StringComparison.Ordinal);
        const string extension = "102\n{ACAD_XDICTIONARY\n360\nF002\n102\n}\n";
        const string filterDictionary = "0\nDICTIONARY\n5\nF003\n330\nF002\n100\nAcDbDictionary\n281\n1\n3\nSPATIAL\n360\nF004\n";
        int recordStart = drawing.IndexOf("0\nXRECORD\n", StringComparison.Ordinal);
        string xrecord = drawing[recordStart..drawing.IndexOf("0\nENDSEC", recordStart, StringComparison.Ordinal)];
        drawing = declaration switch
        {
            "absent" => drawing.Replace(extension, "", StringComparison.Ordinal)
                .Remove(drawing.IndexOf("0\nDICTIONARY\n5\nF002\n", StringComparison.Ordinal) - extension.Length,
                    drawing.IndexOf("0\nENDSEC", recordStart, StringComparison.Ordinal) -
                    drawing.IndexOf("0\nDICTIONARY\n5\nF002\n", StringComparison.Ordinal)),
            "missing target" => drawing.Replace(xrecord, "", StringComparison.Ordinal),
            "missing filter dictionary" => drawing.Replace(filterDictionary + xrecord, "", StringComparison.Ordinal),
            _ => drawing,
        };
        var token = TestContext.Current.CancellationToken;
        var read = CadReaders.CreateDefault().Read(new MemoryStream(binary
            ? CadImportSourceTests.Binary(drawing, legacy: false) : System.Text.Encoding.ASCII.GetBytes(drawing)), CadFormat.Dxf, token);
        var document = Assert.IsType<RawCadDocument>(read.Document);
        var insert = Assert.Single(document.Entities, entity => entity.Geometry is RawInsert);
        var space = Assert.Single(document.Blocks, block => block.Kind == RawBlockKind.ModelSpace).Id;
        var session = CadImportSession.Create(document, new CadImportParameters(.00001), token);
        var result = CadSectionImport.Derive(session, new(space) { Scale = new(space, .001) }, token);
        if (declaration == "absent")
        {
            var geometry = Assert.IsType<RawInsert>(insert.Geometry);
            Assert.Equal(RawPresence.Missing, geometry.Clip.Presence);
            Assert.Empty(geometry.ClipDependencies);
            Assert.True(result.Status == CadSectionImportStatus.Verified,
                string.Join("\n", read.Diagnostics.Select(d => d.ReaderMessage ?? d.Description)
                    .Concat(result.Candidate?.Source?.Findings.Select(f => f.ToString()) ?? [])
                    .Concat(result.Candidate?.Findings.Select(f => f.ToString()) ?? [])));
            var section = SpanDraft.Engineering.CadSectionMeasurement.ValidateAndMeasure(result.Snapshot!);
            Assert.Equal(2400, section.Area.SquareMillimeters, 8);
        }
        else
        {
            var geometry = Assert.IsType<RawInsert>(insert.Geometry);
            Assert.Equal(RawPresence.Unavailable, geometry.Clip.Presence);
            var dependency = geometry.ClipDependencies[^1];
            Assert.Equal(declaration == "missing filter dictionary" ? RawClipRole.FilterDictionary : RawClipRole.SpatialFilter,
                dependency.Role);
            Assert.Equal(declaration == "missing filter dictionary" ? 0xF003ul : 0xF004ul, dependency.TargetHandle.Value);
            Assert.Equal(declaration == "wrong target type" ? RawReferenceStatus.Unsupported : RawReferenceStatus.Missing, dependency.Status);
            Assert.Single(read.Diagnostics, diagnostic => diagnostic is
                { Code: CadDiagnosticCode.UnresolvedClip, Scope.Entity: var entity } && entity == insert.Id);
            Assert.Equal(CadSectionImportStatus.Blocked, result.Status);
            Assert.Null(result.Snapshot);
        }
    }

    [Theory]
    [InlineData(false, "50", true)]
    [InlineData(true, "50", true)]
    [InlineData(false, "1E1", false)]
    [InlineData(true, "1E1", false)]
    public void IdenticalViewStyleNoticesHaveDifferentImpactWhenTheStoredTargetIsGeometry(
        bool binary, string referencedHandle, bool displayOnly)
    {
        string drawing = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "CadImport", "clip-dependency.dxf"))
            .Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace("102\n{ACAD_XDICTIONARY\n360\nF002\n102\n}\n", "", StringComparison.Ordinal)
            .Replace("0\nSECTION\n2\nTABLES\n",
                "0\nSECTION\n2\nCLASSES\n0\nCLASS\n1\nACDBDETAILVIEWSTYLE\n2\nAcDbDetailViewStyle\n" +
                "3\nObjectDBX Classes\n90\n0\n280\n0\n281\n0\n0\nENDSEC\n0\nSECTION\n2\nTABLES\n", StringComparison.Ordinal);
        int formerClip = drawing.IndexOf("0\nDICTIONARY\n5\nF002\n", StringComparison.Ordinal);
        drawing = drawing[..formerClip] +
            "3\nACAD_DETAILVIEWSTYLE\n350\nF003\n0\nDICTIONARY\n5\nF003\n330\n90\n100\nAcDbDictionary\n" +
            "281\n1\n3\nStandard\n350\nF004\n0\nACDBDETAILVIEWSTYLE\n5\nF004\n330\nF003\n" +
            "100\nAcDbModelDocViewStyle\n100\nAcDbDetailViewStyle\n340\n" + referencedHandle + "\n0\nENDSEC\n0\nEOF\n";

        var token = TestContext.Current.CancellationToken;
        var read = CadReaders.CreateDefault().Read(new MemoryStream(binary
            ? CadImportSourceTests.Binary(drawing, legacy: false) : System.Text.Encoding.ASCII.GetBytes(drawing)), CadFormat.Dxf, token);
        var document = Assert.IsType<RawCadDocument>(read.Document);
        var notices = read.Diagnostics.Where(d => d.Code == CadDiagnosticCode.ReaderNotice &&
            d.Severity == CadDiagnosticSeverity.Warning).ToArray();
        Assert.Equal(3, notices.Length);
        Assert.All(notices, n => Assert.Equal(displayOnly ? CadImpact.OptionalInformation :
            CadImpact.ContourCompletenessUncertain, n.Impact));
        var space = Assert.Single(document.Blocks, b => b.Kind == RawBlockKind.ModelSpace).Id;
        var occurrence = Assert.Single(document.Entities, e => e.Geometry is RawInsert);
        var session = CadImportSession.Create(document, new CadImportParameters(.00001), token);
        var attempt = CadSectionImport.Derive(session, new(space)
        {
            Scale = new(space, .001),
            OuterBoundarySource = new(document.Entities.Single(e => e.Origin.Handle.Value == 0x1E1).Id,
                [new(occurrence.Id, 0, 0)]),
        }, token);
        Assert.Equal(displayOnly ? CadSectionImportStatus.Verified : CadSectionImportStatus.Blocked, attempt.Status);
        Assert.Equal(displayOnly, attempt.Snapshot is not null);
    }

    [Fact]
    public void ClippingMatricesAttributesAndBoundariesRemainIndependentOfDrawingContours()
    {
        var result = ReadStructure();
        var document = Assert.IsType<RawCadDocument>(result.Document);
        var entity = Assert.Single(document.Entities.Where(e => e.LayerName == "CLIP" && e.Geometry is RawInsert));
        var insert = Assert.IsType<RawInsert>(entity.Geometry);
        Assert.Equal(RawReferenceStatus.Resolved, insert.Reference.Status);
        Assert.True(insert.Clip.HasValue, string.Join("\n", result.Diagnostics.Select(d => d.ReaderMessage ?? d.Description)));
        var clip = Assert.IsType<RawClip>(insert.Clip.Value);
        Assert.Equal(new RawPlanePoint[] { new(1, 2), new(3, 5) }, clip.Boundary);
        Assert.Equal(RawField<double>.Stored(17), clip.FrontDistance);
        Assert.Equal(29, clip.BackDistance.Value);
        Assert.Equal(RawPresence.Stored, clip.InverseOriginalTransform.Presence);
        Assert.Equal(RawPresence.Stored, clip.BoundaryTransform.Presence);
        Assert.Equal(new double[] { 1, 0, 0, -7, 0, 1, 0, -8, 0, 0, 1, -9 }, clip.InverseOriginalTransform.Value);
        Assert.Equal(new double[] { 1, 0, 0, 11, 0, 1, 0, 12, 0, 0, 1, 13 }, clip.BoundaryTransform.Value);
        Assert.Contains(result.Diagnostics, d => d.Scope.Entity == entity.Id && d.Code == CadDiagnosticCode.UnresolvedClip);

        var attributeId = Assert.Single(insert.Attributes);
        var attribute = document.Entities.Single(e => e.Id == attributeId);
        Assert.Equal(RawEntityRole.InsertAttribute, attribute.Role);
        Assert.Equal(entity.Id, attribute.Parent);
        var data = Assert.IsType<RawAttribute>(attribute.Geometry);
        Assert.Equal("LABEL", data.Tag);
        Assert.Equal("instance", data.Text);
        Assert.DoesNotContain(document.Blocks.SelectMany(b => b.Entities), id => id == attributeId);
        Assert.Contains(document.Entities, e => e.Role == RawEntityRole.AttributeDefinition &&
            e.Geometry is RawAttribute { Text: "definition" });

        var hatch = Assert.Single(document.Entities.Select(e => e.Geometry).OfType<RawHatch>());
        Assert.Equal(2, hatch.Paths.Length);
        var path = hatch.Paths[0];
        var contour = Assert.Single(document.Entities.Where(e => e.LayerName == "ANCHOR"));
        Assert.Equal(contour.Id, Assert.Single(path.Sources));
        var line = Assert.IsType<RawPolyline>(contour.Geometry);
        Assert.Equal(2, line.ConstantWidth.Value);
        Assert.Equal(.125, line.Vertices[1].StartWidth.Value);
        Assert.Equal(.375, line.Vertices[1].EndWidth.Value);
        var boundary = Assert.IsType<RawHatchPolyline>(Assert.Single(path.Edges));
        Assert.True(boundary.Closed);
        Assert.Equal(.5, boundary.Vertices[1].Bulge);
        var arc = Assert.IsType<RawHatchArc>(hatch.Paths[1].Edges[0]);
        Assert.False(arc.CounterClockwise);
        Assert.Equal(new RawPlanePoint(2, 3), arc.Center);
    }

    [Fact]
    public void LayoutAndMeshVariantsKeepTheirRolesAndNativeProperties()
    {
        var result = ReadStructure();
        var document = Assert.IsType<RawCadDocument>(result.Document);
        var layout = Assert.Single(document.Layouts.Where(l => l.Name == "Sheet2"));
        var sheet = Assert.Single(document.Blocks.Where(b => b.Id == layout.Block));
        Assert.Equal(RawBlockKind.PaperSpace, sheet.Kind);
        Assert.Equal(layout.Id, sheet.Layout);
        var layer = Assert.Single(document.Layers.Where(l => l.Name == "HIDDEN"));
        Assert.False(layer.IsOn);
        var pattern = Assert.Single(document.LineTypes.Where(l => l.Id == layer.LineType.Id));
        Assert.Equal(new double[] { 2, -1 }, pattern.Segments.Select(s => s.Length));
        var entities = document.Entities.Where(e => e.Block == sheet.Id).ToArray();
        Assert.Contains(entities, e => e.Layer == layer.Id && e.IsInvisible.Value);
        Assert.Contains(entities, e => e.Geometry is RawViewport viewport && viewport.FrozenLayers.Contains(layer.Id));

        var mesh = Assert.Single(document.Entities.Where(e => e.LayerName == "POLYMESH" && e.Geometry is RawPolyline));
        var polygon = Assert.IsType<RawPolyline>(mesh.Geometry);
        Assert.Equal(RawSupport.Unsupported, mesh.Support);
        Assert.Equal(RawPolylineKind.PolygonMesh, polygon.Kind);
        Assert.Equal(RawFrame.Owner, polygon.Frame);
        Assert.Equal(new RawPolygonMesh(2, 2, 0, 0), polygon.PolygonMesh);
        Assert.Equal(4, polygon.Vertices.Length);
        var faces = Assert.Single(document.Entities.Where(e => e.LayerName == "POLYFACE" && e.Geometry is RawPolyline));
        var polyface = Assert.IsType<RawPolyline>(faces.Geometry);
        Assert.Equal(RawPolylineKind.PolyfaceMesh, polyface.Kind);
        var face = Assert.Single(polyface.Faces);
        Assert.Equal(((short)1, (short)2, (short)3, (short)0), (face.First, face.Second, face.Third, face.Fourth));
    }

    private static CadReadResult ReadStructure() => CadReaders.CreateDefault().Read(File.OpenRead(
        Path.Combine(AppContext.BaseDirectory, "Fixtures", "CadImport", "structure.dxf")),
        CadFormat.Dxf, TestContext.Current.CancellationToken);
}
