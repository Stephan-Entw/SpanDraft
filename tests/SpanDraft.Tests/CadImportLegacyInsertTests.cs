using System.Text;
using SpanDraft.Import;
using Xunit;

namespace SpanDraft.Tests;

// The placement of a pre-R13 DXF INSERT comes from its source record, whatever the group order. ACadSharp 3.8.60
// keeps or drops these groups depending on where the array counts appear. That format has no subclass markers.
public sealed class CadImportLegacyInsertTests
{
    // Every placement group with a value that differs from its default.
    private static readonly (int Code, string Value)[] Full =
    [
        (2, "B"), (10, "7"), (20, "-3"), (30, "4"), (41, "2"), (42, "3"), (43, "4"), (50, "30"),
        (70, "3"), (71, "2"), (44, "5"), (45, "6"), (210, "0"), (220, "0.6"), (230, "0.8"),
    ];

    public enum Order { Documented, Reversed, CountsFirst, CountsAfterPoint, NormalFirst, NameLast, Interleaved }

    private static (int Code, string Value)[] Arrange(Order order)
    {
        int[] counts = [70, 71, 44, 45];
        return order switch
        {
            Order.Reversed => [.. Full.Reverse()],
            Order.CountsFirst => [.. Full.OrderBy(g => counts.Contains(g.Code) ? 0 : 1)],
            Order.CountsAfterPoint => [.. Full.OrderBy(g => g.Code is 2 or 10 or 20 or 30 ? 0 : counts.Contains(g.Code) ? 1 : 2)],
            Order.NormalFirst => [.. Full.OrderBy(g => g.Code >= 210 ? 0 : 1)],
            Order.NameLast => [.. Full.OrderBy(g => g.Code == 2 ? 1 : 0)],
            Order.Interleaved => [.. Full.Where((_, i) => i % 2 == 1), .. Full.Where((_, i) => i % 2 == 0)],
            _ => Full,
        };
    }

    public static TheoryData<string?, Order, bool> Orders()
    {
        var data = new TheoryData<string?, Order, bool>();
        foreach (var order in Enum.GetValues<Order>())
        {
            foreach (var version in new[] { null, "AC1006", "AC1009" })
                data.Add(version, order, false);
            data.Add("AC1006", order, true);
            data.Add("AC1009", order, true);
        }
        return data;
    }

    [Theory]
    [MemberData(nameof(Orders))]
    public void TheStoredPlacementDoesNotDependOnTheGroupOrder(string? version, Order order, bool binary)
    {
        var result = Read(version, Insert(Arrange(order)), binary);

        var entity = Assert.Single(ModelEntities(result));
        Assert.Equal(RawSupport.Extracted, entity.Support);
        var insert = Assert.IsType<RawInsert>(entity.Geometry);
        Assert.Equal(new RawPoint(7, -3, 4), insert.InsertionPoint);
        Assert.Equal(new RawLocation(new(7, -3, 4), RawFrame.Object), entity.Location);
        Assert.Equal(new RawVector(2, 3, 4), insert.Scale);
        AssertDegrees(30, insert.Rotation);
        Assert.Equal(new RawVector(0, 0.6, 0.8), insert.Normal);
        Assert.Equal((2, 3, 6d, 5d), (insert.Rows, insert.Columns, insert.RowSpacing, insert.ColumnSpacing));
        Assert.Equal((RawReferenceStatus.Resolved, "B"), (insert.Reference.Status, insert.Reference.Name));

        // Ax = (-1, 0, 0) and Ay = (0, -0.8, 0.6) for this normal; scale and rotation apply to the block line,
        // rotation to the cell offsets.
        var lines = Placed(result).Curves.Cast<PlacedLine>().ToArray();
        Assert.Equal(6, lines.Length);
        double root = Math.Sqrt(3);
        AssertPoint((-7, 4.8, 1.4), lines[0].Start);
        AssertPoint((-7 - root, 4, 2), lines[0].End);
        AssertPoint((-4 - 5 * root, 0.8 - 2.4 * root, 4.4 + 1.8 * root), lines[5].Start);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("AC1006")]
    [InlineData("AC1009")]
    public void AbsentOptionalGroupsTakeTheFormatDefaults(string? version)
    {
        var result = Read(version, Insert([(2, "B"), (10, "7"), (20, "-3")]));

        var entity = Assert.Single(ModelEntities(result));
        Assert.Equal(RawSupport.Extracted, entity.Support);
        var insert = Assert.IsType<RawInsert>(entity.Geometry);
        Assert.Equal(new RawPoint(7, -3, 0), insert.InsertionPoint);
        Assert.Equal(new RawVector(1, 1, 1), insert.Scale);
        Assert.Equal(0, insert.Rotation.Value);
        Assert.Equal(new RawVector(0, 0, 1), insert.Normal);
        Assert.Equal((1, 1, 0d, 0d), (insert.Rows, insert.Columns, insert.RowSpacing, insert.ColumnSpacing));
        var line = Assert.IsType<PlacedLine>(Assert.Single(Placed(result).Curves));
        AssertPoint((7, -3, 0), line.Start);
        AssertPoint((8, -3, 0), line.End);
    }

