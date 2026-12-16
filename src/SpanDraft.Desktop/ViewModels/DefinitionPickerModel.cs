using SpanDraft.Core.Sections;
using SpanDraft.Desktop.Libraries;
using SpanDraft.Desktop.Resources;
using SpanDraft.Desktop.State;

namespace SpanDraft.Desktop.ViewModels;

/// <summary>One row of the section picker: where it comes from and what a choice of it adopts.</summary>
internal sealed record PickerItem(string Group, string Title, string Details, ISectionDefinition Section, bool IsSelected,
    ProjectDefinition<ISectionDefinition>? Snapshot, SectionLibraryEntry? Entry)
{
    public bool IsSnapshot => Snapshot is not null;
}

/// <summary>
/// Grouping and de-duplication of the section picker, free of controls. Every library entry appears once (favorites only under
/// "Favoriten"); a library entry identical to a project snapshot (same stored name and definition) is hidden, the snapshot row carries
/// the selection marker. Same stored name with another definition: both stay and the library entry says "Abweichende Definition".
/// The label generated for a snapshot without a name is display only.
/// </summary>
internal static class DefinitionPickerModel
{
    internal static IReadOnlyList<PickerItem> Build(IReadOnlyList<ProjectDefinition<ISectionDefinition>> snapshots,
        IReadOnlyList<SectionLibraryEntry> library, Guid target, Func<IReadOnlyCollection<Guid>, string> usage,
        Func<ISectionDefinition, string> displayName)
    {
        string Label(ProjectDefinition<ISectionDefinition> s) => s.Name ?? displayName(s.Value);
        bool SameName(ProjectDefinition<ISectionDefinition> s, SectionLibraryEntry e) =>
            string.Equals(s.Name, e.Name, StringComparison.Ordinal);
        bool Same(ProjectDefinition<ISectionDefinition> s, SectionLibraryEntry e) =>
            SameName(s, e) && ProjectState.SectionContentEquals(e.Section, s.Value);
        var items = new List<PickerItem>();
        // Snapshots stay; a library entry identical to a snapshot (same stored name and definition) is hidden: choosing it gives the same result.
        foreach (var snapshot in snapshots)
            items.Add(new(Strings.PickerProject, Label(snapshot), usage(snapshot.Segments), snapshot.Value, snapshot.Segments.Contains(target), snapshot, null));
        var visible = library.Where(e => !snapshots.Any(s => Same(s, e))).ToList();
        // Same name, other definition: both are listed and the library entry says so.
        string Details(SectionLibraryEntry e) => snapshots.Any(s => SameName(s, e)) ? Strings.DefinitionDiffers : "";
        foreach (var e in visible.Where(e => e.IsFavorite))
            items.Add(new(Strings.Favorites, e.Name, Details(e), e.Section, false, null, e));
        foreach (var e in visible.Where(e => !e.IsFavorite))
            items.Add(new(Strings.MySections, e.Name, Details(e), e.Section, false, null, e));
        return items;
    }
}
