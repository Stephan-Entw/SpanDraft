namespace SpanDraft.Desktop.Persistence;

/// <summary>Small I/O seam shared by projects, recovery, settings and local user libraries.</summary>
public interface IProjectFileStore
{
    Task<byte[]?> ReadAsync(string path);
    Task WriteAtomicAsync(string path, byte[] bytes, CancellationToken cancellationToken = default);
    Task DeleteAsync(string path);

    /// <summary>
    /// Publishes a new file only when the destination does not exist; returns false and leaves it untouched otherwise.
    /// The default is a check followed by an atomic write; <see cref="ProjectFileStore"/> makes the creation itself atomic.
    /// </summary>
    async Task<bool> TryWriteNewAtomicAsync(string path, byte[] bytes, CancellationToken cancellationToken = default)
    {
        if (await ReadAsync(path) is not null) return false;
        await WriteAtomicAsync(path, bytes, cancellationToken);
        return true;
    }

    /// <summary>
    /// Holds the exclusive writer lock of <paramref name="path"/> until the result is disposed. Every writer that checks
    /// the content of the file before replacing it takes the lock first, so no other writer can change the file between
    /// the check and the write. The default serializes the writers of this process; <see cref="ProjectFileStore"/>
    /// extends the lock to every SpanDraft process.
    /// </summary>
    Task<IAsyncDisposable> LockExclusiveAsync(string path, CancellationToken cancellationToken = default) =>
        InProcessFileLocks.AcquireAsync(path, cancellationToken);

    /// <summary>
    /// Takes a shared or exclusive hold on <paramref name="path"/> without waiting; null when a hold of the other kind (or an
    /// exclusive one) exists, or the location does not allow one. The operating system releases a hold of
    /// <see cref="ProjectFileStore"/> when its process ends; the default works within this process.
    /// </summary>
    Task<IAsyncDisposable?> TryHoldAsync(string path, bool exclusive) => Task.FromResult(InProcessFileHolds.Shared.TryAcquire(path, exclusive));

    /// <summary>The names of the files directly in <paramref name="directory"/>; null when the directory does not exist.</summary>
    Task<IReadOnlyList<string>?> ListFilesAsync(string directory) =>
        throw new NotSupportedException("This file store cannot list a directory.");

    /// <summary>
    /// Renames <paramref name="source"/> to <paramref name="destination"/> only when the destination does not exist;
    /// returns false and changes nothing otherwise. The default copies and deletes; <see cref="ProjectFileStore"/> renames.
    /// </summary>
    async Task<bool> TryMoveNewAsync(string source, string destination, CancellationToken cancellationToken = default)
    {
        var bytes = await ReadAsync(source) ?? throw new FileNotFoundException("The file to rename does not exist.", source);
        if (!await TryWriteNewAtomicAsync(destination, bytes, cancellationToken)) return false;
        await DeleteAsync(source);
        return true;
    }

    /// <summary>Creates <paramref name="directory"/> and its parents when they are missing.</summary>
    Task CreateDirectoryAsync(string directory) => Task.CompletedTask;

    /// <summary>
    /// Asks the operating system to make the names in <paramref name="directory"/> durable, such as a completed rename.
    /// This narrows what a power failure can lose; it is no guarantee, and it is a no-op where it is not supported.
    /// </summary>
    Task SyncDirectoryAsync(string directory) => Task.CompletedTask;

    /// <summary>The bytes that can still be written where <paramref name="directory"/> is; null when the location does not tell.</summary>
    Task<long?> AvailableSpaceAsync(string directory) => Task.FromResult<long?>(null);
}

/// <summary>Per-path writer locks of one process: the lock of stores without a file system.</summary>
internal static class InProcessFileLocks
{
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, SemaphoreSlim> s_locks = new(StringComparer.Ordinal);

    internal static async Task<IAsyncDisposable> AcquireAsync(string path, CancellationToken cancellationToken)
    {
        var gate = s_locks.GetOrAdd(path, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(cancellationToken);
        return new Release(gate);
    }

    private sealed class Release(SemaphoreSlim gate) : IAsyncDisposable
    {
        private int _released;
        public ValueTask DisposeAsync()
        {
            if (Interlocked.Exchange(ref _released, 1) == 0) gate.Release();
            return ValueTask.CompletedTask;
        }
    }
}

/// <summary>Shared and exclusive holds of one process: the holds of stores without a file system.</summary>
internal sealed class InProcessFileHolds
{
    internal static readonly InProcessFileHolds Shared = new();
    // The number of shared holds, or -1 for an exclusive one.
    private readonly Dictionary<string, int> _holds = new(StringComparer.Ordinal);

