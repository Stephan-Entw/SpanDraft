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
/// Compressed versions next to the uncompressed ones of SpanDraft 2.0.0, saves that never read the older versions, and the
/// separate cleanup: it removes a version only while every condition holds, and a save or a restore always comes first.
/// </summary>
public sealed class LibraryMaintenanceTests
{
    private const string FilePath = "library.json";
    private static readonly DateTime Now = new(2026, 12, 17, 12, 0, 0, DateTimeKind.Utc);
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static byte[] Bytes(params string[] names) =>
        SectionLibraryCodec.Serialize(new(names.Select(n => new SectionLibraryEntry(n, SectionTestShapes.Shape(4)))));

    private static LibraryFile File(Files files, Func<DateTime>? clock = null, Func<byte[], LibraryContentCheck>? check = null) =>
        new(files, FilePath, clock: clock ?? (() => Now), check: check ?? SectionLibraryStore.Check, zone: TimeZoneInfo.Utc);

    private static string Keep(Files files, long sequence, byte[] content, DateTime saved, bool packed = false, bool pending = false,
        LibraryVersionReason reason = LibraryVersionReason.Saved)
    {
        var names = new LibraryVersionNames(FilePath);
        string path = names.PathOf(names.Name(sequence, saved, LibraryVersionNames.Checksum(content), reason, pending, packed));
        files.Data[path] = packed ? LibraryVersionPacking.Pack(content) : content;
        return path;
    }

    /// <summary>A library whose newest version is the file, after <paramref name="count"/> versions of one day.</summary>
    private static Files OneDay(int count, bool packed = false)
    {
        var files = new Files();
        for (int i = 1; i <= count; i++) Keep(files, i, Bytes($"E{i}"), Now.AddMinutes(i - count), packed);
        files.Data[FilePath] = Bytes($"E{count}");
        return files;
    }

    // ---- compressed versions ----------------------------------------------------------------------------------------

    [Fact]
    public void ACompressedVersionGivesBackEveryByteAndABrokenOneGivesNothing()
    {
        // A library damaged to zero bytes is kept as well.
        Assert.Empty(Assert.IsType<byte[]>(LibraryVersionPacking.Unpack("v.json.gz", LibraryVersionPacking.Pack([]))));
        foreach (byte[] content in new[] { [7], Bytes("A"), Enumerable.Repeat((byte)'x', 200_000).ToArray() })
        {
            byte[] stored = LibraryVersionPacking.Pack(content);
            Assert.Equal(content, LibraryVersionPacking.Unpack("v.json.gz", stored));
            // Cut at every place: no prefix passes as the content.
            for (int length = 0; length < Math.Min(stored.Length, 400); length++)
                Assert.Null(LibraryVersionPacking.Unpack("v.json.gz", stored[..length]));
            Assert.Null(LibraryVersionPacking.Unpack("v.json.gz", stored[..^1]));
        }
        byte[] library = LibraryVersionPacking.Pack(Bytes("A", "B"));
        for (int i = 0; i < library.Length; i++)
        {
            byte[] changed = library.ToArray(); changed[i] ^= 0x20;
            // The header holds a few bytes without meaning; everything else must be noticed or give the same content.
            if (LibraryVersionPacking.Unpack("v.json.gz", changed) is { } content && !content.SequenceEqual(Bytes("A", "B")))
                Assert.NotEqual(LibraryVersionNames.Checksum(Bytes("A", "B")), LibraryVersionNames.Checksum(content));
        }
        Assert.Equal(library, LibraryVersionPacking.Unpack("v.json", library));
    }

    [Fact]
    public void ContentBeyondTheLimitIsNotUnpackedAndAFalseLengthIsNoticed()
    {
        byte[] stored = LibraryVersionPacking.Pack(new byte[100_000]);
        Assert.Null(LibraryVersionPacking.Unpack("v.json.gz", stored, maximum: 99_999));
        Assert.NotNull(LibraryVersionPacking.Unpack("v.json.gz", stored, maximum: 100_000));
        foreach (uint claimed in new uint[] { 0, 99_999, 100_001, uint.MaxValue })
        {
            byte[] lying = stored.ToArray();
            System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(lying.AsSpan(lying.Length - 4), claimed);
            Assert.Null(LibraryVersionPacking.Unpack("v.json.gz", lying));
        }
    }

