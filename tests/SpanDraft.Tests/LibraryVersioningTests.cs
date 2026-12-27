using System.Text;
using System.Text.Json.Nodes;
using SpanDraft.Desktop.Libraries;
using SpanDraft.Desktop.Persistence;
using SpanDraft.Desktop.Services;
using Xunit;
using static SpanDraft.Tests.LibraryTestSupport;
using static SpanDraft.Tests.LibraryVersionTestSupport;
using static SpanDraft.Tests.ProjectTestSupport;

namespace SpanDraft.Tests;

/// <summary>
/// The versions of both user libraries: every saved state is kept, completed versions never change, the order holds
/// for any clock, only completely validated versions count for the cleanup, unconfirmed saves are kept, and the atomic
/// replacement is the one moment the state changes, whatever fails or crashes before or after it.
/// </summary>
public sealed class LibraryVersioningTests
{
    private const string FilePath = "library.json";

    /// <summary>One user library with a clock the test moves; the same operations for materials and sections.</summary>
    private sealed class Library
    {
        private readonly MaterialLibraryService? _materials;
        private readonly SectionLibraryService? _sections;

        public Library(bool material, Files files, Func<DateTime> clock, TimeZoneInfo? zone = null)
        {
            IsMaterial = material;
            if (material) _materials = new(new MaterialLibraryStore(files, FilePath, clock: clock, zone: zone));
            else _sections = new(new SectionLibraryStore(files, FilePath, clock: clock, zone: zone));
        }

        public bool IsMaterial { get; }
        public LibraryFile File => _materials?.File ?? _sections!.File!;
        public Task LoadAsync() => _materials?.LoadAsync() ?? _sections!.LoadAsync();
        public Task ReloadAsync() => _materials?.ReloadAsync() ?? _sections!.ReloadAsync();
        public Task<LibraryMutationResult> AddAsync(string name) => _materials is not null
            ? _materials.AddAsync(MaterialEntry(name)) : _sections!.AddAsync(name, SectionTestShapes.Shape(4));
        public Task<LibraryMutationResult> DeleteAsync(string name) => _materials is not null
            ? _materials.DeleteAsync(_materials.State.Snapshot!.Find(name)!) : _sections!.DeleteAsync(_sections.State.Snapshot!.Find(name)!);
        public IReadOnlyList<string> Names => _materials is not null ? _materials.State.Snapshot?.All.Select(e => e.Name).ToArray() ?? []
            : _sections!.State.Snapshot?.All.Select(e => e.Name).ToArray() ?? [];
        public LibraryFailure? Failure => _materials is not null ? _materials.State.Failure : _sections!.State.Failure;
        public LibraryVersionInventory? Offered => _materials is not null ? _materials.State.Versions : _sections!.State.Versions;
        public bool IsMissing => _materials?.State.IsMissing ?? _sections!.State.IsMissing;
        public Task<LibraryVersionInventory> ListVersionsAsync() => _materials?.ListVersionsAsync() ?? _sections!.ListVersionsAsync();
        public async Task<LibraryMutationResult> RestoreAsync(LibraryVersion version) => _materials is not null
            ? await _materials.RestoreAsync(await _materials.RestoreCandidateAsync(version), _materials.State)
            : await _sections!.RestoreAsync(await _sections.RestoreCandidateAsync(version), _sections.State);
        public byte[] Bytes(params string[] names) => IsMaterial
            ? MaterialLibraryCodec.Serialize(new(names.Select(n => MaterialEntry(n))))
            : SectionLibraryCodec.Serialize(new(names.Select(n => new SectionLibraryEntry(n, SectionTestShapes.Shape(4)))));
        public string[] NamesIn(byte[] content) => IsMaterial
            ? MaterialLibraryCodec.Deserialize(content).All.Select(e => e.Name).ToArray()
            : SectionLibraryCodec.Deserialize(content).All.Select(e => e.Name).ToArray();
    }

    /// <summary>A clock the test sets; every reading returns the time last set.</summary>
    private sealed class TestClock
    {
        public DateTime Now { get; set; } = new(2026, 12, 17, 10, 30, 0, DateTimeKind.Utc);
        public DateTime Read() => Now;
    }

    /// <summary>A crash: not an I/O failure, so no handler of the write sees it; only finally blocks run, as when a process ends.</summary>
    private sealed class Crash : Exception;

    private static async Task<Library> Loaded(bool material, Files files, TestClock? clock = null, TimeZoneInfo? zone = null)
    {
        var library = new Library(material, files, (clock ?? new TestClock()).Read, zone);
        await library.LoadAsync();
        return library;
    }

