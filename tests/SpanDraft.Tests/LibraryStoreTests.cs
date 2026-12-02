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
                token => store.SaveAsync(new([MaterialEntry()]), token));
        }
        var sections = new SectionLibraryStore(files, path, ensureDirectory);
        return (async () => (await sections.LoadAsync()).All.Count,
            token => sections.SaveAsync(new([new("Fixture section", SectionTestShapes.Shape(4, r: .5))]), token));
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
            Assert.Equal("library", path); Assert.Equal(token, actualToken); Assert.Equal(1, directories);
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
            "version" => Encoding.UTF8.GetBytes(json.Replace($"\"formatVersion\": {(material ? MaterialLibraryCodec.Version : SectionLibraryCodec.Version)}", "\"formatVersion\": 99")),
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

        Assert.Equal(LibraryFailureKind.Format, services.Materials.State.Failure?.Kind);
        Assert.Equal(LibraryFailureKind.Format, services.Sections.State.Failure?.Kind);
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
}
