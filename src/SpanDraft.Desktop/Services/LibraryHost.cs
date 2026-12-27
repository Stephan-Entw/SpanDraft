using SpanDraft.Desktop.Persistence;

namespace SpanDraft.Desktop.Services;

/// <summary>
/// What the user chose to restore, a version or another file: the exact bytes as they were checked, and what they hold.
/// A candidate that cannot be read carries the failure instead of a library and cannot be restored.
/// </summary>
public sealed record LibraryRestoreCandidate<TLibrary>(string Path, TLibrary? Library, ILibraryReview? Review,
    LibraryFailure? Failure) where TLibrary : class
{
    internal byte[] Content { get; init; } = [];
    /// <summary>The version this candidate is, or null for another file.</summary>
    public LibraryVersion? Version { get; init; }
    public bool CanRestore => Failure is null && Library is not null && Version?.IsDamagedOriginal != true;
}

/// <summary>
/// The technical lifecycle shared by both user library services: the published state, loading, reloading, versioned and
/// guarded writes, review repairs, restoring a version or another file, and an empty start after a damaged file. Every
/// write expects the file to hold the bytes of the published state, so nothing that someone else wrote in the meantime
/// is ever overwritten. The services keep their library-specific rules and plans; this class knows no library model.
/// </summary>
internal sealed class LibraryHost<TLibrary> where TLibrary : class
{
    // Changes only under the gate, when the libraries moved to another folder.
    private volatile ILibraryStore<TLibrary>? _store;
    private readonly Func<Task<ILibraryStore<TLibrary>>>? _open;
    private readonly Action<TLibrary> _publish;
    private readonly Func<TLibrary> _createEmpty;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly object _sync = new();
    private LibraryMaintenance? _maintenance;
    private Task? _loading;
    private volatile LibraryState<TLibrary> _state = new(null, 0, LibraryFailure.NotLoaded);

    /// <param name="publish">Prepares a library for publication (a section library is frozen).</param>
    /// <param name="createEmpty">The empty library: the content of a missing file and of a composition without persistence.</param>
    /// <param name="transient">Published at once, for a composition without persistence that needs no load.</param>
    /// <param name="open">Gives the store in the folder in use now; it is asked at every load and reload. Null: a fixed place.</param>
    internal LibraryHost(ILibraryStore<TLibrary>? store, Action<TLibrary> publish, Func<TLibrary> createEmpty, TLibrary? transient = null,
        Func<Task<ILibraryStore<TLibrary>>>? open = null)
    {
        _open = open;
        _store = store;
        _publish = publish;
        _createEmpty = createEmpty;
        if (store is not null) _maintenance = new(store.File);
        if (transient is not null) { publish(transient); _state = new(transient, 0, null) { HasKnownContent = true }; }
    }

    internal LibraryState<TLibrary> State => _state;
    internal LibraryFile? File => _store?.File;
    /// <summary>The cleanup of old versions in the background; null without persistence.</summary>
    internal LibraryMaintenance? Maintenance => _maintenance;
    /// <summary>Changes are possible only for a readable, reviewed and current library that has a persistence.</summary>
    internal bool CanMutate => _store is not null && _state is { IsAvailable: true, Review: null, IsOutdated: false };
    internal event Action<LibraryChangedEventArgs>? Changed;

    /// <summary>
    /// Runs reading, checking and writing of whole files away from the UI thread, because a library of imported contours takes
    /// noticeable time. The state is still published by the caller, on its own context and under the gate.
    /// </summary>
    private static Task<T> InBackground<T>(Func<Task<T>> work) => SynchronizationContext.Current is null ? work() : Task.Run(work);

    /// <summary>Loads the library once; later calls return the same load.</summary>
    internal Task LoadAsync()
    {
        lock (_sync) return _loading ??= LoadCoreAsync();
    }

