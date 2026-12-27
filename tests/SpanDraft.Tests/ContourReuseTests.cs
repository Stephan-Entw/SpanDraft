using System.Globalization;
using System.Text;
using System.Text.Json;
using SpanDraft.Core.Sections;
using SpanDraft.Core.Sections.Geometry;
using SpanDraft.Desktop.Libraries;
using SpanDraft.Desktop.Persistence;
using SpanDraft.Desktop.Services;
using SpanDraft.Desktop.State;
using Xunit;
using static SpanDraft.Tests.ProjectTestSupport;

namespace SpanDraft.Tests;

/// <summary>
/// Contours in the section library: a definition that was checked is reused only for exactly the same text, reading on
/// several cores gives what reading on one gives, and the direct writer gives the text of the serializer.
/// </summary>
public sealed class ContourReuseTests
{
    private static ContourSectionDefinition Contour(int seed, int elements = 12, bool hole = true)
    {
        var points = Enumerable.Range(0, elements).Select(i =>
        {
            double angle = 2 * Math.PI * i / elements, radius = .1 + seed * 1.2345678901e-5 + (i % 2 == 0 ? .01 : 0);
            return SectionPoint.FromMeters(radius * Math.Cos(angle), radius * Math.Sin(angle));
        }).ToArray();
        var center = SectionPoint.FromMeters(.01, .02); var start = SectionPoint.FromMeters(.03, .02);
        return new(new SectionGeometry(new SectionContour(points.Select((p, i) => new SectionLine(p, points[(i + 1) % points.Length]))),
            hole ? [new SectionContour([new SectionArc(center, start, start, seed % 2 == 0 ? ArcDirection.Clockwise : ArcDirection.Counterclockwise)])] : []));
    }

    private static UserSectionLibrary Library(int count, int elements = 12, int first = 0) =>
        new(Enumerable.Range(first, count).Select(i => new SectionLibraryEntry($"C{i}", Contour(i, elements))));

    [Theory]
    [InlineData("favorite")]
    [InlineData("rename")]
    [InlineData("group")]
    [InlineData("rename group")]
    [InlineData("delete")]
    [InlineData("duplicate")]
    [InlineData("other geometry")]
    public async Task AChangeOfTheLibraryReadsNoUnchangedContourAgain(string change)
    {
        // Contours of this case only, because the known contours are shared by the whole process.
        int first = 5000 + 100 * change.Sum(c => c);
        var files = new Files(); files.Data["library.json"] = SectionLibraryCodec.Serialize(Library(5, first: first));
        var service = new SectionLibraryService(new SectionLibraryStore(files, "library.json"));
        await service.LoadAsync();
        var before = service.State.Snapshot!.All.ToArray();
        if (change == "rename group") Assert.True((await service.AssignGroupAsync(before[0], new SectionGroupTarget.New("G"))).Succeeded);
        var entry = service.State.Snapshot!.All[0];

        var result = await (change switch
        {
            "favorite" => service.SetFavoriteAsync(entry, true),
            "rename" => service.RenameAsync(entry, "Renamed"),
            "group" => service.AssignGroupAsync(entry, new SectionGroupTarget.New("G")),
            "rename group" => service.RenameGroupAsync(service.State.Snapshot!.Groups[0], "H"),
            "delete" => service.DeleteAsync(entry),
            "duplicate" => service.AddAsync("Copy", entry.Section),
            _ => service.ReplaceDefinitionAsync(entry, entry.Name, Contour(first + 50))
        });

        Assert.True(result.Succeeded);
        // The check of the new file met the very instances that were read at the start: none was calculated again.
        var known = before.Select(e => e.Section).ToHashSet(ReferenceEqualityComparer.Instance);
        var reread = SectionLibraryCodec.Deserialize(files.Content("library.json")!).All;
        Assert.Equal(change == "other geometry" ? 1 : 0, reread.Count(e => !known.Contains(e.Section)));
        Assert.All(reread, e => Assert.True(ProjectState.SectionContentEquals(e.Section, service.State.Snapshot!.Find(e.Name)!.Section)));
    }