    private static string Sum(byte[] content) =>
        Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(content))[..16];

    private static string Keep(Files files, long sequence, byte[] content, string reason = "saved", bool pending = false, string time = "20261201T080000000Z")
    {
        string path = Path.Combine(VersionsDirectory, $"{sequence:D8}_{time}_{Sum(content)}_{reason}{(pending ? ".pending" : "")}.json");
        files.Data[path] = content;
        return path;
    }

    private static Dictionary<string, byte[]> Snapshot(Files files) =>
        Versions(files).Where(v => !v.Pending).ToDictionary(v => v.Path, v => v.Content);

    // ---- every saved state ------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task EverySavedStateIsVersionedIncludingTheFirstAndTheLibraryIsNeverNewerThanItsVersions(bool material)
    {
        var files = new Files();
        var library = await Loaded(material, files);

        Assert.True((await library.AddAsync("A")).Succeeded);
        Assert.True((await library.AddAsync("B")).Succeeded);
        Assert.True((await library.DeleteAsync("A")).Succeeded);

        var versions = Versions(files);
        Assert.Equal(["saved", "saved", "saved"], versions.Select(v => v.Reason));
        Assert.Equal([["A"], ["A", "B"], ["B"]], versions.Select(v => library.NamesIn(v.Content)));
        Assert.All(versions, v => Assert.False(v.Pending));
        Assert.Equal(files.Content(FilePath), versions[^1].Content);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AnExistingLibraryIsVersionedBeforeItsFirstChangeButNotWhenItIsOnlyLoaded(bool material)
    {
        var files = new Files();
        var probe = new Library(material, files, new TestClock().Read);
        byte[] existing = probe.Bytes("Old");
        files.Data[FilePath] = existing;
        var library = await Loaded(material, files);
        // Loading writes nothing, not even a version.
        Assert.Empty(files.VersionWrites); Assert.Empty(Versions(files));

        Assert.True((await library.AddAsync("New")).Succeeded);

        var versions = Versions(files);
        Assert.Equal(["existing", "saved"], versions.Select(v => v.Reason));
        Assert.Equal(existing, versions[0].Content);
        Assert.Equal(files.Content(FilePath), versions[1].Content);
    }

    // ---- 1. completed versions never change; only an immediately repeated state is skipped -------------------------

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CompletedVersionsNeverChangeAndOnlyAnImmediatelyRepeatedStateIsSkipped(bool material)
    {
        var files = new Files();
        var library = await Loaded(material, files);
        Assert.True((await library.AddAsync("A")).Succeeded);
        Assert.True((await library.AddAsync("B")).Succeeded);
        var before = Snapshot(files);

        // Back to an earlier state: a new version, the earlier identical one stays as it is (no global deduplication).
        Assert.True((await library.DeleteAsync("B")).Succeeded);
        var versions = Versions(files);
        Assert.Equal(3, versions.Length);
        Assert.Equal(versions[0].Content, versions[2].Content);
        Assert.All(before, kept => Assert.Equal(kept.Value, Content(files, kept.Key)));

        // The same bytes saved again right after: no new version, nothing renamed.
        byte[] current = files.Content(FilePath)!;
        var all = Snapshot(files);
        await new LibraryFile(files, FilePath, check: material ? MaterialLibraryStore.Check : SectionLibraryStore.Check)
            .WriteAsync(new(LibraryWriteKind.Save, current, current), TestContext.Current.CancellationToken);
        Assert.Equal(all.Keys.Order(), Snapshot(files).Keys.Order());
        Assert.All(all, kept => Assert.Equal(kept.Value, Content(files, kept.Key)));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ARestoreAlwaysCreatesANewVersionAndLeavesTheRestoredOneAsItWas(bool material)
    {
        var files = new Files();
        var library = await Loaded(material, files);
        Assert.True((await library.AddAsync("A")).Succeeded);
        Assert.True((await library.AddAsync("B")).Succeeded);
        var before = Snapshot(files);
        var first = (await library.ListVersionsAsync()).Versions[^1];

        Assert.True((await library.RestoreAsync(first)).Succeeded);

        var versions = Versions(files);
        Assert.Equal(["saved", "saved", "restored"], versions.Select(v => v.Reason));
        Assert.Equal(Content(files, first.Path), versions[2].Content);
        Assert.All(before, kept => Assert.Equal(kept.Value, Content(files, kept.Key)));
        Assert.Equal(["A"], library.Names);
    }

    // ---- 2. unconfirmed saves ---------------------------------------------------------------------------------------

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ASaveThatCrashedBeforeTheReplacementStaysAsAnUnconfirmedRestorableVersion(bool material)
    {
        var files = new Files();
        var library = await Loaded(material, files);
        Assert.True((await library.AddAsync("A")).Succeeded);
        files.BeforeWrite = (path, _, _) => path == FilePath ? throw new Crash() : Task.CompletedTask;
        await Assert.ThrowsAsync<Crash>(() => library.AddAsync("Lost"));
        files.BeforeWrite = null;
        var pending = Assert.Single(Versions(files), v => v.Pending);

        // The next session saves something else: the unconfirmed save differs from the file and is still kept.
        var next = await Loaded(material, files);
        Assert.Equal(["A"], next.Names);
        Assert.True((await next.AddAsync("B")).Succeeded);
        Assert.Equal(pending.Content, Content(files, pending.Path));
        var listed = Assert.Single((await next.ListVersionsAsync()).Versions, v => v.Path == pending.Path);
        Assert.False(listed.IsConfirmed); Assert.True(listed.IsIntact); Assert.True(listed.CanRestore);
        Assert.Equal(["A", "Lost"], next.NamesIn(Content(files, listed.Path)));
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    [InlineData(true, false)]
    public async Task AnUnconfirmedSaveIsOfferedOnlyWhenNoConfirmedIntactVersionExists(bool material, bool confirmedExists)
    {
        var files = new Files(); var probe = new Library(material, files, new TestClock().Read);
        files.Data[FilePath] = Encoding.UTF8.GetBytes("{");
        if (confirmedExists) Keep(files, 1, probe.Bytes("Confirmed"), time: "20261201T080000000Z");
        Keep(files, 2, probe.Bytes("Unconfirmed", "Newer"), pending: true, time: "20261202T080000000Z");

        var library = await Loaded(material, files);

        var offered = library.Offered!.Offered!;
        Assert.Equal(confirmedExists, offered.IsConfirmed);
        Assert.Equal(confirmedExists ? ["Confirmed"] : ["Unconfirmed", "Newer"], library.NamesIn(Content(files, offered.Path)));
        Assert.Equal(!confirmedExists, library.Offered.LatestConfirmedIntact is null);
        Assert.True((await library.RestoreAsync(offered)).Succeeded);
        Assert.Equal(Content(files, offered.Path), files.Content(FilePath));
    }

    // ---- 3. cleanup -------------------------------------------------------------------------------------------------

    private static LibraryVersion Version(long sequence, DateTime savedUtc, LibraryVersionStatus status = LibraryVersionStatus.Intact,
        LibraryVersionReason reason = LibraryVersionReason.Saved, bool pending = false) =>
        new($"v{sequence}", sequence, savedUtc, reason, pending, status, 1) { IsConfirmed = !pending };

    private static readonly DateTime Now = new(2026, 12, 17, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void TheCleanupKeepsTheTenNewestAndTheNewestOfEachOfTheLastThirtyDays()
    {
        var versions = new List<LibraryVersion>();
        long sequence = 0;
        // Five versions on each of 40 days; the oldest day is day 39 before today.
        for (int day = 39; day >= 0; day--)
            for (int hour = 8; hour < 13; hour++)
                versions.Add(Version(++sequence, Now.Date.AddDays(-day).AddHours(hour)));
        var inventory = new LibraryVersionInventory(versions.OrderByDescending(v => v.Sequence).ToArray());

        var removed = LibraryVersionRetention.ToRemove(inventory, Now, TimeZoneInfo.Utc).ToHashSet();
        var kept = versions.Where(v => !removed.Contains(v)).ToArray();

        var tenNewest = versions.OrderByDescending(v => v.Sequence).Take(10);
        Assert.All(tenNewest, v => Assert.Contains(v, kept));
        for (int day = 0; day < 30; day++)
        {
            var newestOfDay = versions.Where(v => v.SavedUtc.Date == Now.Date.AddDays(-day)).MaxBy(v => v.Sequence)!;
            Assert.Contains(newestOfDay, kept);
        }
        Assert.DoesNotContain(kept, v => v.SavedUtc.Date < Now.Date.AddDays(-29));
        // The ten newest span today and yesterday (five each); 28 further days keep one each.
        Assert.Equal(10 + 28, kept.Length);
    }

    [Fact]
    public void OnlyCompletelyValidatedIntactVersionsCountAndNoOtherVersionIsRemoved()
    {
        var versions = new List<LibraryVersion>();
        for (int i = 1; i <= 12; i++) versions.Add(Version(i, Now.AddMinutes(-100 + i)));
        // Newer than every intact version: none of them may take a place of the ten newest.
        versions.Add(Version(13, Now.AddMinutes(-80), LibraryVersionStatus.Damaged));
        versions.Add(Version(14, Now.AddMinutes(-79), LibraryVersionStatus.Altered));
        versions.Add(Version(15, Now.AddMinutes(-78), LibraryVersionStatus.NeedsReview));
        versions.Add(Version(16, Now.AddMinutes(-77), LibraryVersionStatus.NewerVersion));
        versions.Add(Version(17, Now.AddMinutes(-76), LibraryVersionStatus.ForeignFormat));
        versions.Add(Version(18, Now.AddMinutes(-75), reason: LibraryVersionReason.Damaged, status: LibraryVersionStatus.Damaged));
        versions.Add(Version(19, Now.AddMinutes(-74), pending: true));
        var inventory = new LibraryVersionInventory(versions.OrderByDescending(v => v.Sequence).ToArray());

        var removed = LibraryVersionRetention.ToRemove(inventory, Now, TimeZoneInfo.Utc);

        // Of the twelve intact versions of one day the ten newest and the newest of the day stay: two go.
        Assert.Equal([1L, 2L], removed.Select(v => v.Sequence).Order());
    }

    [Theory]
    [InlineData("inaccessible version")]
    [InlineData("inaccessible folder")]
    public void AnIncompleteInventoryRemovesNothing(string incomplete)
    {
        var versions = Enumerable.Range(1, 15).Select(i => Version(i, Now.AddMinutes(i))).ToList();
        if (incomplete == "inaccessible version") versions.Add(Version(16, Now.AddMinutes(16), LibraryVersionStatus.Inaccessible));
        var inventory = new LibraryVersionInventory(versions.OrderByDescending(v => v.Sequence).ToArray(),
            incomplete == "inaccessible folder" ? new UnauthorizedAccessException() : null);

        Assert.Empty(LibraryVersionRetention.ToRemove(inventory, Now, TimeZoneInfo.Utc));
        // Negative control: the same versions, completely readable, are cleaned up.
        Assert.NotEmpty(LibraryVersionRetention.ToRemove(new(Enumerable.Range(1, 15).Select(i => Version(i, Now.AddMinutes(i))).Reverse().ToArray()),
            Now, TimeZoneInfo.Utc));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TheCleanupAfterSavesRemovesOnlyWhenEveryVersionCouldBeRead(bool material)
    {
        var files = new Files(); var clock = new TestClock();
        var library = await Loaded(material, files, clock);
        for (int i = 1; i <= 12; i++) { clock.Now = clock.Now.AddMinutes(1); Assert.True((await library.AddAsync($"E{i}")).Succeeded); }
        // The saves themselves removed nothing; the cleanup keeps the ten newest of one day.
        Assert.Equal(12, Versions(files).Length);
        Assert.Equal(LibraryMaintenanceOutcome.Done, await library.File.MaintainAsync(TestContext.Current.CancellationToken));
        Assert.Equal(Enumerable.Range(3, 10).Select(i => (long)i), Versions(files).Select(v => v.Sequence));
        string unreadable = Versions(files)[0].Path;
        files.BeforeRead = path => path == unreadable ? throw new UnauthorizedAccessException("Injected.") : Task.CompletedTask;

        clock.Now = clock.Now.AddMinutes(1);
        Assert.True((await library.AddAsync("E13")).Succeeded);
        Assert.Equal(LibraryMaintenanceOutcome.Blocked, await library.File.MaintainAsync(TestContext.Current.CancellationToken));
        Assert.Equal(11, Versions(files).Length);

        // Negative control: once the version can be read again, the next cleanup removes it.
        files.BeforeRead = null;
        clock.Now = clock.Now.AddMinutes(1);
        Assert.True((await library.AddAsync("E14")).Succeeded);
        Assert.Equal(LibraryMaintenanceOutcome.Done, await library.File.MaintainAsync(TestContext.Current.CancellationToken));
        Assert.Equal(10, Versions(files).Length);
    }

    [Fact]
    public async Task EqualContentIsCheckedOnceButEveryVersionIsStillReadAndComparedWithItsChecksum()
    {
        var files = new Files(); var clock = new TestClock();
        var probe = new Library(false, files, clock.Read);
        var checks = new List<string>();
        var file = new LibraryFile(files, FilePath, clock: clock.Read, zone: TimeZoneInfo.Utc,
            check: bytes => { checks.Add(Sum(bytes)); return SectionLibraryStore.Check(bytes); });
        byte[]? current = null;
        for (int i = 1; i <= 12; i++)
        {
            clock.Now = clock.Now.AddMinutes(1);
            byte[] next = probe.Bytes($"E{i}");
            await file.WriteAsync(new(LibraryWriteKind.Save, current, next), TestContext.Current.CancellationToken);
            current = next;
        }
        Assert.Equal(LibraryMaintenanceOutcome.Done, await file.MaintainAsync(TestContext.Current.CancellationToken));
        Assert.Equal(12, checks.Count);
        Assert.Equal(12, checks.Distinct().Count());
        Assert.Equal(10, Versions(files).Length);

        // A version whose file changes after its check is no longer the known content.
        var changed = Versions(files)[3];
        files.Data[changed.Path] = LibraryVersionPacking.Pack(probe.Bytes("Changed afterwards"));
        var inventory = await file.ListVersionsAsync(current);
        Assert.Equal(LibraryVersionStatus.Altered, Assert.Single(inventory.Versions, v => v.Path == changed.Path).Status);
        Assert.Equal(9, inventory.Versions.Count(v => v.IsIntact));
        // It counts as no intact version, so the next cleanup removes nothing.
        clock.Now = clock.Now.AddMinutes(1);
        await file.WriteAsync(new(LibraryWriteKind.Save, current, probe.Bytes("E13")), TestContext.Current.CancellationToken);
        Assert.Equal(LibraryMaintenanceOutcome.NothingToDo, await file.MaintainAsync(TestContext.Current.CancellationToken));
        Assert.Equal(11, Versions(files).Length);

        // Another object, like another start of the program, trusts no earlier check.
        checks.Clear();
        await new LibraryFile(files, FilePath, check: bytes => { checks.Add(Sum(bytes)); return SectionLibraryStore.Check(bytes); }).ListVersionsAsync(null);
        Assert.Equal(10, checks.Count);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FilesAreReadAndWrittenAwayFromTheUiContextAndTheResultReturnsToIt(bool material)
    {
        var files = new Files(); var ui = new ManualSynchronizationContext();
        files.Data[FilePath] = new Library(material, files, new TestClock().Read).Bytes("A");
        var work = new System.Collections.Concurrent.ConcurrentQueue<SynchronizationContext?>();
        files.BeforeRead = _ => { work.Enqueue(SynchronizationContext.Current); return Task.CompletedTask; };
        files.BeforeWrite = (_, _, _) => { work.Enqueue(SynchronizationContext.Current); return Task.CompletedTask; };
        var announced = new List<SynchronizationContext?>();
        var sections = new SectionLibraryService(new SectionLibraryStore(files, FilePath));
        var materials = new MaterialLibraryService(new MaterialLibraryStore(files, FilePath));
        sections.Changed += _ => announced.Add(SynchronizationContext.Current);
        materials.Changed += _ => announced.Add(SynchronizationContext.Current);

        T Run<T>(Func<Task<T>> operation) { var task = ui.Start(operation); ui.RunUntil(task); return task.GetAwaiter().GetResult(); }
        Run(async () => { await (material ? materials.LoadAsync() : sections.LoadAsync()); return 0; });
        Assert.Single(announced);
        var result = Run(() => material ? materials.AddAsync(MaterialEntry("B")) : sections.AddAsync("B", SectionTestShapes.Shape(4)));

        Assert.True(result.Succeeded);
        Assert.NotEmpty(work);
        Assert.All(work, Assert.Null);
        Assert.Equal([ui, ui], announced);
    }

    // ---- 5. the atomic replacement is the moment the state changes --------------------------------------------------

    [Theory]
    [InlineData(false, "sync")]
    [InlineData(true, "sync")]
    [InlineData(false, "confirm")]
    [InlineData(true, "confirm")]
    [InlineData(false, "cleanup")]
    [InlineData(true, "cleanup")]
    public async Task AFailureAfterTheReplacementNeverFallsBackNorRemovesItsVersion(bool material, string step)
    {
        var files = new Files(); var clock = new TestClock();
        var library = await Loaded(material, files, clock);
        for (int i = 1; i <= 11; i++) { clock.Now = clock.Now.AddMinutes(1); Assert.True((await library.AddAsync($"E{i}")).Succeeded); }
        switch (step)
        {
            case "sync": files.FailSync = true; break;
            case "confirm": files.FailMovePrefix = VersionsDirectory; break;
            default: files.FailDelete = true; break;
        }

        clock.Now = clock.Now.AddMinutes(1);
        var result = await library.AddAsync("New");
        await library.File.MaintainAsync(TestContext.Current.CancellationToken);

        Assert.True(result.Succeeded);
        Assert.Contains("New", library.Names);
        byte[] published = files.Content(FilePath)!;
        Assert.Contains("New", library.NamesIn(published));
        var newest = Newest(files);
        Assert.Equal(published, newest.Content);
        Assert.Equal(step == "confirm", newest.Pending);
        // An unconfirmed rename is still the confirmed state: it holds the file and is the newest.
        Assert.True((await library.ListVersionsAsync()).Versions[0].IsConfirmed);
        Assert.True((await library.AddAsync("After")).Succeeded);
    }

    public static IEnumerable<object[]> CrashSteps() =>
        from material in new[] { false, true }
        from step in new[] { "existing version", "pending version", "replacement", "sync", "confirm", "cleanup" }
        select new object[] { material, step };

    [Theory]
    [MemberData(nameof(CrashSteps))]
    public async Task ACrashInAnyStepLeavesTheOldOrTheNewStateAndThatStateIsAlwaysAVersion(bool material, string step)
    {
        var files = new Files(); var clock = new TestClock();
        var probe = new Library(material, files, clock.Read);
        byte[] old = probe.Bytes(Enumerable.Range(1, 11).Select(i => $"E{i}").ToArray());
        files.Data[FilePath] = old;
        // Eleven earlier versions, so that the cleanup has something to remove; the newest is not the file (an older SpanDraft wrote it).
        for (int i = 1; i <= 11; i++) Keep(files, i, probe.Bytes($"V{i}"), time: $"20261217T{i:D2}0000000Z");
        var library = await Loaded(material, files, clock);
        string versions = VersionsDirectory;
        switch (step)
        {
            case "existing version": files.BeforeWrite = (p, _, _) => p.Contains("_existing", StringComparison.Ordinal) ? throw new Crash() : Task.CompletedTask; break;
            case "pending version": files.BeforeWrite = (p, _, _) => p.Contains(".pending", StringComparison.Ordinal) ? throw new Crash() : Task.CompletedTask; break;
            case "replacement": files.BeforeWrite = (p, _, _) => p == FilePath ? throw new Crash() : Task.CompletedTask; break;
            case "sync": files.BeforeSync = _ => throw new Crash(); break;
            case "confirm": files.BeforeMove = (_, _) => throw new Crash(); break;
            default: files.BeforeDelete = p => p.StartsWith(versions, StringComparison.Ordinal) ? throw new Crash() : Task.CompletedTask; break;
        }

        if (step == "cleanup")
        {
            Assert.True((await library.AddAsync("New")).Succeeded);
            await Assert.ThrowsAsync<Crash>(() => library.File.MaintainAsync(TestContext.Current.CancellationToken));
        }
        else await Assert.ThrowsAsync<Crash>(() => library.AddAsync("New"));
        files.BeforeWrite = null; files.BeforeSync = null; files.BeforeMove = null; files.BeforeDelete = null;

        byte[] published = files.Content(FilePath)!;
        bool replaced = step is "sync" or "confirm" or "cleanup";
        Assert.Equal(replaced, !published.SequenceEqual(old));
        if (replaced) Assert.Contains("New", probe.NamesIn(published));
        // The published state is a complete version from the moment of the replacement on.
        if (replaced || step is "pending version") Assert.Contains(Versions(files), v => v.Content.SequenceEqual(published));
        Assert.All(Versions(files), v => Assert.Equal(Sum(v.Content), Path.GetFileName(v.Path).Split('_')[2]));

        // A new session finds a readable library and completes the interrupted write with its next save.
        var next = await Loaded(material, files, clock);
        Assert.Null(next.Failure);
        Assert.True((await next.AddAsync("After")).Succeeded);
        var inventory = await next.ListVersionsAsync();
        Assert.True(inventory.IsComplete);
        Assert.Equal(files.Content(FilePath), Content(files, inventory.LatestConfirmedIntact!.Path));
        if (replaced) Assert.Contains(inventory.Versions, v => v.IsConfirmed && Content(files, v.Path).SequenceEqual(published));
        if (step == "replacement")
            // The save that never became the file stays as an unconfirmed version.
            Assert.Contains(inventory.Versions, v => !v.IsConfirmed && v.IsIntact && probe.NamesIn(Content(files, v.Path)).Contains("New"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AFailedReplacementRemovesOnlyItsNeverPublishedPendingVersion(bool material)
    {
        var files = new Files();
        var library = await Loaded(material, files);
        Assert.True((await library.AddAsync("A")).Succeeded);
        var before = Snapshot(files);
        files.FailWritePath = FilePath;

        Assert.Equal(LibraryMutationOutcome.PersistFailed, (await library.AddAsync("Lost")).Outcome);

        Assert.DoesNotContain(Versions(files), v => v.Pending);
        Assert.Equal(before.Keys.Order(), Snapshot(files).Keys.Order());
        Assert.Equal(["A"], library.Names);
    }

    [Theory]
    [InlineData(false, "list")]
    [InlineData(true, "list")]
    [InlineData(false, "disk full")]
    [InlineData(true, "disk full")]
    public async Task NoStateIsSavedWithoutItsVersion(bool material, string failure)
    {
        var files = new Files();
        var library = await Loaded(material, files);
        Assert.True((await library.AddAsync("A")).Succeeded);
        byte[] before = files.Content(FilePath)!;
        if (failure == "list") files.FailListDirectories.Add(VersionsDirectory);
        else files.BeforeWrite = (path, _, _) => path.StartsWith(VersionsDirectory, StringComparison.Ordinal)
            ? throw new IOException("No space left on device", 28) : Task.CompletedTask;
        files.Writes.Clear();

        var result = await library.AddAsync("Lost");

        Assert.Equal(LibraryMutationOutcome.PersistFailed, result.Outcome);
        Assert.IsType<LibraryVersionException>(result.Failure);
        Assert.Equal(failure == "disk full", SpanDraft.Desktop.ViewModels.MainWindowViewModel.IsDiskFull(result.Failure));
        Assert.Equal(before, files.Content(FilePath)); Assert.Empty(files.Writes);
        Assert.Equal(["A"], library.Names);
    }

    // ---- 6. a library that needs a repair is classified separately --------------------------------------------------

    [Fact]
    public async Task AVersionThatNeedsARepairIsNeverTheOfferedIntactVersion()
    {
        var files = new Files(); var probe = new Library(false, files, new TestClock().Read);
        byte[] needsReview = Encoding.UTF8.GetBytes(new JsonObject
        {
            ["format"] = SectionLibraryCodec.Format, ["formatVersion"] = 2, ["groups"] = new JsonArray(),
            ["entries"] = new JsonArray(new JsonObject { ["name"] = "T1", ["group"] = "Träger", ["section"] = new JsonObject { ["type"] = "circle", ["diameter"] = .03 } })
        }.ToJsonString());
        files.Data[FilePath] = Encoding.UTF8.GetBytes("{");
        Keep(files, 1, probe.Bytes("Intact"), time: "20261201T080000000Z");
        Keep(files, 2, needsReview, time: "20261202T080000000Z");

        var library = await Loaded(false, files);

        var inventory = library.Offered!;
        var review = inventory.Versions[0];
        Assert.Equal(LibraryVersionStatus.NeedsReview, review.Status);
        Assert.False(review.IsIntact); Assert.True(review.CanRestore);
        Assert.Equal(["Intact"], library.NamesIn(Content(files, inventory.Offered!.Path)));
    }

    [Theory]
    [InlineData(false, "{ broken", LibraryVersionStatus.Damaged)]
    [InlineData(true, "{ broken", LibraryVersionStatus.Damaged)]
    [InlineData(false, "foreign", LibraryVersionStatus.ForeignFormat)]
    [InlineData(true, "newer", LibraryVersionStatus.NewerVersion)]
    [InlineData(false, "altered", LibraryVersionStatus.Altered)]
    [InlineData(true, "altered", LibraryVersionStatus.Altered)]
    public async Task EveryVersionIsCompletelyCheckedAndAnInvalidOneIsNeverOffered(bool material, string content, LibraryVersionStatus expected)
    {
        var files = new Files(); var probe = new Library(material, files, new TestClock().Read);
        string format = material ? MaterialLibraryCodec.Format : SectionLibraryCodec.Format;
        int version = material ? MaterialLibraryCodec.Version : SectionLibraryCodec.Version;
        files.Data[FilePath] = Encoding.UTF8.GetBytes("{");
        byte[] bytes = content switch
        {
            "foreign" => Encoding.UTF8.GetBytes("{ \"format\": \"SpanDraft.Project\", \"formatVersion\": 10 }"),
            "newer" => Encoding.UTF8.GetBytes($"{{ \"format\": \"{format}\", \"formatVersion\": {version + 1} }}"),
            "altered" => probe.Bytes("Intact"),
            _ => Encoding.UTF8.GetBytes(content)
        };
        string path = Keep(files, 1, bytes);
        if (content == "altered") files.Data[path] = probe.Bytes("Changed afterwards");

        var library = await Loaded(material, files);

        var listed = Assert.Single(library.Offered!.Versions);
        Assert.Equal(expected, listed.Status);
        Assert.False(listed.CanRestore); Assert.Null(library.Offered.Offered);
    }

    // ---- 7. a missing file ------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AMissingFileOffersItsNewestIntactVersionWithoutWritingAnything(bool material)
    {
        var files = new Files();
        var library = await Loaded(material, files);
        Assert.True((await library.AddAsync("A")).Succeeded);
        Assert.True((await library.AddAsync("B")).Succeeded);
        files.Data.TryRemove(FilePath, out _);
        files.Writes.Clear(); while (files.VersionWrites.TryDequeue(out _)) { }

        var reopened = await Loaded(material, files);

        Assert.True(reopened.IsMissing); Assert.Empty(reopened.Names);
        Assert.Equal(["A", "B"], reopened.NamesIn(Content(files, reopened.Offered!.Offered!.Path)));
        Assert.Empty(files.Writes); Assert.Empty(files.VersionWrites);
        int before = Versions(files).Length;
        Assert.True((await reopened.RestoreAsync(reopened.Offered.Offered)).Succeeded);
        Assert.Equal(["A", "B"], reopened.Names);
        // The restored state equals the newest version, and the restore is still a version of its own.
        Assert.Equal(before + 1, Versions(files).Length);
        Assert.Equal("restored", Newest(files).Reason);
    }

    // ---- newer and foreign files ------------------------------------------------------------------------------------

    [Theory]
    [InlineData(false, "newer")]
    [InlineData(true, "newer")]
    [InlineData(false, "foreign")]
    [InlineData(true, "foreign")]
    public async Task NoWriteEverReplacesANewerOrForeignFileNotEvenARestore(bool material, string kind)
    {
        var files = new Files(); var probe = new Library(material, files, new TestClock().Read);
        string format = material ? MaterialLibraryCodec.Format : SectionLibraryCodec.Format;
        int version = material ? MaterialLibraryCodec.Version : SectionLibraryCodec.Version;
        byte[] current = kind == "newer"
            ? Encoding.UTF8.GetBytes($"{{ \"format\": \"{format}\", \"formatVersion\": {version + 1} }}")
            : Encoding.UTF8.GetBytes("{ \"format\": \"SpanDraft.Project\", \"formatVersion\": 10 }");
        files.Data[FilePath] = current;
        Keep(files, 1, probe.Bytes("Kept"));
        var library = await Loaded(material, files);
        var kept = (await library.ListVersionsAsync()).Versions[0];
        files.Writes.Clear();

        Assert.Equal(LibraryMutationOutcome.Unavailable, (await library.RestoreAsync(kept)).Outcome);
        // Also directly at the file, under its lock, for every kind of write.
        var file = new LibraryFile(files, FilePath, check: material ? MaterialLibraryStore.Check : SectionLibraryStore.Check);
        foreach (var write in Enum.GetValues<LibraryWriteKind>())
            await Assert.ThrowsAsync<LibraryWriteRefusedException>(() => file.WriteAsync(new(write, current, probe.Bytes("Kept")), TestContext.Current.CancellationToken));

        Assert.Equal(current, files.Content(FilePath)); Assert.Empty(files.Writes);
        Assert.Single(Versions(files));
    }

    // ---- 8. order and calendar days ---------------------------------------------------------------------------------

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TheOrderHoldsWhenTheClockStandsStillOrRunsBackwards(bool material)
    {
        var files = new Files(); var clock = new TestClock();
        var library = await Loaded(material, files, clock);
        Assert.True((await library.AddAsync("A")).Succeeded);
        Assert.True((await library.AddAsync("B")).Succeeded);      // the same millisecond
        clock.Now = clock.Now.AddHours(-5);                           // the clock was set back
        Assert.True((await library.AddAsync("C")).Succeeded);

        var versions = Versions(files);
        Assert.Equal([1L, 2L, 3L], versions.Select(v => v.Sequence));
        Assert.Equal([["A"], ["A", "B"], ["A", "B", "C"]], versions.Select(v => library.NamesIn(v.Content)));
        var inventory = await library.ListVersionsAsync();
        Assert.Equal(["A", "B", "C"], library.NamesIn(Content(files, inventory.LatestConfirmedIntact!.Path)));
        Assert.Equal([3L, 2L, 1L], inventory.Versions.Select(v => v.Sequence));
    }

    [Fact]
    public void TheDaysOfTheCleanupAreLocalCalendarDays()
    {
        // 23:30 UTC is already the next day ten hours east of UTC.
        var zone = TimeZoneInfo.CreateCustomTimeZone("Test+10", TimeSpan.FromHours(10), "Test+10", "Test+10");
        var now = new DateTime(2026, 12, 17, 12, 0, 0, DateTimeKind.Utc);           // 22:00 local on 17 December
        // Two versions 30 days ago in UTC terms: 23:00 UTC is 09:00 local of the next day, 13:00 UTC is 23:00 local of the same day.
        var earlyUtc = Version(1, new DateTime(2026, 11, 17, 13, 0, 0, DateTimeKind.Utc));   // local 17 November: outside the 30 days
        var lateUtc = Version(2, new DateTime(2026, 11, 17, 23, 0, 0, DateTimeKind.Utc));    // local 18 November: inside
        var versions = new List<LibraryVersion> { earlyUtc, lateUtc };
        // Eleven recent versions take the places of the ten newest, so that the older ones are decided by their day.
        for (int i = 0; i < 11; i++) versions.Add(Version(3 + i, now.AddMinutes(-60 + i)));
        var inventory = new LibraryVersionInventory(versions.OrderByDescending(v => v.Sequence).ToArray());

        var removed = LibraryVersionRetention.ToRemove(inventory, now, zone);

        Assert.DoesNotContain(lateUtc, removed);
        Assert.Contains(earlyUtc, removed);
        // Negative control: counted in UTC days, both would be on 17 November and outside the 30 days.
        var utcRemoved = LibraryVersionRetention.ToRemove(inventory, now, TimeZoneInfo.Utc);
        Assert.Contains(lateUtc, utcRemoved);
    }

    [Fact]
    public void AVersionDatedInTheFutureIsKept()
    {
        var future = Version(1, Now.AddDays(3));
        var versions = new[] { future }.Concat(Enumerable.Range(2, 12).Select(i => Version(i, Now.AddMinutes(-i)))).ToArray();
        Assert.DoesNotContain(future, LibraryVersionRetention.ToRemove(new(versions.OrderByDescending(v => v.Sequence).ToArray()), Now, TimeZoneInfo.Utc));
    }
}
