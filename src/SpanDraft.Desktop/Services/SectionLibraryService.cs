using SpanDraft.Core.Sections;
using SpanDraft.Desktop.Libraries;
using SpanDraft.Desktop.Persistence;

namespace SpanDraft.Desktop.Services;

/// <summary>
/// The one authoritative user section library; same fail-closed and transaction rules as the material library.
/// Every change runs through <see cref="MutateAsync"/> on a private working copy. Expectations are checked against the
/// affected entry or group only, so independent changes never block each other, and nothing is merged silently.
/// </summary>
public sealed class SectionLibraryService(SectionLibraryStore? store)
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly object _sync = new();
    private Task? _loading;
    private volatile LibraryState<UserSectionLibrary> _state = new(null, 0, LibraryFailure.NotLoaded);

    /// <summary>A composition without persistence: the library is empty and cannot be changed.</summary>
    public static SectionLibraryService Transient() => new(null) { _state = new(Published(new UserSectionLibrary()), 0, null) };

    public LibraryState<UserSectionLibrary> State => _state;
    public long Revision => _state.Revision;
    public bool CanMutate => _state.IsAvailable && store is not null;
    public event Action<LibraryChangedEventArgs>? Changed;

    public Task LoadAsync()
    {
        lock (_sync) return _loading ??= LoadCoreAsync();
    }

    private async Task LoadCoreAsync()
    {
        if (store is null) _state = new(Published(new UserSectionLibrary()), 0, null);
        else
        {
            try { _state = new(Published(await store.LoadAsync()), 0, null); }
            catch (Exception e) when (LibraryFailure.IsFailure(e)) { _state = new(null, 0, LibraryFailure.From(e)); }
        }
        Changed?.Invoke(new(_state.Revision));
    }

    private static UserSectionLibrary Published(UserSectionLibrary library)
    {
        library.Freeze();
        return library;
    }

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
        if (current.FindGroup(newName) is { } other && !ReferenceEquals(other, expectedGroup)) return LibraryConflictKind.GroupAlreadyExists;
        if (!string.Equals(expectedGroup.Name, newName, StringComparison.Ordinal)) work.RenameGroup(expectedGroup, newName);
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
    private async Task<LibraryMutationResult> MutateAsync(Func<UserSectionLibrary, UserSectionLibrary, LibraryConflictKind?> plan)
    {
        LibraryMutationResult result;
        await _gate.WaitAsync();
        try
        {
            var state = _state;
            if (!CanMutate) return LibraryMutationResult.Unavailable();
            var current = state.Snapshot!;
            var next = current.CreateWorkingCopy();
            try
            {
                if (plan(current, next) is { } kind) return LibraryMutationResult.Conflicted(kind);
            }
            catch (Exception e) when (e is ArgumentException or KeyNotFoundException) { return LibraryMutationResult.Invalid(e); }
            if (next.SameState(current)) return LibraryMutationResult.Committed(state.Revision);
            try { await store!.SaveAsync(next); }
            catch (Exception e) when (LibraryFailure.IsFailure(e)) { return LibraryMutationResult.PersistFailed(e); }
            _state = new(Published(next), state.Revision + 1, null);
            result = LibraryMutationResult.Committed(_state.Revision);
        }
        finally { _gate.Release(); }
        Changed?.Invoke(new(result.Revision));
        return result;
    }
}
