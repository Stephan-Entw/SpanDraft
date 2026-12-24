using SpanDraft.Import;
using Xunit;

namespace SpanDraft.Tests;

// Placement values of pre-R13 DXF records that ACadSharp 3.8.60 does not deliver: the extrusion direction of an
// INSERT that follows its array counts, and group 38, the elevation of drawings before R11.
public sealed class CadImportLegacyPlacementTests
{
    private const string Counts = "70\n3\n71\n2\n44\n5\n45\n6\n";
    private const string Tilted = "210\n0\n220\n0.6\n230\n0.8\n";
    private const string Position = "2\nB\n10\n7\n20\n-3\n30\n4\n";

    public enum Kind { Line, Circle, Arc, Insert, ArrayInsert }

    [Theory]
    [InlineData("AC1006", false)]
    [InlineData("AC1006", true)]
    [InlineData("AC1009", false)]
    [InlineData("AC1009", true)]
    public void APreModernArrayInsertKeepsItsExtrusionDirection(string version, bool binary)
    {
        var result = Read(version, Record("INSERT", Position + Counts + Tilted), binary);

        var insert = Assert.IsType<RawInsert>(Verified(result, "INSERT").Geometry);
        Assert.Equal(new RawVector(0, 0.6, 0.8), insert.Normal);
        Assert.Equal(new RawPoint(7, -3, 4), insert.InsertionPoint);
        Assert.Equal((2, 3, 6d, 5d), (insert.Rows, insert.Columns, insert.RowSpacing, insert.ColumnSpacing));

        // The arbitrary axis algorithm gives Ax = (-1, 0, 0) and Ay = (0, -0.8, 0.6) for this normal.
        var lines = Lines(result);
        Assert.Equal(6, lines.Length);
        AssertPoint((-7, 4.8, 1.4), lines[0].Start);
        AssertPoint((-8, 4.8, 1.4), lines[0].End);
        AssertPoint((-17, 0, 5), lines[5].Start);
    }

    [Theory]
    [InlineData("AC1006", "")]
    [InlineData("AC1006", Counts)]
    [InlineData("AC1009", "")]
    [InlineData("AC1009", Counts)]
    public void APreModernInsertWithoutAnExtrusionTakesTheFormatDefault(string version, string counts)
    {
        var result = Read(version, Record("INSERT", Position + counts));

        var insert = Assert.IsType<RawInsert>(Verified(result, "INSERT").Geometry);
        Assert.Equal(new RawVector(0, 0, 1), insert.Normal);
        AssertPoint((7, -3, 4), Lines(result)[0].Start);
    }

    // Controls: the reader already delivers these.
    [Theory]
    [InlineData("AC1006")]
    [InlineData("AC1009")]
    public void APreModernSingleInsertKeepsItsExtrusionDirection(string version)
    {
        var result = Read(version, Record("INSERT", Position + Tilted));

        Assert.Equal(new RawVector(0, 0.6, 0.8), Assert.IsType<RawInsert>(Verified(result, "INSERT").Geometry).Normal);
        AssertPoint((-7, 4.8, 1.4), Assert.Single(Lines(result)).Start);
    }

    [Theory]
    [InlineData("AC1015", "AcDbBlockReference", "")]
    [InlineData("AC1015", "AcDbMInsertBlock", Counts)]
    [InlineData("AC1032", "AcDbMInsertBlock", Counts)]
    public void AModernInsertKeepsItsExtrusionDirection(string version, string marker, string counts)
    {
        var result = Read(version,
            $"0\nINSERT\n5\n1A\n100\nAcDbEntity\n8\n0\n100\n{marker}\n" + Position + counts + Tilted);

        Assert.Equal(new RawVector(0, 0.6, 0.8), Assert.IsType<RawInsert>(Verified(result, "INSERT").Geometry).Normal);
        AssertPoint((-7, 4.8, 1.4), Lines(result)[0].Start);
    }