    private async Task LoadCoreAsync()
    {
        if (_store is null && _open is null) _state = Empty(0);
        else
        {
            await _gate.WaitAsync();
            try { _state = await InBackground(() => ReadStateAsync(0)); }
            finally { _gate.Release(); }
            // A session that ended soon after its last save left its cleanup to this one.
            if (_state is { IsAvailable: true, IsMissing: false }) _maintenance?.Request(LibraryMaintenance.AfterLoad);
        }
        Changed?.Invoke(new(_state.Revision));
    }

    private LibraryState<TLibrary> Empty(long revision)
    {
        var library = _createEmpty();
        _publish(library);
        return new(library, revision, null) { HasKnownContent = true };
    }

    /// <summary>Reads the file as it is now, and the versions a damaged or missing file offers; never writes.</summary>
    private async Task<LibraryState<TLibrary>> ReadStateAsync(long revision)
    {
        byte[]? bytes;
        try
        {
            if (_open is not null && await _open() is { } opened && (_store is null || opened.File.Guard?.SamePlace(_store.File.Guard) != true))
            {
                _store = opened;
                _maintenance = new(opened.File) { Wait = _maintenance?.Wait ?? Task.Delay };
            }
            bytes = await _store!.File.ReadAsync();
        }
        catch (Exception e) when (LibraryFailure.IsFailure(e)) { return new(null, revision, LibraryFailure.From(e)); }
        if (bytes is null) return Empty(revision) with { Versions = await _store.File.FindOfferAsync(null) };
        try
        {
            var read = _store.Read(bytes);
            _publish(read.Library);
            return new(read.Library, revision, null) { Content = bytes, HasKnownContent = true, Review = read.Review };
        }
        catch (Exception e) when (LibraryFailure.IsFailure(e))
        {
            var failure = LibraryFailure.From(e);
            var versions = failure.Kind == LibraryFailureKind.Damaged ? await _store.File.FindOfferAsync(bytes) : null;
            return new(null, revision, failure) { Content = bytes, HasKnownContent = true, Versions = versions };
        }
    }

    /// <summary>
    /// Reads the file again and publishes what it holds now, also after a failure or an outdated write. Drafts of the
    /// editors are not part of the library and stay as they are; their saves are checked against the new state.
    /// </summary>
    internal async Task ReloadAsync()
    {
        if (_store is null && _open is null) return;
        await LoadAsync();
        LibraryState<TLibrary> state;
        await _gate.WaitAsync();
        try { long next = _state.Revision + 1; _state = state = await InBackground(() => ReadStateAsync(next)); }
        finally { _gate.Release(); }
        Changed?.Invoke(new(state.Revision));
    }

    /// <summary>
    /// Plans a change against the published snapshot and writes it. The plan returns a conflict, or the next library, or
    /// neither when the outcome equals the published state (then nothing is written).
    /// </summary>
    internal Task<LibraryMutationResult> MutateAsync(Func<TLibrary, (LibraryConflictKind? Conflict, TLibrary? Next)> plan) => RunAsync(async () =>
    {
        var state = _state;
        if (!CanMutate) return LibraryMutationResult.Unavailable();
        TLibrary? next;
        try
        {
            var (conflict, planned) = plan(state.Snapshot!);
            if (conflict is { } kind) return LibraryMutationResult.Conflicted(kind);
            next = planned;
        }
        catch (Exception e) when (e is ArgumentException or KeyNotFoundException) { return LibraryMutationResult.Invalid(e); }
        if (next is null) return LibraryMutationResult.Committed(state.Revision);
        return await WriteAsync(state, next, LibraryWriteKind.Save);
    });

