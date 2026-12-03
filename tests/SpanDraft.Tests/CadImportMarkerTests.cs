using System.Text;
using SpanDraft.Import;
using Xunit;
using static SpanDraft.Tests.CadImportTestDrawing;

namespace SpanDraft.Tests;

// From R13 on, ACadSharp 3.8.60 assigns the groups of a DXF record by its subclass markers and silently drops what
// it cannot assign. A record without exactly its markers around its geometry must not become verified geometry.
public sealed class CadImportMarkerTests
{
    public enum Kind { Line, Circle, Arc, Ellipse, LightPolyline, Insert, ArrayInsert, Polyline2D, Polyline3D }

    // None: no marker at all. Missing: only AcDbEntity. Late: the type markers follow the geometry.
    public enum Defect { None, Missing, Wrong, Doubled, Foreign, Late }

    public static TheoryData<Kind, string, bool> Unmarked()
    {
        var data = new TheoryData<Kind, string, bool>();
        foreach (var kind in Enum.GetValues<Kind>())
        {
            foreach (var version in (string[])["AC1012", "AC1014", "AC1015", "AC1032"])
                data.Add(kind, version, false);
            data.Add(kind, "AC1015", true);
        }
        return data;
    }

    [Theory]
    [MemberData(nameof(Unmarked))]
    public void AnUnmarkedModernRecordIsNeverVerified(Kind kind, string version, bool binary)
    {
        // Vertices without their type marker make the reader throw, so only the polyline header is altered.
        AssertRefused(Read(version, Entity(kind, Defect.None), binary), kind);
    }

    public static TheoryData<Kind, Defect> Contradictions()
    {
        var data = new TheoryData<Kind, Defect>();
        foreach (var kind in Enum.GetValues<Kind>())
            // The reader throws on a repeated POLYLINE marker before any record can be assessed.
            foreach (var defect in Enum.GetValues<Defect>().Where(d => d != Defect.None &&
                (d != Defect.Doubled || kind is not (Kind.Polyline2D or Kind.Polyline3D))))
                data.Add(kind, defect);
        return data;
    }

    [Theory]
    [MemberData(nameof(Contradictions))]
    public void AMissingOrContradictingModernMarkerIsNeverVerified(Kind kind, Defect defect) =>
        AssertRefused(Read("AC1015", Entity(kind, defect), binary: false), kind);

    [Theory]
    [InlineData("AcDbArc")]
    [InlineData("AcDbCircle")]
    public void AnArcNeedsBothOfItsMarkers(string omitted)
    {
        string entity = Entity(Kind.Arc, defect: null).Replace($"100\n{omitted}\n", "", StringComparison.Ordinal);

        AssertRefused(Read("AC1015", entity, binary: false), Kind.Arc);
    }

    [Theory]
    [InlineData("AC1015", "AC1015")]
    [InlineData("AC1009", "AC1015")]
    public void ARepeatedVersionDeclarationDoesNotWaiveTheMarkers(string first, string second)
    {
        string text = Drawing(first, Entity(Kind.Line, Defect.None)).Replace($"1\n{first}\n",
            $"1\n{first}\n9\n$ACADVER\n1\n{second}\n", StringComparison.Ordinal);

        var document = Assert.IsType<RawCadDocument>(CadImportTestDrawing.Read(text).Document);

        var line = Assert.Single(document.Entities,
            e => e.Origin.SourceType == "LINE" && e.Block == ModelSpace(document).Id);
        Assert.Equal(RawSupport.Incomplete, line.Support);
    }

    public static TheoryData<Kind, string, bool> Conforming()
    {
        var data = new TheoryData<Kind, string, bool>();
        foreach (var kind in Enum.GetValues<Kind>())
        {
            data.Add(kind, "AC1015", false);
            data.Add(kind, "AC1015", true);
            data.Add(kind, "AC1032", false);
        }
        return data;
    }

    [Theory]
    [MemberData(nameof(Conforming))]
    public void AConformingModernRecordStaysVerified(Kind kind, string version, bool binary) =>
        AssertVerified(Read(version, Entity(kind, defect: null), binary), kind);

