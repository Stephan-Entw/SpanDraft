using System.Collections.Concurrent;

namespace SpanDraft.Desktop.Persistence;

/// <summary>
/// Findings in a readable library file that must be reviewed by the user before the library can be changed again. The
/// file stays untouched until the user confirms a repair; each library defines its own findings.
/// </summary>
public interface ILibraryReview;

/// <summary>A library read from a file, with the findings that block changes until they were reviewed.</summary>
public sealed record LibraryRead<TLibrary>(TLibrary Library, ILibraryReview? Review = null) where TLibrary : class;

/// <summary>The format-specific half of a user library file; <see cref="LibraryFile"/> is the technical half.</summary>
internal interface ILibraryStore<TLibrary> where TLibrary : class
{
    LibraryFile File { get; }
    /// <summary>Reads a complete file; an unusable one throws <see cref="LibraryFormatException"/> with its classification.</summary>
    LibraryRead<TLibrary> Read(byte[] bytes);
    /// <summary>The bytes that replace <paramref name="previous"/> (null: no file); checks rules that depend on the previous content.</summary>
    byte[] Serialize(TLibrary library, byte[]? previous);
}

/// <summary>The library file no longer holds what its writer read: someone else changed, replaced or deleted it.</summary>
public sealed class LibraryFileChangedException(string path)
    : Exception($"The file '{path}' was changed outside this library since it was read.")
{
    /// <summary>The file that changed: the library file or the source of a restore.</summary>
    public string Path { get; } = path;
}

/// <summary>
/// The library file or its versions are not in a state that allows the write, checked again under the writer lock: for
/// example a newer or foreign file, which no write ever replaces. Nothing was written.
/// </summary>
public sealed class LibraryWriteRefusedException(string reason) : Exception(reason);

/// <summary>A version could not be kept, so the library file was not replaced: no state is saved without its version.</summary>
public sealed class LibraryVersionException(string message, Exception? inner = null) : IOException(message, inner);

/// <summary>What a write does, which decides the reason of its version and which current file it may replace.</summary>
public enum LibraryWriteKind
{
    /// <summary>A change of a readable library (or the first save of a missing file).</summary>
    Save,
    /// <summary>The reviewed repair of a readable library with findings.</summary>
    Repair,
    /// <summary>An earlier version or another file replaces a readable, damaged or missing library file.</summary>
    Restore,
    /// <summary>An empty library replaces a damaged file that has no intact version to restore.</summary>
    StartEmpty
}

/// <summary>
/// One write of a library file: the bytes the file must still hold (<see cref="Expected"/>, null: no file) and the bytes
/// that replace them. <see cref="SourcePath"/> names a file that must still hold <see cref="Bytes"/> under the lock, such
/// as the version or the file that is restored.
/// </summary>
public sealed record LibraryWrite(LibraryWriteKind Kind, byte[]? Expected, byte[] Bytes, string? SourcePath = null);

/// <summary>The version of the written state; it is confirmed when its rename after the replacement succeeded.</summary>
public sealed record LibraryWriteOutcome(string? Version, bool VersionConfirmed);

/// <summary>
/// The technical lifecycle of one user library file, shared by the material and the section library: reading the exact
/// bytes, versioning every state, replacing the file only while it still holds what the writer expects, restoring and
/// cleaning up versions. It knows neither formats nor library models: the store checks content for it.
/// </summary>
/// <remarks>
/// A write runs completely under the writer lock of the file, which every SpanDraft process honors:
/// <list type="number">
/// <item>Check the file against the expectation, and its kind against the write (a newer or foreign file is never replaced).</item>
/// <item>Complete an interrupted write: the newest version, if it is pending and holds the file, is confirmed.</item>
/// <item>Keep the current file as a version unless the newest version holds it already (a damaged file as a damaged original).</item>
/// <item>Keep the new content as a pending version unless the newest version holds it already (a restore always gets one).</item>
/// <item>Replace the file atomically. This is the moment the state changes; a failure before it changes nothing.</item>
/// <item>Synchronize the folder, confirm the pending version, clean up. A failure here never undoes the replacement.</item>
/// </list>
/// </remarks>
public sealed class LibraryFile
{
    private readonly IProjectFileStore _files;
    private readonly Action? _ensureDirectory;
    private readonly Func<DateTime> _clock;
    private readonly Func<byte[], LibraryContentCheck> _check;
    private readonly TimeZoneInfo _zone;
    private readonly LibraryVersionNames _names;
    // The check is a pure function of the bytes, so equal content needs it once in the lifetime of this object. The key is the
    // complete SHA-256 of bytes that were just read: a changed file has another key and is checked again.
    private readonly ConcurrentDictionary<string, LibraryContentCheck> _checked = new(StringComparer.Ordinal);

