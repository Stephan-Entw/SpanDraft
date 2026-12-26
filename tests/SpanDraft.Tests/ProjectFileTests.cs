using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using SpanDraft.Desktop.Persistence;
using SpanDraft.Desktop.State;
using Xunit;
using static SpanDraft.Tests.ProjectTestSupport;

namespace SpanDraft.Tests;

public sealed class ProjectFileTests
{
    [Theory]
    [InlineData(0)] [InlineData(1)] [InlineData(2)] [InlineData(3)] [InlineData(4)]
    public void TheSameTechnicalSnapshotSerializesIdenticallyWithGermanAndUsRegionalFormats(int section)
    {
        var state = Regular(State(section));
        byte[] german;
        using (new ResultCultureScope("de-DE", "en-US")) german = ProjectFileCodec.Serialize(state);
        using (new ResultCultureScope("en-US", "de-DE"))
        {
            var english = ProjectFileCodec.Serialize(state);
            Assert.Equal(german, english);
            Assert.True(Regular(state).ContentEquals(ProjectFileCodec.Deserialize(german)));
            Assert.True(Regular(state).ContentEquals(ProjectFileCodec.Deserialize(english)));
        }
    }

    [Theory]
    [InlineData(0)] [InlineData(4)]
    public void ProjectFilesUseLineFeedsOnEveryPlatform(int section)
    {
        // Independent of Environment.NewLine: indented output breaks lines with LF only, never CRLF.
        var bytes = ProjectFileCodec.Serialize(State(section));
        Assert.Contains((byte)'\n', bytes);
        Assert.DoesNotContain((byte)'\r', bytes);
    }