    public static TheoryData<Kind, string?, bool> PreModern()
    {
        var data = new TheoryData<Kind, string?, bool>();
        // A pre-R13 array INSERT is outside this rule and covered by the source tests. The reader already
        // exposes a pre-R13 3D POLYLINE, and a 2D one before R11, only as incomplete.
        foreach (var kind in Enum.GetValues<Kind>().Where(k => k is not (Kind.ArrayInsert or Kind.Polyline3D)))
        {
            data.Add(kind, "AC1009", false);
            data.Add(kind, "AC1009", true);
            data.Add(kind, null, false);
            if (kind != Kind.Polyline2D)
                data.Add(kind, "AC1006", false);
        }
        return data;
    }

    [Theory]
    [MemberData(nameof(PreModern))]
    public void AnUnmarkedPreModernRecordStaysVerified(Kind kind, string? version, bool binary) =>
        AssertVerified(Read(version, Entity(kind, Defect.None, preModern: true), binary), kind);

    [Theory]
    [InlineData(Defect.None)]
    [InlineData(Defect.Missing)]
    [InlineData(Defect.Wrong)]
    [InlineData(Defect.Doubled)]
    [InlineData(Defect.Foreign)]
    [InlineData(Defect.Late)]
    public void ABlockWithoutItsMarkerHasNoUsableBasePoint(Defect defect)
    {
        var result = CadImportTestDrawing.Read(Drawing("AC1015", Entity(Kind.Insert, defect: null), Block(defect)));
        var document = Assert.IsType<RawCadDocument>(result.Document);

        var block = Assert.Single(document.Blocks, b => b.Name == "B");
        Assert.False(block.BasePoint.HasValue);
        Assert.Contains(result.Diagnostics, d => d.Scope.Block == block.Id && d.Impact == CadImpact.GeometryUnavailable &&
            d.Scope.Field == "DXF subclass markers");
        var placement = CadPlacement.Place(document, TestContext.Current.CancellationToken);
        Assert.Empty(placement.Curves);
        Assert.Contains(placement.Diagnostics, d => d.Issue == CadPlacementIssue.UnusableBlockBasePoint);
    }

    [Theory]
    [InlineData("AC1015", null)]
    [InlineData("AC1009", Defect.None)]
    public void AUsableBlockKeepsItsBasePoint(string version, Defect? defect)
    {
        var document = Assert.IsType<RawCadDocument>(CadImportTestDrawing.Read(
            Drawing(version, Entity(Kind.Insert, defect), Block(defect))).Document);

        var block = Assert.Single(document.Blocks, b => b.Name == "B");
        Assert.Equal(new RawPoint(2, 3, 4), block.BasePoint.Value);
        Assert.Single(CadPlacement.Place(document, TestContext.Current.CancellationToken).Curves);
    }

    private static string TypeName(Kind kind) => kind switch
    {
        Kind.Line => "LINE",
        Kind.Circle => "CIRCLE",
        Kind.Arc => "ARC",
        Kind.Ellipse => "ELLIPSE",
        Kind.LightPolyline => "LWPOLYLINE",
        Kind.Insert or Kind.ArrayInsert => "INSERT",
        _ => "POLYLINE",
    };

    private static void AssertRefused(CadReadResult result, Kind kind)
    {
        var document = Assert.IsType<RawCadDocument>(result.Document);
        var entity = Assert.Single(document.Entities,
            e => e.Origin.SourceType == TypeName(kind) && e.Block == ModelSpace(document).Id);
        Assert.Equal(RawSupport.Incomplete, entity.Support);
        Assert.IsType<RawUnsupported>(entity.Geometry);
        Assert.Null(entity.Location);
        Assert.Contains(result.Diagnostics, d => d.Scope.Entity == entity.Id && d.Code == CadDiagnosticCode.InvalidField &&
            d.Impact == CadImpact.GeometryUnavailable && d.Scope.Field == "DXF subclass markers");

        var placement = CadPlacement.Place(document, TestContext.Current.CancellationToken);
        var placed = Assert.Single(placement.Entities, e => e.Id.Entity == entity.Id);
        Assert.Equal(PlacedEntityState.Unavailable, placed.State);
        Assert.DoesNotContain(placement.Curves, c => c.Id.Entity == entity.Id || c.Id.Path.Any(i => i.Insert == entity.Id));
        Assert.DoesNotContain(placement.Entities, e => e.Id.Path.Any(i => i.Insert == entity.Id));
    }

