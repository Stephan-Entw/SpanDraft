using System.Text;
using SpanDraft.Desktop.Libraries;
using SpanDraft.Desktop.Persistence;
using SpanDraft.Desktop.Services;
using Xunit;
using static SpanDraft.Tests.LibraryTestSupport;
using static SpanDraft.Tests.LibraryVersionTestSupport;
using static SpanDraft.Tests.ProjectTestSupport;

namespace SpanDraft.Tests;

/// <summary>
/// The shared file protection of both user libraries: every write expects the file to hold what the library read or
/// wrote last, under a writer lock; the replaced state is kept as a version; a damaged file is replaced by an empty
/// library only on request and only without an intact version, and a chosen file is restored only after it was
/// completely validated.
/// </summary>
public sealed class LibraryFileProtectionTests
{
    private static readonly DateTime Clock = new(2026, 12, 17, 10, 30, 0, DateTimeKind.Utc);

    /// <summary>One user library behind its service, the same operations for materials and sections.</summary>
    internal sealed class Library
    {
        private readonly MaterialLibraryService? _materials;
        private readonly SectionLibraryService? _sections;

        public Library(bool material, Files files, string path = "library.json")
        {
            Path = path; IsMaterial = material;
            if (material) _materials = new(new MaterialLibraryStore(files, path, clock: () => Clock));
            else _sections = new(new SectionLibraryStore(files, path, clock: () => Clock));
        }

        public string Path { get; }
        public bool IsMaterial { get; }
        public Task LoadAsync() => _materials?.LoadAsync() ?? _sections!.LoadAsync();
        public Task ReloadAsync() => _materials?.ReloadAsync() ?? _sections!.ReloadAsync();
        public Task<LibraryMutationResult> AddAsync(string name) => _materials is not null
            ? _materials.AddAsync(MaterialEntry(name)) : _sections!.AddAsync(name, SectionTestShapes.Shape(4));
        public IReadOnlyList<string> Names => _materials is not null ? _materials.State.Snapshot?.All.Select(e => e.Name).ToArray() ?? []
            : _sections!.State.Snapshot?.All.Select(e => e.Name).ToArray() ?? [];
        public LibraryFailure? Failure => _materials is not null ? _materials.State.Failure : _sections!.State.Failure;
        public bool IsOutdated => _materials is not null ? _materials.State.IsOutdated : _sections!.State.IsOutdated;
        public bool CanMutate => _materials?.CanMutate ?? _sections!.CanMutate;
        public long Revision => _materials?.Revision ?? _sections!.Revision;
        public Task<LibraryMutationResult> StartEmptyAsync() => _materials is not null
            ? _materials.StartEmptyAsync(_materials.State) : _sections!.StartEmptyAsync(_sections.State);
        public LibraryVersionInventory? OfferedVersions => _materials is not null ? _materials.State.Versions : _sections!.State.Versions;
        public Task<LibraryVersionInventory> ListVersionsAsync() => _materials?.ListVersionsAsync() ?? _sections!.ListVersionsAsync();
        public async Task<LibraryMutationResult> RestoreVersionAsync(LibraryVersion version) => _materials is not null
            ? await _materials.RestoreAsync(await _materials.RestoreCandidateAsync(version), _materials.State)
            : await _sections!.RestoreAsync(await _sections.RestoreCandidateAsync(version), _sections.State);
        public async Task<(bool CanRestore, LibraryFailureKind? Failure, Func<Task<LibraryMutationResult>> Restore)> InspectAsync(string path)
        {
            if (_materials is not null)
            {
                var candidate = await _materials.InspectRestoreAsync(path); var state = _materials.State;
                return (candidate.CanRestore, candidate.Failure?.Kind, () => _materials.RestoreAsync(candidate, state));
            }
            var sections = await _sections!.InspectRestoreAsync(path); var current = _sections.State;
            return (sections.CanRestore, sections.Failure?.Kind, () => _sections.RestoreAsync(sections, current));
        }
        public byte[] File(params string[] names) => IsMaterial
            ? MaterialLibraryCodec.Serialize(new(names.Select(n => MaterialEntry(n))))
            : SectionLibraryCodec.Serialize(new(names.Select(n => new SectionLibraryEntry(n, SectionTestShapes.Shape(4)))));
        public string Format => IsMaterial ? MaterialLibraryCodec.Format : SectionLibraryCodec.Format;
        public int Version => IsMaterial ? MaterialLibraryCodec.Version : SectionLibraryCodec.Version;
    }

    private static async Task<Library> Loaded(bool material, Files files, string path = "library.json")
    {
        var library = new Library(material, files, path);
        await library.LoadAsync();
        return library;
    }

