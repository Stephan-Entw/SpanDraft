using SpanDraft.Core.Sections;
using SpanDraft.Desktop.Libraries;
using SpanDraft.Desktop.Persistence;

namespace SpanDraft.Desktop.Services;

/// <summary>
/// The one authoritative user section library; same fail-closed and transaction rules as the material library.
/// Every change runs through <see cref="MutateAsync"/> on a private working copy. Expectations are checked against the
/// affected entry or group only, so independent changes never block each other, and nothing is merged silently.
/// </summary>
public sealed class SectionLibraryService
{
    private readonly LibraryHost<UserSectionLibrary> _host;

    public SectionLibraryService(SectionLibraryStore? store) : this(store, null, null) { }

    /// <summary>The library in the folder of the user, which can change while the program runs.</summary>
    internal SectionLibraryService(SectionLibraryStore? store, LibraryFolder? folder) : this(store, null, folder) { }

    private SectionLibraryService(SectionLibraryStore? store, UserSectionLibrary? transient, LibraryFolder? folder = null)
    {
        _host = new(store, library => library.Freeze(), () => new UserSectionLibrary(), transient,
            folder is null ? null : async () => await folder.OpenSectionsAsync());
        _host.Changed += e => Changed?.Invoke(e);
    }

    /// <summary>A composition without persistence: the library is empty and cannot be changed.</summary>
    public static SectionLibraryService Transient() => new(null, new UserSectionLibrary(), null);

    public LibraryState<UserSectionLibrary> State => _host.State;
    public long Revision => _host.State.Revision;
    /// <summary>Changes are possible only for a readable, reviewed and current library that has a persistence.</summary>
    public bool CanMutate => _host.CanMutate;
    /// <summary>The library file, for the ways out of a failure; null without persistence.</summary>
    public LibraryFile? File => _host.File;
    public event Action<LibraryChangedEventArgs>? Changed;

    /// <summary>Loads the user library once; later calls return the same load.</summary>
    public Task LoadAsync() => _host.LoadAsync();

    /// <summary>Reads the file again; editor drafts are kept and checked against the new state when they are saved.</summary>
    public Task ReloadAsync() => _host.ReloadAsync();

    /// <summary>The findings that block changes until the user reviewed them; null for a library without findings.</summary>
    public SectionLibraryReview? Review => _host.State.Review as SectionLibraryReview;

    /// <summary>
    /// Applies the repair the user confirmed for <paramref name="reviewed"/>, after keeping the unchanged file as a version.
    /// Refused when the library was reloaded or changed since the review was shown.
    /// </summary>
    public Task<LibraryMutationResult> RepairAsync(SectionLibraryReview reviewed)
    {
        ArgumentNullException.ThrowIfNull(reviewed);
        return _host.RepairAsync(reviewed, reviewed.Repair);
    }

    /// <summary>
    /// Replaces a damaged file by an empty library after keeping it as a version; only when no intact version can be
    /// restored (see <see cref="LibraryState{TLibrary}.Versions"/>).
    /// </summary>
    public Task<LibraryMutationResult> StartEmptyAsync(LibraryState<UserSectionLibrary> expectedState) => _host.StartEmptyAsync(expectedState);

    /// <summary>The versions of the library, newest first, each completely checked; never writes.</summary>
    public Task<LibraryVersionInventory> ListVersionsAsync() => _host.ListVersionsAsync();

    /// <summary>The versions by their names, newest first, without reading them; <see cref="CheckVersionAsync"/> checks each.</summary>
    public Task<LibraryVersionInventory> ListVersionNamesAsync() => _host.ListVersionNamesAsync();

    /// <summary>Reads and completely checks one listed version; null when it no longer exists. Never writes.</summary>
    public Task<LibraryVersion?> CheckVersionAsync(LibraryVersion version) => _host.CheckVersionAsync(version);

    /// <summary>Keeps the cleanup of every process away from the versions until disposed; null when that is not possible.</summary>
    public Task<IAsyncDisposable?> HoldVersionsAsync() => _host.HoldVersionsAsync();

    /// <summary>The cleanup of old versions in the background; null without persistence.</summary>
    internal LibraryMaintenance? Maintenance => _host.Maintenance;

