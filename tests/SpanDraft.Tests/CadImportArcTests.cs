using System.Text;
using SpanDraft.Import;
using Xunit;
using static SpanDraft.Tests.CadImportTestDrawing;

namespace SpanDraft.Tests;

// The geometry of a DXF ARC is read from its own source groups. ACadSharp 3.8.60 loses centre, thickness and
// normal of a pre-R13 ARC without refusing the entity. Unmarked R13+ records are refused, see the marker tests.
public sealed class CadImportArcTests
{
    private static readonly (int Code, string Value)[] Stored =
    [
        (39, "1.5"), (10, "7.25"), (20, "-3.5"), (30, "4.125"), (40, "2.75"), (210, "0"), (220, "0.6"), (230, "0.8"),
        (50, "33.5"), (51, "287.25"),
    ];

    public enum Source { R12, R2000WithoutSubclasses, R2000 }

    [Theory]
    [InlineData(Source.R12, false)]
    [InlineData(Source.R12, true)]
    [InlineData(Source.R2000, false)]
    [InlineData(Source.R2000, true)]
    public void StoredArcGeometryIsTakenFromTheSourceRecord(Source source, bool binary)
    {
        var arc = Assert.Single(Document(Read(source, Arc(source, Stored), binary)).Entities,
            e => e.Origin.SourceType == "ARC");

        Assert.Equal(RawSupport.Extracted, arc.Support);
        var geometry = Assert.IsType<RawArc>(arc.Geometry);
        Assert.Equal(new RawPoint(7.25, -3.5, 4.125), geometry.Center);
        Assert.Equal(2.75, geometry.Radius);
        AssertDegrees(33.5, geometry.Start);
        AssertDegrees(287.25, geometry.End);
        Assert.Equal(new RawVector(0, 0.6, 0.8), geometry.Normal);
        Assert.Equal(1.5, geometry.Thickness);
        Assert.Equal(new RawLocation(new(7.25, -3.5, 4.125), RawFrame.Object), arc.Location);
    }

    [Theory]
    [InlineData(Source.R12)]
    [InlineData(Source.R2000)]
    public void AbsentOptionalArcGroupsTakeTheFormatDefaults(Source source)
    {
        var groups = Stored.Where(g => g.Code is not (30 or 39 or 210 or 220 or 230)).ToArray();

        var arc = Assert.Single(Document(Read(source, Arc(source, groups))).Entities,
            e => e.Origin.SourceType == "ARC");

        Assert.Equal(RawSupport.Extracted, arc.Support);
        var geometry = Assert.IsType<RawArc>(arc.Geometry);
        Assert.Equal(new RawPoint(7.25, -3.5, 0), geometry.Center);
        AssertDegrees(287.25, geometry.End);
        Assert.Equal(new RawVector(0, 0, 1), geometry.Normal);
        Assert.Equal(0, geometry.Thickness);
    }

    [Fact]
    public void EveryHandlelessArcReadsItsOwnRecord()
    {
        static string One(double x, double radius) => FormattableString.Invariant(
            $"0\nARC\n8\n0\n10\n{x}\n20\n{x + 1}\n30\n{x + 2}\n40\n{radius}\n50\n{radius}\n51\n{radius + 90}\n");
        const string circle = "0\nCIRCLE\n8\n0\n10\n50\n20\n60\n30\n0\n40\n9\n";
        string blocks = "0\nBLOCK\n8\n0\n2\nB\n70\n0\n10\n0\n20\n0\n30\n0\n3\nB\n1\n\n" +
            One(100, 3) + circle + One(200, 4) + "0\nENDBLK\n8\n0\n";
        string entities = One(300, 5) + circle + One(400, 6) + "0\nINSERT\n8\n0\n2\nB\n10\n0\n20\n0\n30\n0\n";

        var document = Document(CadImportTestDrawing.Read(Legacy(entities, blocks)));

        var arcs = document.Entities.Where(e => e.Origin.SourceType == "ARC").ToArray();
        Assert.All(arcs, a => Assert.Equal(RawSupport.Extracted, a.Support));
        Assert.Equal(
            [("B", 100d, 3d), ("B", 200d, 4d), ("*Model_Space", 300d, 5d), ("*Model_Space", 400d, 6d)],
            arcs.Select(a => (document.Blocks.Single(b => b.Id == a.Block).Name,
                ((RawArc)a.Geometry).Center.X, ((RawArc)a.Geometry).Radius)).OrderBy(a => a.Item2));
        foreach (var arc in arcs.Select(a => (RawArc)a.Geometry))
        {
            Assert.Equal(new RawPoint(arc.Center.X, arc.Center.X + 1, arc.Center.X + 2), arc.Center);
            AssertDegrees(arc.Radius, arc.Start);
            AssertDegrees(arc.Radius + 90, arc.End);
        }
    }

    public static TheoryData<Source, int> RepeatedGroups()
    {
        var data = new TheoryData<Source, int>();
        foreach (var source in Enum.GetValues<Source>())
            foreach (var (code, _) in Stored)
                data.Add(source, code);
        return data;
    }