    [Theory]
    [InlineData(30)]
    [InlineData(41)]
    [InlineData(42)]
    [InlineData(43)]
    [InlineData(50)]
    [InlineData(70)]
    [InlineData(71)]
    [InlineData(44)]
    [InlineData(45)]
    [InlineData(210)]
    public void EachAbsentOptionalValueIsDefaultedAlone(int omitted)
    {
        // The normal is one value.
        var groups = Arrange(Order.CountsFirst)
            .Where(g => omitted == 210 ? g.Code < 210 : g.Code != omitted).ToArray();

        var insert = Assert.IsType<RawInsert>(Assert.Single(ModelEntities(Read("AC1006", Insert(groups)))).Geometry);

        double Kept(int code, double value, double absent) => omitted == code ? absent : value;
        Assert.Equal(new RawPoint(7, -3, Kept(30, 4, 0)), insert.InsertionPoint);
        Assert.Equal(new RawVector(Kept(41, 2, 1), Kept(42, 3, 1), Kept(43, 4, 1)), insert.Scale);
        AssertDegrees(Kept(50, 30, 0), insert.Rotation);
        Assert.Equal(omitted == 210 ? new RawVector(0, 0, 1) : new RawVector(0, 0.6, 0.8), insert.Normal);
        Assert.Equal(((int)Kept(71, 2, 1), (int)Kept(70, 3, 1), Kept(45, 6, 0), Kept(44, 5, 0)),
            (insert.Rows, insert.Columns, insert.RowSpacing, insert.ColumnSpacing));
    }

    public static TheoryData<int> PlacementGroups() =>
        [10, 20, 30, 41, 42, 43, 50, 70, 71, 44, 45, 210, 220, 230];

    [Theory]
    [MemberData(nameof(PlacementGroups))]
    public void ARepeatedPlacementGroupIsNotGuessed(int code)
    {
        var groups = Full.SelectMany(g => g.Code == code ? new[] { g, g } : [g]).ToArray();

        AssertRefused(Read("AC1006", Insert(groups)), $"DXF group {code}");
        AssertRefused(Read("AC1009", Insert([.. groups.Reverse()])), $"DXF group {code}");
    }

    [Theory]
    [InlineData(10)]
    [InlineData(20)]
    [InlineData(210)]
    [InlineData(220)]
    [InlineData(230)]
    public void APartialPointOrNormalIsNotGuessed(int code)
    {
        var groups = Full.Where(g => g.Code != code).ToArray();

        AssertRefused(Read("AC1006", Insert(groups)), $"DXF group {code}");
        AssertRefused(Read(null, Insert(groups)), $"DXF group {code}");
    }

    [Theory]
    [InlineData(10, "x")]
    [InlineData(20, "NaN")]
    [InlineData(30, "x")]
    [InlineData(41, "x")]
    [InlineData(41, "0")]
    [InlineData(42, "0")]
    [InlineData(43, "0")]
    [InlineData(50, "")]
    [InlineData(44, "x")]
    [InlineData(70, "0")]
    [InlineData(71, "0")]
    [InlineData(70, "2.5")]
    [InlineData(71, "40000")]
    public void AnInvalidPlacementValueIsNotReplaced(int code, string value)
    {
        var groups = Full.Select(g => g.Code == code ? (g.Code, value) : g).ToArray();

        AssertRefused(Read("AC1006", Insert(groups)), $"DXF group {code}");
    }

    public static TheoryData<string?, string, bool, bool> MarkedRecords()
    {
        var data = new TheoryData<string?, string, bool, bool>();
        string[] markers =
        [
            "AcDbEntity", "AcDbBlockReference", "AcDbEntity AcDbBlockReference", "AcDbEntity AcDbMInsertBlock",
            "AcDbSomethingElse",
        ];
        foreach (var set in markers)
            foreach (var array in new[] { false, true })
            {
                foreach (var version in new[] { null, "AC1006", "AC1009" })
                    data.Add(version, set, array, false);
                data.Add("AC1009", set, array, true);
            }
        return data;
    }

