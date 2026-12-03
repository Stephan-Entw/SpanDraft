using SpanDraft.Import;
using Xunit;

namespace SpanDraft.Tests;

public sealed class CadImportStructureTests
{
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