    [Theory]
    [InlineData(0, "de-DE")]
    [InlineData(1, "en-US")]
    [InlineData(2, "de-DE")]
    [InlineData(3, "en-US")]
    [InlineData(4, "de-DE")]
    [InlineData(4, "en-US")]
    public void FullRoundtripPreservesEveryValueAndTypeAcrossCultures(int section, string culture)
    {
        var previous = CultureInfo.CurrentCulture;
        var previousUi = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
            var state = Regular(State(section));
            var bytes = ProjectFileCodec.Serialize(state);
            var loaded = ProjectFileCodec.Deserialize(bytes);
            Assert.True(Regular(state).ContentEquals(loaded));
            Assert.Equal(ProjectFileCodec.Version, JsonNode.Parse(bytes)!["formatVersion"]!.GetValue<int>());
            Assert.Equal(BitConverter.DoubleToInt64Bits(state.Document.Length.Meters), BitConverter.DoubleToInt64Bits(loaded.Document.Length.Meters));
            Assert.Equal(state.Document.NamedEntities, loaded.Document.NamedEntities);
            Assert.Equal(state.Document.NamingState, loaded.Document.NamingState);
            var json = Encoding.UTF8.GetString(bytes);
            Assert.Contains("\n", json); Assert.Contains("\"format\": \"SpanDraft.Project\"", json);
            Assert.Contains("210000000000", json);
            foreach (string excluded in new[] { "revisionId", "savedRevision", "filePath", "analysis", "$type", "SpanDraft.Core" })
                Assert.DoesNotContain(excluded, json);
        }
        finally { CultureInfo.CurrentCulture = previous; CultureInfo.CurrentUICulture = previousUi; }
    }

    [Theory]
    [InlineData("format")]
    [InlineData("formatVersion")]
    [InlineData("document")]
    [InlineData("presentation")]
    [InlineData("document.installation")]
    [InlineData("document.length")]
    [InlineData("document.material")]
    [InlineData("document.material.name")]
    [InlineData("document.material.youngsModulus")]
    [InlineData("document.material.yieldStrength")]
    [InlineData("document.section.type")]
    [InlineData("document.section.width")]
    [InlineData("document.section.height")]
    [InlineData("document.supports")]
    [InlineData("document.supports.0.id")]
    [InlineData("document.supports.0.name")]
    [InlineData("document.supports.0.type")]
    [InlineData("document.supports.0.position")]
    [InlineData("document.pointLoads")]
    [InlineData("document.pointLoads.0.id")]
    [InlineData("document.pointLoads.0.name")]
    [InlineData("document.pointLoads.0.type")]
    [InlineData("document.pointLoads.0.position")]
    [InlineData("document.pointLoads.0.value")]
    [InlineData("document.distributedLoads")]
    [InlineData("document.distributedLoads.0.id")]
    [InlineData("document.distributedLoads.0.name")]
    [InlineData("document.distributedLoads.0.startPosition")]
    [InlineData("document.distributedLoads.0.endPosition")]
    [InlineData("document.distributedLoads.0.startIntensity")]
    [InlineData("document.distributedLoads.0.endIntensity")]
    [InlineData("document.namingState")]
    [InlineData("document.namingState.nextSupportOrdinal")]
    [InlineData("document.namingState.nextForceNumber")]
    [InlineData("document.namingState.nextMomentNumber")]
    [InlineData("document.namingState.nextDistributedLoadNumber")]
    [InlineData("presentation.annotationOffsets")]
    [InlineData("presentation.annotationOffsets.0.entityId")]
    [InlineData("presentation.annotationOffsets.0.dx")]
    [InlineData("presentation.annotationOffsets.0.dy")]
    public void MissingRequiredFieldIsRejectedEvenWhenItsDefaultWouldBeValid(string path)
    {
        var root = JsonNode.Parse(ProjectFileCodec.Serialize(State()))!;
        Remove(root, path);
        Assert.Throws<ProjectFormatException>(() => Read(root));
    }

    [Theory]
    [InlineData("format", "Other")]
    [InlineData("formatVersion", 0)]
    [InlineData("formatVersion", ProjectFileCodec.Version + 1)]
    [InlineData("document.length", 0)]
    [InlineData("document.length", -1)]
    [InlineData("document.material.youngsModulus", 0)]
    [InlineData("document.material.yieldStrength", -1)]
    [InlineData("document.section.type", "future")]
    [InlineData("document.section.width", 0)]
    [InlineData("document.supports.0.id", "00000000-0000-0000-0000-000000000000")]
    [InlineData("document.supports.0.id", "invalid")]
    [InlineData("document.supports.0.type", "future")]
    [InlineData("document.supports.0.name", " ")]
    [InlineData("document.supports.0.name", " A ")]
    [InlineData("document.supports.0.position", -1)]
    [InlineData("document.supports.0.position", 2)]
    [InlineData("document.pointLoads.0.type", "future")]
    [InlineData("document.pointLoads.0.position", -1)]
    [InlineData("document.pointLoads.0.position", 2)]
    [InlineData("document.distributedLoads.0.startPosition", -1)]
    [InlineData("document.distributedLoads.0.endPosition", 0)]
    [InlineData("document.distributedLoads.0.endPosition", 2)]
    [InlineData("document.namingState.nextSupportOrdinal", 0)]
    [InlineData("document.namingState.nextForceNumber", -1)]
    [InlineData("document.namingState.nextMomentNumber", 0)]
    [InlineData("document.namingState.nextDistributedLoadNumber", 0)]
    [InlineData("presentation.annotationOffsets.0.entityId", "00000000-0000-0000-0000-000000000000")]
    public void InvalidKnownDataIsRejected(string path, object value)
    {
        var root = JsonNode.Parse(ProjectFileCodec.Serialize(State()))!;
        Set(root, path, JsonValue.Create(value));
        Assert.Throws<ProjectFormatException>(() => Read(root));
    }

    [Theory]
    [InlineData(ProjectFileCodec.Version + 1, true)]
    [InlineData(ProjectFileCodec.Version + 100, true)]
    [InlineData(0, false)]
    [InlineData(-1, false)]
    public void OnlyAVersionNewerThanTheCurrentFormatIsReportedAsNewer(int version, bool newer)
    {
        var root = JsonNode.Parse(ProjectFileCodec.Serialize(State()))!;
        root["formatVersion"] = version;
        Assert.Equal(newer, Assert.Throws<ProjectFormatException>(() => Read(root)).IsNewerVersion);
    }

    [Theory]
    [InlineData("document")]
    [InlineData("document.supports")]
    [InlineData("document.supports.0")]
    [InlineData("document.material.name")]
    [InlineData("document.section.width")]
    [InlineData("document.pointLoads.0.value")]
    [InlineData("presentation.annotationOffsets")]
    [InlineData("presentation.annotationOffsets.0.dx")]
    public void NullIsNotTreatedAsMissingDefaults(string path)
    {
        var root = JsonNode.Parse(ProjectFileCodec.Serialize(State()))!;
        Set(root, path, null);
        Assert.Throws<ProjectFormatException>(() => Read(root));
    }

    [Theory]
    [InlineData("id")]
    [InlineData("name")]
    [InlineData("position")]
    [InlineData("offset")]
    public void CrossEntityInvariantsRejectDuplicateIdsNamesPositionsAndOffsets(string collision)
    {
        var root = JsonNode.Parse(ProjectFileCodec.Serialize(State()))!;
        if (collision == "id") Set(root, "document.pointLoads.0.id", JsonValue.Create(SupportId));
        if (collision == "name") Set(root, "document.pointLoads.0.name", JsonValue.Create("a"));
        if (collision == "position") Set(root, "document.supports.1.position", JsonValue.Create(0));
        if (collision == "offset") Set(root, "presentation.annotationOffsets.1.entityId", JsonValue.Create(SupportId));
        Assert.Throws<ProjectFormatException>(() => Read(root));
    }

    [Theory]
    [InlineData("document.length")]
    [InlineData("document.material.youngsModulus")]
    [InlineData("document.pointLoads.0.value")]
    [InlineData("document.distributedLoads.0.startIntensity")]
    [InlineData("document.distributedLoads.0.endIntensity")]
    [InlineData("presentation.annotationOffsets.0.dx")]
    public void OverflowingNumbersAreRejected(string path)
    {
        var root = JsonNode.Parse(ProjectFileCodec.Serialize(State()))!;
        Set(root, path, JsonValue.Create("OVERFLOW"));
        var json = root.ToJsonString().Replace("\"OVERFLOW\"", "1e999");
        Assert.Throws<ProjectFormatException>(() => ProjectFileCodec.Deserialize(Encoding.UTF8.GetBytes(json)));
    }

    [Theory]
    [InlineData("{")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("{\"format\":\"SpanDraft.Project\",\"format\":\"Other\"}")]
    public void MalformedRootsAreRejected(string json) => Assert.Throws<ProjectFormatException>(() =>
        ProjectFileCodec.Deserialize(Encoding.UTF8.GetBytes(json)));

    [Fact]
    public void ExtraFieldsAreIgnoredAndUnsupportedSolverStateCanBePersisted()
    {
        var state = State();
        state = state with { Document = state.Document.WithSupports([]), Presentation = new() };
        var root = JsonNode.Parse(ProjectFileCodec.Serialize(state))!;
        root["future"] = "extra"; root["document"]!["material"]!["future"] = 123;
        Assert.True(Regular(state).ContentEquals(Read(root)));
    }

    [Theory]
    [InlineData(1, "wallThickness")]
    [InlineData(2, "diameter")]
    [InlineData(3, "outerDiameter")]
    [InlineData(3, "wallThickness")]
    [InlineData(4, "area")]
    [InlineData(4, "axes")]
    public void EverySectionVariantRequiresItsConstructiveData(int section, string field)
    {
        var root = JsonNode.Parse(ProjectFileCodec.Serialize(State(section)))!;
        Remove(root, "document.section." + field);
        Assert.Throws<ProjectFormatException>(() => Read(root));
    }

    [Fact]
    public async Task CreateNewWriteNeverOverwritesAnExistingFileAndLeavesNoTemporaryFile()
    {
        string directory = Path.Combine(Path.GetTempPath(), "SpanDraft-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var store = new ProjectFileStore(); var path = Path.Combine(directory, "backup.json");
            Assert.True(await store.TryWriteNewAtomicAsync(path, [1, 2, 3], TestContext.Current.CancellationToken));
            Assert.False(await store.TryWriteNewAtomicAsync(path, [9, 9], TestContext.Current.CancellationToken));
            Assert.Equal(new byte[] { 1, 2, 3 }, await store.ReadAsync(path));
            Assert.Equal([path], Directory.GetFiles(directory));
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    [Fact]
    public async Task PhysicalAtomicStoreReplacesCompleteFilesAndCleansTemporaryFilesOnFailure()
    {
        string directory = Path.Combine(Path.GetTempPath(), "SpanDraft-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var store = new ProjectFileStore(); var path = Path.Combine(directory, "test.spandraft");
            await store.WriteAtomicAsync(path, ProjectFileCodec.Serialize(State(0)), TestContext.Current.CancellationToken);
            await store.WriteAtomicAsync(path, ProjectFileCodec.Serialize(State(1)), TestContext.Current.CancellationToken);
            Assert.True(Regular(State(1)).ContentEquals(ProjectFileCodec.Deserialize((await store.ReadAsync(path))!)));
            using var cancelled = new CancellationTokenSource(); cancelled.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => store.WriteAtomicAsync(path, [1, 2, 3], cancelled.Token));
            Assert.True(Regular(State(1)).ContentEquals(ProjectFileCodec.Deserialize((await store.ReadAsync(path))!)));
            var destinationDirectory = Path.Combine(directory, "blocked"); Directory.CreateDirectory(destinationDirectory);
            var failure = await Record.ExceptionAsync(() =>
                store.WriteAtomicAsync(destinationDirectory, [1, 2, 3], TestContext.Current.CancellationToken));
            Assert.True(failure is IOException or UnauthorizedAccessException,
                $"Expected a filesystem write failure, got {failure?.GetType().Name ?? "no exception"}.");
            Assert.True(Regular(State(1)).ContentEquals(ProjectFileCodec.Deserialize((await store.ReadAsync(path))!)));
            Assert.Empty(Directory.GetFiles(directory, "*.tmp"));
            await store.DeleteAsync(path); Assert.Null(await store.ReadAsync(path));
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    private static ProjectState Read(JsonNode root) => ProjectFileCodec.Deserialize(Encoding.UTF8.GetBytes(root.ToJsonString()));
    private static (JsonNode Parent, string Key) Parent(JsonNode root, string path)
    {
        var parts = path.Split('.');
        foreach (string part in parts[..^1]) root = root is JsonArray array ? array[int.Parse(part)]! : root[part]!;
        return (root, parts[^1]);
    }
    private static void Remove(JsonNode root, string path)
    {
        var (parent, key) = Parent(root, path);
        ((JsonObject)parent).Remove(key);
    }
    private static void Set(JsonNode root, string path, JsonNode? value)
    {
        var (parent, key) = Parent(root, path);
        if (parent is JsonArray array) array[int.Parse(key)] = value; else parent[key] = value;
    }
    [Theory]
    [InlineData(null, null)] [InlineData("", "  ")]
    [InlineData(" Bridge A ", " Drawing 12 ")]
    public void CurrentVersionRoundtripNormalizesProjectInformation(string? project, string? reference)
    {
        var info = new ProjectInfo(" Beam 1 ", project, reference, " Ada Lovelace ");
        var state = State() with { Info = info };
        var bytes = ProjectFileCodec.Serialize(state);
        var loaded = ProjectFileCodec.Deserialize(bytes);
        Assert.True(Regular(state).ContentEquals(loaded)); Assert.Equal(info, loaded.Info);
        Assert.Equal("Beam 1", loaded.Info!.CalculationTitle); Assert.Equal("Ada Lovelace", loaded.Info.Author);
        Assert.Equal(string.IsNullOrWhiteSpace(project) ? null : project.Trim(), loaded.Info.ProjectTitle);
        Assert.Equal(string.IsNullOrWhiteSpace(reference) ? null : reference.Trim(), loaded.Info.Reference);
        var json = JsonNode.Parse(bytes)!;
        Assert.Equal(ProjectFileCodec.Version, json["formatVersion"]!.GetValue<int>());
        Assert.Equal("Beam 1", json["info"]!["calculationTitle"]!.GetValue<string>());
    }

    [Theory]
    [InlineData("calculationTitle", null)] [InlineData("calculationTitle", "null")]
    [InlineData("calculationTitle", "\" \\t\"")] [InlineData("calculationTitle", "123")]
    [InlineData("author", null)] [InlineData("author", "null")]
    [InlineData("author", "\"\"")] [InlineData("author", "true")]
    [InlineData("author", "\" \\t \"")]
    public void InvalidVersionThreeInfoNeverLoadsAsLegacy(string field, string? value)
    {
        var root = JsonNode.Parse(ProjectFileCodec.Serialize(State() with { Info = new("Beam", null, null, "Author") }))!;
        AsHistorical(root, 3);
        if (value is null) root["info"]!.AsObject().Remove(field);
        else root["info"]![field] = JsonNode.Parse(value);
        Assert.Throws<ProjectFormatException>(() => ProjectFileCodec.Deserialize(Encoding.UTF8.GetBytes(root.ToJsonString())));
    }

    [Theory]
    [InlineData(null, "Author")] [InlineData("", "Author")] [InlineData(" ", "Author")]
    public void ProjectInfoAllowsAnAuthorWithoutTitle(string? title, string? author) =>
        Assert.Equal(new ProjectInfo(null, null, null, author), new ProjectInfo(title, null, null, author));

    [Fact]
    public void V10AndLaterRoundTripEverySubsetOfMetadataAndV9StillRequiresATitle()
    {
        for (int mask = 0; mask < 16; mask++)
        {
            var state = State() with { Info = new((mask & 1) != 0 ? "Calculation" : null,
                (mask & 2) != 0 ? "Project" : null, (mask & 4) != 0 ? "Ref" : null, (mask & 8) != 0 ? "Author" : null) };
            var root = JsonNode.Parse(ProjectFileCodec.Serialize(state))!;
            Assert.Equal(11, root["formatVersion"]!.GetValue<int>());
            Assert.Equal(mask == 0, root["info"] is null);
            Assert.Equal(state.Info, Read(root).Info);
            root["formatVersion"] = 10;
            Assert.Equal(state.Info, Read(root).Info);
            root["formatVersion"] = 9;
            if (mask != 0 && (mask & 1) == 0)
            {
                Assert.Throws<ProjectFormatException>(() => Read(root));
                root["info"]!["calculationTitle"] = "  ";
                Assert.Throws<ProjectFormatException>(() => Read(root));
            }
            else Assert.Equal(state.Info, Read(root).Info);
        }
    }

    [Theory]
    [InlineData(3, false)] [InlineData(3, true)] [InlineData(4, false)] [InlineData(4, true)]
    [InlineData(5, false)] [InlineData(5, true)]
    public void VersionsThreeToFiveAllowMissingOrNullInfoForLegacy(int version, bool explicitNull)
    {
        var root = JsonNode.Parse(ProjectFileCodec.Serialize(State()))!;
        AsHistorical(root, version);
        if (explicitNull) root["info"] = null;
        var loaded = ProjectFileCodec.Deserialize(Encoding.UTF8.GetBytes(root.ToJsonString()));
        Assert.Null(loaded.Info); Assert.True(Regular(State()).ContentEquals(loaded));
    }

    [Fact]
    public void HistoricalVersionTwoDocumentIsReadWithoutInventedInformation()
    {
        var bytes = Encoding.UTF8.GetBytes("""
            {"format":"SpanDraft.Project","formatVersion":2,
             "document":{"length":2,"bendingAxis":"y",
               "material":{"name":"Steel","youngsModulus":210000000000,"yieldStrength":235000000},
               "section":{"type":"rectangle","width":0.1,"height":0.2},
               "supports":[],"pointLoads":[],"distributedLoads":[],
               "namingState":{"nextSupportOrdinal":1,"nextForceNumber":1,"nextMomentNumber":1,"nextDistributedLoadNumber":1}},
             "presentation":{"annotationOffsets":[]}}
            """);
        var state = ProjectFileCodec.Deserialize(bytes);
        Assert.Null(state.Info); Assert.Equal(2, state.Document.Length.Meters);
        Assert.Null(state.Document.Material.StrengthType);
        Assert.Throws<ProjectFormatException>(() => ProjectFileCodec.Serialize(state));
        Assert.True(Regular(state).ContentEquals(ProjectFileCodec.Deserialize(ProjectFileCodec.SerializeRecovery(state))));
    }

    [Fact]
    public void IncomingVersionThreeInfoIsTrimmedBeforeItBecomesProjectState()
    {
        var root = JsonNode.Parse(ProjectFileCodec.Serialize(State()))!;
        AsHistorical(root, 3);
        root["info"] = new JsonObject { ["calculationTitle"] = " Beam ", ["author"] = " Author ",
            ["projectTitle"] = "  ", ["reference"] = " Drawing " };
        var loaded = ProjectFileCodec.Deserialize(Encoding.UTF8.GetBytes(root.ToJsonString()));
        Assert.Equal(new ProjectInfo("Beam", null, "Drawing", "Author"), loaded.Info);
        Assert.Equal("Drawing", JsonNode.Parse(ProjectFileCodec.Serialize(loaded))!["info"]!["reference"]!.GetValue<string>());
    }

    [Theory]
    [InlineData(null, null)] [InlineData("", null)] [InlineData(" \t ", null)]
    [InlineData(" Ada Lovelace ", "Ada Lovelace")]
    public void OptionalAuthorIsNormalizedAndRoundtripsWithoutLosingProjectData(string? author, string? expected)
    {
        for (int section = 0; section < 5; section++)
        {
            var state = State(section) with { Info = new(" Beam ", " Project ", " Drawing ", author) };
            Assert.Equal(expected, state.Info.Author);
            var bytes = ProjectFileCodec.Serialize(state);
            var loaded = ProjectFileCodec.Deserialize(bytes);
            Assert.True(Regular(state).ContentEquals(loaded));
            Assert.Equal(expected, loaded.Info!.Author);
            var root = JsonNode.Parse(bytes)!;
            Assert.Equal(ProjectFileCodec.Version, root["formatVersion"]!.GetValue<int>());
            Assert.Equal(expected is not null, root["info"]!.AsObject().ContainsKey("author"));
        }
    }

    [Theory]
    [InlineData(null)] [InlineData("null")] [InlineData("\"\"")] [InlineData("\" \\t \"")]
    public void CurrentVersionReadsMissingNullAndBlankAuthors(string? author)
    {
        var state = State() with { Info = new("Beam", "Project", "Drawing", null) };
        var root = JsonNode.Parse(ProjectFileCodec.Serialize(state))!;
        if (author is not null) root["info"]!["author"] = JsonNode.Parse(author);
        Assert.True(Regular(state).ContentEquals(Read(root)));
    }

    [Theory]
    [InlineData("calculationTitle", null)] [InlineData("calculationTitle", "null")]
    [InlineData("calculationTitle", "\" \\t\"")] [InlineData("calculationTitle", "123")]
    [InlineData("author", "true")] [InlineData("author", "123")] [InlineData("author", "{}")]
    public void CurrentAndHistoricalInfoValidation(string field, string? value)
    {
        var root = JsonNode.Parse(ProjectFileCodec.Serialize(State() with { Info = new("Beam", null, null, null) }))!;
        if (value is null) root["info"]!.AsObject().Remove(field);
        else root["info"]![field] = JsonNode.Parse(value);
        if (field == "calculationTitle" && value != "123") Assert.Null(Read(root).Info);
        else Assert.Throws<ProjectFormatException>(() => Read(root));
        root["formatVersion"] = 9;
        Assert.Throws<ProjectFormatException>(() => Read(root));
    }

    [Theory]
    [InlineData(null)] [InlineData("")] [InlineData(" \t ")]
    public void DirectVersionThreeMappingStillRequiresAnAuthor(string? author)
    {
        var current = JsonSerializer.Deserialize<ProjectFileV4>(AsHistorical(JsonNode.Parse(ProjectFileCodec.Serialize(State()))!, 4).ToJsonString(),
            ProjectFileCodec.JsonOptions)!;
        var historical = new ProjectFileV3 { Format = ProjectFileCodec.Format, FormatVersion = 3,
            Document = current.Document, Presentation = current.Presentation,
            Info = new() { CalculationTitle = "Beam", Author = author! } };
        Assert.Throws<ProjectFormatException>(() => ProjectFileCodec.FromDto(historical));
        Assert.Throws<ProjectFormatException>(() => ProjectFileCodec.FromDto(historical with { FormatVersion = 4 }));
    }

    [Theory]
    [InlineData(0)] [InlineData(1)] [InlineData(2)] [InlineData(3)] [InlineData(4)]
    public void HistoricalVersionThreeInfoAndTechnicalDataSurviveSavingAsTheCurrentVersion(int section)
    {
        var state = State(section) with { Info = new("Beam", "Project", "Drawing", "Author") };
        var historical = JsonNode.Parse(ProjectFileCodec.Serialize(state))!;
        AsHistorical(historical, 3);
        var loaded = Read(historical);
        Assert.True(Regular(state).ContentEquals(loaded));
        var current = JsonNode.Parse(ProjectFileCodec.Serialize(loaded))!;
        Assert.Equal(ProjectFileCodec.Version, current["formatVersion"]!.GetValue<int>());
        // The distributed loads keep their values; only their wire shape differs between the versions.
        var downgraded = AsHistorical(JsonNode.Parse(current.ToJsonString())!, 3);
        foreach (string field in new[] { "info", "document", "presentation" })
            Assert.True(JsonNode.DeepEquals(historical[field], downgraded[field]), field);
        Assert.True(loaded.ContentEquals(Read(current)));
    }
}