    [Theory]
    [MemberData(nameof(MarkedRecords))]
    public void APreModernInsertWithSubclassMarkersIsRefused(string? version, string markers, bool array, bool binary)
    {
        var names = markers.Split(' ');
        var record = new StringBuilder("0\nINSERT\n");
        if (names[0] == "AcDbEntity")
            record.Append("100\nAcDbEntity\n");
        record.Append("8\n0\n");
        foreach (var name in names.Where(n => n != "AcDbEntity"))
            record.Append("100\n").Append(name).Append('\n');
        foreach (var (code, value) in Full.Where(g => array || g.Code is not (70 or 71 or 44 or 45)))
            record.Append(code).Append('\n').Append(value).Append('\n');
        // A conforming neighbor keeps its placement.
        record.Append(Insert([(2, "B"), (10, "100"), (20, "0")]));

        AssertRefused(Read(version, record.ToString(), binary), "DXF subclass markers", neighbors: 1);
    }

    [Fact]
    public void ATrailingMarkerRefusesThePreModernInsertToo()
    {
        var result = Read("AC1009", Insert(Full) + "100\nAcDbBlockReference\n");

        AssertRefused(result, "DXF subclass markers");
    }

    private static string Insert(IEnumerable<(int Code, string Value)> groups) =>
        "0\nINSERT\n8\n0\n" + string.Concat(groups.Select(g => $"{g.Code}\n{g.Value}\n"));

    // The block holds a unit line along X with the base point at the origin.
    private static CadReadResult Read(string? version, string entities, bool binary = false)
    {
        string header = version is null ? "" : $"0\nSECTION\n2\nHEADER\n9\n$ACADVER\n1\n{version}\n0\nENDSEC\n";
        const string block = "0\nBLOCK\n8\n0\n2\nB\n70\n0\n10\n0\n20\n0\n3\nB\n1\n\n" +
            "0\nLINE\n8\n0\n10\n0\n20\n0\n11\n1\n21\n0\n0\nENDBLK\n8\n0\n";
        string text = $"999\nFixture\n{header}0\nSECTION\n2\nBLOCKS\n{block}0\nENDSEC\n" +
            $"0\nSECTION\n2\nENTITIES\n{entities}0\nENDSEC\n0\nEOF\n";
        if (!binary)
            return CadImportTestDrawing.Read(text);
        return CadReaders.CreateDefault().Read(new MemoryStream(CadImportSourceTests.Binary(text, legacy: true)),
            CadFormat.Dxf, TestContext.Current.CancellationToken);
    }

    private static RawEntity[] ModelEntities(CadReadResult result)
    {
        var document = Assert.IsType<RawCadDocument>(result.Document);
        var model = Assert.Single(document.Blocks, b => b.Kind == RawBlockKind.ModelSpace);
        return [.. document.Entities.Where(e => e.Block == model.Id)];
    }

    // The first model-space entity is under test; each neighbor places one line.
    private static void AssertRefused(CadReadResult result, string field, int neighbors = 0)
    {
        var entities = ModelEntities(result);
        Assert.Equal(1 + neighbors, entities.Length);
        var entity = entities[0];
        Assert.Equal(RawSupport.Incomplete, entity.Support);
        Assert.IsType<RawUnsupported>(entity.Geometry);
        Assert.Null(entity.Location);
        Assert.Contains(result.Diagnostics, d => d.Scope.Entity == entity.Id && d.Code == CadDiagnosticCode.InvalidField &&
            d.Impact == CadImpact.GeometryUnavailable && d.Scope.Field == field);

        var placement = Placed(result);
        Assert.Equal(PlacedEntityState.Unavailable, Assert.Single(placement.Entities, e => e.Id.Entity == entity.Id).State);
        Assert.DoesNotContain(placement.Entities, e => e.Id.Path.Any(i => i.Insert == entity.Id));
        Assert.Equal(neighbors, placement.Curves.Length);
    }

    private static CadPlacementResult Placed(CadReadResult result) =>
        CadPlacement.Place(Assert.IsType<RawCadDocument>(result.Document), TestContext.Current.CancellationToken);

    private static void AssertDegrees(double degrees, RawAngle angle)
    {
        Assert.Equal(RawAngleUnit.Radians, angle.Unit);
        Assert.Equal(degrees / 180 * Math.PI, angle.Value, tolerance: 4e-15);
    }

    private static void AssertPoint((double X, double Y, double Z) expected, PlacedPoint actual)
    {
        Assert.Equal(expected.X, actual.X, tolerance: 1e-12);
        Assert.Equal(expected.Y, actual.Y, tolerance: 1e-12);
        Assert.Equal(expected.Z, actual.Z, tolerance: 1e-12);
    }
}
