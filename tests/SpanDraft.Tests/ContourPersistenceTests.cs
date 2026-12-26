using System.Text;
using System.Text.Json.Nodes;
using SpanDraft.Core.Beams;
using SpanDraft.Core.Sections;
using SpanDraft.Core.Sections.Geometry;
using SpanDraft.Core.Sections.Parametric;
using SpanDraft.Core.Units;
using SpanDraft.Desktop.Libraries;
using SpanDraft.Desktop.Persistence;
using SpanDraft.Desktop.State;
using SpanDraft.Desktop.ViewModels;
using Xunit;
using static SpanDraft.Tests.ProjectTestSupport;

namespace SpanDraft.Tests;

/// <summary>
/// docs/PROJECT_FORMAT.md#contour-sections: a stored contour is read back as exactly the definition that was written, in
/// projects, libraries and recovery, without the drawing it came from. No earlier format version contains one.
/// </summary>
public sealed class ContourPersistenceTests
{
    private static readonly DateTimeOffset Written = new(2026, 12, 26, 8, 0, 0, TimeSpan.Zero);
    private static readonly SectionInstallation Turned = SectionInstallation.FromParts(1, .1234567890123);

    private static ContourSectionDefinition Contour(string name)
    {
        Length Mm(double value) => Length.FromMillimeters(value);
        var tube = new RectangularHollowSectionGeometry(Mm(60), Mm(100), Mm(4), Mm(6)).Geometry;
        var angle = new AngleSectionGeometry(Mm(100), Mm(60), Mm(8), Mm(10)).Geometry;
        return new(name switch
        {
            "tube" => tube,
            "coupled" => angle,
            // Reversed elements keep the point that fixes the radius of their arcs, as after mirroring an import.
            "reversed" => new(tube.OuterContour.Reversed(), tube.Holes.Select(hole => hole.Reversed())),
            "half reversed" => new(tube.OuterContour, tube.Holes.Select(hole => hole.Reversed())),
            // Coordinates without a short decimal form, far from the zero point, and holes that are full circles.
            "far" => new(Moved(angle.OuterContour, 1234.1 / 3, -Math.PI * 1e3),
                [Circle(1234.1 / 3 + .004, -Math.PI * 1e3 + .03, .001, false), Circle(1234.1 / 3 + .05, -Math.PI * 1e3 + .004, .0015, true)]),
            _ => throw new ArgumentOutOfRangeException(nameof(name))
        });

        static SectionContour Circle(double y, double z, double radius, bool reversed)
        {
            var start = SectionPoint.FromMeters(y + radius, z);
            var circle = new SectionContour([new SectionArc(SectionPoint.FromMeters(y, z), start, start, ArcDirection.Counterclockwise)]);
            return reversed ? circle.Reversed() : circle;
        }

        // Far away an arc end no longer lies exactly on the circle, so the shape is drawn with straight edges.
        static SectionContour Moved(SectionContour contour, double y, double z)
        {
            var points = contour.Segments.Select(s => SectionPoint.FromMeters(s.Start.Y.Meters + y, s.Start.Z.Meters + z)).ToArray();
            return new(points.Select((point, i) => new SectionLine(point, points[(i + 1) % points.Length])));
        }
    }

    public static TheoryData<string> Contours => ["tube", "coupled", "reversed", "half reversed", "far"];

    private static ProjectState Project(ISectionDefinition section) => State() with
    {
        Document = new([new EditorSegment(State().Document.Segments[0].Material, section, new SegmentBending.InstalledGeometry(Turned), "8080")
            { Length = Length.FromMeters(2) }], [], []),
        Presentation = new()
    };

    /// <summary>The same stored elements and, bit for bit, the same values.</summary>
    private static void Same(ContourSectionDefinition expected, ISectionDefinition actual)
    {
        var read = Assert.IsType<ContourSectionDefinition>(actual);
        Assert.NotSame(expected, read);
        Assert.True(ProjectState.SectionContentEquals(expected, read));
        Assert.Equal(Values(expected), Values(read));

        static long[] Values(ContourSectionDefinition section) => new[] { section.GeometryProperties.Centroid.Y.Meters,
                section.GeometryProperties.Centroid.Z.Meters, section.GeometryProperties.Iyz.MetersToTheFourth, section.Area.SquareMeters }
            .Concat(section.Axes.SelectMany(a => new[] { a.SecondMomentOfArea.MetersToTheFourth, a.PositiveSectionModulus.CubicMeters, a.NegativeSectionModulus.CubicMeters }))
            .Concat(section.Geometry.Holes.Prepend(section.Geometry.OuterContour).SelectMany(c => c.Segments).OfType<SectionArc>()
                .SelectMany(arc => new[] { arc.Radius.Meters, arc.SweepRadians }))
            .Select(BitConverter.DoubleToInt64Bits).ToArray();
    }