    [Fact]
    public async Task OldAndNewVersionsShareOneNumberingAndBothCanBeRestoredByteForByte()
    {
        var files = new Files();
        byte[] v1 = Encoding.UTF8.GetBytes("{ \"format\": \"SpanDraft.SectionLibrary\", \"formatVersion\": 1, \"entries\": [] }");
        string old = Keep(files, 7, v1, Now.AddDays(-2)), interrupted = Keep(files, 8, Bytes("A"), Now.AddDays(-1), pending: true);
        files.Data[FilePath] = Bytes("A");
        var service = new SectionLibraryService(new SectionLibraryStore(files, FilePath, clock: () => Now));
        await service.LoadAsync();

        Assert.True((await service.AddAsync("B", SectionTestShapes.Shape(4))).Succeeded);

        // The interrupted save of 2.0.0 is confirmed under its own name and form; the new one continues the numbers.
        var versions = Versions(files);
        Assert.Equal([7L, 8L, 9L], versions.Select(v => v.Sequence));
        Assert.All(versions, v => Assert.False(v.Pending));
        Assert.Equal([false, false, true], versions.Select(v => v.Path.EndsWith(".json.gz", StringComparison.Ordinal)));
        Assert.Equal(files.Content(FilePath), versions[2].Content);
        Assert.False(files.Data.ContainsKey(interrupted)); Assert.Equal(v1, files.Data[old]);

        foreach (var (index, expected) in new[] { (2, v1), (0, versions[2].Content) })
        {
            var chosen = (await service.ListVersionsAsync()).Versions.Single(v => v.Sequence == versions[2 - index].Sequence);
            Assert.True((await service.RestoreAsync(await service.RestoreCandidateAsync(chosen), service.State)).Succeeded);
            Assert.Equal(expected, files.Content(FilePath));
        }
        // The first real change writes the current format again.
        Assert.True((await service.AddAsync("C", SectionTestShapes.Shape(4))).Succeeded);
        Assert.Equal(SectionLibraryCodec.Version, (int)JsonNode.Parse(files.Content(FilePath)!)!["formatVersion"]!);
    }

    [Fact]
    public async Task ALibraryDamagedToZeroBytesIsKeptAndReplaced()
    {
        var files = new Files(); files.Data[FilePath] = [];
        var service = new SectionLibraryService(new SectionLibraryStore(files, FilePath));
        await service.LoadAsync();
        Assert.True((await service.StartEmptyAsync(service.State)).Succeeded);
        Assert.Equal(["damaged", "empty"], Versions(files).Select(v => v.Reason));
        Assert.Empty(Versions(files)[0].Content);
    }

    [Theory]
    [InlineData("cut")]
    [InlineData("no gzip")]
    [InlineData("other content")]
    public async Task ABrokenCompressedVersionIsListedAsAlteredAndHidesNoOther(string damage)
    {
        var files = OneDay(3, packed: true);
        string path = Versions(files)[1].Path;
        files.Data[path] = damage switch
        {
            "cut" => files.Data[path][..^20], "no gzip" => Bytes("E2"), _ => LibraryVersionPacking.Pack(Bytes("Other"))
        };

        var inventory = await File(files).ListVersionsAsync(files.Content(FilePath));

        Assert.Equal([LibraryVersionStatus.Intact, LibraryVersionStatus.Altered, LibraryVersionStatus.Intact], inventory.Versions.Select(v => v.Status));
    }

    [Fact]
    public async Task ACompressedVersionFromElsewhereCanBeChosenAsAFileToRestore()
    {
        var files = OneDay(1);
        files.Data["copy.json.gz"] = LibraryVersionPacking.Pack(Bytes("Copied")); files.Data["broken.json.gz"] = [1, 2, 3];
        var service = new SectionLibraryService(new SectionLibraryStore(files, FilePath, clock: () => Now));
        await service.LoadAsync();

        Assert.Equal(LibraryFailureKind.Damaged, (await service.InspectRestoreAsync("broken.json.gz")).Failure!.Kind);
        Assert.True((await service.RestoreAsync(await service.InspectRestoreAsync("copy.json.gz"), service.State)).Succeeded);
        Assert.Equal(Bytes("Copied"), files.Content(FilePath));
    }

    // ---- saves do not depend on the history -------------------------------------------------------------------------

    [Fact]
    public async Task ASaveReadsNoVersionButTheNewestAndRemovesNone()
    {
        var files = OneDay(39);
        var reads = new System.Collections.Concurrent.ConcurrentQueue<string>();
        int checks = 0;
        var file = File(files, check: bytes => { checks++; return SectionLibraryStore.Check(bytes); });
        files.BeforeRead = path => { reads.Enqueue(path); return Task.CompletedTask; };

        await file.WriteAsync(new(LibraryWriteKind.Save, files.Content(FilePath), Bytes("Next")), Token);

        files.BeforeRead = null;
        var versions = Versions(files);
        Assert.Equal(40, versions.Length);
        // The library, the version that holds it, and the new version read back.
        Assert.Equal([39L, 40L], reads.Where(p => p != FilePath).Select(p => long.Parse(Path.GetFileName(p)[..8], System.Globalization.CultureInfo.InvariantCulture)).Distinct().Order());
        Assert.Equal(2, checks);
    }