    private static void AssertVerified(CadReadResult result, Kind kind)
    {
        var document = Assert.IsType<RawCadDocument>(result.Document);
        var entity = Assert.Single(document.Entities,
            e => e.Origin.SourceType == TypeName(kind) && e.Block == ModelSpace(document).Id);
        Assert.Equal(RawSupport.Extracted, entity.Support);
        // Values that the reader drops from an unmarked modern record.
        switch (entity.Geometry)
        {
            case RawLine line:
                Assert.Equal((new RawPoint(7, -3, 4), new RawPoint(8, 9, 10)), (line.Start, line.End));
                break;
            case RawCircle circle:
                Assert.Equal(new RawPoint(7, -3, 4), circle.Center);
                break;
            case RawArc arc:
                Assert.Equal(new RawPoint(7, -3, 4), arc.Center);
                break;
            case RawEllipse ellipse:
                Assert.Equal((new RawPoint(7, -3, 4), new RawVector(5, 1, 0)), (ellipse.Center, ellipse.MajorAxis));
                break;
            case RawPolyline polyline:
                Assert.Equal(4, polyline.Elevation.Value);
                Assert.Equal(1, polyline.Flags & 1);
                Assert.Equal(2, polyline.Vertices.Length);
                break;
            case RawInsert insert:
                Assert.Equal(new RawPoint(7, -3, 4), insert.InsertionPoint);
                Assert.Equal(new RawVector(2, 3, 4), insert.Scale);
                Assert.Equal(kind == Kind.ArrayInsert ? (2, 3) : (1, 1), (insert.Rows, insert.Columns));
                break;
            default:
                Assert.Fail($"Unexpected geometry {entity.Geometry.GetType().Name}");
                break;
        }

        var placement = CadPlacement.Place(document, TestContext.Current.CancellationToken);
        var placed = Assert.Single(placement.Entities, e => e.Id.Entity == entity.Id);
        Assert.Equal(entity.Geometry is RawInsert ? PlacedEntityState.Expanded : PlacedEntityState.Curves, placed.State);
        Assert.NotEmpty(placement.Curves);
    }

    private static RawBlock ModelSpace(RawCadDocument document) =>
        Assert.Single(document.Blocks, b => b.Kind == RawBlockKind.ModelSpace);

    // The model-space entity under test; a null defect is the conforming R13+ record.
    private static string Entity(Kind kind, Defect? defect, bool preModern = false) => kind switch
    {
        Kind.Line => Record("LINE", "5\n1A\n", ["AcDbLine"],
            "39\n1.5\n10\n7\n20\n-3\n30\n4\n11\n8\n21\n9\n31\n10\n210\n0\n220\n0.6\n230\n0.8\n", defect),
        Kind.Circle => Record("CIRCLE", "5\n1A\n", ["AcDbCircle"],
            "39\n1.5\n10\n7\n20\n-3\n30\n4\n40\n2\n210\n0\n220\n0.6\n230\n0.8\n", defect),
        Kind.Arc => Record("ARC", "5\n1A\n", ["AcDbCircle"],
            "10\n7\n20\n-3\n30\n4\n40\n2\n210\n0\n220\n0.6\n230\n0.8\n", defect, ("AcDbArc", "50\n33\n51\n280\n")),
        Kind.Ellipse => Record("ELLIPSE", "5\n1A\n", ["AcDbEllipse"],
            "10\n7\n20\n-3\n30\n4\n11\n5\n21\n1\n31\n0\n210\n0\n220\n0\n230\n1\n40\n0.5\n41\n0.5\n42\n2.5\n", defect),
        Kind.LightPolyline => Record("LWPOLYLINE", "5\n1A\n", ["AcDbPolyline"],
            "90\n2\n70\n1\n38\n4\n39\n1.5\n10\n1\n20\n2\n42\n0.5\n10\n5\n20\n6\n210\n0\n220\n0.6\n230\n0.8\n", defect),
        Kind.Insert => Record("INSERT", "5\n1A\n", ["AcDbBlockReference"],
            "2\nB\n10\n7\n20\n-3\n30\n4\n41\n2\n42\n3\n43\n4\n50\n30\n210\n0\n220\n0.6\n230\n0.8\n", defect),
        Kind.ArrayInsert => Record("INSERT", "5\n1A\n", ["AcDbMInsertBlock"],
            "2\nB\n10\n7\n20\n-3\n30\n4\n41\n2\n42\n3\n43\n4\n50\n30\n70\n3\n71\n2\n44\n5\n45\n6\n210\n0\n220\n0.6\n230\n0.8\n",
            defect),
        Kind.Polyline2D => Polyline("AcDb2dPolyline", "AcDb2dVertex", 1, 0, defect, preModern),
        _ => Polyline("AcDb3dPolyline", "AcDb3dPolylineVertex", 9, 32, defect, preModern),
    };