    /// <param name="clock">The current time; a time of kind <see cref="DateTimeKind.Local"/> is converted, any other is UTC.</param>
    /// <param name="check">The complete check of content by the library format.</param>
    /// <param name="zone">The time zone of the calendar days the cleanup keeps.</param>
    public LibraryFile(IProjectFileStore files, string path, Action? ensureDirectory = null, Func<DateTime>? clock = null,
        Func<byte[], LibraryContentCheck>? check = null, TimeZoneInfo? zone = null)
    {
        ArgumentNullException.ThrowIfNull(files);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        _files = files;
        Path = path;
        _ensureDirectory = ensureDirectory;
        _clock = clock ?? (() => DateTime.UtcNow);
        _check = check ?? (_ => new(LibraryContentKind.Intact, 0));
        _zone = zone ?? TimeZoneInfo.Local;
        _names = new(path);
    }

    public string Path { get; }
    public string Directory => System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(Path))!;
    /// <summary>The folder of the versions of this file.</summary>
    public string VersionsDirectory => _names.Directory;

    /// <summary>The exact bytes, or null when the file does not exist.</summary>
    public Task<byte[]?> ReadAsync() => _files.ReadAsync(Path);

    /// <summary>Reads any other file, such as a file the user chose to restore.</summary>
    public Task<byte[]?> ReadOtherAsync(string path) => _files.ReadAsync(path);

    public static bool SameContent(byte[]? a, byte[]? b) =>
        a is null ? b is null : b is not null && a.AsSpan().SequenceEqual(b);

    private DateTime NowUtc()
    {
        var now = _clock();
        return now.Kind == DateTimeKind.Local ? now.ToUniversalTime() : DateTime.SpecifyKind(now, DateTimeKind.Utc);
    }

    /// <summary>
    /// Lists and completely checks every version, newest first; never writes. <paramref name="current"/> is the content of
    /// the library file, which confirms the newest pending version when it holds the same.
    /// </summary>
    public Task<LibraryVersionInventory> ListVersionsAsync(byte[]? current) => ListVersionsAsync(current, keepContent: true);

    /// <param name="keepContent">False: only the results are needed, so that not all versions are in memory at once.</param>
    private async Task<LibraryVersionInventory> ListVersionsAsync(byte[]? current, bool keepContent)
    {
        IReadOnlyList<string>? names;
        try { names = await _files.ListFilesAsync(_names.Directory); }
        catch (Exception e) when (IsIo(e)) { return new([], e); }
        if (names is null) return LibraryVersionInventory.None;
        var parsed = Parse(names);
        long newest = parsed.Count == 0 ? 0 : parsed.Max(p => p.Sequence);
        var versions = new List<LibraryVersion>(parsed.Count);
        foreach (var entry in parsed.OrderByDescending(p => p.Sequence))
        {
            string path = _names.PathOf(entry.Name);
            byte[]? bytes;
            try { bytes = await _files.ReadAsync(path); }
            catch (Exception e) when (IsIo(e))
            {
                versions.Add(new(path, entry.Sequence, entry.SavedUtc, entry.Reason, entry.IsPending, LibraryVersionStatus.Inaccessible, 0)
                    { Checksum = entry.Checksum, Error = e, IsConfirmed = !entry.IsPending });
                continue;
            }
            // A version removed by another instance since the listing is simply gone.
            if (bytes is null) continue;
            var (status, entries) = Classify(bytes, entry.Checksum);
            bool confirmed = !entry.IsPending || (entry.Sequence == newest && SameContent(bytes, current));
            versions.Add(new(path, entry.Sequence, entry.SavedUtc, entry.Reason, entry.IsPending, status, entries)
                { Checksum = entry.Checksum, Content = keepContent ? bytes : null, IsConfirmed = confirmed });
        }
        return new(versions);
    }

    private (LibraryVersionStatus Status, int Entries) Classify(byte[] bytes, string checksum)
    {
        string hash = LibraryVersionNames.Hash(bytes);
        if (LibraryVersionNames.ChecksumOf(hash) != checksum) return (LibraryVersionStatus.Altered, 0);
        var check = Check(bytes, hash);
        return (check.Kind switch
        {
            LibraryContentKind.Intact => LibraryVersionStatus.Intact,
            LibraryContentKind.NeedsReview => LibraryVersionStatus.NeedsReview,
            LibraryContentKind.ForeignFormat => LibraryVersionStatus.ForeignFormat,
            LibraryContentKind.NewerVersion => LibraryVersionStatus.NewerVersion,
            _ => LibraryVersionStatus.Damaged
        }, check.IsReadable ? check.Entries : 0);
    }

    /// <summary>The complete check of content; the result for the same bytes is reused.</summary>
    internal LibraryContentCheck Check(byte[] bytes) => Check(bytes, LibraryVersionNames.Hash(bytes));

    private LibraryContentCheck Check(byte[] bytes, string hash)
    {
        if (_checked.TryGetValue(hash, out var known)) return known;
        try { return _checked[hash] = _check(bytes); }
        catch (Exception e) when (e is not OutOfMemoryException) { return new(LibraryContentKind.Damaged, 0); }
    }

    private List<LibraryVersionNames.Parsed> Parse(IEnumerable<string> names)
    {
        var parsed = new List<LibraryVersionNames.Parsed>();
        foreach (string name in names)
            if (_names.TryParse(name, out var entry)) parsed.Add(entry);
        return parsed;
    }

    /// <summary>
    /// Versions and writes <paramref name="write"/> as described in the remarks of this class. Returns after the file was
    /// replaced; afterwards only the confirmation and the cleanup can fail, and they never undo the replacement.
    /// </summary>
    /// <exception cref="LibraryFileChangedException">The file, or the source of a restore, does not hold what was expected.</exception>
    /// <exception cref="LibraryWriteRefusedException">The file or its versions do not allow this write.</exception>
    /// <exception cref="LibraryVersionException">A version could not be kept; the file was not replaced.</exception>
    public async Task<LibraryWriteOutcome> WriteAsync(LibraryWrite write, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(write);
        cancellationToken.ThrowIfCancellationRequested();
        await using (await _files.LockExclusiveAsync(Path, cancellationToken))
        {
            // 1. The file and the source must hold what the writer saw; a newer or foreign file is never replaced.
            var current = await _files.ReadAsync(Path);
            if (!SameContent(current, write.Expected)) throw new LibraryFileChangedException(Path);
            LibraryContentKind? currentKind = current is null ? null : Check(current).Kind;
            Allow(write.Kind, currentKind);
            if (write.SourcePath is { } source && !SameContent(await _files.ReadAsync(source), write.Bytes))
                throw new LibraryFileChangedException(source);
            if (!Check(write.Bytes).IsReadable) throw new ArgumentException("The new content is no readable library.", nameof(write));

            // 2. The versions as they are now; an interrupted write is completed first.
            var folder = await ScanAsync();
            bool completed = await CompleteInterruptedAsync(folder, current);
            if (write.Kind == LibraryWriteKind.StartEmpty)
            {
                var inventory = await ListVersionsAsync(current);
                if (!inventory.IsComplete) throw new LibraryWriteRefusedException("Not every version could be checked.");
                if (inventory.HasIntact) throw new LibraryWriteRefusedException("An intact version can be restored.");
            }
            long next = folder.Sequence + 1;
            string? newestPath = folder.Newest is { } last ? _names.PathOf(last.Name) : null;
            bool newestPending = folder.Newest is { IsPending: true } && !completed;
            if (completed) newestPath = _names.Confirmed(newestPath!);
            byte[]? newest = newestPath is null ? null : await ReadVersionAsync(newestPath);

            // 3. The current file is kept unless the newest version holds it already.
            cancellationToken.ThrowIfCancellationRequested();
            if (current is not null && !SameContent(newest, current))
            {
                var reason = currentKind == LibraryContentKind.Damaged ? LibraryVersionReason.Damaged : LibraryVersionReason.Existing;
                newestPath = await KeepVersionAsync(next++, reason, current, pending: false);
                newestPending = false;
                newest = current;
            }

            // 4. The new content is kept before it is published; only a repeated identical save needs none.
            string? pending = null;
            string? toConfirm;
            if (write.Kind != LibraryWriteKind.Restore && SameContent(newest, write.Bytes))
                toConfirm = newestPending ? newestPath : null;
            else
                toConfirm = pending = await KeepVersionAsync(next, ReasonOf(write.Kind), write.Bytes, pending: true);

            // 5. The replacement is the moment the state changes.
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                _ensureDirectory?.Invoke();
                await _files.WriteAtomicAsync(Path, write.Bytes, cancellationToken);
            }
            catch (Exception e) when (IsIo(e) || e is OperationCanceledException)
            {
                if (pending is not null) await DiscardUnpublishedAsync(pending, write.Expected);
                throw;
            }

            // 6. Nothing below may undo the replacement or remove its version.
            await TryAsync(() => _files.SyncDirectoryAsync(System.IO.Path.GetDirectoryName(Path) ?? ""));
            bool confirmed = toConfirm is null || await TryConfirmAsync(toConfirm);
            await TryAsync(() => CleanUpAsync(write.Bytes, folder.Temporary));
            return new(toConfirm is null ? newestPath : confirmed ? _names.Confirmed(toConfirm) : toConfirm, confirmed);
        }
    }

    private static void Allow(LibraryWriteKind kind, LibraryContentKind? current)
    {
        if (current is LibraryContentKind.NewerVersion or LibraryContentKind.ForeignFormat)
            throw new LibraryWriteRefusedException("A newer or foreign file is never replaced.");
        bool allowed = kind switch
        {
            LibraryWriteKind.Save or LibraryWriteKind.Repair => current is null or LibraryContentKind.Intact or LibraryContentKind.NeedsReview,
            LibraryWriteKind.Restore => true,
            LibraryWriteKind.StartEmpty => current == LibraryContentKind.Damaged,
            _ => false
        };
        if (!allowed) throw new LibraryWriteRefusedException($"A {kind} cannot replace this file.");
    }

    private static LibraryVersionReason ReasonOf(LibraryWriteKind kind) => kind switch
    {
        LibraryWriteKind.Repair => LibraryVersionReason.Repaired,
        LibraryWriteKind.Restore => LibraryVersionReason.Restored,
        LibraryWriteKind.StartEmpty => LibraryVersionReason.Empty,
        _ => LibraryVersionReason.Saved
    };

    private sealed record Folder(long Sequence, LibraryVersionNames.Parsed? Newest, IReadOnlyList<string> Temporary);

    /// <summary>The names in the folder of the versions; a folder that cannot be listed allows no version and so no write.</summary>
    private async Task<Folder> ScanAsync()
    {
        IReadOnlyList<string>? names;
        try { names = await _files.ListFilesAsync(_names.Directory); }
        catch (Exception e) when (IsIo(e)) { throw new LibraryVersionException("The versions of the library cannot be listed.", e); }
        names ??= [];
        var parsed = Parse(names);
        var newest = parsed.Count == 0 ? (LibraryVersionNames.Parsed?)null : parsed.MaxBy(p => p.Sequence);
        // Temporary files of a write that was interrupted; under the lock no other writer can own one.
        var temporary = names.Where(IsTemporaryVersion).ToArray();
        return new(newest?.Sequence ?? 0, newest, temporary);
    }

    private bool IsTemporaryVersion(string name)
    {
        // ProjectFileStore creates .<destination>.<lowercase N-format UUID v4>.tmp.
        int separator = name.Length - (1 + 32 + ".tmp".Length);
        if (separator <= 1 || name[0] != '.' || name[separator] != '.' || !name.EndsWith(".tmp", StringComparison.Ordinal))
            return false;
        string id = name.Substring(separator + 1, 32);
        if (!Guid.TryParseExact(id, "N", out var guid) || guid.Version != 4 || guid.Variant is < 8 or > 11
            || guid.ToString("N") != id) return false;

        string destination = name[1..separator];
        return _names.TryParse(destination, out var version) && version.Sequence > 0
            && destination == _names.Name(version.Sequence, version.SavedUtc, version.Checksum, version.Reason, version.IsPending);
    }

    private async Task<byte[]?> ReadVersionAsync(string path)
    {
        try { return await _files.ReadAsync(path); }
        catch (Exception e) when (IsIo(e)) { throw new LibraryVersionException("The newest version cannot be read.", e); }
    }

    /// <summary>
    /// Confirms the newest version when it is pending and holds the file: its write was interrupted after the replacement.
    /// Any other pending version stays as an unconfirmed save; it is never removed because it differs from the file.
    /// </summary>
    private async Task<bool> CompleteInterruptedAsync(Folder folder, byte[]? current)
    {
        if (folder.Newest is not { IsPending: true } pending || current is null) return false;
        string path = _names.PathOf(pending.Name);
        byte[]? bytes;
        try { bytes = await _files.ReadAsync(path); }
        catch (Exception e) when (IsIo(e)) { return false; }
        return SameContent(bytes, current) && await TryConfirmAsync(path);
    }

    /// <summary>
    /// Writes a new version under a name no file has, reads it back and compares it. A failure removes only the file this
    /// call created and throws, so nothing is replaced without a complete version.
    /// </summary>
    private async Task<string> KeepVersionAsync(long sequence, LibraryVersionReason reason, byte[] content, bool pending)
    {
        string path = _names.PathOf(_names.Name(sequence, NowUtc(), LibraryVersionNames.Checksum(content), reason, pending));
        bool created = false;
        try
        {
            await _files.CreateDirectoryAsync(_names.Directory);
            created = await _files.TryWriteNewAtomicAsync(path, content);
            if (!created) throw new LibraryVersionException($"The version '{path}' exists already.");
            if (SameContent(await _files.ReadAsync(path), content)) return path;
            throw new LibraryVersionException($"The version '{path}' does not hold the content it was written with.");
        }
        catch (Exception e) when (IsIo(e))
        {
            // Only the file this call created is removed; a name that was taken is never touched.
            if (created) await TryAsync(() => _files.DeleteAsync(path));
            throw e as LibraryVersionException ?? new LibraryVersionException("A version of the library could not be kept.", e);
        }
    }

    /// <summary>
    /// Removes the pending version of a replacement that failed, but only when the file still holds its previous content:
    /// then the pending state was never published. Otherwise it stays as an unconfirmed save.
    /// </summary>
    private async Task DiscardUnpublishedAsync(string pending, byte[]? expected)
    {
        try
        {
            if (SameContent(await _files.ReadAsync(Path), expected)) await _files.DeleteAsync(pending);
        }
        catch (Exception e) when (IsIo(e)) { }
    }

    private async Task<bool> TryConfirmAsync(string pending)
    {
        try { return await _files.TryMoveNewAsync(pending, _names.Confirmed(pending)); }
        catch (Exception e) when (IsIo(e)) { return false; }
    }

    /// <summary>Removes what the retention does not keep, only after every version could be read and checked.</summary>
    private async Task CleanUpAsync(byte[] current, IReadOnlyList<string> temporaryFiles)
    {
        var inventory = await ListVersionsAsync(current, keepContent: false);
        if (!inventory.IsComplete) return;
        foreach (string temporary in temporaryFiles)
            await TryAsync(() => _files.DeleteAsync(_names.PathOf(temporary)));
        foreach (var version in LibraryVersionRetention.ToRemove(inventory, NowUtc(), _zone))
            await TryAsync(() => _files.DeleteAsync(version.Path));
    }

    private static async Task TryAsync(Func<Task> action)
    {
        try { await action(); }
        catch (Exception e) when (IsIo(e)) { }
    }

    private static bool IsIo(Exception e) =>
        e is IOException or UnauthorizedAccessException or System.Security.SecurityException or NotSupportedException;
}