    // ---- the names decide first -------------------------------------------------------------------------------------

    [Theory]
    [InlineData(8, 0, false)]
    [InlineData(1, 19, false)]
    [InlineData(10, 20, false)]
    [InlineData(15, 0, true)]
    [InlineData(10, 40, true)]
    public async Task TheNamesTellWhetherAnyContentMustBeRead(int today, int earlierDays, bool expected)
    {
        var files = new Files(); long sequence = 0;
        for (int day = earlierDays; day > 0; day--) Keep(files, ++sequence, Bytes($"D{day}"), Now.AddDays(-day));
        for (int i = 0; i < today; i++) Keep(files, ++sequence, Bytes($"T{i}"), Now.AddMinutes(i - today));
        files.Data[FilePath] = Bytes($"T{today - 1}");
        int reads = 0;
        files.BeforeRead = _ => { reads++; return Task.CompletedTask; };

        var outcome = await File(files).MaintainAsync(Token);

        Assert.Equal(expected ? LibraryMaintenanceOutcome.Done : LibraryMaintenanceOutcome.NothingToDo, outcome);
        Assert.Equal(expected, reads > 0);
        Assert.Equal(expected, Versions(files).Length < sequence);
    }

    [Fact]
    public void ThePrecheckNeverMissesAVersionTheCompleteCheckWouldRemove()
    {
        const int Seed = 20261227;
        var random = new Random(Seed);
        int removed = 0;
        for (int round = 0; round < 3000; round++)
        {
            int count = random.Next(1, 45);
            var parsed = new List<LibraryVersionNames.Parsed>(); var versions = new List<LibraryVersion>();
            var time = Now.AddDays(-random.Next(0, 60));
            for (int i = 1; i <= count; i++)
            {
                // The clock may also have been set back.
                time = time.AddHours(random.Next(-6, 40));
                var reason = random.Next(12) == 0 ? LibraryVersionReason.Damaged : LibraryVersionReason.Saved;
                bool pending = random.Next(12) == 0;
                parsed.Add(new($"v{i}", i, time, "", reason, pending, true));
                versions.Add(new($"v{i}", i, time, reason, pending, random.Next(4) == 0 ? LibraryVersionStatus.Altered : LibraryVersionStatus.Intact, 0));
            }
            versions.Reverse();
            if (LibraryVersionRetention.ToRemove(new(versions), Now, TimeZoneInfo.Utc).Count == 0) continue;
            removed++;
            Assert.True(LibraryVersionRetention.MayRemove(parsed, Now, TimeZoneInfo.Utc), $"Seed {Seed}, round {round}");
        }
        Assert.True(removed > 100);
    }

    // ---- conditions of a removal ------------------------------------------------------------------------------------

    [Theory]
    [InlineData("missing")]
    [InlineData("damaged")]
    [InlineData("newer")]
    [InlineData("needs review")]
    [InlineData("two versions with one number")]
    public async Task NothingIsRemovedWhileTheLibraryOrTheOrderOfItsVersionsIsInDoubt(string state)
    {
        var files = OneDay(15);
        byte[] intact = files.Content(FilePath)!;
        string? extra = null;
        switch (state)
        {
            case "missing": files.Data.TryRemove(FilePath, out _); break;
            case "damaged": files.Data[FilePath] = Encoding.UTF8.GetBytes("{"); break;
            case "newer": files.Data[FilePath] = Encoding.UTF8.GetBytes("{ \"format\": \"SpanDraft.SectionLibrary\", \"formatVersion\": 99 }"); break;
            case "needs review":
                files.Data[FilePath] = Encoding.UTF8.GetBytes("""{ "format": "SpanDraft.SectionLibrary", "formatVersion": 2, "groups": [], "entries": [{ "name": "A", "group": "Gone", "section": { "type": "circle", "diameter": 0.03 } }] }""");
                break;
            default: extra = Keep(files, 4, Bytes("Copied"), Now); break;
        }
        int before = Versions(files).Length;

        Assert.NotEqual(LibraryMaintenanceOutcome.Done, await File(files).MaintainAsync(Token));
        Assert.Equal(before, Versions(files).Length);

        // Negative control: without the doubt the same versions are cleaned up.
        files.Data[FilePath] = intact;
        if (extra is not null) files.Data.TryRemove(extra, out _);
        Assert.Equal(LibraryMaintenanceOutcome.Done, await File(files).MaintainAsync(Token));
        Assert.Equal(10, Versions(files).Length);
    }