    internal IAsyncDisposable? TryAcquire(string path, bool exclusive)
    {
        lock (_holds)
        {
            int held = _holds.GetValueOrDefault(path);
            if (held < 0 || exclusive && held > 0) return null;
            _holds[path] = exclusive ? -1 : held + 1;
        }
        return new Release(this, path);
    }

    private sealed class Release(InProcessFileHolds owner, string path) : IAsyncDisposable
    {
        private int _released;
        public ValueTask DisposeAsync()
        {
            if (Interlocked.Exchange(ref _released, 1) != 0) return ValueTask.CompletedTask;
            lock (owner._holds)
            {
                if (owner._holds[path] > 1) owner._holds[path]--;
                else owner._holds.Remove(path);
            }
            return ValueTask.CompletedTask;
        }
    }
}

public sealed class ProjectFileStore : IProjectFileStore
{
    public async Task<byte[]?> ReadAsync(string path)
    {
        try
        {
            // Keep reading the opened file while a writer atomically replaces its directory entry.
            await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read,
                FileShare.Read | FileShare.Delete, 4096, FileOptions.Asynchronous);
            long length = stream.Length;
            if (length > Array.MaxLength) throw new IOException("The file is too large to read.");
            var bytes = new byte[(int)length];
            await stream.ReadExactlyAsync(bytes);
            return bytes;
        }
        catch (FileNotFoundException) { return null; }
        catch (DirectoryNotFoundException) { return null; }
    }

    public Task WriteAtomicAsync(string path, byte[] bytes, CancellationToken cancellationToken = default) => Task.Run(async () =>
    {
        string destination = Path.GetFullPath(path);
        string directory = Path.GetDirectoryName(destination)!;
        string temporary = Path.Combine(directory, "." + Path.GetFileName(destination) + "." + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            await using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                4096, FileOptions.Asynchronous))
            {
                await stream.WriteAsync(bytes, cancellationToken);
                await stream.FlushAsync(cancellationToken);
                stream.Flush(flushToDisk: true);
            }
            cancellationToken.ThrowIfCancellationRequested();
            // Same-directory rename publishes a complete file. Failure preserves the old destination.
            File.Move(temporary, destination, overwrite: true);
        }
        finally
        {
            try { File.Delete(temporary); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }, cancellationToken);

    public Task<bool> TryWriteNewAtomicAsync(string path, byte[] bytes, CancellationToken cancellationToken = default) => Task.Run(async () =>
    {
        string destination = Path.GetFullPath(path);
        string directory = Path.GetDirectoryName(destination)!;
        string temporary = Path.Combine(directory, "." + Path.GetFileName(destination) + "." + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            await using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                4096, FileOptions.Asynchronous))
            {
                await stream.WriteAsync(bytes, cancellationToken);
                await stream.FlushAsync(cancellationToken);
                stream.Flush(flushToDisk: true);
            }
            cancellationToken.ThrowIfCancellationRequested();
            // overwrite: false makes the publication itself the existence check, so a concurrent creator can never be replaced.
            try { File.Move(temporary, destination, overwrite: false); return true; }
            catch (IOException) when (File.Exists(destination)) { return false; }
        }
        finally
        {
            try { File.Delete(temporary); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }, cancellationToken);

    public Task<IReadOnlyList<string>?> ListFilesAsync(string directory) => Task.Run<IReadOnlyList<string>?>(() =>
    {
        string full = Path.GetFullPath(directory.Length == 0 ? "." : directory);
        try { return Directory.EnumerateFiles(full).Select(Path.GetFileName).OfType<string>().ToArray(); }
        catch (DirectoryNotFoundException) { return null; }
    });

    public Task<bool> TryMoveNewAsync(string source, string destination, CancellationToken cancellationToken = default) => Task.Run(() =>
    {
        cancellationToken.ThrowIfCancellationRequested();
        // overwrite: false makes the rename itself the existence check, so an existing destination is never replaced.
        try { File.Move(source, destination, overwrite: false); return true; }
        catch (IOException) when (File.Exists(destination) && File.Exists(source)) { return false; }
    }, cancellationToken);

