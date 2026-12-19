using SpanDraft.Core.Materials;
using SpanDraft.Desktop.Libraries;
using SpanDraft.Desktop.Persistence;

namespace SpanDraft.Desktop.Services;

/// <summary>
/// The one authoritative user material library and the built-in catalog of the application. A mutation is visible only
/// after it was persisted; a library that failed to load stays closed instead of becoming an empty writable one.
/// </summary>
public sealed class MaterialLibraryService
{
    private readonly LibraryHost<UserMaterialLibrary> _host;
    private readonly Func<BuiltInMaterialCatalog> _builtInLoader;
    private BuiltInMaterialCatalog? _builtIns;
    private LibraryFailure? _builtInFailure;

    public MaterialLibraryService(MaterialLibraryStore? store, Func<BuiltInMaterialCatalog>? builtInLoader = null)
        : this(store, builtInLoader, null) { }

    private MaterialLibraryService(MaterialLibraryStore? store, Func<BuiltInMaterialCatalog>? builtInLoader, UserMaterialLibrary? transient)
    {
        _host = new(store, _ => { }, () => new UserMaterialLibrary(), transient);
        _host.Changed += e => Changed?.Invoke(e);
        _builtInLoader = builtInLoader ?? MaterialCatalogCodec.LoadBuiltIn;
        // The built-ins are an embedded resource, independent of any user file: they exist once per service, from the start.
        LoadBuiltIns();
    }

    /// <summary>A composition without persistence: built-ins are loaded, the user library is empty and cannot be changed.</summary>
    public static MaterialLibraryService Transient(Func<BuiltInMaterialCatalog>? builtInLoader = null) =>
        new(null, builtInLoader, new UserMaterialLibrary());

    public LibraryState<UserMaterialLibrary> State => _host.State;
    public BuiltInMaterialCatalog? BuiltIns => _builtIns;
    public LibraryFailure? BuiltInFailure => _builtInFailure;
    public long Revision => _host.State.Revision;
    /// <summary>Mutations are possible only for a readable and current library that has a persistence.</summary>
    public bool CanMutate => _host.CanMutate;
    /// <summary>The library file, for the ways out of a failure; null without persistence.</summary>
    public LibraryFile? File => _host.File;
    public event Action<LibraryChangedEventArgs>? Changed;

    /// <summary>Loads the user library once; later calls return the same load. The built-in catalog is not reloaded.</summary>
    public Task LoadAsync() => _host.LoadAsync();

    /// <summary>Reads the user file again; editor drafts are kept and checked against the new state when they are saved.</summary>
    public Task ReloadAsync() => _host.ReloadAsync();

    /// <summary>
    /// Replaces a damaged file by an empty library after keeping it as a version; only when no intact version can be
    /// restored (see <see cref="LibraryState{TLibrary}.Versions"/>).
    /// </summary>
    public Task<LibraryMutationResult> StartEmptyAsync(LibraryState<UserMaterialLibrary> expectedState) => _host.StartEmptyAsync(expectedState);

    /// <summary>The versions of the library, newest first, each completely checked; never writes.</summary>
    public Task<LibraryVersionInventory> ListVersionsAsync() => _host.ListVersionsAsync();

    /// <summary>A checked version as a restore candidate.</summary>
    public LibraryRestoreCandidate<UserMaterialLibrary> RestoreCandidate(LibraryVersion version) => _host.Candidate(version);

    /// <summary>Reads and completely validates another file the user chose; never writes.</summary>
    public Task<LibraryRestoreCandidate<UserMaterialLibrary>> InspectRestoreAsync(string path) => _host.InspectAsync(path);

    /// <summary>Restores a checked version or file verbatim as a new version; the current file is kept as a version first.</summary>
    public Task<LibraryMutationResult> RestoreAsync(LibraryRestoreCandidate<UserMaterialLibrary> candidate,
        LibraryState<UserMaterialLibrary> expectedState) => _host.RestoreAsync(candidate, expectedState);

    private void LoadBuiltIns()
    {
        try
        {
            var catalog = _builtInLoader();
            if (catalog.Find("S235JR") is null) throw new LibraryFormatException("Missing S235JR.");
            _builtIns = catalog; _builtInFailure = null;
        }
        catch (Exception e) when (LibraryFailure.IsFailure(e)) { _builtIns = null; _builtInFailure = LibraryFailure.From(e); }
    }

    public Task<LibraryMutationResult> AddAsync(Material entry) => MutateAsync(current =>
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (current.Find(entry.Name) is not null) return (LibraryConflictKind.AlreadyExists, null);
        return (null, next => next.Add(entry));
    });

    /// <summary>Replaces the entry the editor started from; the replacement may carry a new name.</summary>
    public Task<LibraryMutationResult> ReplaceAsync(Material expectedOriginal, Material replacement) => MutateAsync(current =>
    {
        ArgumentNullException.ThrowIfNull(expectedOriginal);
        ArgumentNullException.ThrowIfNull(replacement);
        if (Check(current, expectedOriginal, out var found) is { } conflict) return (conflict, null);
        if (current.Find(replacement.Name) is { } other && !ReferenceEquals(other, found)) return (LibraryConflictKind.TargetNameTaken, null);
        return (null, next => next.Replace(found!.Name, replacement));
    });

    public Task<LibraryMutationResult> RenameAsync(Material expectedOriginal, string newName)
    {
        ArgumentNullException.ThrowIfNull(expectedOriginal);
        Material renamed;
        try
        {
            if (expectedOriginal.StrengthType is not { } strength) throw new ArgumentException("A strength type is required.", nameof(expectedOriginal));
            renamed = new(newName, expectedOriginal.YoungsModulus, expectedOriginal.YieldStrength, strength, expectedOriginal.Density,
                expectedOriginal.PoissonRatio, expectedOriginal.Category, expectedOriginal.MaterialNumber, expectedOriginal.OtherStandards, expectedOriginal.Note);
        }
        catch (ArgumentException e) { return Task.FromResult(LibraryMutationResult.Invalid(e)); }
        return ReplaceAsync(expectedOriginal, renamed);
    }

    public Task<LibraryMutationResult> DeleteAsync(Material expectedOriginal) => MutateAsync(current =>
    {
        ArgumentNullException.ThrowIfNull(expectedOriginal);
        if (Check(current, expectedOriginal, out var found) is { } conflict) return (conflict, null);
        return (null, next => next.Remove(found!.Name));
    });

    // Only the entry the caller started from matters; changes to other entries are no conflict.
    private static LibraryConflictKind? Check(UserMaterialLibrary current, Material expected, out Material? found)
    {
        found = current.Find(expected.Name);
        if (found is null) return LibraryConflictKind.OriginalMissing;
        return MaterialSnapshotComparison.Equals(found, expected) ? null : LibraryConflictKind.OriginalChanged;
    }

    // The published snapshot is never touched: the change is made on a copy and published after persisting.
    private Task<LibraryMutationResult> MutateAsync(
        Func<UserMaterialLibrary, (LibraryConflictKind? Conflict, Action<UserMaterialLibrary>? Apply)> plan) =>
        _host.MutateAsync(current =>
        {
            var (conflict, apply) = plan(current);
            if (conflict is { } kind) return (kind, null);
            var next = new UserMaterialLibrary(current.All);
            apply!(next);
            return (null, next);
        });
}