    // A pre-R13 drawing has no markers anywhere. A modern case keeps conforming vertices and alters the header.
    private static string Polyline(string type, string vertexType, int flags, int vertexFlags, Defect? defect,
        bool preModern)
    {
        string Vertex(string handle, int x, int y) => Record("VERTEX", $"5\n{handle}\n330\n20\n",
            ["AcDbVertex", vertexType], FormattableString.Invariant($"10\n{x}\n20\n{y}\n30\n4\n70\n{vertexFlags}\n"),
            preModern ? Defect.None : null);

        return Record("POLYLINE", "5\n20\n", [type],
                FormattableString.Invariant($"66\n1\n10\n0\n20\n0\n30\n4\n70\n{flags}\n"), defect) +
            Vertex("21", 1, 2) + Vertex("22", 5, 6) + "0\nSEQEND\n5\n23\n330\n20\n8\n0\n";
    }

    private static string Record(string type, string identity, string[] markers, string geometry, Defect? defect,
        (string Marker, string Groups)? second = null)
    {
        string Marker(string name) => $"100\n{name}\n";
        var text = new StringBuilder($"0\n{type}\n{identity}");
        if (defect != Defect.None)
            text.Append(Marker("AcDbEntity"));
        text.Append("8\n0\n");
        string types = string.Concat(markers.Select(Marker));
        text.Append(defect switch
        {
            null or Defect.Foreign => types,
            Defect.Wrong => string.Concat(markers.SkipLast(1).Select(Marker)) + Marker("AcDbText"),
            Defect.Doubled => types + Marker(markers[^1]),
            _ => "",
        });
        text.Append(geometry);
        if (defect == Defect.Late)
            text.Append(types);
        if (second is { } tail)
        {
            if (defect is null or Defect.Wrong or Defect.Doubled or Defect.Foreign)
                text.Append(Marker(tail.Marker));
            text.Append(tail.Groups);
            if (defect == Defect.Late)
                text.Append(Marker(tail.Marker));
        }
        if (defect == Defect.Foreign)
            text.Append(Marker("AcDbText"));
        return text.ToString();
    }

    private static string Block(Defect? defect) =>
        Record("BLOCK", "5\n30\n", ["AcDbBlockBegin"], "2\nB\n70\n0\n10\n2\n20\n3\n30\n4\n3\nB\n1\n\n", defect) +
        ModernLine(0, 0, 1, 1, "31") + "0\nENDBLK\n5\n32\n100\nAcDbEntity\n8\n0\n100\nAcDbBlockEnd\n";

    private static string Drawing(string? version, string entities, string? blocks = null)
    {
        string header = version is null ? "" : $"0\nSECTION\n2\nHEADER\n9\n$ACADVER\n1\n{version}\n0\nENDSEC\n";
        bool modern = version is not null && string.CompareOrdinal(version, "AC1012") >= 0;
        // The target of the references under test follows the rules of the drawing version.
        blocks ??= Block(modern ? null : Defect.None);
        return $"999\nFixture\n{header}0\nSECTION\n2\nBLOCKS\n{blocks}0\nENDSEC\n" +
            $"0\nSECTION\n2\nENTITIES\n{entities}0\nENDSEC\n0\nEOF\n";
    }

    private static CadReadResult Read(string? version, string entity, bool binary)
    {
        string text = Drawing(version, entity);
        if (!binary)
            return CadImportTestDrawing.Read(text);
        bool legacy = version == "AC1009";
        // The binary writer has no comment group in the R13+ code layout.
        if (!legacy)
            text = text["999\nFixture\n".Length..];
        return CadReaders.CreateDefault().Read(new MemoryStream(CadImportSourceTests.Binary(text, legacy)), CadFormat.Dxf,
            TestContext.Current.CancellationToken);
    }
}