    [Theory]
    [InlineData("library")]
    [InlineData("kept version")]
    [InlineData("new version")]
    [InlineData("removed version")]
    public async Task AChangeBetweenTheCheckAndTheRemovalStopsTheRemoval(string change)
    {
        var files = OneDay(15);
        string[] paths = Versions(files).Select(v => v.Path).ToArray();
        var lockTaken = new TaskCompletionSource();
        // The writer lock is held while the cleanup checks; the change happens before it can take the lock.
        var held = await files.LockExclusiveAsync(FilePath, Token);
        files.BeforeRead = path => { if (path == paths[0]) lockTaken.TrySetResult(); return Task.CompletedTask; };
        var running = File(files).MaintainAsync(Token);
        await WaitFor(lockTaken.Task);
        files.BeforeRead = null;
        switch (change)
        {
            case "library": files.Data[FilePath] = Bytes("Outside"); break;
            case "kept version": files.Data[paths[^1]] = Bytes("Outside"); break;
            case "new version": Keep(files, 16, Bytes("Outside"), Now); break;
            default: files.Data.TryRemove(paths[5], out _); break;
        }
        int before = Versions(files).Length;
        await held.DisposeAsync();

        Assert.Equal(LibraryMaintenanceOutcome.Interrupted, await WaitFor(running));
        Assert.Equal(before, Versions(files).Length);
    }

    [Fact]
    public async Task ASaveStopsTheCleanupAndIsNeverHeldUpByIt()
    {
        var files = OneDay(15); var file = File(files);
        var reached = new TaskCompletionSource(); var go = new TaskCompletionSource();
        string slow = Versions(files)[7].Path;
        files.BeforeRead = async path => { if (path == slow) { reached.TrySetResult(); await go.Task; } };
        var running = file.MaintainAsync(Token);
        await WaitFor(reached.Task);

        // The cleanup is in the middle of its checks: the save completes nevertheless.
        await WaitFor(file.WriteAsync(new(LibraryWriteKind.Save, files.Content(FilePath), Bytes("Next")), Token));
        go.SetResult();

        Assert.Equal(LibraryMaintenanceOutcome.Interrupted, await WaitFor(running));
        Assert.Equal(16, Versions(files).Length);
        files.BeforeRead = null;
        Assert.Equal(LibraryMaintenanceOutcome.Done, await file.MaintainAsync(Token));
        Assert.Equal(10, Versions(files).Length);
    }

    [Fact]
    public async Task ARunningRestoreKeepsEveryVersionUntilItEnds()
    {
        var files = OneDay(15);
        var restoring = await File(files).HoldVersionsAsync();
        var second = await File(files).HoldVersionsAsync();
        Assert.NotNull(restoring); Assert.NotNull(second);

        Assert.Equal(LibraryMaintenanceOutcome.Interrupted, await File(files).MaintainAsync(Token));
        await restoring.DisposeAsync();
        Assert.Equal(LibraryMaintenanceOutcome.Interrupted, await File(files).MaintainAsync(Token));
        Assert.Equal(15, Versions(files).Length);
        await second.DisposeAsync();
        Assert.Equal(LibraryMaintenanceOutcome.Done, await File(files).MaintainAsync(Token));
        Assert.Equal(10, Versions(files).Length);
    }

    [Fact]
    public async Task TimeWithoutASaveAgesNoVersionOut()
    {
        var files = new Files();
        for (int i = 1; i <= 30; i++) Keep(files, i, Bytes($"D{i}"), Now.AddDays(i - 30));
        files.Data[FilePath] = Bytes("D30");

        // Half a year later the program is only started: everything is as the last save left it.
        Assert.Equal(LibraryMaintenanceOutcome.NothingToDo, await File(files, () => Now.AddDays(180)).MaintainAsync(Token));
        Assert.Equal(30, Versions(files).Length);

        // The first save then is of a new day, and the ten newest stay.
        var file = File(files, () => Now.AddDays(180));
        await file.WriteAsync(new(LibraryWriteKind.Save, files.Content(FilePath), Bytes("Later")), Token);
        Assert.Equal(LibraryMaintenanceOutcome.Done, await file.MaintainAsync(Token));
        Assert.Equal(10, Versions(files).Length);
    }