    [Fact]
    public void OnlyTheSameTextIsReusedAndAnErrorIsNeverRemembered()
    {
        var reuse = new ContourReuse();
        byte[] text = Encoding.UTF8.GetBytes("[0.1, 0.2]"), similar = Encoding.UTF8.GetBytes("[0.1, 0.20000000000000001]");
        var known = reuse.GetOrRead(text, () => Contour(1));
        Assert.Same(known, reuse.GetOrRead(text, () => throw new InvalidOperationException("Read again.")));
        Assert.NotSame(known, reuse.GetOrRead(similar, () => Contour(1)));
        Assert.Equal(2, reuse.Computed);

        byte[] invalid = Encoding.UTF8.GetBytes("[]");
        for (int i = 0; i < 2; i++) Assert.Throws<ArgumentException>(() => reuse.GetOrRead(invalid, () => throw new ArgumentException("Invalid.")));
        Assert.Equal(4, reuse.Computed);
        Assert.Equal(text.Length + similar.Length, reuse.Size);
        reuse.Clear();
        Assert.Equal(0, reuse.Size);
    }

    [Fact]
    public void TheReuseIsLimitedAndDropsWhatWasNotUsedForTheLongestTime()
    {
        var reuse = new ContourReuse(capacity: 1000);
        var section = Contour(1);
        byte[] Text(int i) => Encoding.UTF8.GetBytes(i.ToString("D100", CultureInfo.InvariantCulture));
        for (int i = 0; i < 200; i++)
        {
            reuse.GetOrRead(Text(i), () => section);
            reuse.GetOrRead(Text(0), () => section);
            Assert.InRange(reuse.Size, 100, 1000);
        }
        // The first one was used all the time and read only once.
        Assert.Equal(200, reuse.Computed);
    }

    [Fact]
    public void TheSameContourAtTheSameTimeIsReadOnce()
    {
        var reuse = new ContourReuse(); byte[] text = [1, 2, 3];
        var found = new ContourSectionDefinition[64];
        Parallel.For(0, found.Length, i => found[i] = reuse.GetOrRead(text, () => { Thread.Sleep(20); return Contour(1); }));
        Assert.Equal(1, reuse.Computed);
        Assert.All(found, f => Assert.Same(found[0], f));
    }

    [Fact]
    public void ReadingOnSeveralCoresKeepsTheOrderAndEveryValue()
    {
        var library = Library(300, elements: 40, first: 900_000);
        byte[] bytes = SectionLibraryCodec.Serialize(library);
        Assert.True(bytes.Length > SectionLibraryCodec.ParallelSize);
        ContourReuse.Shared.Clear();
        var parallel = SectionLibraryCodec.Deserialize(bytes);
        Assert.Equal(library.All.Select(e => e.Name), parallel.All.Select(e => e.Name));
        for (int i = 0; i < library.All.Count; i++)
        {
            var (expected, actual) = ((ContourSectionDefinition)library.All[i].Section, (ContourSectionDefinition)parallel.All[i].Section);
            Assert.True(ProjectState.SectionContentEquals(expected, actual));
            // The derived values are the same to the last bit.
            Assert.Equal(expected.Area, actual.Area);
            Assert.Equal(expected.Axes.Select(a => (a.AxisDesignation, a.SecondMomentOfArea, a.PositiveSectionModulus, a.NegativeSectionModulus)),
                actual.Axes.Select(a => (a.AxisDesignation, a.SecondMomentOfArea, a.PositiveSectionModulus, a.NegativeSectionModulus)));
        }
        Assert.Equal(bytes, SectionLibraryCodec.Serialize(parallel));
    }