    private static byte[] Bytes(JsonNode node) => Encoding.UTF8.GetBytes(node.ToJsonString());

    [Theory]
    [MemberData(nameof(Contours))]
    public void EveryElementIsOneLineWithoutWhiteSpaceAndTheLayoutNeverMattersForReading(string name)
    {
        var contour = Contour(name);
        var entry = new SectionLibraryEntry("8080", contour);
        foreach (byte[] file in new[] { SectionLibraryCodec.Serialize(new([entry])), ProjectFileCodec.Serialize(Project(contour)) })
        {
            var lines = Encoding.UTF8.GetString(file).ReplaceLineEndings("\n").Split('\n').Where(line => line.StartsWith("{\"end\":[", StringComparison.Ordinal)).ToArray();
            Assert.Equal(contour.Geometry.Holes.Prepend(contour.Geometry.OuterContour).Sum(c => c.Segments.Count), lines.Length);
            Assert.All(lines, line => Assert.DoesNotContain(' ', line));
        }
        // Files written with indented elements, and files without any line break, hold the same definition.
        var node = JsonNode.Parse(SectionLibraryCodec.Serialize(new([entry])))!;
        string indented = node.ToJsonString(new() { WriteIndented = true });
        Assert.Contains("  \"end\": [\n", indented.ReplaceLineEndings("\n"));
        Same(contour, SectionLibraryCodec.Deserialize(Encoding.UTF8.GetBytes(indented)).All[0].Section);
        Same(contour, SectionLibraryCodec.Deserialize(Bytes(node)).All[0].Section);
    }

    // ---- round trips ------------------------------------------------------------------------------------------------

    [Theory]
    [MemberData(nameof(Contours))]
    public void AProjectAndItsRecoveryReturnExactlyTheContour(string name)
    {
        var (contour, state) = (Contour(name), Project(Contour(name)));
        var bytes = ProjectFileCodec.Serialize(state);
        var read = ProjectFileCodec.Deserialize(bytes);
        Same(contour, read.Document.Segments[0].Section);
        Assert.Equal(new SegmentBending.InstalledGeometry(Turned), read.Document.Segments[0].Bending);
        Assert.Equal("8080", read.Document.Segments[0].SectionDisplayName);
        Assert.True(state.ContentEquals(read));
        Assert.Equal(bytes, ProjectFileCodec.Serialize(read));

        Same(contour, ProjectRecovery.Decode(ProjectRecovery.Encode(new(state, null, Written))).State.Document.Segments[0].Section);
    }

    [Theory]
    [MemberData(nameof(Contours))]
    public void TheSetupRecoveryReturnsExactlyTheContourOfEverySegment(string name)
    {
        var contour = Contour(name);
        var bending = new SegmentBending.InstalledGeometry(Turned);
        var draft = new ProjectSetupDraft(Section: contour, Bending: bending, SectionDisplayName: "8080",
            FurtherSegments: [new(null, null, contour, bending, "8080")], Mechanics: BeamMechanics.GlobalBending);
        var restored = ProjectSetupRecovery.Decode(ProjectSetupRecovery.Encode(new(draft, Written))).Draft;
        Same(contour, restored.Section!);
        Same(contour, restored.FurtherSegments![0].Section!);
        Assert.True(draft.ContentEquals(restored));
    }

    [Theory]
    [MemberData(nameof(Contours))]
    public void ALibraryReturnsExactlyTheContourWithItsGroupAndName(string name)
    {
        var library = new UserSectionLibrary([new("8080", Contour(name), "Maschine", true), new("Welle", new CircleSectionGeometry(Length.FromMillimeters(30)))],
            [new SectionLibraryGroup("Maschine")]);
        var bytes = SectionLibraryCodec.Serialize(library);
        var read = SectionLibraryCodec.Deserialize(bytes);
        var entry = read.Find("8080")!;
        Same(Contour(name), entry.Section);
        Assert.Equal(("Maschine", true, false), (entry.GroupName, entry.IsFavorite, entry.IsAutomaticName));
        Assert.Equal(bytes, SectionLibraryCodec.Serialize(read));
    }