    /// <summary>A checked version as a restore candidate, read again and compared with its checksum.</summary>
    public Task<LibraryRestoreCandidate<UserSectionLibrary>> RestoreCandidateAsync(LibraryVersion version) => _host.CandidateAsync(version);

    /// <summary>Reads and completely validates another file the user chose; never writes.</summary>
    public Task<LibraryRestoreCandidate<UserSectionLibrary>> InspectRestoreAsync(string path) => _host.InspectAsync(path);

    /// <summary>Restores a checked version or file verbatim as a new version; the current file is kept as a version first.</summary>
    public Task<LibraryMutationResult> RestoreAsync(LibraryRestoreCandidate<UserSectionLibrary> candidate,
        LibraryState<UserSectionLibrary> expectedState) => _host.RestoreAsync(candidate, expectedState);

    /// <summary>Adds a section; <paramref name="target"/> (default: by shape) decides the group. A new entry is no favorite unless asked.</summary>
    public Task<LibraryMutationResult> AddAsync(string name, ISectionDefinition section, SectionGroupTarget? target = null, bool isFavorite = false, bool isAutomaticName = false) => MutateAsync((current, work) =>
    {
        ArgumentNullException.ThrowIfNull(section);
        LibraryNames.Validate(name);
        if (current.Find(name) is not null) return LibraryConflictKind.AlreadyExists;
        if (Resolve(current, work, target, out var group) is { } conflict) return conflict;
        work.Add(new(name, section, group, isFavorite, isAutomaticName));
        return null;
    });

    /// <summary>
    /// A complete edit: name, definition and group come from the arguments; the favorite flag stays unless given. The kind of the
    /// name comes from <paramref name="isAutomaticName"/>; without it the original's kind stays for an unchanged name, and a
    /// different name counts as chosen by the user.
    /// </summary>
    public Task<LibraryMutationResult> ReplaceAsync(SectionLibraryEntry expectedOriginal, string name, ISectionDefinition section,
        SectionGroupTarget target, bool? isFavorite = null, bool? isAutomaticName = null) => MutateAsync((current, work) =>
    {
        ArgumentNullException.ThrowIfNull(expectedOriginal);
        ArgumentNullException.ThrowIfNull(section);
        ArgumentNullException.ThrowIfNull(target);
        LibraryNames.Validate(name);
        if (Check(current, expectedOriginal, out var found) is { } conflict) return conflict;
        if (current.Find(name) is { } other && !ReferenceEquals(other, found)) return LibraryConflictKind.TargetNameTaken;
        if (Resolve(current, work, target, out var group) is { } groupConflict) return groupConflict;
        work.Replace(found!.Name, new(name, section, group, isFavorite ?? found.IsFavorite, KindOfName(found, name, isAutomaticName)));
        return null;
    });

    /// <summary>
    /// A change of name and definition only: the group and the favorite flag of the checked original are kept. The kind of the
    /// name follows <see cref="ReplaceAsync"/>.
    /// </summary>
    public Task<LibraryMutationResult> ReplaceDefinitionAsync(SectionLibraryEntry expectedOriginal, string name, ISectionDefinition section,
        bool? isAutomaticName = null) => MutateAsync((current, work) =>
    {
        ArgumentNullException.ThrowIfNull(expectedOriginal);
        ArgumentNullException.ThrowIfNull(section);
        LibraryNames.Validate(name);
        if (Check(current, expectedOriginal, out var found) is { } conflict) return conflict;
        if (current.Find(name) is { } other && !ReferenceEquals(other, found)) return LibraryConflictKind.TargetNameTaken;
        work.Replace(found!.Name, new(name, section, found.GroupName, found.IsFavorite, KindOfName(found, name, isAutomaticName)));
        return null;
    });

    public Task<LibraryMutationResult> RenameAsync(SectionLibraryEntry expectedOriginal, string newName)
    {
        ArgumentNullException.ThrowIfNull(expectedOriginal);
        try { LibraryNames.Validate(newName); }
        catch (ArgumentException e) { return Task.FromResult(LibraryMutationResult.Invalid(e)); }
        return ReplaceDefinitionAsync(expectedOriginal, newName, expectedOriginal.Section);
    }