    [Fact]
    public void OfSeveralInvalidEntriesAlwaysTheFirstOfTheFileIsReported()
    {
        // The first entry fails late, at the end of a long contour, and all others at once: on several cores they are done first.
        var root = System.Text.Json.Nodes.JsonNode.Parse(SectionLibraryCodec.Serialize(Library(1, elements: 20_000, first: 910_000)))!;
        var elements = root["entries"]![0]!["section"]!["geometry"]!["outer"]!["elements"]!.AsArray();
        elements[^1] = new System.Text.Json.Nodes.JsonObject { ["end"] = new System.Text.Json.Nodes.JsonArray(0, 0), ["direction"] = "sideways" };
        for (int i = 1; i < 200; i++)
            root["entries"]!.AsArray().Add(new System.Text.Json.Nodes.JsonObject { ["name"] = $"E{i}", ["section"] = new System.Text.Json.Nodes.JsonObject { ["type"] = "unknown" } });
        byte[] bytes = Encoding.UTF8.GetBytes(root.ToJsonString());
        for (int i = 0; i < 10; i++)
            Assert.Contains("direction", Assert.Throws<LibraryFormatException>(() => SectionLibraryCodec.Deserialize(bytes)).Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("""{ "name": "A" }""")]
    [InlineData("""{ "name": "A", "section": null }""")]
    [InlineData("""{ "name": "A", "section": { "type": "contour" } }""")]
    [InlineData("""{ "name": "A", "section": { "type": "contour", "geometry": null } }""")]
    [InlineData("""{ "name": "A", "section": { "type": "contour", "geometry": { "outer": null } } }""")]
    [InlineData("""{ "name": null, "section": { "type": "circle", "diameter": 0.1 } }""")]
    [InlineData("""{ "name": "A", "favorite": null, "section": { "type": "circle", "diameter": 0.1 } }""")]
    [InlineData("""{ "name": "A", "isAutomaticName": 1, "section": { "type": "circle", "diameter": 0.1 } }""")]
    [InlineData("null")]
    [InlineData("7")]
    public void AnIncompleteEntryIsRefused(string entry)
    {
        string File(string e) => $$"""{ "format": "SpanDraft.SectionLibrary", "formatVersion": 3, "groups": [], "entries": [{{e}}] }""";
        Assert.Throws<LibraryFormatException>(() => SectionLibraryCodec.Deserialize(Encoding.UTF8.GetBytes(File(entry))));
        // Negative control: the file around it is valid.
        Assert.Single(SectionLibraryCodec.Deserialize(Encoding.UTF8.GetBytes(File("""{ "name": "A", "section": { "type": "circle", "diameter": 0.1 } }"""))).All);
    }

    [Theory]
    [InlineData("\n")]
    [InlineData("\r\n")]
    public void TheDirectWriterGivesTheTextOfTheSerializer(string newLine)
    {
        double[] numbers = [0, -0.0, .1, -.1, 1.0 / 3, 1e-5, 1e-7, 123456789.123, 1e15, 1e16, 1e21, -1e300, double.Epsilon, double.MaxValue, 0.30000000000000004, .025000000000000001];
        var elements = new List<ContourElementWire>();
        foreach (double y in numbers)
            foreach (double z in numbers)
            {
                elements.Add(new() { End = new(y, z) });
                elements.Add(new() { End = new(z, y), Center = new(y, y), Direction = "clockwise" });
                elements.Add(new() { End = new(z, z), Center = new(y, z), Direction = "counterclockwise", RadiusFrom = "end" });
            }
        var options = new JsonSerializerOptions(LibraryJson.Options) { NewLine = newLine };
        var compact = new JsonSerializerOptions(options) { WriteIndented = false };

        string written = JsonSerializer.Serialize(new ContourWire { Start = new(1, 2), Elements = elements.ToArray() }, options);

        string lines = "[" + string.Join(",", elements.Select(e => newLine + JsonSerializer.Serialize(e, compact))) + "]";
        Assert.Equal("{" + newLine + "  \"start\": [1, 2]," + newLine + "  \"elements\": " + lines + newLine + "}", written);
        Assert.Equal(elements, JsonSerializer.Deserialize<ContourWire>(written, options)!.Elements);
    }
}