    [Fact]
    public async Task AStoredContourIsTheSameDefinitionInTheLibraryAndInAProjectAfterReopeningBoth()
    {
        var files = new Files();
        var main = new MainWindowViewModel(files: files, services: TestServices.Create(sectionStore: new(files, "sections")));
        await main.Services.InitializeAsync();
        Assert.Null(await main.SaveSectionAsync(new SectionLibraryEntry("8080", Contour("reversed"))));

        var reopened = new MainWindowViewModel(files: files, services: TestServices.Create(sectionStore: new(files, "sections")));
        await reopened.Services.InitializeAsync();
        var stored = reopened.UserSections.Find("8080")!.Section;
        var project = ProjectFileCodec.Deserialize(ProjectFileCodec.Serialize(Project(Contour("reversed"))));
        Assert.True(ProjectState.SectionContentEquals(stored, project.Document.Segments[0].Section));
    }

    // ---- wire -------------------------------------------------------------------------------------------------------

    [Fact]
    public void TheWireHoldsOnlyTheGeometry()
    {
        var root = JsonNode.Parse(ProjectFileCodec.Serialize(Project(Contour("half reversed"))))!;
        var section = root["document"]!["section"]!.AsObject();
        Assert.Equal(["type", "geometry"], section.Select(p => p.Key).Order().Reverse());
        var geometry = section["geometry"]!.AsObject();
        Assert.Equal(["outer", "holes"], geometry.Select(p => p.Key));
        Assert.DoesNotContain("radiusFrom", geometry["outer"]!.ToJsonString());
        Assert.Contains("\"radiusFrom\":\"end\"", geometry["holes"]!.ToJsonString());
        var elements = geometry["outer"]!["elements"]!.AsArray();
        Assert.Equal(8, elements.Count);
        Assert.All(elements, e => Assert.Subset(new HashSet<string> { "end", "center", "direction", "radiusFrom" }, e!.AsObject().Select(p => p.Key).ToHashSet()));
        // A point stays on one line in the indented file.
        Assert.Matches(@"""start"": \[[^\n]+, [^\n]+\]", Encoding.UTF8.GetString(ProjectFileCodec.Serialize(Project(Contour("tube")))));
    }

    [Theory]
    [InlineData("start", "[0]")]
    [InlineData("start", "[0, 0, 0]")]
    [InlineData("start", "[0, null]")]
    [InlineData("start", "[0, 1e999]")]
    [InlineData("start", "null")]
    [InlineData("start", "[0, 0]")]                               // the contour no longer closes
    [InlineData("elements", "[]")]
    [InlineData("elements", "null")]
    [InlineData("elements/0", "null")]
    [InlineData("elements/0/end", null)]
    [InlineData("elements/1/direction", "\"clockwise\"")]        // a line has none
    [InlineData("elements/1/radiusFrom", "\"end\"")]
    [InlineData("elements/0/direction", null)]
    [InlineData("elements/0/direction", "\"left\"")]
    [InlineData("elements/0/radiusFrom", "\"start\"")]
    [InlineData("elements/0/center", null)]                      // the direction of an arc that has no centre
    [InlineData("elements/0/center", "[0.01, 0.02]")]            // the ends are on no common circle
    public void InvalidContourDataIsRejectedEverywhere(string path, string? value)
    {
        void Damage(JsonNode section)
        {
            var parts = ("geometry/outer/" + path).Split('/');
            var parent = parts[..^1].Aggregate(section, (node, key) => int.TryParse(key, out int i) ? node[i]! : node[key]!);
            var replacement = value is null ? null : JsonNode.Parse(value);
            if (int.TryParse(parts[^1], out int index)) parent[index] = replacement;
            else if (value is null) parent.AsObject().Remove(parts[^1]);
            else parent[parts[^1]] = replacement;
        }
        var project = JsonNode.Parse(ProjectFileCodec.Serialize(Project(Contour("tube"))))!;
        // The outline of the tube starts with an arc and a line.
        var elements = project["document"]!["section"]!["geometry"]!["outer"]!["elements"]!;
        Assert.True(elements[0]!["center"] is not null && elements[1]!["center"] is null);
        Damage(project["document"]!["section"]!);
        Assert.Throws<ProjectFormatException>(() => ProjectFileCodec.Deserialize(Bytes(project)));
        var library = JsonNode.Parse(SectionLibraryCodec.Serialize(new([new("8080", Contour("tube"))])))!;
        Damage(library["entries"]![0]!["section"]!);
        Assert.Throws<LibraryFormatException>(() => SectionLibraryCodec.Deserialize(Bytes(library)));
    }

    // ---- earlier versions -------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(8)] [InlineData(9)] [InlineData(10)]
    public void EarlierProjectVersionsReadEveryOtherSectionButNoContour(int version)
    {
        var tube = new RectangularHollowSectionGeometry(Length.FromMillimeters(60), Length.FromMillimeters(100), Length.FromMillimeters(4), Length.FromMillimeters(6));
        JsonNode Wire(ISectionDefinition section)
        {
            var root = JsonNode.Parse(ProjectFileCodec.Serialize(Project(section) with { Info = null }))!;
            root["formatVersion"] = version;
            return root;
        }
        Assert.IsType<RectangularHollowSectionGeometry>(ProjectFileCodec.Deserialize(Bytes(Wire(tube))).Document.Segments[0].Section);
        Assert.Throws<ProjectFormatException>(() => ProjectFileCodec.Deserialize(Bytes(Wire(Contour("tube")))));
    }

    [Theory]
    [InlineData(1)] [InlineData(4)] [InlineData(5)] [InlineData(6)] [InlineData(8)]
    public void HistoricalFilesNeverTurnIntoAContour(int version)
    {
        string name = version switch { 1 => "rectangle", 4 => "constant-load", 5 => "segments", 6 => "installed-geometry", _ => "stepped-shaft" };
        var root = JsonNode.Parse(Fixture("V" + version, name))!;
        Assert.NotNull(ProjectFileCodec.Deserialize(Bytes(root)));
        root["document"]!["section"] = JsonNode.Parse(ProjectFileCodec.Serialize(Project(Contour("tube"))))!["document"]!["section"]!.DeepClone();
        Assert.Throws<ProjectFormatException>(() => ProjectFileCodec.Deserialize(Bytes(root)));
    }

    [Fact]
    public void AVersion10FileKeepsItsContentAndIsWrittenInTheCurrentVersion()
    {
        var bytes = Fixture("V10", "stepped-shaft");
        Assert.Equal(10, JsonNode.Parse(bytes)!["formatVersion"]!.GetValue<int>());
        var read = ProjectFileCodec.Deserialize(bytes);
        var saved = JsonNode.Parse(ProjectFileCodec.Serialize(read))!;
        Assert.Equal(11, saved["formatVersion"]!.GetValue<int>());
        Assert.True(read.ContentEquals(ProjectFileCodec.Deserialize(Bytes(saved))));
        // Without a contour nothing but the version differs.
        saved["formatVersion"] = 10;
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(bytes), saved));
    }

    [Fact]
    public void EarlierLibraryAndSetupVersionsReadTheirContentButNoContour()
    {
        var circle = new CircleSectionGeometry(Length.FromMillimeters(30));
        foreach (int version in new[] { 1, 2 })
        {
            byte[] Library(ISectionDefinition section)
            {
                var root = JsonNode.Parse(SectionLibraryCodec.Serialize(new([new("A", section, "G", true)], [new SectionLibraryGroup("G")])))!;
                root["formatVersion"] = version;
                return Bytes(root);
            }
            var entry = SectionLibraryCodec.Deserialize(Library(circle)).All.Single();
            Assert.Equal(version == 2 ? "G" : null, entry.GroupName);
            Assert.Throws<LibraryFormatException>(() => SectionLibraryCodec.Deserialize(Library(Contour("tube"))));
        }

        byte[] Setup(ISectionDefinition section, bool further)
        {
            var bending = new SegmentBending.InstalledGeometry(Turned);
            var root = JsonNode.Parse(ProjectSetupRecovery.Encode(new(new ProjectSetupDraft(Section: further ? circle : section, Bending: bending,
                FurtherSegments: further ? [new(null, null, section, bending, null)] : null, Mechanics: BeamMechanics.GlobalBending), Written)))!;
            root["recoveryVersion"] = 5;
            return Bytes(root);
        }
        foreach (bool further in new[] { false, true })
        {
            Assert.IsType<CircleSectionGeometry>(ProjectSetupRecovery.Decode(Setup(circle, further)).Draft.Section);
            Assert.Throws<ProjectFormatException>(() => ProjectSetupRecovery.Decode(Setup(Contour("tube"), further)));
        }
    }

    private static byte[] Fixture(string version, string name) => File.ReadAllBytes(
        Path.Combine(AppContext.BaseDirectory, "Fixtures", version, name + ".spandraft"));
}
