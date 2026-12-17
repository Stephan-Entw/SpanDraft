using SpanDraft.Core.Sections;
using SpanDraft.Desktop.State;

namespace SpanDraft.Desktop.Libraries;

/// <summary>
/// A section template. The beam's selected bending axis is not part of the preset.
/// <see cref="GroupName"/> is the canonical name of an own group, or null for the group of the section's shape.
/// <see cref="IsAutomaticName"/> tells how the name came about: generated from the definition (true) or chosen by the user
/// (false). The name stays the unique key either way; the flag only decides what a taken-over copy does with its name.
/// </summary>
public sealed class SectionLibraryEntry
{
    public SectionLibraryEntry(string name, ISectionDefinition section, string? groupName = null, bool isFavorite = false, bool isAutomaticName = false)
    {
        LibraryNames.Validate(name);
        ArgumentNullException.ThrowIfNull(section);
        if (groupName is not null) LibraryNames.Validate(groupName);
        Name = name;
        Section = section;
        GroupName = groupName;
        IsFavorite = isFavorite;
        IsAutomaticName = isAutomaticName;
    }

    public string Name { get; }
    public ISectionDefinition Section { get; }
    public string? GroupName { get; }
    public bool IsFavorite { get; }
    /// <summary>True: the name was generated from the definition. False: the user chose it (also the reading of files without the information).</summary>
    public bool IsAutomaticName { get; }

    internal SectionLibraryEntry WithGroup(string? groupName) => new(Name, Section, groupName, IsFavorite, IsAutomaticName);
    internal SectionLibraryEntry WithFavorite(bool isFavorite) => new(Name, Section, GroupName, isFavorite, IsAutomaticName);

    /// <summary>Whether two definitions describe the same section. The name and the library metadata do not take part.</summary>
    public static bool SameDefinition(ISectionDefinition a, ISectionDefinition b) => ProjectState.SectionContentEquals(a, b);

    /// <summary>
    /// Whether two entries are the same library state: the exact name, the complete definition, the exact canonical group
    /// name, the favorite flag and the kind of the name. A change of letter case alone is a change.
    /// </summary>
    public static bool SameEntry(SectionLibraryEntry? a, SectionLibraryEntry? b) =>
        ReferenceEquals(a, b) || a is not null && b is not null
            && string.Equals(a.Name, b.Name, StringComparison.Ordinal)
            && string.Equals(a.GroupName, b.GroupName, StringComparison.Ordinal)
            && a.IsFavorite == b.IsFavorite && a.IsAutomaticName == b.IsAutomaticName && SameDefinition(a.Section, b.Section);
}