    public Task<LibraryMutationResult> DeleteAsync(SectionLibraryEntry expectedOriginal) => MutateAsync((current, work) =>
    {
        ArgumentNullException.ThrowIfNull(expectedOriginal);
        if (Check(current, expectedOriginal, out var found) is { } conflict) return conflict;
        work.Remove(found!.Name);
        return null;
    });

    public Task<LibraryMutationResult> SetFavoriteAsync(SectionLibraryEntry expectedOriginal, bool isFavorite) => MutateAsync((current, work) =>
    {
        ArgumentNullException.ThrowIfNull(expectedOriginal);
        if (Check(current, expectedOriginal, out var found) is { } conflict) return conflict;
        work.Replace(found!.Name, found.WithFavorite(isFavorite));
        return null;
    });

    /// <summary>Moves an entry to a group, or back to its shape group. The favorite flag is independent.</summary>
    public Task<LibraryMutationResult> AssignGroupAsync(SectionLibraryEntry expectedOriginal, SectionGroupTarget target) => MutateAsync((current, work) =>
    {
        ArgumentNullException.ThrowIfNull(expectedOriginal);
        ArgumentNullException.ThrowIfNull(target);
        if (Check(current, expectedOriginal, out var found) is { } conflict) return conflict;
        if (Resolve(current, work, target, out var group) is { } groupConflict) return groupConflict;
        work.Replace(found!.Name, found.WithGroup(group));
        return null;
    });

    /// <summary>Renames the group and every reference to it. A change of letter case alone is a change.</summary>
    public Task<LibraryMutationResult> RenameGroupAsync(SectionLibraryGroup expectedGroup, string newName) => MutateAsync((current, work) =>
    {
        ArgumentNullException.ThrowIfNull(expectedGroup);
        LibraryNames.Validate(newName);
        if (!current.Groups.Contains(expectedGroup)) return LibraryConflictKind.GroupMissing;
        if (string.Equals(expectedGroup.Name, newName, StringComparison.Ordinal)) return null;
        // A stored group may carry a name that is reserved by now; a name the user enters may not be reserved.
        SectionLibraryGroupNames.ValidateEntered(newName);
        if (current.FindGroup(newName) is { } other && !ReferenceEquals(other, expectedGroup)) return LibraryConflictKind.GroupAlreadyExists;
        work.RenameGroup(expectedGroup, newName);
        return null;
    });

    /// <summary>Moves the group by one position, if the groups still have the order the move started from.</summary>
    public Task<LibraryMutationResult> MoveGroupAsync(SectionLibraryGroup group, SectionGroupMove move,
        IReadOnlyList<SectionLibraryGroup> expectedOrder) => MutateAsync((current, work) =>
    {
        ArgumentNullException.ThrowIfNull(group);
        ArgumentNullException.ThrowIfNull(expectedOrder);
        int offset = move switch
        {
            SectionGroupMove.Earlier => -1,
            SectionGroupMove.Later => 1,
            _ => throw new ArgumentOutOfRangeException(nameof(move), move, "Unknown group move direction.")
        };
        if (!current.Groups.SequenceEqual(expectedOrder, ReferenceEqualityComparer.Instance)) return LibraryConflictKind.GroupOrderChanged;
        if (!current.Groups.Contains(group)) return LibraryConflictKind.GroupMissing;
        work.MoveGroup(group, offset);
        return null;
    });

    /// <summary>Deletes the group, if its members are still the confirmed ones. Members keep every other change and return to their shape group.</summary>
    public Task<LibraryMutationResult> DeleteGroupAsync(SectionLibraryGroup group, IReadOnlyCollection<string> expectedMemberNames) => MutateAsync((current, work) =>
    {
        ArgumentNullException.ThrowIfNull(group);
        ArgumentNullException.ThrowIfNull(expectedMemberNames);
        if (!current.Groups.Contains(group)) return LibraryConflictKind.GroupMissing;
        var actual = current.MembersOf(group).Select(entry => entry.Name).ToHashSet(StringComparer.Ordinal);
        if (!actual.SetEquals(expectedMemberNames)) return LibraryConflictKind.GroupMembersChanged;
        work.RemoveGroup(group);
        return null;
    });

    /// <summary>What another section library file offers for an import; never writes.</summary>
    public Task<(IReadOnlyList<LibraryImportCandidate<SectionLibraryEntry>>? Candidates, LibraryFailure? Failure)> ReadImportAsync(string path) =>
        _host.ReadOffersAsync(path, bytes => SectionLibraryCodec.ReadCandidates(bytes));

