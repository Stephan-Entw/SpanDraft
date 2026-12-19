namespace SpanDraft.Desktop.Libraries;

/// <summary>
/// The user's section library: ordered entries with library-wide unique names and a flat ordered list of own groups.
/// Shape groups are derived from the section and never stored. A library published by the service is frozen; changes are
/// made on a <see cref="CreateWorkingCopy"/> that shares the immutable entries and groups.
/// </summary>
public sealed class UserSectionLibrary
{
    private readonly NamedLibraryEntries<SectionLibraryEntry> entries;
    private readonly List<SectionLibraryGroup> groups = [];
    private bool frozen;

    public UserSectionLibrary(IEnumerable<SectionLibraryEntry>? entries = null, IEnumerable<SectionLibraryGroup>? groups = null)
    {
        this.entries = new([], entry => entry.Name);
        Groups = this.groups.AsReadOnly();
        foreach (var group in groups ?? []) AddGroup(group);
        foreach (var entry in entries ?? []) Add(entry);
    }

    public IReadOnlyList<SectionLibraryEntry> All => entries.All;
    public IReadOnlyList<SectionLibraryGroup> Groups { get; }
    public bool IsFrozen => frozen;

    public SectionLibraryEntry? Find(string name) => entries.Find(name);
    public SectionLibraryGroup? FindGroup(string name) => groups.Find(group => StringComparer.OrdinalIgnoreCase.Equals(group.Name, name));
    public SectionLibraryGroup? GroupOf(SectionLibraryEntry entry) =>
        entry.GroupName is null ? null : groups.Find(group => string.Equals(group.Name, entry.GroupName, StringComparison.Ordinal));
    public IReadOnlyList<SectionLibraryEntry> MembersOf(SectionLibraryGroup group) =>
        entries.All.Where(entry => string.Equals(entry.GroupName, group.Name, StringComparison.Ordinal)).ToArray();

    internal void Freeze() => frozen = true;

    /// <summary>An unfrozen library with the same entries and groups, independent of this one.</summary>
    internal UserSectionLibrary CreateWorkingCopy() => new(All, Groups);

    /// <summary>Whether both libraries hold the same groups (by identity and order) and the same entries (see <see cref="SectionLibraryEntry.SameEntry"/>) in the same order.</summary>
    internal bool SameState(UserSectionLibrary other) =>
        Groups.SequenceEqual(other.Groups, ReferenceEqualityComparer.Instance)
        && All.Count == other.All.Count && All.Zip(other.All).All(pair => SectionLibraryEntry.SameEntry(pair.First, pair.Second));

    internal void Add(SectionLibraryEntry entry)
    {
        EnsureMutable();
        CheckGroupReference(entry);
        entries.Add(entry);
    }

    internal void Replace(string oldName, SectionLibraryEntry entry)
    {
        EnsureMutable();
        CheckGroupReference(entry);
        entries.Replace(oldName, entry);
    }

    internal bool Remove(string name)
    {
        EnsureMutable();
        return entries.Remove(name);
    }

    internal void AddGroup(SectionLibraryGroup group)
    {
        EnsureMutable();
        ArgumentNullException.ThrowIfNull(group);
        if (FindGroup(group.Name) is not null) throw new ArgumentException("Group names must be unique.", nameof(group));
        groups.Add(group);
    }

    /// <summary>Replaces <paramref name="group"/> by a new instance with the new name and moves its members along.</summary>
    internal SectionLibraryGroup RenameGroup(SectionLibraryGroup group, string newName)
    {
        EnsureMutable();
        int index = IndexOf(group);
        // A rename is always a name the user enters: the input rule applies (stored names are never checked).
        SectionLibraryGroupNames.ValidateEntered(newName);
        var renamed = new SectionLibraryGroup(newName);
        if (groups.FindIndex(other => !ReferenceEquals(other, group) && StringComparer.OrdinalIgnoreCase.Equals(other.Name, newName)) >= 0)
            throw new ArgumentException("Group names must be unique.", nameof(newName));
        var members = MembersOf(group);
        groups[index] = renamed;
        foreach (var member in members) entries.Replace(member.Name, member.WithGroup(renamed.Name));
        return renamed;
    }

    internal void MoveGroup(SectionLibraryGroup group, int offset)
    {
        EnsureMutable();
        int from = IndexOf(group), to = Math.Clamp(from + offset, 0, groups.Count - 1);
        if (to == from) return;
        groups.RemoveAt(from);
        groups.Insert(to, group);
    }

    /// <summary>Removes the group; its members, as they are now, return to their shape group.</summary>
    internal void RemoveGroup(SectionLibraryGroup group)
    {
        EnsureMutable();
        int index = IndexOf(group);
        foreach (var member in MembersOf(group)) entries.Replace(member.Name, member.WithGroup(null));
        groups.RemoveAt(index);
    }

    private int IndexOf(SectionLibraryGroup group)
    {
        ArgumentNullException.ThrowIfNull(group);
        int index = groups.FindIndex(other => ReferenceEquals(other, group));
        return index >= 0 ? index : throw new KeyNotFoundException("Library group not found: " + group.Name);
    }

    private void CheckGroupReference(SectionLibraryEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (entry.GroupName is not null && GroupOf(entry) is null)
            throw new ArgumentException("The entry refers to an unknown group or not to its canonical name.", nameof(entry));
    }

    private void EnsureMutable()
    {
        if (frozen) throw new InvalidOperationException("A published library is read-only.");
    }
}