    public static TheoryData<string, string, string, int> UnusableExtrusions()
    {
        var data = new TheoryData<string, string, string, int>();
        foreach (var version in new[] { "AC1006", "AC1009" })
            foreach (var counts in new[] { "", Counts })
            {
                data.Add(version, counts, "220\n0.6\n230\n0.8\n", 210);
                data.Add(version, counts, "210\n0\n230\n0.8\n", 220);
                data.Add(version, counts, "210\n0\n220\n0.6\n", 230);
                data.Add(version, counts, "230\n0.8\n", 210);
                data.Add(version, counts, "210\n0\n210\n0\n220\n0.6\n230\n0.8\n", 210);
                data.Add(version, counts, "210\n0\n220\n0.6\n230\n0.8\n230\n1\n", 230);
                data.Add(version, counts, "210\n0\n220\nx\n230\n0.8\n", 220);
                data.Add(version, counts, "210\n0\n220\n0.6\n230\nNaN\n", 230);
            }
        return data;
    }

    [Theory]
    [MemberData(nameof(UnusableExtrusions))]
    public void APartialOrAmbiguousExtrusionIsNotGuessed(string version, string counts, string extrusion, int group) =>
        AssertRefused(Read(version, Record("INSERT", Position + counts + extrusion)), "INSERT", group);

    public static TheoryData<string?, Kind, bool> Elevated()
    {
        var data = new TheoryData<string?, Kind, bool>();
        foreach (var kind in Enum.GetValues<Kind>())
        {
            foreach (var version in new[] { null, "AC1002", "AC1004", "AC1006" })
                data.Add(version, kind, false);
            data.Add("AC1006", kind, true);
        }
        return data;
    }

    [Theory]
    [MemberData(nameof(Elevated))]
    public void AnElevationBeforeR11IsAppliedToTheDefiningPoints(string? version, Kind kind, bool binary)
    {
        var result = Read(version, Planar(kind, "38\n5\n"), binary);

        var entity = Verified(result, TypeName(kind));
        var points = entity.Geometry switch
        {
            RawLine line => new[] { line.Start, line.End },
            RawArc arc => [arc.Center],
            RawCircle circle => [circle.Center],
            RawInsert insert => [insert.InsertionPoint],
            _ => [],
        };
        Assert.Equal(kind == Kind.Line ? [new RawPoint(1, 2, 5), new RawPoint(3, 4, 5)] : [new RawPoint(1, 2, 5)], points);
        Assert.Equal(new RawPoint(1, 2, 5), entity.Location!.Value.Point);
        if (entity.Geometry is RawInsert array)
            Assert.Equal(kind == Kind.ArrayInsert ? (2, 3) : (1, 1), (array.Rows, array.Columns));

        var curve = Placed(result).Curves[0];
        Assert.Equal(5, curve is PlacedLine placed ? placed.Start.Z : ((PlacedConic)curve).Center.Z);
    }

    [Fact]
    public void AnElevationBeforeR11LiesAlongTheExtrusionDirection()
    {
        var result = Read("AC1006", Record("CIRCLE", "38\n5\n10\n1\n20\n2\n40\n2\n210\n0\n220\n0\n230\n-1\n"));

        Assert.Equal(new RawPoint(1, 2, 5), Assert.IsType<RawCircle>(Verified(result, "CIRCLE").Geometry).Center);
        AssertPoint((-1, 2, -5), Assert.IsType<PlacedConic>(Assert.Single(Placed(result).Curves)).Center);
    }

    [Theory]
    [InlineData(Kind.Line)]
    [InlineData(Kind.Circle)]
    [InlineData(Kind.Arc)]
    [InlineData(Kind.Insert)]
    public void AZeroElevationChangesNothing(Kind kind)
    {
        var result = Read("AC1006", Planar(kind, "38\n0\n30\n4\n"));

        Assert.Equal(4, Verified(result, TypeName(kind)).Location!.Value.Point.Z);
    }

