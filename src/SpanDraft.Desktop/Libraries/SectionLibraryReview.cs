using SpanDraft.Desktop.Persistence;

namespace SpanDraft.Desktop.Libraries;

/// <summary>
/// A group that sections of the file belong to, but that the group list of the file lacks.
/// </summary>
/// <param name="Name">The name the group is restored with: the spelling of its first reference.</param>
/// <param name="Members">The names of the sections that refer to it, in file order.</param>
/// <param name="Spellings">Every spelling of the references, the first one first; more than one differ in letter case only.</param>
public sealed record MissingSectionGroup(string Name, IReadOnlyList<string> Members, IReadOnlyList<string> Spellings);

/// <summary>
/// The findings of a readable section library file that block changes until the user reviewed them. Until then the
/// sections are listed in their shape groups and the file is not touched. The only repair is lossless: each missing
/// group is restored at the end of the group list, in the order of its first reference, and its sections join it.
/// </summary>
public sealed class SectionLibraryReview : ILibraryReview
{
    internal SectionLibraryReview(IReadOnlyList<MissingSectionGroup> missingGroups)
    {
        if (missingGroups.Count == 0) throw new ArgumentException("A review needs at least one finding.", nameof(missingGroups));
        MissingGroups = missingGroups;
    }

    public IReadOnlyList<MissingSectionGroup> MissingGroups { get; }

    /// <summary>The library after the repair, as a new working copy; <paramref name="current"/> stays unchanged.</summary>
    /// <exception cref="ArgumentException">The library is not the one this review was made for.</exception>
    internal UserSectionLibrary Repair(UserSectionLibrary current)
    {
        ArgumentNullException.ThrowIfNull(current);
        var next = current.CreateWorkingCopy();
        foreach (var missing in MissingGroups)
        {
            if (next.FindGroup(missing.Name) is not null)
                throw new ArgumentException($"The group '{missing.Name}' exists already.", nameof(current));
            var group = new SectionLibraryGroup(missing.Name);
            next.AddGroup(group);
            foreach (string member in missing.Members)
            {
                if (next.Find(member) is not { GroupName: null } entry)
                    throw new ArgumentException($"The section '{member}' is not in the state the review was made for.", nameof(current));
                next.Replace(member, entry.WithGroup(group.Name));
            }
        }
        return next;
    }
}
