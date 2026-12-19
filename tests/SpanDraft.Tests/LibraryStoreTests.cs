using System.Text;
using System.Text.Json;
using SpanDraft.Core.Materials;
using SpanDraft.Core.Sections;
using SpanDraft.Core.Units;
using SpanDraft.Desktop.Libraries;
using SpanDraft.Desktop.Persistence;
using SpanDraft.Desktop.Services;
using Xunit;
using static SpanDraft.Tests.LibraryTestSupport;
using static SpanDraft.Tests.ProjectTestSupport;

namespace SpanDraft.Tests;

public sealed class LibraryStoreTests
{
    private static (Func<Task<int>> Load, Func<CancellationToken, Task> Save) Store(bool material,
        IProjectFileStore files, string path, Action? ensureDirectory = null)
    {
        if (material)
        {
            var store = new MaterialLibraryStore(files, path, ensureDirectory);
            return (async () => (await store.LoadAsync()).All.Count,
                async token => await store.SaveAsync(new([MaterialEntry()]), await files.ReadAsync(path), token));
        }
        var sections = new SectionLibraryStore(files, path, ensureDirectory);
        return (async () => (await sections.LoadAsync()).All.Count,
            async token => await sections.SaveAsync(new([new("Fixture section", SectionTestShapes.Shape(4, r: .5))]), await files.ReadAsync(path), token));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task MissingFileLoadsEmptyAndSavingUsesExistingAtomicStore(bool material)
    {
        var files = new Files(); int directories = 0;
        var store = Store(material, files, "library", () => directories++);
        Assert.Equal(0, await store.Load()); Assert.Empty(files.Writes); Assert.Equal(0, directories);
        var token = TestContext.Current.CancellationToken;
        files.BeforeWrite = (path, bytes, actualToken) =>
        {
            // The new state is kept as a version first; this checks the write of the library file itself.
            if (path != "library") return Task.CompletedTask;
            Assert.Equal(token, actualToken); Assert.Equal(1, directories);
            if (material) Assert.Single(MaterialLibraryCodec.Deserialize(bytes).All);
            else Assert.Single(SectionLibraryCodec.Deserialize(bytes).All);
            return Task.CompletedTask;
        };
        await store.Save(token);
        Assert.Equal(new[] { "library" }, files.Writes); Assert.Equal(1, await store.Load());
    }

    [Theory]
    [InlineData(false, "broken")]
    [InlineData(true, "broken")]
    [InlineData(false, "version")]
    [InlineData(true, "version")]
    [InlineData(false, "domain")]
    [InlineData(true, "domain")]
    [InlineData(false, "byte")]
    [InlineData(true, "byte")]
    [InlineData(false, "surrogate")]
    [InlineData(true, "surrogate")]
    public async Task DamagedFilesAreNeverReplacedEvenAfterFailedLoadOrWithANewStore(bool material, string failure)
    {
        var files = new Files();
        var store = Store(material, files, "library"); await store.Save(TestContext.Current.CancellationToken);
        string json = Encoding.UTF8.GetString(files.Data["library"]);
        files.Data["library"] = failure switch
        {
            "byte" or "surrogate" => UnreadableFormat(files.Data["library"], failure),
            "broken" => Encoding.UTF8.GetBytes("{"),
            "version" => Encoding.UTF8.GetBytes(System.Text.RegularExpressions.Regex.Replace(json, "\"formatVersion\": \\d+", "\"formatVersion\": 99")),
            _ => Encoding.UTF8.GetBytes(material ? json.Replace("\"yieldStrength\": 2345678.901234567", "\"yieldStrength\": -1")
                : json.Replace("\"radius\": 0.5", "\"radius\": -1"))
        };
        byte[] original = files.Data["library"].ToArray(); files.Writes.Clear(); int directories = 0;
        var guarded = Store(material, files, "library", () => directories++);
        await Assert.ThrowsAsync<LibraryFormatException>(() => guarded.Load());
        await Assert.ThrowsAsync<LibraryFormatException>(() => guarded.Save(TestContext.Current.CancellationToken));
        await Assert.ThrowsAsync<LibraryFormatException>(() => Store(material, files, "library").Save(TestContext.Current.CancellationToken));
        Assert.Equal(original, files.Data["library"]); Assert.Empty(files.Writes); Assert.Equal(0, directories);
    }

    // The format value is read by hand, before the serializer sees the file.
    private static byte[] UnreadableFormat(byte[] json, string defect)
    {
        string format = Encoding.UTF8.GetString(json).Contains(MaterialLibraryCodec.Format)
            ? MaterialLibraryCodec.Format : SectionLibraryCodec.Format;
        if (defect == "surrogate")
            return Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(json).Replace($"\"{format}\"", "\"\\uD800\""));
        var damaged = json.ToArray();
        damaged[damaged.AsSpan().IndexOf(Encoding.UTF8.GetBytes(format))] = 0xFC;
        return damaged;
    }

