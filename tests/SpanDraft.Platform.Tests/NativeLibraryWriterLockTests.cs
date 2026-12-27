using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Channels;
using SpanDraft.Desktop.Libraries;
using SpanDraft.Desktop.Persistence;
using SpanDraft.Desktop.Services;
using Xunit;

namespace SpanDraft.Platform.Tests;

/// <summary>
/// The writer lock and the versioned writes of the user library files with real operating-system file locks, atomic
/// replacements and independent SpanDraft processes: concurrent saves lose no update, every replacement is complete
/// for a reader, a write that has to wait finds the other process's change, and a killed writer leaves either the old
/// or the new state, each with its version, and releases the lock.
/// </summary>
public sealed class NativeLibraryWriterLockTests : IDisposable
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);
    private readonly DirectoryInfo _temp = Directory.CreateTempSubdirectory();

    public void Dispose() => _temp.Delete(recursive: true);

    [Fact]
    public async Task MissingAndEmptyVersionDirectoriesAreDistinct()
    {
        var files = new ProjectFileStore();
        string directory = Path.Combine(_temp.FullName, "Backups", "section-library");
        Assert.Null(await files.ListFilesAsync(directory));
        Directory.CreateDirectory(directory);
        Assert.Empty(Assert.IsAssignableFrom<IReadOnlyList<string>>(await files.ListFilesAsync(directory)));
    }

    [Fact]
    public async Task DeniedAccessToBackupsPreventsAnEmptyStart()
    {
        if (OperatingSystem.IsWindows()) { Assert.Skip("Requires Unix directory permissions."); return; }
        var files = new ProjectFileStore();
        string path = Path.Combine(_temp.FullName, "section-library.json");
        var store = new SectionLibraryStore(files, path);
        var service = new SectionLibraryService(store);
        await service.LoadAsync();
        Assert.True((await service.AddAsync("Seed", Shape())).Succeeded);
        byte[] damaged = "{"u8.ToArray();
        await files.WriteAtomicAsync(path, damaged, TestContext.Current.CancellationToken);
        string backups = Path.Combine(_temp.FullName, "Backups");
        var mode = File.GetUnixFileMode(backups);
        try
        {
            File.SetUnixFileMode(backups, UnixFileMode.None);
            var inventory = await store.File.ListVersionsAsync(damaged);
            Assert.IsType<UnauthorizedAccessException>(inventory.FolderError);
            Assert.False(inventory.IsComplete);
            await service.LoadAsync();
            Assert.False((await service.StartEmptyAsync(service.State)).Succeeded);
            Assert.Equal(damaged, await files.ReadAsync(path));
        }
        finally { File.SetUnixFileMode(backups, mode); }
        Assert.True((await store.File.ListVersionsAsync(damaged)).HasIntact);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AFolderIsChangedOnceAndNoOtherInstanceWritesToThePreviousOne(bool sameArea)
    {
        // Independent instances over the real store: they share nothing but the files.
        string shared = Path.Combine(_temp.FullName, "shared"), local = sameArea ? shared : Path.Combine(_temp.FullName, "local");
        string[] targets = [Path.Combine(_temp.FullName, "one"), Path.Combine(_temp.FullName, "two")];
        foreach (string target in targets) Directory.CreateDirectory(target);
        async Task<(LibraryFolder Folder, SectionLibraryService Sections)> StartAsync()
        {
            var folder = new LibraryFolder(new ProjectFileStore(), shared, local); var sections = new SectionLibraryService(null, folder);
            await sections.LoadAsync(); return (folder, sections);
        }
        var stale = await StartAsync();
        Assert.True((await stale.Sections.AddAsync("A", Shape())).Succeeded);
        var changing = new[] { await StartAsync(), await StartAsync() };
        var previews = await Task.WhenAll(changing.Zip(targets, (c, target) => c.Folder.InspectAsync(target)));
        var before = Snapshot(shared);

        var results = await Task.WhenAll(changing.Zip(previews, async (c, preview) =>
        {
            try { await c.Folder.ChangeAsync(preview, TestContext.Current.CancellationToken); return true; }
            catch (LibraryFolderChangedException) { return false; }
        }));

        // Both wanted to replace the same folder; the second one finds that it is not in use any more.
        int winner = Array.IndexOf(results, true); Assert.Equal([winner == 0, winner == 1], results);
        Assert.False(File.Exists(Path.Combine(targets[1 - winner], "section-library.json")));
        Assert.Equal(LibraryConflictKind.FileChanged, (await stale.Sections.AddAsync("Lost", Shape())).Conflict);
        Assert.Equal(LibraryMaintenanceOutcome.Blocked, await stale.Sections.File!.MaintainAsync(TestContext.Current.CancellationToken));
        Assert.Equal(before, Snapshot(shared));
        await stale.Sections.ReloadAsync();
        Assert.Equal(targets[winner], stale.Folder.Current); Assert.True((await stale.Sections.AddAsync("B", Shape())).Succeeded);
        Assert.Equal(["A", "B"], (await StartAsync()).Sections.State.Snapshot!.All.Select(e => e.Name));

        // The library and its versions; the locks and the note about the folder belong to the change.
        static (string, string)[] Snapshot(string folder) => [.. Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
            .Where(f => !Path.GetFileName(f).StartsWith('.') && Path.GetFileName(f) != "library-location.json").Order(StringComparer.Ordinal)
            .Select(f => (f, Convert.ToHexString(File.ReadAllBytes(f))))];
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    [InlineData(false, true)]
    public async Task AChangeToTheFolderThatIsInUseByNowNeverWaitsForItself(bool sameArea, bool overlapping)
    {
        string shared = Path.Combine(_temp.FullName, "shared"), local = sameArea ? shared : Path.Combine(_temp.FullName, "local");
        string target = Path.Combine(_temp.FullName, "target");
        Directory.CreateDirectory(target);
        async Task<(LibraryFolder Folder, SectionLibraryService Sections)> StartAsync()
        {
            var folder = new LibraryFolder(new ProjectFileStore(), shared, local); var sections = new SectionLibraryService(null, folder);
            await sections.LoadAsync(); return (folder, sections);
        }
        var first = await StartAsync();
        Assert.True((await first.Sections.AddAsync("A", Shape())).Succeeded);
        var second = await StartAsync();
        var (mine, theirs) = (await first.Folder.InspectAsync(target), await second.Folder.InspectAsync(target));
        // Guards against a change that waits for itself; a passing one never gets near it.
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        limit.CancelAfter(Timeout);
        if (overlapping) await Task.WhenAll(first.Folder.ChangeAsync(mine, limit.Token), second.Folder.ChangeAsync(theirs, limit.Token));
        else
        {
            await first.Folder.ChangeAsync(mine, limit.Token);
            var before = Contents(_temp.FullName);
            await second.Folder.ChangeAsync(theirs, limit.Token);
            Assert.Equal(before, Contents(_temp.FullName));
        }

        Assert.Equal((target, target), (first.Folder.Current, second.Folder.Current));
        Assert.Single(Directory.GetFiles(Path.Combine(target, "Backups", "section-library")));
        await second.Sections.ReloadAsync();
        Assert.True((await second.Sections.AddAsync("B", Shape())).Succeeded);
        Assert.Equal(["A", "B"], (await StartAsync()).Sections.State.Snapshot!.All.Select(e => e.Name));
    }

    [Fact]
    public async Task AFolderReachedThroughALinkIsTheFolderInUseAndIsNeverLockedTwice()
    {
        var files = new ProjectFileStore();
        string shared = Path.Combine(_temp.FullName, "shared"), target = Path.Combine(_temp.FullName, "target"), link = Path.Combine(_temp.FullName, "link");
        Directory.CreateDirectory(target);
        try { Directory.CreateSymbolicLink(link, target); }
        catch (Exception e) when (OperatingSystem.IsWindows() && e is IOException or UnauthorizedAccessException) { Assert.Skip("Requires the right to create links."); return; }
        async Task<(LibraryFolder Folder, SectionLibraryService Sections)> StartAsync(string local)
        {
            var folder = new LibraryFolder(new ProjectFileStore(), shared, local); var sections = new SectionLibraryService(null, folder);
            await sections.LoadAsync(); return (folder, sections);
        }
        var first = await StartAsync(shared);
        Assert.True((await first.Sections.AddAsync("A", Shape())).Succeeded);
        var second = await StartAsync(shared);
        var aliased = await second.Folder.InspectAsync(link);
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        limit.CancelAfter(Timeout);
        await first.Folder.ChangeAsync(await first.Folder.InspectAsync(target), limit.Token);
        var before = Contents(_temp.FullName);

        // Chosen before the change: by another spelling it is fulfilled alike. Chosen after it, it is the folder in use.
        await second.Folder.ChangeAsync(aliased, limit.Token);
        Assert.Equal(LibraryFolderProblem.InUse, (await second.Folder.InspectAsync(link)).Problem);

        Assert.Equal(before, Contents(_temp.FullName));
        Assert.Equal(target, second.Folder.Current);
        // An edition whose data area is another spelling of the folder has nothing to copy and waits for nothing.
        var clock = Stopwatch.StartNew();
        var third = await StartAsync(link);
        Assert.Equal(target, third.Folder.Current);
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(8), "The data area was locked as a folder of its own.");
        Assert.Equal(["A"], third.Sections.State.Snapshot!.All.Select(e => e.Name));
    }

    // Everything but the locks, which belong to the running processes.
    private static (string, string)[] Contents(string folder) => [.. Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
        .Where(f => !Path.GetFileName(f).StartsWith('.')).Order(StringComparer.Ordinal)
        .Select(f => (f, Convert.ToHexString(File.ReadAllBytes(f)) + File.GetLastWriteTimeUtc(f).Ticks))];

    [Fact]
    public async Task OnlyInterruptedVersionWritesAreRemoved()
    {
        var files = new ProjectFileStore();
        string path = Path.Combine(_temp.FullName, "section-library.json");
        var store = new SectionLibraryStore(files, path);
        var service = new SectionLibraryService(store);
        await service.LoadAsync();
        Assert.True((await service.AddAsync("Seed", Shape())).Succeeded);
        string version = Assert.Single((await store.File.ListVersionsAsync(await files.ReadAsync(path))).Versions).Path;
        string directory = Path.GetDirectoryName(version)!;
        string name = Path.GetFileName(version).Replace(".json.gz", ".pending.json.gz", StringComparison.Ordinal);
        string suffix = $".{Guid.NewGuid():N}.tmp";
        string own = Path.Combine(directory, "." + name + suffix);
        string[] foreign = [".editor.tmp", ".other.json" + suffix, "." + name + ".bad.tmp", ".0" + name + suffix];
        var token = TestContext.Current.CancellationToken;
        await File.WriteAllTextAsync(own, "partial", token);
        foreach (string file in foreign) await File.WriteAllTextAsync(Path.Combine(directory, file), file, token);

        Assert.True((await service.AddAsync("Next", Shape())).Succeeded);
        Assert.Equal(LibraryMaintenanceOutcome.Done, await store.File.MaintainAsync(token));
        Assert.False(File.Exists(own));
        foreach (string file in foreign) Assert.Equal(file, await File.ReadAllTextAsync(Path.Combine(directory, file), token));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AnExportReplacesNoManagedFileInRealFoldersAlsoThroughALink(bool throughLink)
    {
        var token = TestContext.Current.CancellationToken;
        var files = new ProjectFileStore();
        string shared = Path.Combine(_temp.FullName, "shared"), chosen = Path.Combine(_temp.FullName, "chosen"), local = Path.Combine(_temp.FullName, "local");
        foreach (string directory in new[] { shared, chosen, local }) Directory.CreateDirectory(directory);
        await files.WriteAtomicAsync(Path.Combine(local, "settings.json"), "{}"u8.ToArray(), token);
        var folder = new LibraryFolder(files, shared, local, _ => LibraryFolderKind.Local);
        await folder.ChangeAsync(await folder.InspectAsync(chosen), token);
        var service = new SectionLibraryService(null, folder);
        await service.LoadAsync();
        Assert.True((await service.AddAsync("A", Shape())).Succeeded);
        await files.WriteAtomicAsync(Path.Combine(chosen, "material-library.json"), MaterialLibraryCodec.Serialize(new([])), token);
        string version = Assert.Single(Directory.GetFiles(Path.Combine(chosen, "Backups", "section-library")));
        string Reached(string directory)
        {
            if (!throughLink) return directory;
            string link = directory + "-link";
            Directory.CreateSymbolicLink(link, directory);
            return link;
        }
        string chosenPath, sharedPath, localPath;
        try { (chosenPath, sharedPath, localPath) = (Reached(chosen), Reached(shared), Reached(local)); }
        catch (Exception e) when (OperatingSystem.IsWindows() && e is IOException or UnauthorizedAccessException) { Assert.Skip("Requires the right to create links."); return; }
        string[] targets = [Path.Combine(chosenPath, "section-library.json"), Path.Combine(chosenPath, "material-library.json"), Path.Combine(chosenPath, "library-folder.json"),
            Path.Combine(chosenPath, "Backups", "section-library", Path.GetFileName(version)), Path.Combine(sharedPath, "library-location.json"), Path.Combine(localPath, "settings.json")];
        foreach (string target in targets)
        {
            byte[] before = await File.ReadAllBytesAsync(target, token);
            Assert.IsType<ArgumentException>(await service.ExportAsync(new HashSet<string> { "A" }, target));
            Assert.Equal(before, await File.ReadAllBytesAsync(target, token));
        }
        Assert.Null(await service.ExportAsync(new HashSet<string> { "A" }, Path.Combine(chosenPath, "mine.json")));
    }

    [Fact]
    public async Task AWriteThatWaitsForAnotherProcessFindsItsChangeAndOverwritesNothing()
    {
        string path = Path.Combine(_temp.FullName, "section-library.json");
        var files = new ProjectFileStore();
        var seed = SectionLibraryCodec.Serialize(new([new("Seed", Shape())]));
        await files.WriteAtomicAsync(path, seed, TestContext.Current.CancellationToken);
        var service = new SectionLibraryService(new SectionLibraryStore(files, path));
        await service.LoadAsync();
        using var other = new Writer("library-writer", path);
        await other.SendAsync("lock", "locked");

        var waiting = service.AddAsync("Mine", Shape());
        string outside = Encoding.UTF8.GetString(SectionLibraryCodec.Serialize(new([new("Outside", Shape())]))).ReplaceLineEndings(" ");
        await other.SendAsync("write " + outside, "written");
        Assert.False(waiting.IsCompleted);
        await other.SendAsync("release", "released");
        var result = await waiting.WaitAsync(Timeout, TestContext.Current.CancellationToken);

        Assert.Equal(LibraryConflictKind.FileChanged, result.Conflict);
        Assert.Equal(["Outside"], SectionLibraryCodec.Deserialize((await files.ReadAsync(path))!).All.Select(e => e.Name));
        Assert.True(service.State.IsOutdated);
    }

    [Fact]
    public async Task TheLockOfAnotherProcessIsAnAccessFailureAfterTheTimeoutAndFreeAfterItsRelease()
    {
        string path = Path.Combine(_temp.FullName, "material-library.json");
        using var other = new Writer("library-writer", path);
        await other.SendAsync("lock", "locked");

        var error = await Assert.ThrowsAsync<IOException>(() =>
            ProjectFileStore.LockExclusiveAsync(path, TimeSpan.FromMilliseconds(300), TestContext.Current.CancellationToken));
        Assert.Contains("another SpanDraft process", error.Message);

        await other.SendAsync("release", "released");
        await using (await ProjectFileStore.LockExclusiveAsync(path, Timeout, TestContext.Current.CancellationToken)) { }
    }

    [Fact]
    public async Task TheLockIsReleasedWhenTheHoldingProcessIsKilled()
    {
        string path = Path.Combine(_temp.FullName, "material-library.json");
        using var other = new Writer("library-writer", path);
        await other.SendAsync("lock", "locked");
        other.Kill();
        await using (await ProjectFileStore.LockExclusiveAsync(path, Timeout, TestContext.Current.CancellationToken)) { }
    }

    [Fact]
    public async Task TwoLocksOfOneProcessExcludeEachOtherToo()
    {
        string path = Path.Combine(_temp.FullName, "section-library.json");
        var first = await ProjectFileStore.LockExclusiveAsync(path, Timeout, TestContext.Current.CancellationToken);
        var second = ProjectFileStore.LockExclusiveAsync(path, Timeout, TestContext.Current.CancellationToken);
        Assert.False(second.IsCompleted);
        await first.DisposeAsync();
        await using (await second.WaitAsync(Timeout, TestContext.Current.CancellationToken)) { }
    }

    [Fact]
    public async Task ProcessesSavingConcurrentlyLoseNoUpdateAndReadersOnlySeeCompleteFiles()
    {
        const int Count = 12;
        string path = Path.Combine(_temp.FullName, "section-library.json");
        var files = new ProjectFileStore();
        await files.WriteAtomicAsync(path, SectionLibraryCodec.Serialize(new([new("Seed", Shape())])), TestContext.Current.CancellationToken);
        using var first = new Writer("library-saver", path, "A", Count.ToString(System.Globalization.CultureInfo.InvariantCulture));
        using var second = new Writer("library-saver", path, "B", Count.ToString(System.Globalization.CultureInfo.InvariantCulture));
        await first.ExpectStartAsync(); await second.ExpectStartAsync();
        using var stop = new CancellationTokenSource();
        var reads = Task.Run(async () =>
        {
            // The atomic replacement: a reader sees the old or the new file, never a partial one.
            int checkedReads = 0;
            while (!stop.IsCancellationRequested)
            {
                byte[]? bytes = await files.ReadAsync(path);
                Assert.NotNull(bytes);
                Assert.Equal(LibraryContentKind.Intact, SectionLibraryStore.Check(bytes).Kind);
                checkedReads++;
            }
            return checkedReads;
        }, TestContext.Current.CancellationToken);

        var done = Task.WhenAll(first.SendAsync("go", "done"), second.SendAsync("go", "done"));
        await done.WaitAsync(TimeSpan.FromSeconds(120), TestContext.Current.CancellationToken);
        await stop.CancelAsync();
        Assert.True(await reads > 0);

        byte[] final = (await files.ReadAsync(path))!;
        var names = SectionLibraryCodec.Deserialize(final).All.Select(e => e.Name).ToHashSet();
        Assert.Equal(1 + 2 * Count, names.Count);
        Assert.All(Enumerable.Range(1, Count), i => { Assert.Contains($"A-{i}", names); Assert.Contains($"B-{i}", names); });
        var versions = await new SectionLibraryStore(files, path).File.ListVersionsAsync(final);
        Assert.True(versions.IsComplete);
        Assert.All(versions.Versions, v => Assert.Equal(LibraryVersionStatus.Intact, v.Status));
        Assert.Equal(versions.Versions.Count, versions.Versions.Select(v => v.Sequence).Distinct().Count());
        Assert.Equal(final, Content(versions.LatestConfirmedIntact!));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AWriterInAnotherProcessBlocksTheReplacementUntilItIsKilled(bool locked)
    {
        string path = Path.Combine(_temp.FullName, "section-library.json");
        var files = new ProjectFileStore();
        await files.WriteAtomicAsync(path, SectionLibraryCodec.Serialize(new([new("Seed", Shape())])), TestContext.Current.CancellationToken);
        var service = new SectionLibraryService(new SectionLibraryStore(files, path));
        await service.LoadAsync();
        // Negative control: the other process does not take the writer lock, so nothing makes this write wait.
        using var other = locked ? new Writer("library-saver", path, "Other", "1", "pause-replace")
            : new Writer("library-saver", path, "Other", "1", "pause-replace", "no-lock");
        await other.SendAsync("go", "paused");

        var mine = service.AddAsync("Mine", Shape());
        if (!locked)
        {
            Assert.True((await mine.WaitAsync(Timeout, TestContext.Current.CancellationToken)).Succeeded);
            return;
        }
        await Task.Delay(500, TestContext.Current.CancellationToken);
        Assert.False(mine.IsCompleted);
        other.Kill();
        Assert.True((await mine.WaitAsync(Timeout, TestContext.Current.CancellationToken)).Succeeded);
        Assert.Equal(["Seed", "Mine"], SectionLibraryCodec.Deserialize((await files.ReadAsync(path))!).All.Select(e => e.Name));
    }

    [Fact]
    public async Task AWriterKilledBeforeTheReplacementLeavesTheOldFileAndItsSaveAsAnUnconfirmedVersion()
    {
        string path = Path.Combine(_temp.FullName, "section-library.json");
        var files = new ProjectFileStore();
        byte[] seed = SectionLibraryCodec.Serialize(new([new("Seed", Shape())]));
        await files.WriteAtomicAsync(path, seed, TestContext.Current.CancellationToken);
        using (var other = new Writer("library-saver", path, "Other", "1", "pause-replace"))
        {
            await other.SendAsync("go", "paused");
            other.Kill();
        }

        Assert.Equal(seed, await files.ReadAsync(path));
        var store = new SectionLibraryStore(files, path);
        var versions = await store.File.ListVersionsAsync(seed);
        var unconfirmed = Assert.Single(versions.Versions, v => !v.IsConfirmed);
        Assert.True(unconfirmed.IsIntact);
        Assert.Equal(["Seed", "Other-1"], SectionLibraryCodec.Deserialize(Content(unconfirmed)).All.Select(e => e.Name));
        Assert.Equal(seed, Content(versions.LatestConfirmedIntact!));

        // The lock is free again, and the unconfirmed save survives the next write: it is never removed for differing.
        var service = new SectionLibraryService(store);
        await service.LoadAsync();
        Assert.True((await service.AddAsync("Mine", Shape())).Succeeded);
        Assert.Contains((await store.File.ListVersionsAsync(await files.ReadAsync(path))).Versions, v => v.Path == unconfirmed.Path && !v.IsConfirmed);
    }

    [Fact]
    public async Task AWriterKilledAfterTheReplacementLeavesTheNewFileWhoseVersionIsConfirmedByTheNextWrite()
    {
        string path = Path.Combine(_temp.FullName, "section-library.json");
        var files = new ProjectFileStore();
        await files.WriteAtomicAsync(path, SectionLibraryCodec.Serialize(new([new("Seed", Shape())])), TestContext.Current.CancellationToken);
        using (var other = new Writer("library-saver", path, "Other", "1", "pause-confirm"))
        {
            await other.SendAsync("go", "paused");
            other.Kill();
        }

        byte[] published = (await files.ReadAsync(path))!;
        Assert.Equal(["Seed", "Other-1"], SectionLibraryCodec.Deserialize(published).All.Select(e => e.Name));
        var store = new SectionLibraryStore(files, path);
        var newest = (await store.File.ListVersionsAsync(published)).Versions[0];
        Assert.True(newest.IsPending); Assert.True(newest.IsConfirmed); Assert.Equal(published, Content(newest));

        var service = new SectionLibraryService(store);
        await service.LoadAsync();
        Assert.True((await service.AddAsync("Mine", Shape())).Succeeded);
        var after = await store.File.ListVersionsAsync(await files.ReadAsync(path));
        Assert.DoesNotContain(after.Versions, v => v.IsPending);
        Assert.Contains(after.Versions, v => v.Sequence == newest.Sequence && Content(v).SequenceEqual(published));
    }

    [Fact]
    public async Task ARestoreInAnotherProcessKeepsTheVersionsUntilItEndsOrIsKilled()
    {
        string path = Path.Combine(_temp.FullName, "section-library.json");
        var token = TestContext.Current.CancellationToken;
        var service = new SectionLibraryService(new SectionLibraryStore(new ProjectFileStore(), path));
        service.Maintenance!.Wait = _ => Task.Delay(System.Threading.Timeout.Infinite, token);
        await service.LoadAsync();
        for (int i = 0; i < 12; i++) Assert.True((await service.AddAsync($"E{i}", Shape())).Succeeded);
        int Count() => Directory.GetFiles(service.File!.VersionsDirectory).Length;

        using (var first = new Writer("library-writer", path))
        using (var second = new Writer("library-writer", path))
        {
            // Shared holds exist next to each other, and neither keeps a save waiting.
            await first.SendAsync("hold", "held"); await second.SendAsync("hold", "held");
            Assert.True((await service.AddAsync("While held", Shape()).WaitAsync(Timeout, token)).Succeeded);
            Assert.Equal(LibraryMaintenanceOutcome.Interrupted, await service.File!.MaintainAsync(token));
            await first.SendAsync("unhold", "unheld");
            Assert.Equal(LibraryMaintenanceOutcome.Interrupted, await service.File.MaintainAsync(token));
            Assert.Equal(13, Count());
            second.Kill();
        }
        Assert.Equal(LibraryMaintenanceOutcome.Done, await service.File!.MaintainAsync(token));
        Assert.Equal(10, Count());
    }

    [Fact]
    public async Task CleanupsOfSeveralInstancesAtOnceKeepExactlyTheRetainedVersions()
    {
        string path = Path.Combine(_temp.FullName, "section-library.json");
        var token = TestContext.Current.CancellationToken;
        var service = new SectionLibraryService(new SectionLibraryStore(new ProjectFileStore(), path));
        service.Maintenance!.Wait = _ => Task.Delay(System.Threading.Timeout.Infinite, token);
        await service.LoadAsync();
        for (int i = 0; i < 20; i++) Assert.True((await service.AddAsync($"E{i}", Shape())).Succeeded);
        string[] newest = Directory.GetFiles(service.File!.VersionsDirectory).Order(StringComparer.Ordinal).TakeLast(10).ToArray();

        var instances = Enumerable.Range(0, 4).Select(_ => new SectionLibraryStore(new ProjectFileStore(), path).File).ToArray();
        for (int round = 0; round < 5; round++) await Task.WhenAll(instances.Select(f => Task.Run(() => f.MaintainAsync(token), token)));

        Assert.Equal(newest, Directory.GetFiles(service.File.VersionsDirectory).Order(StringComparer.Ordinal));
    }

    /// <summary>The probe, the copy and the note on a real file system, with two editions that have data areas of their own.</summary>
    [Fact]
    public async Task ARealFolderCanBeChosenAndADisconnectedOneIsNeverCreated()
    {
        var token = TestContext.Current.CancellationToken; var files = new ProjectFileStore();
        string shared = Path.Combine(_temp.FullName, "shared"), local = Path.Combine(_temp.FullName, "local"), chosen = Path.Combine(_temp.FullName, "chosen");
        Directory.CreateDirectory(local); Directory.CreateDirectory(chosen);
        await File.WriteAllBytesAsync(Path.Combine(local, "section-library.json"), SectionLibraryCodec.Serialize(new([new("Seed", Shape())])), token);
        var folder = new LibraryFolder(files, shared, local); var service = new SectionLibraryService(null, folder);
        await service.LoadAsync();
        Assert.Equal(Path.Combine(shared, "section-library.json"), service.File!.Path);

        var preview = await folder.InspectAsync(chosen);
        Assert.Equal(LibraryFolderProblem.None, preview.Problem); Assert.Empty(Directory.GetFileSystemEntries(chosen));
        await folder.ChangeAsync(preview, token);
        await service.ReloadAsync();
        Assert.True((await service.AddAsync("New", Shape())).Succeeded);

        // The drive is gone: neither the lock of a save nor a start creates the folder again.
        string away = chosen + "-away"; Directory.Move(chosen, away);
        Assert.False((await service.AddAsync("Lost", Shape())).Succeeded);
        var next = new SectionLibraryService(null, new LibraryFolder(files, shared, local));
        await next.LoadAsync();
        Assert.IsType<LibraryFolderUnavailableException>(next.State.Failure!.Cause);
        Assert.False(Directory.Exists(chosen));
        Directory.Move(away, chosen);
        await next.ReloadAsync();
        Assert.Equal(["Seed", "New"], next.State.Snapshot!.All.Select(e => e.Name));
    }

    [Fact]
    public async Task GoingBackToTheFirstFolderKeepsTheNewEntriesAndAFolderThatIsGoneIsNotCreatedAgain()
    {
        var token = TestContext.Current.CancellationToken; var files = new ProjectFileStore();
        string shared = Path.Combine(_temp.FullName, "first"), chosen = Path.Combine(_temp.FullName, "second"), gone = Path.Combine(_temp.FullName, "third");
        foreach (string directory in new[] { shared, chosen, gone }) Directory.CreateDirectory(directory);
        Assert.True(await files.AvailableSpaceAsync(chosen) > 0);
        var folder = new LibraryFolder(files, shared, shared, _ => LibraryFolderKind.Local); var service = new SectionLibraryService(null, folder);
        await service.LoadAsync(); Assert.True((await service.AddAsync("Seed", Shape())).Succeeded);
        await folder.ChangeAsync(await folder.InspectAsync(chosen), token); await service.ReloadAsync();
        Assert.True((await service.AddAsync("New", Shape())).Succeeded);

        var preview = await folder.InspectAsync(gone); Directory.Delete(gone);
        await Assert.ThrowsAsync<LibraryFolderUnavailableException>(() => folder.ChangeAsync(preview, token));
        Assert.False(Directory.Exists(gone)); Assert.Equal(chosen, folder.Current);

        preview = await folder.InspectAsync(shared);
        Assert.Equal((LibraryFolderProblem.None, LibraryFolderStep.Update), (preview.Problem, preview.Sections)); Assert.Empty(preview.Differences);
        await folder.ChangeAsync(preview, token); await service.ReloadAsync();
        Assert.Equal(["Seed", "New"], service.State.Snapshot!.All.Select(e => e.Name));
        Assert.Equal(2, (await service.File!.ListVersionsAsync(service.State.Content)).Versions.Count(v => v.CanRestore));
        Assert.Empty(Directory.GetFiles(shared, "*.tmp", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task AWriteProtectedFolderIsRefused()
    {
        if (OperatingSystem.IsWindows()) { Assert.Skip("Requires Unix directory permissions."); return; }
        string chosen = Path.Combine(_temp.FullName, "protected"); Directory.CreateDirectory(chosen);
        File.SetUnixFileMode(chosen, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        try
        {
            var preview = await new LibraryFolder(new ProjectFileStore(), Path.Combine(_temp.FullName, "shared"), Path.Combine(_temp.FullName, "shared")).InspectAsync(chosen);
            Assert.Equal(LibraryFolderProblem.NotWritable, preview.Problem);
        }
        finally { File.SetUnixFileMode(chosen, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute); }
    }

    private static byte[] Content(LibraryVersion version)
    {
        using var stored = File.OpenRead(version.Path);
        using var content = new MemoryStream();
        if (!version.Path.EndsWith(".gz", StringComparison.Ordinal)) stored.CopyTo(content);
        else using (var gzip = new System.IO.Compression.GZipStream(stored, System.IO.Compression.CompressionMode.Decompress)) gzip.CopyTo(content);
        return content.ToArray();
    }

    private static SpanDraft.Core.Sections.ISectionDefinition Shape() =>
        new SpanDraft.Core.Sections.Parametric.RectangleSectionGeometry(SpanDraft.Core.Units.Length.FromMeters(.1), SpanDraft.Core.Units.Length.FromMeters(.2));

    /// <summary>A second SpanDraft process that writes the library file under the production writer lock.</summary>
    private sealed class Writer : IDisposable
    {
        private readonly Process _process;
        private readonly Channel<string> _lines = Channel.CreateUnbounded<string>();
        private readonly StringBuilder _errors = new();

        public Writer(params string[] arguments)
        {
            string helper = Path.Combine(AppContext.BaseDirectory, "SpanDraft.Activation.ProcessHost.dll");
            var start = new ProcessStartInfo(DotnetHost())
            {
                RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
                UseShellExecute = false, CreateNoWindow = true
            };
            start.ArgumentList.Add(helper);
            foreach (string argument in arguments) start.ArgumentList.Add(argument);
            _process = new Process { StartInfo = start };
            _process.OutputDataReceived += (_, e) => { if (e.Data is { } line) _lines.Writer.TryWrite(line); else _lines.Writer.TryComplete(); };
            _process.ErrorDataReceived += (_, e) => { if (e.Data is { } line) lock (_errors) _errors.AppendLine(line); };
            _process.Start();
            _process.BeginOutputReadLine();
            _process.BeginErrorReadLine();
        }

        public async Task ExpectStartAsync()
        {
            if (!_started) { await ExpectAsync("waiting"); _started = true; }
        }

        public async Task SendAsync(string command, string reply)
        {
            await ExpectStartAsync();
            _process.StandardInput.WriteLine(command);
            _process.StandardInput.Flush();
            await ExpectAsync(reply);
        }

        private bool _started;

        /// <summary>Ends the process without letting it release anything itself, as a crash would.</summary>
        public void Kill()
        {
            _process.Kill(entireProcessTree: true);
            _process.WaitForExit();
        }

        private async Task ExpectAsync(string expected)
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
            timeout.CancelAfter(Timeout);
            try
            {
                while (true)
                {
                    string line = await _lines.Reader.ReadAsync(timeout.Token);
                    if (line == expected) return;
                }
            }
            catch (Exception e) when (e is OperationCanceledException or ChannelClosedException)
            {
                string errors; lock (_errors) errors = _errors.ToString();
                Assert.Fail($"The writer process did not answer '{expected}'. Errors: {errors}");
            }
        }

        public void Dispose()
        {
            try
            {
                if (!_process.HasExited)
                {
                    _process.StandardInput.WriteLine("exit");
                    _process.StandardInput.Flush();
                    if (!_process.WaitForExit(5000)) _process.Kill(entireProcessTree: true);
                }
            }
            catch (InvalidOperationException) { }
            _process.Dispose();
        }

        private static string DotnetHost()
        {
            string root = Path.GetFullPath(Path.Combine(RuntimeEnvironment.GetRuntimeDirectory(), "..", "..", ".."));
            string muxer = Path.Combine(root, OperatingSystem.IsWindows() ? "dotnet.exe" : "dotnet");
            return File.Exists(muxer) ? muxer : "dotnet";
        }
    }
}
