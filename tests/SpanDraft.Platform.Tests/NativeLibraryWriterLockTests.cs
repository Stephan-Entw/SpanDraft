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
        string name = Path.GetFileNameWithoutExtension(version) + ".pending.json";
        string suffix = $".{Guid.NewGuid():N}.tmp";
        string own = Path.Combine(directory, "." + name + suffix);
        string[] foreign = [".editor.tmp", ".other.json" + suffix, "." + name + ".bad.tmp", ".0" + name + suffix];
        var token = TestContext.Current.CancellationToken;
        await File.WriteAllTextAsync(own, "partial", token);
        foreach (string file in foreign) await File.WriteAllTextAsync(Path.Combine(directory, file), file, token);

        Assert.True((await service.AddAsync("Next", Shape())).Succeeded);
        Assert.False(File.Exists(own));
        foreach (string file in foreign) Assert.Equal(file, await File.ReadAllTextAsync(Path.Combine(directory, file), token));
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
        Assert.Equal(final, versions.LatestConfirmedIntact!.Content);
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
        Assert.Equal(["Seed", "Other-1"], SectionLibraryCodec.Deserialize(unconfirmed.Content!).All.Select(e => e.Name));
        Assert.Equal(seed, versions.LatestConfirmedIntact!.Content);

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
        Assert.True(newest.IsPending); Assert.True(newest.IsConfirmed); Assert.Equal(published, newest.Content);

        var service = new SectionLibraryService(store);
        await service.LoadAsync();
        Assert.True((await service.AddAsync("Mine", Shape())).Succeeded);
        var after = await store.File.ListVersionsAsync(await files.ReadAsync(path));
        Assert.DoesNotContain(after.Versions, v => v.IsPending);
        Assert.Contains(after.Versions, v => v.Sequence == newest.Sequence && v.Content!.SequenceEqual(published));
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