    // ---- guarded writes ---------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ASecondInstanceNeverOverwritesTheFirstAndCanContinueAfterAReload(bool material)
    {
        var files = new Files();
        files.Data["library.json"] = new Library(material, files).File("Seed");
        var first = await Loaded(material, files); var second = await Loaded(material, files);

        Assert.True((await first.AddAsync("First")).Succeeded);
        long revision = second.Revision;
        var refused = await second.AddAsync("Second");

        Assert.Equal(LibraryConflictKind.FileChanged, refused.Conflict);
        Assert.True(second.IsOutdated); Assert.False(second.CanMutate); Assert.True(second.Revision > revision);
        Assert.Equal(["Seed"], second.Names);
        Assert.Equal(["Seed", "First"], (await Loaded(material, files)).Names);
        await second.ReloadAsync();
        Assert.False(second.IsOutdated);
        Assert.True((await second.AddAsync("Second")).Succeeded);
        Assert.Equal(["Seed", "First", "Second"], (await Loaded(material, files)).Names);
    }

    [Theory]
    [InlineData(false, "changed")]
    [InlineData(true, "changed")]
    [InlineData(false, "deleted")]
    [InlineData(true, "deleted")]
    [InlineData(false, "created")]
    [InlineData(true, "created")]
    [InlineData(false, "same")]
    [InlineData(true, "same")]
    public async Task AnyChangeOutsideTheLibraryRefusesTheWriteAndKeepsTheFile(bool material, string change)
    {
        var files = new Files(); var probe = new Library(material, files);
        if (change != "created") files.Data["library.json"] = probe.File("Seed");
        var library = await Loaded(material, files);
        switch (change)
        {
            case "changed": files.Data["library.json"] = probe.File("Seed", "Outside"); break;
            case "deleted": files.Data.TryRemove("library.json", out _); break;
            case "created": files.Data["library.json"] = probe.File("Outside"); break;
            // Negative control: identical bytes written by someone else are no change.
            default: files.Data["library.json"] = files.Content("library.json")!; break;
        }
        byte[]? before = files.Content("library.json"); files.Writes.Clear();

        var result = await library.AddAsync("Mine");

        if (change == "same") { Assert.True(result.Succeeded); return; }
        Assert.Equal(LibraryConflictKind.FileChanged, result.Conflict);
        Assert.Equal(before, files.Content("library.json")); Assert.Empty(files.Writes);
        Assert.True(library.IsOutdated);
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    [InlineData(true, false)]
    public async Task AWriterThatComesBetweenCheckAndWriteWaitsForTheLockAndThenFindsTheChange(bool material, bool locked)
    {
        var files = new Files { WithoutWriterLock = !locked };
        files.Data["library.json"] = new Library(material, files).File("Seed");
        var first = await Loaded(material, files); var second = await Loaded(material, files);
        Task<LibraryMutationResult>? competing = null;
        files.BeforeWrite = (path, _, _) =>
        {
            // The first writer has checked the file and holds the lock; the second instance tries to write now.
            if (path == "library.json" && competing is null)
            {
                competing = second.AddAsync("Second");
                if (locked) Assert.False(competing.IsCompleted);
            }
            return Task.CompletedTask;
        };

        Assert.True((await first.AddAsync("First")).Succeeded);
        var result = await competing!;

        if (locked)
        {
            Assert.Equal(LibraryConflictKind.FileChanged, result.Conflict);
            Assert.Equal(["Seed", "First"], (await Loaded(material, files)).Names);
        }
        else
        {
            // Negative control: without the lock the same interleaving loses an update.
            Assert.True(result.Succeeded);
            Assert.DoesNotContain("Second", (await Loaded(material, files)).Names);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AFailedWriteKeepsTheExpectationSoTheNextWriteStillSucceeds(bool material)
    {
        var files = new Files();
        files.Data["library.json"] = new Library(material, files).File("Seed");
        var library = await Loaded(material, files);
        files.FailWritePath = "library.json";
        Assert.Equal(LibraryMutationOutcome.PersistFailed, (await library.AddAsync("Lost")).Outcome);
        Assert.False(library.IsOutdated); Assert.Equal(["Seed"], library.Names);
        files.FailWritePath = null;
        Assert.True((await library.AddAsync("Kept")).Succeeded);
        Assert.Equal(["Seed", "Kept"], (await Loaded(material, files)).Names);
    }

    // ---- an empty start after a damaged file ------------------------------------------------------------------------

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ADamagedFileWithoutVersionsStartsEmptyAndIsKeptAsADamagedOriginal(bool material)
    {
        var files = new Files();
        byte[] damaged = Encoding.UTF8.GetBytes("{ \"format\": \"broken");
        files.Data["library.json"] = damaged;
        var library = await Loaded(material, files);
        Assert.Equal(LibraryFailureKind.Damaged, library.Failure?.Kind);
        Assert.Equal(new { Accessible = true, Complete = true, Intact = false },
            new { Accessible = library.OfferedVersions!.IsAccessible, Complete = library.OfferedVersions.IsComplete, Intact = library.OfferedVersions.HasIntact });

        var result = await library.StartEmptyAsync();

        Assert.True(result.Succeeded);
        var versions = Versions(files);
        Assert.Equal(["damaged", "empty"], versions.Select(v => v.Reason));
        Assert.Equal(damaged, versions[0].Content);
        Assert.Equal(files.Content("library.json"), versions[1].Content); Assert.False(versions[1].Pending);
        Assert.Null(library.Failure); Assert.Empty(library.Names); Assert.True(library.CanMutate);
        Assert.Empty((await Loaded(material, files)).Names);
    }

    [Theory]
    [InlineData(false, "foreign")]
    [InlineData(true, "foreign")]
    [InlineData(false, "newer")]
    [InlineData(true, "newer")]
    [InlineData(false, "access")]
    [InlineData(true, "access")]
    [InlineData(false, "valid")]
    [InlineData(true, "valid")]
    [InlineData(false, "intact version")]
    [InlineData(true, "intact version")]
    [InlineData(false, "unconfirmed version")]
    [InlineData(true, "unconfirmed version")]
    [InlineData(false, "versions inaccessible")]
    [InlineData(true, "versions inaccessible")]
    public async Task NoOtherStateStartsEmpty(bool material, string content)
    {
        var files = new Files(); var probe = new Library(material, files);
        files.Data["library.json"] = content switch
        {
            "foreign" => Encoding.UTF8.GetBytes("{ \"format\": \"SpanDraft.Project\", \"formatVersion\": 10 }"),
            "newer" => Encoding.UTF8.GetBytes($"{{ \"format\": \"{probe.Format}\", \"formatVersion\": {probe.Version + 1} }}"),
            "valid" or "access" => probe.File("Seed"),
            _ => Encoding.UTF8.GetBytes("{")
        };
        if (content is "intact version" or "unconfirmed version")
        {
            byte[] intact = probe.File("Kept");
            files.Data[Path.Combine(VersionsDirectory, $"00000001_20261201T080000000Z_{Sum(intact)}_saved{(content == "unconfirmed version" ? ".pending" : "")}.json")] = intact;
        }
        if (content == "versions inaccessible") files.FailListDirectories.Add(VersionsDirectory);
        if (content == "access") files.BeforeRead = _ => throw new IOException("Injected read failure.");
        var library = await Loaded(material, files);
        files.BeforeRead = null; byte[] before = files.Content("library.json")!; files.Writes.Clear();

        var result = await library.StartEmptyAsync();

        Assert.Equal(LibraryConflictKind.StateChanged, result.Conflict);
        Assert.Equal(before, files.Content("library.json")); Assert.Empty(files.Writes);
    }

    [Theory]
    [InlineData(false, "version fails")]
    [InlineData(true, "version fails")]
    [InlineData(false, "version corrupt")]
    [InlineData(true, "version corrupt")]
    [InlineData(false, "changed")]
    [InlineData(true, "changed")]
    [InlineData(false, "intact version appeared")]
    [InlineData(true, "intact version appeared")]
    public async Task AnEmptyStartWhoseVersionFailsOrWhoseStateChangedWritesNothing(bool material, string failure)
    {
        var files = new Files(); var probe = new Library(material, files);
        byte[] damaged = Encoding.UTF8.GetBytes("{");
        files.Data["library.json"] = damaged;
        var library = await Loaded(material, files);
        switch (failure)
        {
            case "version fails": files.FailWritePrefix = VersionsDirectory; break;
            case "version corrupt": files.CorruptWritePrefix = VersionsDirectory; break;
            case "changed": files.Data["library.json"] = Encoding.UTF8.GetBytes("{ \"other\""); break;
            default:
                // Another instance kept an intact version since the band was shown: the empty start is checked again under the lock.
                byte[] intact = probe.File("Kept");
                files.Data[Path.Combine(VersionsDirectory, $"00000001_20261201T080000000Z_{Sum(intact)}_saved.json")] = intact;
                break;
        }
        byte[] before = files.Content("library.json")!;

        var result = await library.StartEmptyAsync();

        Assert.False(result.Succeeded);
        Assert.Equal(failure switch
        {
            "changed" => (LibraryConflictKind?)LibraryConflictKind.FileChanged,
            "intact version appeared" => LibraryConflictKind.StateChanged,
            _ => null
        }, result.Conflict);
        if (failure.StartsWith("version", StringComparison.Ordinal))
        {
            Assert.Equal(LibraryMutationOutcome.PersistFailed, result.Outcome);
            Assert.IsType<LibraryVersionException>(result.Failure);
            // No faulty version remains.
            Assert.Empty(Versions(files));
        }
        Assert.Equal(before, files.Content("library.json"));
        Assert.Equal(LibraryFailureKind.Damaged, library.Failure?.Kind);
    }

    // ---- restoring a copy -------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ARestoreKeepsTheCurrentFileAsAVersionAndWritesTheValidatedFileVerbatim(bool material)
    {
        var files = new Files(); var probe = new Library(material, files);
        byte[] current = probe.File("Current");
        // A copy in its own layout: it is restored byte for byte, not re-serialized.
        byte[] copy = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(probe.File("Restored")).Replace("\n", "\r\n"));
        files.Data["library.json"] = current; files.Data["elsewhere/copy.json"] = copy;
        var library = await Loaded(material, files);

        var (canRestore, failure, restore) = await library.InspectAsync("elsewhere/copy.json");
        Assert.True(canRestore); Assert.Null(failure);
        var result = await restore();

        Assert.True(result.Succeeded);
        var versions = Versions(files);
        Assert.Equal(["existing", "restored"], versions.Select(v => v.Reason));
        Assert.Equal(current, versions[0].Content); Assert.Equal(copy, versions[1].Content);
        Assert.Equal(copy, files.Content("library.json"));
        Assert.Equal(["Restored"], library.Names); Assert.True(library.CanMutate);
        Assert.Equal(copy, files.Content("elsewhere/copy.json"));
    }

    [Fact]
    public async Task AVersion1SectionCopyIsRestoredAsVersion1()
    {
        var files = new Files(); var probe = new Library(false, files);
        files.Data["library.json"] = probe.File("Current");
        byte[] v1 = Encoding.UTF8.GetBytes(SectionLibraryV1Fixture);
        files.Data["copy.json"] = v1;
        var library = await Loaded(false, files);
        var (_, _, restore) = await library.InspectAsync("copy.json");
        Assert.True((await restore()).Succeeded);
        Assert.Equal(v1, files.Content("library.json"));
        Assert.Equal(9, library.Names.Count);
    }

    [Theory]
    [InlineData(false, "{", LibraryFailureKind.Damaged)]
    [InlineData(true, "{", LibraryFailureKind.Damaged)]
    [InlineData(false, "{ \"format\": \"SpanDraft.Project\" }", LibraryFailureKind.ForeignFormat)]
    [InlineData(true, "newer", LibraryFailureKind.NewerVersion)]
    [InlineData(false, "other library", LibraryFailureKind.ForeignFormat)]
    [InlineData(true, "missing", LibraryFailureKind.Access)]
    public async Task AnInvalidCopyIsReportedAndCannotBeRestored(bool material, string content, LibraryFailureKind expected)
    {
        var files = new Files(); var probe = new Library(material, files);
        files.Data["library.json"] = probe.File("Current");
        if (content != "missing")
            files.Data["copy.json"] = content switch
            {
                "newer" => Encoding.UTF8.GetBytes($"{{ \"format\": \"{probe.Format}\", \"formatVersion\": {probe.Version + 1} }}"),
                "other library" => new Library(!material, files).File("Other"),
                _ => Encoding.UTF8.GetBytes(content)
            };
        var library = await Loaded(material, files); byte[] before = files.Content("library.json")!; files.Writes.Clear();

        var (canRestore, failure, restore) = await library.InspectAsync("copy.json");

        Assert.False(canRestore); Assert.Equal(expected, failure);
        Assert.Equal(LibraryMutationOutcome.Unavailable, (await restore()).Outcome);
        Assert.Equal(before, files.Content("library.json")); Assert.Empty(files.Writes);
    }

    [Theory]
    [InlineData(false, "copy changed")]
    [InlineData(true, "copy changed")]
    [InlineData(false, "library changed")]
    [InlineData(true, "library changed")]
    [InlineData(false, "reloaded")]
    [InlineData(true, "reloaded")]
    [InlineData(false, "version fails")]
    [InlineData(true, "version fails")]
    [InlineData(false, "version corrupt")]
    [InlineData(true, "version corrupt")]
    [InlineData(false, "write fails")]
    [InlineData(true, "write fails")]
    [InlineData(false, "itself")]
    [InlineData(true, "itself")]
    public async Task AFailedRestoreLeavesTheLibraryFileAndStateAsTheyWere(bool material, string failure)
    {
        var files = new Files(); var probe = new Library(material, files);
        files.Data["library.json"] = probe.File("Current"); files.Data["copy.json"] = probe.File("Restored");
        var library = await Loaded(material, files);
        var (canRestore, _, restore) = await library.InspectAsync(failure == "itself" ? "library.json" : "copy.json");
        Assert.True(canRestore);
        switch (failure)
        {
            case "copy changed": files.Data["copy.json"] = probe.File("Swapped"); break;
            case "library changed": files.Data["library.json"] = probe.File("Outside"); break;
            case "reloaded": await library.ReloadAsync(); break;
            case "version fails": files.FailWritePrefix = VersionsDirectory; break;
            case "version corrupt": files.CorruptWritePrefix = VersionsDirectory; break;
            case "write fails": files.FailWritePath = "library.json"; break;
        }
        byte[] before = files.Content("library.json")!;

        var result = await restore();

        Assert.False(result.Succeeded);
        Assert.Equal(before, files.Content("library.json"));
        Assert.Equal(["Current"], library.Names);
        Assert.Equal(failure switch
        {
            "copy changed" or "library changed" => (LibraryMutationOutcome?)LibraryMutationOutcome.Conflict,
            "reloaded" => LibraryMutationOutcome.Conflict,
            "itself" => LibraryMutationOutcome.Invalid,
            _ => LibraryMutationOutcome.PersistFailed
        }, result.Outcome);
        if (failure == "copy changed") Assert.Equal(LibraryConflictKind.SourceChanged, result.Conflict);
        var versions = Versions(files);
        if (failure == "write fails")
            // The current file was kept before the failed write; the pending restore was never published and is gone.
            Assert.Equal([("existing", before)], versions.Select(v => (v.Reason, v.Content)));
        else
            // No faulty or premature version remains (the current file may have been kept before the failure).
            Assert.All(versions, v => Assert.Equal(before, v.Content));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ADamagedLibraryCanBeRestoredFromAFileAndTheDamagedFileIsKept(bool material)
    {
        var files = new Files(); var probe = new Library(material, files);
        byte[] damaged = Encoding.UTF8.GetBytes("{");
        files.Data["library.json"] = damaged; files.Data["copy.json"] = probe.File("Restored");
        var library = await Loaded(material, files);
        var (_, _, restore) = await library.InspectAsync("copy.json");

        var result = await restore();

        Assert.True(result.Succeeded);
        Assert.Equal(["damaged", "restored"], Versions(files).Select(v => v.Reason));
        Assert.Equal(damaged, Versions(files)[0].Content);
        Assert.Equal(["Restored"], library.Names); Assert.Null(library.Failure);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AnAccessFailureCannotBeRestoredOverBecauseTheCurrentFileCannotBeKept(bool material)
    {
        var files = new Files(); var probe = new Library(material, files);
        files.Data["library.json"] = probe.File("Current"); files.Data["copy.json"] = probe.File("Restored");
        files.BeforeRead = path => path == "library.json" ? throw new IOException("Injected read failure.") : Task.CompletedTask;
        var library = await Loaded(material, files);
        Assert.Equal(LibraryFailureKind.Access, library.Failure?.Kind);
        var (canRestore, _, restore) = await library.InspectAsync("copy.json");
        Assert.True(canRestore);

        Assert.Equal(LibraryConflictKind.StateChanged, (await restore()).Conflict);
        Assert.Empty(files.Writes);
    }

    // ---- reload -----------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AReloadReadsTheFileAsItIsNowAndRecoversFromAnAccessFailure(bool material)
    {
        var files = new Files(); var probe = new Library(material, files);
        files.Data["library.json"] = probe.File("Seed");
        files.BeforeRead = _ => throw new IOException("Injected read failure.");
        var library = await Loaded(material, files);
        Assert.Equal(LibraryFailureKind.Access, library.Failure?.Kind);
        files.BeforeRead = null; files.Data["library.json"] = probe.File("Seed", "Later");
        long revision = library.Revision;

        await library.ReloadAsync();

        Assert.Null(library.Failure); Assert.Equal(["Seed", "Later"], library.Names);
        Assert.True(library.Revision > revision); Assert.True(library.CanMutate);
        Assert.Empty(files.Writes);
    }

    private static string Sum(byte[] content) =>
        Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(content))[..16];
}