    // Startup awaits both libraries, so a file nobody can read must close its library instead of failing the load.
    [Theory]
    [InlineData("byte")]
    [InlineData("surrogate")]
    public async Task UnreadableTextInBothLibrariesLeavesThemUnavailableAndStartupContinues(string defect)
    {
        var files = new Files();
        files.Data["materials"] = UnreadableFormat(MaterialLibraryCodec.Serialize(new([MaterialEntry()])), defect);
        files.Data["sections"] = UnreadableFormat(
            SectionLibraryCodec.Serialize(new([new("Fixture section", SectionTestShapes.Shape(4))])), defect);
        var services = TestServices.Create(materialStore: new(files, "materials"), sectionStore: new(files, "sections"), load: false);

        await WaitFor(services.InitializeAsync());

        Assert.Equal(LibraryFailureKind.Damaged, services.Materials.State.Failure?.Kind);
        Assert.Equal(LibraryFailureKind.Damaged, services.Sections.State.Failure?.Kind);
        Assert.False(services.Materials.CanMutate);
        Assert.False(services.Sections.CanMutate);
        Assert.NotNull(services.Materials.BuiltIns);
        Assert.Empty(files.Writes);
    }

    // A document of each format that uses every string-carrying member, including every section type.
    private static (byte[] Bytes, Action<byte[]> Decode) TextDocument(string kind, string text)
    {
        var material = MaterialNoteTestSupport.WithNote(
            WithMetadata(MaterialEntry(text), MaterialCategory.StainlessSteel, "1.2345", ["Standard"]),
            new MaterialNote("Note", new Dictionary<string, string> { ["de"] = "Hinweis" }));
        var manual = new ManualSectionDefinition(Area.FromSquareMeters(.001),
            new(SectionAxisDesignation.Y, SecondMomentOfArea.FromMetersToTheFourth(1e-7), SectionModulus.FromCubicMeters(2e-5)),
            new(SectionAxisDesignation.Z, SecondMomentOfArea.FromMetersToTheFourth(3e-7), SectionModulus.FromCubicMeters(4e-5)));
        byte[] materials = MaterialLibraryCodec.Serialize(new([material]));
        return kind switch
        {
            "material library" => (materials, b => MaterialLibraryCodec.Deserialize(b)),
            "material catalog" => (Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(materials)
                .Replace(MaterialLibraryCodec.Format, MaterialCatalogCodec.Format)), b => MaterialCatalogCodec.Deserialize(b)),
            _ => (SectionLibraryCodec.Serialize(new(Enumerable.Range(0, 8)
                    .Select(i => new SectionLibraryEntry($"{text} {i}", SectionTestShapes.Shape(i)))
                    .Append(new SectionLibraryEntry(text, manual)))),
                b => SectionLibraryCodec.Deserialize(b))
        };
    }

    [Theory]
    [InlineData("material library")]
    [InlineData("material catalog")]
    [InlineData("section library")]
    public void UnreadableTextInAnyStringIsAtMostAFormatError(string kind)
    {
        var (bytes, decode) = TextDocument(kind, "Name");
        decode(bytes);
        var literals = new List<(int Start, int Length)>();
        var reader = new Utf8JsonReader(bytes);
        while (reader.Read())
            if (reader.TokenType is JsonTokenType.PropertyName or JsonTokenType.String)
                literals.Add(((int)reader.TokenStartIndex, reader.ValueSpan.Length + 2));
        Assert.NotEmpty(literals);
        foreach (var (start, length) in literals)
        {
            List<byte[]> damaged =
            [
                [.. bytes[..start], .. "\"\\uD800\""u8.ToArray(), .. bytes[(start + length)..]],
                [.. bytes[..start], .. "\"\\uDC00\""u8.ToArray(), .. bytes[(start + length)..]]
            ];
            if (length > 2)
            {
                var invalid = bytes.ToArray();
                invalid[start + 1] = 0xFC;
                damaged.Add(invalid);
            }
            foreach (var input in damaged)
            {
                var error = Record.Exception(() => decode(input));
                Assert.True(error is null or LibraryFormatException,
                    $"{error?.GetType().Name} for {Encoding.UTF8.GetString(bytes, start, length)}: {error?.Message}");
            }
        }
    }

    // Compatibility: what was accepted before stays accepted.
    [Theory]
    [InlineData("material library")]
    [InlineData("material catalog")]
    [InlineData("section library")]
    public void ValidUnicodeAndTextThatIsNeverReadStayAccepted(string kind)
    {
        const string text = "Träger 😀";
        var (bytes, decode) = TextDocument(kind, text);
        decode(bytes);
        int body = Array.IndexOf(bytes, (byte)'{') + 1;
        // Raw non-ASCII text, and bytes that are not UTF-8 in the value of a property nobody reads.
        decode([.. bytes[..body], .. Encoding.UTF8.GetBytes($"\"unread\":\"{text}\","), .. bytes[body..]]);
        decode([.. bytes[..body], .. "\"unread\":\""u8.ToArray(), 0xFC, .. "\","u8.ToArray(), .. bytes[body..]]);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task ReadFailuresPropagateWithoutFallbackOrWrite(bool material, bool unauthorized)
    {
        var files = new Files { BeforeRead = _ => throw (unauthorized
            ? new UnauthorizedAccessException("Injected") : new IOException("Injected")) };
        var store = Store(material, files, "library");
        var load = await Record.ExceptionAsync(() => store.Load());
        var save = await Record.ExceptionAsync(() => store.Save(TestContext.Current.CancellationToken));
        Assert.Equal(unauthorized ? typeof(UnauthorizedAccessException) : typeof(IOException), load!.GetType());
        Assert.Equal(load.GetType(), save!.GetType()); Assert.Empty(files.Writes); Assert.Empty(files.Data);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WriteFailureAndCancellationKeepPreviousFile(bool material)
    {
        var files = new Files(); var store = Store(material, files, "library");
        await store.Save(TestContext.Current.CancellationToken); byte[] previous = files.Data["library"].ToArray();
        files.Writes.Clear(); files.FailWritePath = "library";
        await Assert.ThrowsAsync<IOException>(() => store.Save(TestContext.Current.CancellationToken));
        Assert.Equal(previous, files.Data["library"]); Assert.Empty(files.Writes);
        files.FailWritePath = null;
        using var cancelled = new CancellationTokenSource(); cancelled.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => store.Save(cancelled.Token));
        Assert.Equal(previous, files.Data["library"]); Assert.Empty(files.Writes);
        int directories = 0;
        using var duringRead = new CancellationTokenSource();
        files.BeforeRead = _ => { duringRead.Cancel(); return Task.CompletedTask; };
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            Store(material, files, "library", () => directories++).Save(duringRead.Token));
        Assert.Equal(0, directories); Assert.Empty(files.Writes); Assert.Equal(previous, files.Data["library"]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task PhysicalStoresCreateDirectoryAndPreserveCorruptDataWithoutTemporaryFiles(bool material)
    {
        string directory = Path.Combine(Path.GetTempPath(), "SpanDraft-library-tests-" + Guid.NewGuid().ToString("N"));
        string path = Path.Combine(directory, "library.json");
        try
        {
            var store = Store(material, new ProjectFileStore(), path, () => Directory.CreateDirectory(directory));
            Assert.Equal(0, await store.Load()); Assert.False(Directory.Exists(directory));
            await store.Save(TestContext.Current.CancellationToken); Assert.Equal(1, await store.Load());
            await store.Save(TestContext.Current.CancellationToken); Assert.Equal(1, await store.Load());
            Assert.Empty(Directory.GetFiles(directory, "*.tmp"));
            await File.WriteAllTextAsync(path, "{", TestContext.Current.CancellationToken);
            await Assert.ThrowsAsync<LibraryFormatException>(() => store.Load());
            await Assert.ThrowsAsync<LibraryFormatException>(() => store.Save(TestContext.Current.CancellationToken));
            Assert.Equal("{", await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken));
            Assert.Empty(Directory.GetFiles(directory, "*.tmp"));
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true); }
    }

    [Fact]
    public void LocalPathsUseTheExistingSpanDraftApplicationDataDirectory()
    {
        string directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SpanDraft");
        Assert.Equal(Path.Combine(directory, "material-library.json"), MaterialLibraryStore.Local(new Files()).FilePath);
        Assert.Equal(Path.Combine(directory, "section-library.json"), SectionLibraryStore.Local(new Files()).FilePath);
    }

    // ---- Section library migration from format version 1 ---------------------------------------------------------

    private static SectionLibraryService LoadedService(Files files, string path = "sections")
    {
        var service = new SectionLibraryService(new SectionLibraryStore(files, path));
        service.LoadAsync().GetAwaiter().GetResult();
        return service;
    }

    [Fact]
    public async Task LoadingAVersion1FileNeverRewritesItAndTheFirstChangeMigratesItLosslessly()
    {
        var files = new Files(); byte[] v1 = Encoding.UTF8.GetBytes(SectionLibraryV1Fixture);
        files.Data["sections"] = v1.ToArray();
        var service = LoadedService(files);
        Assert.True(service.CanMutate); Assert.Equal(9, service.State.Snapshot!.All.Count);
        Assert.Equal(v1, files.Data["sections"]); Assert.Empty(files.Writes);
        // A change that decides to do nothing writes nothing either.
        Assert.True((await service.SetFavoriteAsync(service.State.Snapshot.Find("Circle")!, false)).Succeeded);
        Assert.Equal(v1, files.Data["sections"]); Assert.Empty(files.Writes); Assert.Equal(0, service.Revision);

        Assert.True((await service.SetFavoriteAsync(service.State.Snapshot.Find("Circle")!, true)).Succeeded);
        var migrated = SectionLibraryCodec.Deserialize(files.Data["sections"]);
        Assert.Equal(2, System.Text.Json.Nodes.JsonNode.Parse(files.Data["sections"])!["formatVersion"]!.GetValue<int>());
        Assert.Equal(new[] { "Circle" }, migrated.All.Where(e => e.IsFavorite).Select(e => e.Name));
        foreach (var (entry, (_, section)) in migrated.All.Zip(SectionLibraryV1Expected()))
            Assert.True(SectionLibraryEntry.SameDefinition(section, entry.Section), entry.Name);
        Assert.Single(files.Writes);
    }

    [Fact]
    public async Task AFailedMigrationKeepsTheOriginalFileThePublishedStateAndTheRevision()
    {
        var files = new Files(); byte[] v1 = Encoding.UTF8.GetBytes(SectionLibraryV1Fixture);
        files.Data["sections"] = v1.ToArray();
        var service = LoadedService(files); var before = service.State.Snapshot; int events = 0; service.Changed += _ => events++;
        files.FailWritePath = "sections";
        var result = await service.AddAsync("New", SectionLibraryV1Expected()[0].Section);
        Assert.Equal(LibraryMutationOutcome.PersistFailed, result.Outcome);
        Assert.Equal(v1, files.Data["sections"]); Assert.Same(before, service.State.Snapshot); Assert.Equal(0, service.Revision); Assert.Equal(0, events);
        files.FailWritePath = null;
        Assert.True((await service.AddAsync("New", SectionLibraryV1Expected()[0].Section)).Succeeded);
        Assert.Equal(10, SectionLibraryCodec.Deserialize(files.Data["sections"]).All.Count);
    }

    [Theory]
    [InlineData("future")]
    [InlineData("broken")]
    public async Task AnUnsupportedOrDamagedSectionFileIsNeverOverwrittenByAMigrationAttempt(string defect)
    {
        var files = new Files(); var v2 = SectionLibraryCodec.Serialize(new([new("A", SectionTestShapes.Shape(0))]));
        files.Data["sections"] = defect == "broken" ? Encoding.UTF8.GetBytes("{")
            : Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(v2).Replace("\"formatVersion\": 2", "\"formatVersion\": 3"));
        byte[] original = files.Data["sections"].ToArray();
        var service = LoadedService(files);
        Assert.False(service.CanMutate);
        Assert.Equal(LibraryMutationOutcome.Unavailable, (await service.AddAsync("B", SectionTestShapes.Shape(1))).Outcome);
        // Even a store that was created later refuses to replace the file.
        await Assert.ThrowsAsync<LibraryFormatException>(() => new SectionLibraryStore(files, "sections")
            .SaveAsync(new([new("B", SectionTestShapes.Shape(1))]), original, TestContext.Current.CancellationToken));
        Assert.Equal(original, files.Data["sections"]); Assert.Empty(files.Writes);
    }

    [Fact]
    public async Task AVersion2FileWithGroupsAndFavoritesSurvivesALoadAndChangeRoundtripUnchangedElsewhere()
    {
        var files = new Files();
        var seed = new UserSectionLibrary([new("A", SectionTestShapes.Shape(0), "Wellen", true), new("B", SectionTestShapes.Shape(1))],
            [new SectionLibraryGroup("Wellen"), new("Leer")]);
        files.Data["sections"] = SectionLibraryCodec.Serialize(seed);
        var service = LoadedService(files);
        await service.AddAsync("C", SectionTestShapes.Shape(2));
        var saved = SectionLibraryCodec.Deserialize(files.Data["sections"]);
        Assert.Equal(new[] { "Wellen", "Leer" }, saved.Groups.Select(g => g.Name));
        Assert.Equal(new string?[] { "Wellen", null, null }, saved.All.Select(e => e.GroupName));
        Assert.Equal(new[] { true, false, false }, saved.All.Select(e => e.IsFavorite));
    }

    [Fact]
    public void TheMaterialLibraryFileContractIsUnchangedAndStillRejectsVersion2()
    {
        Assert.Equal(1, MaterialLibraryCodec.Version);
        var json = MaterialLibraryCodec.Serialize(new([MaterialEntry()]));
        Assert.Contains("\"formatVersion\": 1", Encoding.UTF8.GetString(json));
        Assert.Throws<LibraryFormatException>(() => MaterialLibraryCodec.Deserialize(
            Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(json).Replace("\"formatVersion\": 1", "\"formatVersion\": 2"))));
    }
}