    // ---- when it runs -----------------------------------------------------------------------------------------------

    [Fact]
    public async Task SavesInQuickSuccessionShareOneCleanupThatNoSaveWaitsFor()
    {
        var files = OneDay(10);
        var service = new SectionLibraryService(new SectionLibraryStore(files, FilePath, clock: () => Now, zone: TimeZoneInfo.Utc));
        var pauses = new System.Collections.Concurrent.ConcurrentQueue<TimeSpan>(); var pause = new TaskCompletionSource();
        service.Maintenance!.Wait = duration => { pauses.Enqueue(duration); return pause.Task; };
        await service.LoadAsync();
        for (int i = 0; i < 5; i++) Assert.True((await service.AddAsync($"N{i}", SectionTestShapes.Shape(4))).Succeeded);
        // Every save is complete, and the cleanup has not begun.
        Assert.Equal(15, Versions(files).Length);

        var running = service.Maintenance.Current;
        pause.SetResult();
        await WaitFor(running);

        Assert.Equal(10, Versions(files).Length);
        Assert.InRange(pauses.Count, 1, 2);
        // A later save asks for a new run.
        Assert.True((await service.AddAsync("Last", SectionTestShapes.Shape(4))).Succeeded);
        await WaitFor(service.Maintenance.Current);
        Assert.Equal(10, Versions(files).Length);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task APublishedLibraryCannotBeChangedFromOutside(bool material)
    {
        var files = new Files();
        if (material)
        {
            var service = new MaterialLibraryService(new MaterialLibraryStore(files, FilePath));
            await service.LoadAsync();
            Assert.True((await service.AddAsync(MaterialEntry("A"))).Succeeded);
            var published = service.State.Snapshot!;
            Assert.True(published.IsFrozen);
            Assert.Throws<InvalidOperationException>(() => published.Add(MaterialEntry("B")));
            Assert.Throws<InvalidOperationException>(() => published.Replace("A", MaterialEntry("B")));
            Assert.Throws<InvalidOperationException>(() => published.Remove("A"));
            Assert.Equal(["A"], published.All.Select(m => m.Name));
            Assert.True((await service.AddAsync(MaterialEntry("B"))).Succeeded);
        }
        else
        {
            var service = new SectionLibraryService(new SectionLibraryStore(files, FilePath));
            await service.LoadAsync();
            Assert.True((await service.AddAsync("A", SectionTestShapes.Shape(4))).Succeeded);
            Assert.True(service.State.Snapshot!.IsFrozen);
        }
    }

    // ---- damaged library: the newest intact version first -----------------------------------------------------------

    [Fact]
    public async Task ADamagedLibraryOffersTheNewestIntactVersionWithoutReadingOlderOnes()
    {
        var files = OneDay(39, packed: true);
        files.Data[FilePath] = Encoding.UTF8.GetBytes("{");
        string newest = Versions(files)[^1].Path;
        files.Data[newest] = [1, 2, 3];
        var reads = new System.Collections.Concurrent.ConcurrentQueue<string>();
        files.BeforeRead = path => { reads.Enqueue(path); return Task.CompletedTask; };

        var inventory = await File(files).FindOfferAsync(files.Content(FilePath));

        Assert.Equal(38, inventory.Offered!.Sequence);
        Assert.Equal(2, reads.Count);
        // What was not checked is no ground for an empty start.
        Assert.False(inventory.IsComplete); Assert.Equal(37, inventory.Versions.Count(v => v.Status == LibraryVersionStatus.Unchecked));
    }

    [Fact]
    public async Task AnEmptyLibraryNeedsTheCompleteCheckOfEveryVersion()
    {
        var files = new Files();
        for (int i = 1; i <= 12; i++) Keep(files, i, Encoding.UTF8.GetBytes($"{{ broken {i}"), Now.AddMinutes(i));
        files.Data[FilePath] = Encoding.UTF8.GetBytes("{");
        var service = new SectionLibraryService(new SectionLibraryStore(files, FilePath));
        await service.LoadAsync();
        Assert.True(service.State.Versions!.IsComplete); Assert.Equal(12, service.State.Versions.Versions.Count(v => v.Status == LibraryVersionStatus.Damaged));

        // An intact version that appears meanwhile is found under the lock.
        string late = Keep(files, 13, Bytes("Late"), Now);
        Assert.Equal(LibraryMutationOutcome.Conflict, (await service.StartEmptyAsync(service.State)).Outcome);
        files.Data.TryRemove(late, out _);
        Assert.True((await service.StartEmptyAsync(service.State)).Succeeded);
    }
}
