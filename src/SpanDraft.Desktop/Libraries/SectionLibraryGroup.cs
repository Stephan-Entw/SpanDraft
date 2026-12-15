namespace SpanDraft.Desktop.Libraries;

/// <summary>
/// A user group. Instances are immutable and survive unchanged library snapshots, so a deleted and later re-created group
/// of the same name is a different object. There is no persistent identity beyond the name.
/// </summary>
public sealed class SectionLibraryGroup
{
    public SectionLibraryGroup(string name)
    {
        LibraryNames.Validate(name);
        if (SectionLibraryGroupNames.IsReserved(name))
            throw new ArgumentException("The group name is reserved.", nameof(name));
        Name = name;
    }

    public string Name { get; }
}