    public static TheoryData<string?, Kind, string> UnusableElevations()
    {
        var data = new TheoryData<string?, Kind, string>();
        foreach (var kind in Enum.GetValues<Kind>())
        {
            // A stored Z coordinate next to a nonzero elevation, a repeated elevation and an unreadable one.
            data.Add("AC1006", kind, "38\n5\n30\n0\n");
            data.Add(null, kind, "38\n5\n30\n5\n");
            data.Add("AC1006", kind, "38\n5\n38\n5\n");
            data.Add("AC1006", kind, "38\n0\n38\n5\n");
            data.Add("AC1002", kind, "38\nx\n");
            // R11 and R12 have no elevation group.
            data.Add("AC1009", kind, "38\n5\n");
        }
        data.Add("AC1006", Kind.Line, "38\n5\n31\n0\n");
        return data;
    }

    [Theory]
    [MemberData(nameof(UnusableElevations))]
    public void AnElevationThatCannotBeAppliedIsNotDropped(string? version, Kind kind, string elevation) =>
        AssertRefused(Read(version, Planar(kind, elevation)), TypeName(kind), 38);

    [Theory]
    [InlineData(null, "38\n5\n", "")]
    [InlineData(null, "", "38\n5\n")]
    [InlineData("AC1009", "38\n5\n", "")]
    [InlineData("AC1009", "", "38\n5\n")]
    public void APolylineWithAnElevationGroupIsIncomplete(string? version, string header, string vertex)
    {
        string Vertex(int x) => $"0\nVERTEX\n8\n0\n{vertex}10\n{x}\n20\n2\n";

        var result = Read(version, Record("POLYLINE", header + "66\n1\n70\n0\n") + Vertex(1) + Vertex(3) +
            "0\nSEQEND\n8\n0\n");

        AssertRefused(result, "POLYLINE", 38);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("AC1006")]
    [InlineData("AC1009")]
    public void ABlockWithAnElevationGroupHasNoUsableBasePoint(string? version)
    {
        var result = Read(version, Record("INSERT", "2\nB\n10\n1\n20\n2\n"), block: Block("38\n5\n"));

        var document = Assert.IsType<RawCadDocument>(result.Document);
        var block = Assert.Single(document.Blocks, b => b.Name == "B");
        Assert.False(block.BasePoint.HasValue);
        Assert.Contains(result.Diagnostics, d => d.Scope.Block == block.Id && d.Code == CadDiagnosticCode.InvalidField &&
            d.Impact == CadImpact.GeometryUnavailable && d.Scope.Field == "DXF group 38");
        Assert.Empty(Placed(result).Curves);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("AC1006")]
    [InlineData("AC1009")]
    public void APreModernLightweightPolylineKeepsItsElevation(string? version)
    {
        var result = Read(version, Record("LWPOLYLINE", "38\n5\n90\n2\n70\n0\n10\n1\n20\n2\n10\n3\n20\n4\n"));

        Assert.Equal(5, Assert.IsType<RawPolyline>(Verified(result, "LWPOLYLINE").Geometry).Elevation.Value);
        Assert.Equal(5, Assert.IsType<PlacedLine>(Assert.Single(Placed(result).Curves)).Start.Z);
    }

    private static string TypeName(Kind kind) => kind switch
    {
        Kind.Line => "LINE",
        Kind.Circle => "CIRCLE",
        Kind.Arc => "ARC",
        _ => "INSERT",
    };

    // A planar record whose depth is given only by the supplied groups.
    private static string Planar(Kind kind, string depth) => Record(TypeName(kind), depth + kind switch
    {
        Kind.Line => "10\n1\n20\n2\n11\n3\n21\n4\n",
        Kind.Circle => "10\n1\n20\n2\n40\n2\n",
        Kind.Arc => "10\n1\n20\n2\n40\n2\n50\n0\n51\n90\n",
        Kind.Insert => "2\nB\n10\n1\n20\n2\n",
        _ => "2\nB\n10\n1\n20\n2\n" + Counts,
    });

