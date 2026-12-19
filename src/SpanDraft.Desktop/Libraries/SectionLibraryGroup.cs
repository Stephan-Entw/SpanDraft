namespace SpanDraft.Desktop.Libraries;

/// <summary>
/// A user group. Instances are immutable and survive unchanged library snapshots, so a deleted and later re-created group
/// of the same name is a different object. There is no persistent identity beyond the name. Any valid name can be
/// stored: the reservation of <see cref="SectionLibraryGroupNames"/> applies to names the user enters, never to stored
/// data, so a file stays readable when a later version reserves more names.
/// </summary>
public sealed class SectionLibraryGroup
{
    public SectionLibraryGroup(string name)
    {
        LibraryNames.Validate(name);
        Name = name;
    }

    public string Name { get; }
}