    [Theory]
    [MemberData(nameof(RepeatedGroups))]
    public void ARepeatedArcGroupIsNotGuessed(Source source, int code)
    {
        var groups = Stored.SelectMany(g => g.Code == code ? new[] { g, (g.Code, "0.25") } : [g]).ToArray();

        AssertRefused(Read(source, Arc(source, groups) + Sentinel(source)), code);
    }

    [Theory]
    [InlineData(Source.R12, "10", 10)]
    [InlineData(Source.R12, "20", 20)]
    [InlineData(Source.R12, "40", 40)]
    [InlineData(Source.R12, "50", 50)]
    [InlineData(Source.R12, "51", 51)]
    [InlineData(Source.R2000WithoutSubclasses, "51", 51)]
    [InlineData(Source.R12, "210", 210)]
    [InlineData(Source.R12, "220", 220)]
    [InlineData(Source.R12, "230", 230)]
    [InlineData(Source.R12, "220 230", 220)]
    [InlineData(Source.R12, "210 220", 210)]
    [InlineData(Source.R2000WithoutSubclasses, "230", 230)]
    [InlineData(Source.R2000, "210", 210)]
    public void AMissingRequiredOrPartialArcGroupIsNotGuessed(Source source, string omitted, int reported)
    {
        var codes = omitted.Split(' ').Select(int.Parse).ToArray();
        var groups = Stored.Where(g => !codes.Contains(g.Code)).ToArray();

        AssertRefused(Read(source, Arc(source, groups) + Sentinel(source)), reported);
    }

    [Theory]
    [InlineData(10, "x")]
    [InlineData(30, "x")]
    [InlineData(39, "1.5 2")]
    [InlineData(40, "-2")]
    [InlineData(50, "")]
    [InlineData(210, "x")]
    [InlineData(230, "NaN")]
    public void AnUnreadableArcGroupIsNotGuessed(int code, string value)
    {
        var groups = Stored.Select(g => g.Code == code ? (g.Code, value) : g).ToArray();

        AssertRefused(Read(Source.R12, Arc(Source.R12, groups) + Line(0, 0, 1, 1)), code);
    }

    private static void AssertRefused(CadReadResult result, int code)
    {
        var document = Document(result);
        var arc = Assert.Single(document.Entities, e => e.Origin.SourceType == "ARC");
        Assert.Equal(RawSupport.Incomplete, arc.Support);
        Assert.IsType<RawUnsupported>(arc.Geometry);
        Assert.Null(arc.Location);
        Assert.Contains(result.Diagnostics, d => d.Code == CadDiagnosticCode.InvalidField &&
            d.Impact == CadImpact.GeometryUnavailable && d.Scope.Entity == arc.Id && d.Scope.Field == $"DXF group {code}");
        Assert.Contains(document.Entities, e => e.Geometry is RawLine);
    }

    // An unaffected neighbor in the form its drawing version requires.
    private static string Sentinel(Source source) => source == Source.R12 ? Line(0, 0, 1, 1) : ModernLine(0, 0, 1, 1);

    private static void AssertDegrees(double degrees, RawAngle angle)
    {
        Assert.Equal(RawAngleUnit.Radians, angle.Unit);
        Assert.Equal(degrees / 180 * Math.PI, angle.Value, tolerance: 4e-15);
    }

    private static string Arc(Source source, IReadOnlyList<(int Code, string Value)> groups)
    {
        var text = new StringBuilder("0\nARC\n");
        if (source != Source.R12)
            text.Append("5\n1A\n");
        if (source == Source.R2000)
            text.Append("100\nAcDbEntity\n");
        text.Append("8\n0\n");
        if (source == Source.R2000)
            text.Append("100\nAcDbCircle\n");
        foreach (var (code, value) in groups.Where(g => g.Code is not (50 or 51)))
            text.Append(code).Append('\n').Append(value).Append('\n');
        if (source == Source.R2000)
            text.Append("100\nAcDbArc\n");
        foreach (var (code, value) in groups.Where(g => g.Code is 50 or 51))
            text.Append(code).Append('\n').Append(value).Append('\n');
        return text.ToString();
    }

    private static CadReadResult Read(Source source, string entities, bool binary = false)
    {
        string text = source == Source.R12 ? Legacy(entities) : Modern(entities);
        if (!binary)
            return CadImportTestDrawing.Read(text);
        // The binary writer has no comment group in the R13+ code layout.
        if (source != Source.R12)
            text = text["999\nFixture\n".Length..];
        return CadReaders.CreateDefault().Read(
            new MemoryStream(CadImportSourceTests.Binary(text, legacy: source == Source.R12)), CadFormat.Dxf,
            TestContext.Current.CancellationToken);
    }

    private static RawCadDocument Document(CadReadResult result) => Assert.IsType<RawCadDocument>(result.Document);
}