    /// <summary>Writes the chosen sections with their groups as a library file of its own; null when it succeeded.</summary>
    public Task<Exception?> ExportAsync(IReadOnlySet<string> names, string path) => _host.State.Snapshot is { } library
        ? _host.ExportAsync(LibraryExchange.Export(library, names), path, SectionLibraryCodec.Serialize)
        : Task.FromResult<Exception?>(new InvalidOperationException("The library cannot be read."));

    /// <summary>
    /// Carries out a confirmed import as one change: one save, one version, one revision and one notification, or none of it.
    /// Every expectation is checked against the published state first. A replaced entry keeps its favorite flag and, unless
    /// the import brings one along, its group; new entries are no favorites.
    /// </summary>
    /// <param name="withGroups">Takes over the groups: an existing one of the same name is used, a missing one is created.</param>
    public Task<LibraryMutationResult> ImportAsync(IReadOnlyList<LibraryImportChange<SectionLibraryEntry>> changes, bool withGroups)
    {
        ArgumentNullException.ThrowIfNull(changes);
        return MutateAsync((current, work) =>
        {
            foreach (var change in changes)
                if (change.ExpectedOriginal is { } original) { if (Check(current, original, out _) is { } conflict) return conflict; }
                else if (current.Find(change.Entry.Name) is not null) return LibraryConflictKind.AlreadyExists;
            foreach (var (original, entry) in changes)
            {
                string? group = null;
                if (withGroups && entry.GroupName is { } name)
                {
                    if (work.FindGroup(name) is null) work.AddGroup(new(name));
                    group = work.FindGroup(name)!.Name;
                }
                if (original is null) work.Add(new(entry.Name, entry.Section, group, isFavorite: false, entry.IsAutomaticName));
                else work.Replace(original.Name, new(original.Name, entry.Section, group ?? original.GroupName, original.IsFavorite, original.IsAutomaticName && entry.IsAutomaticName));
            }
            return null;
        });
    }

    private static bool KindOfName(SectionLibraryEntry original, string name, bool? requested) =>
        requested ?? (string.Equals(original.Name, name, StringComparison.Ordinal) && original.IsAutomaticName);

    /// <summary>The group name a target stands for. An existing group must still be the same instance; a new one is created on the working copy.</summary>
    private static LibraryConflictKind? Resolve(UserSectionLibrary current, UserSectionLibrary work, SectionGroupTarget? target, out string? groupName)
    {
        groupName = null;
        switch (target)
        {
            case null or SectionGroupTarget.ByShape:
                return null;
            case SectionGroupTarget.Existing existing:
                if (!current.Groups.Contains(existing.Group)) return LibraryConflictKind.GroupMissing;
                groupName = existing.Group.Name;
                return null;
            case SectionGroupTarget.New created:
                SectionLibraryGroupNames.ValidateEntered(created.Name);
                var group = new SectionLibraryGroup(created.Name);
                if (current.FindGroup(group.Name) is not null) return LibraryConflictKind.GroupAlreadyExists;
                work.AddGroup(group);
                groupName = group.Name;
                return null;
            default:
                throw new ArgumentException("Unknown group target.", nameof(target));
        }
    }

    private static LibraryConflictKind? Check(UserSectionLibrary current, SectionLibraryEntry expected, out SectionLibraryEntry? found)
    {
        found = current.Find(expected.Name);
        if (found is null) return LibraryConflictKind.OriginalMissing;
        return SectionLibraryEntry.SameEntry(found, expected) ? null : LibraryConflictKind.OriginalChanged;
    }

    /// <summary>
    /// Plans run against the published snapshot and change a private working copy; they return a conflict before they
    /// change anything. An outcome identical to the published state is committed without a write, revision or event.
    /// </summary>
    private Task<LibraryMutationResult> MutateAsync(Func<UserSectionLibrary, UserSectionLibrary, LibraryConflictKind?> plan) =>
        _host.MutateAsync(current =>
        {
            var next = current.CreateWorkingCopy();
            if (plan(current, next) is { } kind) return (kind, null);
            return (null, next.SameState(current) ? null : next);
        });
}