    private static string Record(string type, string groups) => $"0\n{type}\n8\n0\n{groups}";

    // A unit line along X with the base point at the origin.
    private static string Block(string elevation = "") =>
        $"0\nBLOCK\n8\n0\n{elevation}2\nB\n70\n0\n10\n0\n20\n0\n3\nB\n1\n\n" +
        "0\nLINE\n8\n0\n10\n0\n20\n0\n11\n1\n21\n0\n0\nENDBLK\n8\n0\n";

    private static CadReadResult Read(string? version, string entities, bool binary = false, string? block = null)
    {
        string header = version is null ? "" : $"0\nSECTION\n2\nHEADER\n9\n$ACADVER\n1\n{version}\n0\nENDSEC\n";
        bool modern = version is not null && string.CompareOrdinal(version, "AC1012") >= 0;
        block ??= modern
            ? "0\nBLOCK\n5\n30\n100\nAcDbEntity\n8\n0\n100\nAcDbBlockBegin\n2\nB\n70\n0\n10\n0\n20\n0\n30\n0\n3\nB\n1\n\n" +
                CadImportTestDrawing.ModernLine(0, 0, 1, 0, "31") +
                "0\nENDBLK\n5\n32\n100\nAcDbEntity\n8\n0\n100\nAcDbBlockEnd\n"
            : Block();
        string text = $"999\nFixture\n{header}0\nSECTION\n2\nBLOCKS\n{block}0\nENDSEC\n" +
            $"0\nSECTION\n2\nENTITIES\n{entities}0\nENDSEC\n0\nEOF\n";
        if (!binary)
            return CadImportTestDrawing.Read(text);
        return CadReaders.CreateDefault().Read(new MemoryStream(CadImportSourceTests.Binary(text, legacy: true)),
            CadFormat.Dxf, TestContext.Current.CancellationToken);
    }

    private static RawEntity ModelEntity(CadReadResult result, string type)
    {
        var document = Assert.IsType<RawCadDocument>(result.Document);
        var model = Assert.Single(document.Blocks, b => b.Kind == RawBlockKind.ModelSpace);
        return Assert.Single(document.Entities, e => e.Origin.SourceType == type && e.Block == model.Id);
    }

    private static RawEntity Verified(CadReadResult result, string type)
    {
        var entity = ModelEntity(result, type);
        Assert.Equal(RawSupport.Extracted, entity.Support);
        return entity;
    }

    private static void AssertRefused(CadReadResult result, string type, int group)
    {
        var entity = ModelEntity(result, type);
        Assert.Equal(RawSupport.Incomplete, entity.Support);
        Assert.IsType<RawUnsupported>(entity.Geometry);
        Assert.Null(entity.Location);
        Assert.Contains(result.Diagnostics, d => d.Scope.Entity == entity.Id && d.Code == CadDiagnosticCode.InvalidField &&
            d.Impact == CadImpact.GeometryUnavailable && d.Scope.Field == $"DXF group {group}");
        var placement = Placed(result);
        Assert.Equal(PlacedEntityState.Unavailable, Assert.Single(placement.Entities, e => e.Id.Entity == entity.Id).State);
        Assert.Empty(placement.Curves);
    }

    private static CadPlacementResult Placed(CadReadResult result) =>
        CadPlacement.Place(Assert.IsType<RawCadDocument>(result.Document), TestContext.Current.CancellationToken);

    private static PlacedLine[] Lines(CadReadResult result) => [.. Placed(result).Curves.Cast<PlacedLine>()];

    private static void AssertPoint((double X, double Y, double Z) expected, PlacedPoint actual)
    {
        Assert.Equal(expected.X, actual.X, tolerance: 1e-12);
        Assert.Equal(expected.Y, actual.Y, tolerance: 1e-12);
        Assert.Equal(expected.Z, actual.Z, tolerance: 1e-12);
    }
}