    /// <summary>
    /// Writes the reviewed library that resolves the findings of <paramref name="expectedReview"/>; the unchanged file is
    /// kept as a version first. Refused unless the published state still has exactly that review.
    /// </summary>
    internal Task<LibraryMutationResult> RepairAsync(ILibraryReview expectedReview, Func<TLibrary, TLibrary> repair)
    {
        ArgumentNullException.ThrowIfNull(expectedReview);
        ArgumentNullException.ThrowIfNull(repair);
        return RunAsync(async () =>
        {
            var state = _state;
            if (_store is null || !state.IsAvailable) return LibraryMutationResult.Unavailable();
            if (!ReferenceEquals(state.Review, expectedReview) || state.IsOutdated) return LibraryMutationResult.Conflicted(LibraryConflictKind.StateChanged);
            TLibrary next;
            try { next = repair(state.Snapshot!); }
            catch (Exception e) when (e is ArgumentException or KeyNotFoundException) { return LibraryMutationResult.Invalid(e); }
            return await WriteAsync(state, next, LibraryWriteKind.Repair);
        });
    }

    /// <summary>
    /// Replaces a damaged file by an empty library; the damaged file is kept verbatim as a version first. Only a file that
    /// is classified as damaged, still holds the bytes the user saw and has no intact version to restore can be replaced;
    /// the file checks the versions again under its writer lock.
    /// </summary>
    internal Task<LibraryMutationResult> StartEmptyAsync(LibraryState<TLibrary> expectedState)
    {
        ArgumentNullException.ThrowIfNull(expectedState);
        return RunAsync(async () =>
        {
            var state = _state;
            if (_store is null) return LibraryMutationResult.Unavailable();
            if (!ReferenceEquals(state, expectedState) || state.Failure?.Kind != LibraryFailureKind.Damaged || state.Content is null
                || state.Versions is not { IsComplete: true, HasIntact: false })
                return LibraryMutationResult.Conflicted(LibraryConflictKind.StateChanged);
            // No rule of the new, empty library depends on the damaged content.
            return await WriteAsync(state, _createEmpty(), LibraryWriteKind.StartEmpty, rulesPrevious: null);
        });
    }

    /// <summary>The versions as they are now, newest first, each completely checked; never writes.</summary>
    internal async Task<LibraryVersionInventory> ListVersionsAsync()
    {
        if (_store is null) return LibraryVersionInventory.None;
        var state = _state;
        byte[]? current = state.HasKnownContent ? state.Content : await TryReadAsync();
        return await InBackground(() => _store.File.ListVersionsAsync(current));
    }

    /// <summary>The versions by their names, newest first, without reading any of them; see <see cref="CheckVersionAsync"/>.</summary>
    internal Task<LibraryVersionInventory> ListVersionNamesAsync() =>
        _store is null ? Task.FromResult(LibraryVersionInventory.None) : InBackground(_store.File.ListNamesAsync);

    /// <summary>Reads and completely checks one listed version against the published state; null when it no longer exists.</summary>
    internal Task<LibraryVersion?> CheckVersionAsync(LibraryVersion version)
    {
        byte[]? current = _state.Content;
        return _store is null ? Task.FromResult<LibraryVersion?>(null) : InBackground(() => _store.File.CheckVersionAsync(version, current));
    }

    private async Task<byte[]?> TryReadAsync()
    {
        try { return await _store!.File.ReadAsync(); }
        catch (Exception e) when (LibraryFailure.IsFailure(e)) { return null; }
    }

    /// <summary>
    /// A checked version as a restore candidate, with the library it holds. The version is read again, because the version list
    /// keeps no content; one that changed since its check is no candidate.
    /// </summary>
    internal async Task<LibraryRestoreCandidate<TLibrary>> CandidateAsync(LibraryVersion version)
    {
        ArgumentNullException.ThrowIfNull(version);
        if (_store is null || !version.CanRestore)
            return new(version.Path, null, null, new LibraryFailure(version.Status == LibraryVersionStatus.Inaccessible
                ? LibraryFailureKind.Access : LibraryFailureKind.Damaged, version.Error)) { Version = version };
        var candidate = await InspectAsync(version.Path);
        if (candidate.CanRestore && LibraryVersionNames.Checksum(candidate.Content) != version.Checksum)
            return new(version.Path, null, null, new LibraryFailure(LibraryFailureKind.Damaged)) { Version = version };
        return candidate with { Version = version };
    }

