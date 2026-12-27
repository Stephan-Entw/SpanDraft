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

/// <summary>How a run of the cleanup ended.</summary>
public enum LibraryMaintenanceOutcome
{
    /// <summary>The names of the versions show that nothing can be removed; no content was read.</summary>
    NothingToDo,
    Done,
    /// <summary>A condition for removing versions does not hold, such as a damaged library or an unreadable version.</summary>
    Blocked,
    /// <summary>A save, another process or a running restore came first; a later run can succeed.</summary>
    Interrupted
}

/// <summary>
/// The technical lifecycle of one user library file, shared by the material and the section library: reading the exact
/// bytes, versioning every state, replacing the file only while it still holds what the writer expects, restoring and
/// cleaning up versions. It knows neither formats nor library models: the store checks content for it.
/// </summary>
/// <remarks>
/// The new content is checked and compressed first. The write then runs completely under the writer lock of the file, which
/// every SpanDraft process honors, and never reads older versions than the newest:
/// <list type="number">
/// <item>Check the file against the expectation, and its kind against the write (a newer or foreign file is never replaced).</item>
/// <item>Complete an interrupted write: the newest version, if it is pending and holds the file, is confirmed.</item>
/// <item>Keep the current file as a version unless the newest version holds it already (a damaged file as a damaged original).</item>
/// <item>Keep the new content as a pending version unless the newest version holds it already (a restore always gets one).</item>
/// <item>Replace the file atomically. This is the moment the state changes; a failure before it changes nothing.</item>
/// <item>Synchronize the folder and confirm the pending version. A failure here never undoes the replacement.</item>
/// </list>
/// Old versions are removed separately and later (<see cref="MaintainAsync"/>).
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
    private CancellationTokenSource? _maintenance;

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

    /// <summary>Watches over the folder of the libraries, if the user can choose it; null for a fixed place.</summary>
    internal LibraryFolder.FolderGuard? Guard { get; set; }

    /// <summary>The exact bytes, or null when the file does not exist in its reachable folder.</summary>
    /// <exception cref="LibraryFolderUnavailableException">The folder is not there, which is no missing file.</exception>
    public async Task<byte[]?> ReadAsync()
    {
        if (Guard is not null) await Guard.EnsureAvailableAsync();
        return await _files.ReadAsync(Path);
    }

    /// <summary>
    /// The library content of any other file, such as a version or a file the user chose to restore; a compressed version is
    /// unpacked. Null when it does not exist.
    /// </summary>
    /// <exception cref="LibraryFormatException">A compressed file is broken or incomplete.</exception>
    public async Task<byte[]?> ReadOtherAsync(string path) => await _files.ReadAsync(path) is not { } stored ? null
        : LibraryVersionPacking.Unpack(path, stored) ?? throw new LibraryFormatException("The compressed file is broken or incomplete.");

    /// <summary>
    /// Writes a file that is no part of any library, such as an export; atomically and complete. The one place that decides
    /// it, so that no library can replace the other one, a version or a note about the folder either.
    /// </summary>
    /// <exception cref="ArgumentException">SpanDraft manages the file itself; nothing was written.</exception>
    internal async Task WriteOtherAsync(string path, byte[] bytes)
    {
        if (await (Guard?.IsManagedAsync(path) ?? ManagedLibraryFiles.ContainAsync(_files, path, [Directory], null)))
            throw new ArgumentException("A file that SpanDraft manages itself is never replaced.", nameof(path));
        await _files.WriteAtomicAsync(path, bytes);
    }

    /// <summary>
    /// Keeps the cleanup of every process away from the versions until the result is disposed, for example while the user
    /// chooses and confirms a restore. The operating system releases it when the process ends. Null when the folder does not
    /// allow it; a restore still compares its source with what was checked.
    /// </summary>
    public async Task<IAsyncDisposable?> HoldVersionsAsync()
    {
        // The hold is a file, and nothing is created in a folder that is not the chosen one.
        if (Guard is not null && !await Guard.IsValidAsync()) return null;
        // The cleanup holds it only while it compares and deletes, so it is free again soon.
        for (int attempt = 0; attempt < 40; attempt++)
        {
            if (await _files.TryHoldAsync(HoldPath, exclusive: false) is { } hold) return hold;
            await Task.Delay(50);
        }
        return null;
    }

    private string HoldPath => System.IO.Path.Combine(System.IO.Path.GetDirectoryName(Path) ?? "", "." + System.IO.Path.GetFileName(Path) + ".restore");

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
    public async Task<LibraryVersionInventory> ListVersionsAsync(byte[]? current)
    {
        var listed = await ListNamesAsync();
        var versions = new List<LibraryVersion>(listed.Versions.Count);
        foreach (var version in listed.Versions)
            if (await CheckVersionAsync(version, current) is { } found) versions.Add(found);
        return listed with { Versions = versions };
    }

    /// <summary>
    /// The version a damaged or missing library offers: the newest confirmed intact one, else the newest unconfirmed intact
    /// save. Reads from the newest on and stops at the first confirmed intact version, so older ones stay
    /// <see cref="LibraryVersionStatus.Unchecked"/>; without one, every version was checked.
    /// </summary>
    public async Task<LibraryVersionInventory> FindOfferAsync(byte[]? current)
    {
        var listed = await ListNamesAsync();
        var versions = listed.Versions.ToList();
        for (int confirmed = 0; confirmed < 2; confirmed++)
            for (int i = 0; i < versions.Count; i++)
            {
                // First the final versions; pending ones count only when none of those is intact.
                if (versions[i].IsPending != (confirmed == 1)) continue;
                if (await CheckVersionAsync(versions[i], current) is not { } found) { versions.RemoveAt(i--); continue; }
                versions[i] = found;
                if (found is { IsConfirmed: true, IsIntact: true }) return listed with { Versions = versions };
            }
        return listed with { Versions = versions };
    }

    /// <summary>The versions by their names, newest first, without reading any of them.</summary>
    public async Task<LibraryVersionInventory> ListNamesAsync()
    {
        IReadOnlyList<string>? names;
        try { names = await _files.ListFilesAsync(_names.Directory); }
        catch (Exception e) when (IsIo(e)) { return new([], e); }
        if (names is null) return LibraryVersionInventory.None;
        var parsed = Parse(names).OrderByDescending(p => p.Sequence).ToArray();
        return new(parsed.Select((entry, i) => new LibraryVersion(_names.PathOf(entry.Name), entry.Sequence, entry.SavedUtc, entry.Reason,
            entry.IsPending, LibraryVersionStatus.Unchecked, 0) { Checksum = entry.Checksum, IsConfirmed = !entry.IsPending, IsNewest = i == 0 }).ToArray());
    }

    /// <summary>Reads and completely checks one version; null when it no longer exists. Never writes.</summary>
    public async Task<LibraryVersion?> CheckVersionAsync(LibraryVersion version, byte[]? current)
    {
        ArgumentNullException.ThrowIfNull(version);
        byte[]? stored;
        try { stored = await _files.ReadAsync(version.Path); }
        catch (Exception e) when (IsIo(e)) { return version with { Status = LibraryVersionStatus.Inaccessible, Error = e }; }
        // A version removed by another instance since the listing is simply gone.
        return stored is null ? null : Classify(version, stored, current);
    }

    private LibraryVersion Classify(LibraryVersion version, byte[] stored, byte[]? current)
    {
        if (LibraryVersionPacking.Unpack(version.Path, stored) is not { } bytes) return version with { Status = LibraryVersionStatus.Altered };
        string hash = LibraryVersionNames.Hash(bytes);
        bool same = SameContent(bytes, current);
        version = version with { IsCurrent = same, IsConfirmed = !version.IsPending || (version.IsNewest && same) };
        if (LibraryVersionNames.ChecksumOf(hash) != version.Checksum) return version with { Status = LibraryVersionStatus.Altered };
        var check = Check(bytes, hash);
        return version with
        {
            Status = check.Kind switch
            {
                LibraryContentKind.Intact => LibraryVersionStatus.Intact,
                LibraryContentKind.NeedsReview => LibraryVersionStatus.NeedsReview,
                LibraryContentKind.ForeignFormat => LibraryVersionStatus.ForeignFormat,
                LibraryContentKind.NewerVersion => LibraryVersionStatus.NewerVersion,
                _ => LibraryVersionStatus.Damaged
            },
            Entries = check.IsReadable ? check.Entries : 0
        };
    }

    /// <summary>Takes over the result of a complete check that was just made of the same bytes, so that it is not repeated.</summary>
    internal void Remember(byte[] bytes, LibraryContentCheck check) => _checked[LibraryVersionNames.Hash(bytes)] = check;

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
    /// replaced; afterwards only the confirmation can fail, and it never undoes the replacement.
    /// </summary>
    /// <exception cref="LibraryFileChangedException">The file, or the source of a restore, does not hold what was expected.</exception>
    /// <exception cref="LibraryWriteRefusedException">The file or its versions do not allow this write.</exception>
    /// <exception cref="LibraryVersionException">A version could not be kept; the file was not replaced.</exception>
    public async Task<LibraryWriteOutcome> WriteAsync(LibraryWrite write, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(write);
        cancellationToken.ThrowIfCancellationRequested();
        // A save never waits for the cleanup of this process: it stops at its next step.
        if (Volatile.Read(ref _maintenance) is { } maintenance) try { maintenance.Cancel(); } catch (ObjectDisposedException) { }
        // Everything that takes time and depends on the new content alone happens before the lock.
        var packing = write.Bytes.Length < 256 * 1024 ? null : Task.Run(() => Packed(write.Bytes), CancellationToken.None);
        if (!Check(write.Bytes).IsReadable) throw new ArgumentException("The new content is no readable library.", nameof(write));
        var content = packing is null ? Packed(write.Bytes) : await packing;
        // The lock would create a missing folder, for example the mount point of a drive that is not connected.
        if (Guard is not null) await Guard.EnsureAvailableAsync();
        await using (await _files.LockExclusiveAsync(Path, cancellationToken))
        {
            if (Guard is not null)
            {
                // The wait for the lock may have taken long enough for the folder to become another one.
                await Guard.EnsureAvailableAsync();
                if (!await Guard.IsInUseAsync()) throw new LibraryFileChangedException(Path);
            }
            // 1. The file and the source must hold what the writer saw; a newer or foreign file is never replaced.
            var current = await _files.ReadAsync(Path);
            if (!SameContent(current, write.Expected)) throw new LibraryFileChangedException(Path);
            LibraryContentKind? currentKind = current is null ? null : Check(current).Kind;
            Allow(write.Kind, currentKind);
            if (write.SourcePath is { } source && !await HoldsAsync(source, write.Bytes)) throw new LibraryFileChangedException(source);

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
            string? newestSum = folder.Newest?.Checksum;
            bool newestPending = folder.Newest is { IsPending: true } && !completed;
            if (completed) newestPath = _names.Confirmed(newestPath!);
            // The checksum in the name tells already that a version is another state; an equal one is compared completely.
            async Task<bool> NewestHolds(byte[] bytes, string sum) =>
                newestPath is not null && newestSum == sum && SameContent(await ReadVersionAsync(newestPath), bytes);

            // 3. The current file is kept unless the newest version holds it already.
            cancellationToken.ThrowIfCancellationRequested();
            if (current is not null && !await NewestHolds(current, LibraryVersionNames.Checksum(current)))
            {
                var reason = currentKind == LibraryContentKind.Damaged ? LibraryVersionReason.Damaged : LibraryVersionReason.Existing;
                var kept = Packed(current);
                newestPath = await KeepVersionAsync(next++, reason, kept, pending: false);
                newestSum = kept.Checksum;
                newestPending = false;
            }

            // 4. The new content is kept before it is published; only a repeated identical save needs none.
            string? pending = null;
            string? toConfirm;
            if (write.Kind != LibraryWriteKind.Restore && await NewestHolds(write.Bytes, content.Checksum))
                toConfirm = newestPending ? newestPath : null;
            else
                toConfirm = pending = await KeepVersionAsync(next, ReasonOf(write.Kind), content, pending: true);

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

    private async Task<bool> HoldsAsync(string source, byte[] bytes)
    {
        try { return SameContent(await ReadOtherAsync(source), bytes); }
        catch (LibraryFormatException) { return false; }
    }

    private sealed record PackedContent(byte[] Stored, string Checksum);

    /// <summary>The compressed form of content, unpacked again and compared, so that a version is known to give back every byte.</summary>
    private static PackedContent Packed(byte[] content)
    {
        byte[] stored = LibraryVersionPacking.Pack(content);
        if (!SameContent(LibraryVersionPacking.Unpack(LibraryVersionPacking.Suffix, stored), content))
            throw new LibraryVersionException("A version of the library could not be compressed.");
        return new(stored, LibraryVersionNames.Checksum(content));
    }

    private sealed record Folder(long Sequence, LibraryVersionNames.Parsed? Newest);

    /// <summary>The names in the folder of the versions; a folder that cannot be listed allows no version and so no write.</summary>
    private async Task<Folder> ScanAsync()
    {
        IReadOnlyList<string>? names;
        try { names = await _files.ListFilesAsync(_names.Directory); }
        catch (Exception e) when (IsIo(e)) { throw new LibraryVersionException("The versions of the library cannot be listed.", e); }
        names ??= [];
        var parsed = Parse(names);
        var newest = parsed.Count == 0 ? (LibraryVersionNames.Parsed?)null : parsed.MaxBy(p => p.Sequence);
        return new(newest?.Sequence ?? 0, newest);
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
            && destination == _names.Name(version.Sequence, version.SavedUtc, version.Checksum, version.Reason, version.IsPending, version.IsPacked);
    }

    /// <summary>The content of a version; null when it does not exist or its compressed file is broken.</summary>
    private async Task<byte[]?> ReadVersionAsync(string path)
    {
        try { return await _files.ReadAsync(path) is { } stored ? LibraryVersionPacking.Unpack(path, stored) : null; }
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
        try { bytes = await ReadVersionAsync(path); }
        catch (LibraryVersionException) { return false; }
        return SameContent(bytes, current) && await TryConfirmAsync(path);
    }

    /// <summary>
    /// Writes a new version under a name no file has, reads it back and compares it. A failure removes only the file this
    /// call created and throws, so nothing is replaced without a complete version.
    /// </summary>
    private async Task<string> KeepVersionAsync(long sequence, LibraryVersionReason reason, PackedContent content, bool pending)
    {
        string path = _names.PathOf(_names.Name(sequence, NowUtc(), content.Checksum, reason, pending));
        bool created = false;
        try
        {
            await _files.CreateDirectoryAsync(_names.Directory);
            created = await _files.TryWriteNewAtomicAsync(path, content.Stored);
            if (!created) throw new LibraryVersionException($"The version '{path}' exists already.");
            if (SameContent(await _files.ReadAsync(path), content.Stored)) return path;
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

    /// <summary>
    /// Removes the versions the retention does not keep and the remains of interrupted version writes. The names decide first
    /// whether anything can be removed at all. The complete check of every version runs without the writer lock; the lock is
    /// taken only to compare the library file and every version byte for byte with what was checked, and to delete. A save, a
    /// change by someone else or a running restore ends the run without removing anything more. So does a folder that is not
    /// the chosen one any more: that is checked first, before the lock creates a file there, and right before every removal.
    /// </summary>
    public async Task<LibraryMaintenanceOutcome> MaintainAsync(CancellationToken cancellationToken = default)
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        if (Interlocked.CompareExchange(ref _maintenance, stop, null) is not null) return LibraryMaintenanceOutcome.Interrupted;
        try { return await MaintainCoreAsync(stop.Token); }
        catch (OperationCanceledException) { return LibraryMaintenanceOutcome.Interrupted; }
        catch (Exception e) when (IsIo(e)) { return LibraryMaintenanceOutcome.Blocked; }
        finally { Volatile.Write(ref _maintenance, null); }
    }

    private async Task<LibraryMaintenanceOutcome> MaintainCoreAsync(CancellationToken stop)
    {
        async Task<bool> IsFolderValidAsync() => Guard is null || await Guard.IsValidAsync();
        if (!await IsFolderValidAsync()) return LibraryMaintenanceOutcome.Blocked;
        if (await _files.ListFilesAsync(_names.Directory) is not { } names) return LibraryMaintenanceOutcome.NothingToDo;
        var parsed = Parse(names);
        var temporary = names.Where(IsTemporaryVersion).ToArray();
        // The days count from the last saved state, so a program start alone never ages a version out.
        var now = NowUtc();
        var saved = parsed.Where(p => !p.IsPending).Select(p => p.SavedUtc).DefaultIfEmpty(now).Max();
        if (saved < now) now = saved;
        if (temporary.Length == 0 && !LibraryVersionRetention.MayRemove(parsed, now, _zone)) return LibraryMaintenanceOutcome.NothingToDo;

        // Only an intact library file without open findings allows a removal.
        if (await _files.ReadAsync(Path) is not { } library || Check(library).Kind != LibraryContentKind.Intact) return LibraryMaintenanceOutcome.Blocked;
        var listed = await ListNamesAsync();
        var stored = new Dictionary<string, string>(StringComparer.Ordinal);
        var versions = new List<LibraryVersion>();
        foreach (var version in listed.Versions)
        {
            stop.ThrowIfCancellationRequested();
            if (await _files.ReadAsync(version.Path) is not { } bytes) return LibraryMaintenanceOutcome.Interrupted;
            stored[version.Path] = LibraryVersionNames.Hash(bytes);
            versions.Add(Classify(version, bytes, library));
        }
        var inventory = listed with { Versions = versions };
        if (!inventory.IsComplete) return LibraryMaintenanceOutcome.Blocked;
        var remove = LibraryVersionRetention.ToRemove(inventory, now, _zone);
        if (remove.Count == 0 && temporary.Length == 0) return LibraryMaintenanceOutcome.NothingToDo;

        if (!await IsFolderValidAsync()) return LibraryMaintenanceOutcome.Blocked;
        await using (await _files.LockExclusiveAsync(Path, stop))
        {
            if (!await IsFolderValidAsync()) return LibraryMaintenanceOutcome.Blocked;
            await using var alone = await _files.TryHoldAsync(HoldPath, exclusive: true);
            if (alone is null) return LibraryMaintenanceOutcome.Interrupted;
            var again = await ListNamesAsync();
            if (again.FolderError is not null || !again.Versions.Select(v => v.Path).SequenceEqual(listed.Versions.Select(v => v.Path), StringComparer.Ordinal)
                || !SameContent(await _files.ReadAsync(Path), library)) return LibraryMaintenanceOutcome.Interrupted;
            foreach (var version in listed.Versions)
            {
                stop.ThrowIfCancellationRequested();
                if (await _files.ReadAsync(version.Path) is not { } bytes || LibraryVersionNames.Hash(bytes) != stored[version.Path])
                    return LibraryMaintenanceOutcome.Interrupted;
            }
            // Under the lock no other writer can own a temporary file.
            foreach (string path in temporary.Select(_names.PathOf).Concat(remove.Select(v => v.Path)))
            {
                stop.ThrowIfCancellationRequested();
                if (!await IsFolderValidAsync()) return LibraryMaintenanceOutcome.Blocked;
                await TryAsync(() => _files.DeleteAsync(path));
            }
        }
        return LibraryMaintenanceOutcome.Done;
    }

    private static async Task TryAsync(Func<Task> action)
    {
        try { await action(); }
        catch (Exception e) when (IsIo(e)) { }
    }

    internal static bool IsIo(Exception e) =>
        e is IOException or UnauthorizedAccessException or System.Security.SecurityException or NotSupportedException;
}