    public Task CreateDirectoryAsync(string directory) => Task.Run(() => { Directory.CreateDirectory(directory); });

    public Task SyncDirectoryAsync(string directory) => Task.Run(() =>
    {
        if (OperatingSystem.IsWindows()) return;
        int handle = UnixDirectory.Open(Path.GetFullPath(directory.Length == 0 ? "." : directory), 0);
        if (handle < 0) throw new IOException($"The directory '{directory}' could not be opened to synchronize it (errno {System.Runtime.InteropServices.Marshal.GetLastPInvokeError()}).");
        try
        {
            if (UnixDirectory.Sync(handle) != 0)
                throw new IOException($"The directory '{directory}' could not be synchronized (errno {System.Runtime.InteropServices.Marshal.GetLastPInvokeError()}).");
        }
        finally { UnixDirectory.Close(handle); }
    });

    // Windows tells it for drives with a letter only, not for a share by its network name.
    public Task<long?> AvailableSpaceAsync(string directory) => Task.Run<long?>(() =>
    {
        try { return new DriveInfo(Path.GetFullPath(directory.Length == 0 ? "." : directory)).AvailableFreeSpace; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { return null; }
    });

    private static class UnixDirectory
    {
        [System.Runtime.InteropServices.DllImport("libc", EntryPoint = "open", SetLastError = true)]
        internal static extern int Open([System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.LPUTF8Str)] string path, int flags);
        [System.Runtime.InteropServices.DllImport("libc", EntryPoint = "fsync", SetLastError = true)]
        internal static extern int Sync(int handle);
        [System.Runtime.InteropServices.DllImport("libc", EntryPoint = "close", SetLastError = true)]
        internal static extern int Close(int handle);
    }

    public Task DeleteAsync(string path) => Task.Run(() =>
    {
        try { File.Delete(path); }
        catch (DirectoryNotFoundException) { }
    });

    /// <summary>
    /// A hold is an open handle of a hidden file: shared handles exclude an exclusive one and the other way round, on Windows
    /// through the share mode and on Unix through the advisory lock .NET takes for it.
    /// </summary>
    public Task<IAsyncDisposable?> TryHoldAsync(string path, bool exclusive) => Task.Run<IAsyncDisposable?>(() =>
    {
        try
        {
            return exclusive ? new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None)
                : new FileStream(path, FileMode.OpenOrCreate, FileAccess.Read, FileShare.Read);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    });

    /// <summary>How long a writer waits for another SpanDraft process that holds the lock of the same file.</summary>
    internal static readonly TimeSpan LockTimeout = TimeSpan.FromSeconds(10);

    /// <summary>
    /// The lock is an exclusively opened, hidden sibling file (<c>.name.lock</c>). The operating system releases it when
    /// the holding process ends, also after a crash; the file itself stays, because deleting it could let two writers
    /// lock two different files. A lock that stays taken past <see cref="LockTimeout"/> is an access failure.
    /// </summary>
    public Task<IAsyncDisposable> LockExclusiveAsync(string path, CancellationToken cancellationToken = default) =>
        LockExclusiveAsync(path, LockTimeout, cancellationToken);

    internal static async Task<IAsyncDisposable> LockExclusiveAsync(string path, TimeSpan timeout, CancellationToken cancellationToken)
    {
        string destination = Path.GetFullPath(path);
        string directory = Path.GetDirectoryName(destination)!;
        string lockPath = Path.Combine(directory, "." + Path.GetFileName(destination) + ".lock");
        // In-process writers queue here first: the operating system lock alone gives no fair order.
        var local = await InProcessFileLocks.AcquireAsync(lockPath, cancellationToken);
        try
        {
            Directory.CreateDirectory(directory);
            var waited = System.Diagnostics.Stopwatch.StartNew();
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    var stream = new FileStream(lockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
                    return new FileLock(stream, local);
                }
                catch (IOException error) when (error is not (FileNotFoundException or DirectoryNotFoundException or PathTooLongException))
                {
                    if (waited.Elapsed >= timeout)
                        throw new IOException($"'{destination}' is being written by another SpanDraft process.", error);
                    await Task.Delay(50, cancellationToken);
                }
            }
        }
        catch
        {
            await local.DisposeAsync();
            throw;
        }
    }

    private sealed class FileLock(FileStream stream, IAsyncDisposable local) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync()
        {
            await stream.DisposeAsync();
            await local.DisposeAsync();
        }
    }
}