    /// <summary>Reads and completely validates a file the user chose to restore, also a compressed version; never writes.</summary>
    internal async Task<LibraryRestoreCandidate<TLibrary>> InspectAsync(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        if (_store is null) return new(path, null, null, new LibraryFailure(LibraryFailureKind.Access));
        return await InBackground(async () =>
        {
            byte[]? bytes = null;
            try
            {
                bytes = await _store.File.ReadOtherAsync(path) ?? throw new FileNotFoundException("The copy does not exist.", path);
                var read = _store.Read(bytes);
                // The candidate is what a restore publishes, so nobody may change it from here on.
                _publish(read.Library);
                return new LibraryRestoreCandidate<TLibrary>(path, read.Library, read.Review, null) { Content = bytes };
            }
            catch (Exception e) when (LibraryFailure.IsFailure(e)) { return new(path, null, null, LibraryFailure.From(e)) { Content = bytes ?? [] }; }
        });
    }

    /// <summary>Keeps the cleanup away from the versions while the user chooses and restores one; null when that is not possible.</summary>
    internal async Task<IAsyncDisposable?> HoldVersionsAsync() => _store is null ? null : await _store.File.HoldVersionsAsync();

    /// <summary>
    /// Restores a checked version or file verbatim, so its format version and content stay exactly as kept; the restore
    /// becomes a new version and the current file is kept as a version first. Refused when the candidate changed since it
    /// was checked, when the library was reloaded or changed meanwhile, when the current file cannot be read (it could not
    /// be kept), and for a newer or foreign file, which is never replaced.
    /// </summary>
    internal Task<LibraryMutationResult> RestoreAsync(LibraryRestoreCandidate<TLibrary> candidate, LibraryState<TLibrary> expectedState)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        ArgumentNullException.ThrowIfNull(expectedState);
        return RunAsync(async () =>
        {
            var state = _state;
            if (_store is null || !candidate.CanRestore) return LibraryMutationResult.Unavailable();
            if (!ReferenceEquals(state, expectedState) || !state.HasKnownContent) return LibraryMutationResult.Conflicted(LibraryConflictKind.StateChanged);
            if (SamePath(candidate.Path, _store.File.Path)) return LibraryMutationResult.Invalid(new ArgumentException("The library cannot be restored from itself."));
            if (state.Failure?.Kind is LibraryFailureKind.NewerVersion or LibraryFailureKind.ForeignFormat or LibraryFailureKind.Access)
                return LibraryMutationResult.Unavailable();
            // The candidate holds what was read from exactly these bytes; the write checks that its source still has them.
            await using var hold = await HoldVersionsAsync();
            return await WriteBytesAsync(state, new(LibraryWriteKind.Restore, state.Content, candidate.Content, candidate.Path),
                candidate.Library!, candidate.Review);
        });
    }

    /// <summary>Reads what another library file offers for an import; never writes. A failure says why nothing can be imported.</summary>
    internal Task<(IReadOnlyList<T>? Candidates, LibraryFailure? Failure)> ReadOffersAsync<T>(string path, Func<byte[], IReadOnlyList<T>> read)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        if (_store is null) return Task.FromResult<(IReadOnlyList<T>?, LibraryFailure?)>((null, new(LibraryFailureKind.Access)));
        return InBackground<(IReadOnlyList<T>?, LibraryFailure?)>(async () =>
        {
            try { return (read(await _store.File.ReadOtherAsync(path) ?? throw new FileNotFoundException("The file does not exist.", path)), null); }
            catch (Exception e) when (LibraryFailure.IsFailure(e)) { return (null, LibraryFailure.From(e)); }
        });
    }

    /// <summary>
    /// Writes <paramref name="content"/> as a library file of its own to <paramref name="path"/>, which the user chose. The
    /// file is checked before it is written. The own library file and everything in its folder of versions are refused.
    /// </summary>
    internal async Task<Exception?> ExportAsync(TLibrary content, string path, Func<TLibrary, byte[]> encode)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        if (_store is null) return new InvalidOperationException("The library has no files.");
        if (SamePath(path, _store.File.Path) || SamePath(Path.GetDirectoryName(Path.GetFullPath(path)) ?? "", _store.File.VersionsDirectory))
            return new ArgumentException("An export never replaces the library or one of its versions.", nameof(path));
        return await InBackground<Exception?>(async () =>
        {
            try
            {
                byte[] bytes = encode(content);
                if (_store.File.Check(bytes).Kind != LibraryContentKind.Intact) return new LibraryFormatException("The export is no valid library.");
                await _store.File.WriteOtherAsync(path, bytes);
                return null;
            }
            catch (Exception e) when (LibraryFailure.IsFailure(e)) { return e; }
        });
    }

    /// <summary>Runs one operation under the gate and announces a new revision after the gate is released.</summary>
    private async Task<LibraryMutationResult> RunAsync(Func<Task<LibraryMutationResult>> operation)
    {
        LibraryMutationResult result;
        long before;
        await _gate.WaitAsync();
        try
        {
            before = _state.Revision;
            result = await operation();
        }
        finally { _gate.Release(); }
        long after = _state.Revision;
        if (after != before) Changed?.Invoke(new(after));
        return result;
    }

    private static bool SamePath(string a, string b) => string.Equals(Path.GetFullPath(a), Path.GetFullPath(b),
        OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);

    /// <summary>Writes under the expectation of <paramref name="state"/>; publishes on success, marks the state outdated
    /// when the file changed outside. Must run under the gate.</summary>
    private Task<LibraryMutationResult> WriteAsync(LibraryState<TLibrary> state, TLibrary next, LibraryWriteKind kind) =>
        WriteAsync(state, next, kind, state.Content);

    private async Task<LibraryMutationResult> WriteAsync(LibraryState<TLibrary> state, TLibrary next, LibraryWriteKind kind, byte[]? rulesPrevious)
    {
        byte[] bytes;
        try { bytes = await InBackground(() => Task.FromResult(_store!.Serialize(next, rulesPrevious))); }
        catch (Exception e) when (LibraryFailure.IsFailure(e)) { return LibraryMutationResult.PersistFailed(e); }
        return await WriteBytesAsync(state, new(kind, state.Content, bytes), next, review: null);
    }

    private async Task<LibraryMutationResult> WriteBytesAsync(LibraryState<TLibrary> state, LibraryWrite write, TLibrary next, ILibraryReview? review)
    {
        try { await InBackground(() => _store!.File.WriteAsync(write)); }
        catch (LibraryFileChangedException changed)
        {
            // The library file itself changed outside, or only the version or file to restore did.
            return changed.Path == write.SourcePath ? LibraryMutationResult.Conflicted(LibraryConflictKind.SourceChanged) : Outdated(state);
        }
        catch (LibraryWriteRefusedException) { return LibraryMutationResult.Conflicted(LibraryConflictKind.StateChanged); }
        catch (Exception e) when (LibraryFailure.IsFailure(e)) { return LibraryMutationResult.PersistFailed(e); }
        // The replacement happened: from here on the new state is published, whatever the confirmation did.
        _maintenance!.Request(LibraryMaintenance.AfterSave);
        _publish(next);
        _state = new(next, state.Revision + 1, null) { Content = write.Bytes, HasKnownContent = true, Review = review };
        return LibraryMutationResult.Committed(_state.Revision);
    }

    /// <summary>The file changed outside: the snapshot stays readable but is marked outdated until the user reloads.
    /// Must run under the gate; the new revision is announced by <see cref="RunAsync"/>.</summary>
    private LibraryMutationResult Outdated(LibraryState<TLibrary> state)
    {
        if (!state.IsOutdated) _state = state with { Revision = state.Revision + 1, IsOutdated = true };
        return LibraryMutationResult.Conflicted(LibraryConflictKind.FileChanged);
    }
}
