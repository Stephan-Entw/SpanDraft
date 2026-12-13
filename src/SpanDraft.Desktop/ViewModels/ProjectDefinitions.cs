using System.Globalization;
using SpanDraft.Core.Materials;
using SpanDraft.Core.Sections;
using SpanDraft.Desktop.Resources;
using SpanDraft.Desktop.State;

namespace SpanDraft.Desktop.ViewModels;

internal sealed record ProjectDefinition<T>(T Value, string? Name, List<Guid> Segments);

// Capture one workspace at the point of opening a picker or library. Never cache project data in shared services.
internal sealed class ProjectDefinitions(IReadOnlyList<SegmentDraft> segments)
{
    internal static ProjectDefinitions? From(MainWindowViewModel? owner) => owner?.Mode switch
    {
        MainViewMode.ProjectSetup => owner.Setup.Definitions,
        MainViewMode.Editor when owner.Editor is { } editor => new(editor.Document.Segments.Select(s =>
            new SegmentDraft(s.Id, s.Length, s.Material, s.Section, s.Bending, s.SectionDisplayName)).ToArray()),
        _ => null
    };

    internal IReadOnlyList<ProjectDefinition<ISectionDefinition>> SectionSnapshots() =>
        Snapshots(s => s.Section, s => s.Name, ProjectState.SectionContentEquals);

    internal IReadOnlyList<ProjectDefinition<Material>> MaterialSnapshots() =>
        Snapshots(s => s.Material, _ => null, ProjectState.MaterialContentEquals);

    private IReadOnlyList<ProjectDefinition<T>> Snapshots<T>(Func<SegmentDraft, T?> definition,
        Func<SegmentDraft, string?> name, Func<T, T, bool> equal) where T : class
    {
        var entries = new List<ProjectDefinition<T>>();
        foreach (var segment in segments)
        {
            if (definition(segment) is not { } value) continue;
            var label = name(segment);
            var entry = entries.FirstOrDefault(e => e.Name == label && equal(e.Value, value));
            if (entry is null)
            {
                entry = new(value, label, []);
                entries.Add(entry);
            }
            entry.Segments.Add(segment.Id);
        }
        return entries;
    }

    internal string Usage(IReadOnlyCollection<Guid> ids)
    {
        if (segments.Count == 1) return Strings.SingleBeam;
        var numbers = segments.Select((s, i) => (s.Id, Number: i + 1))
            .Where(item => ids.Contains(item.Id)).Select(item => item.Number).ToArray();
        return numbers.Length > 2
            ? $"{Strings.SetupSegments} {string.Join(", ", numbers)}"
            : string.Join(", ", numbers.Select(n => string.Format(CultureInfo.CurrentUICulture, Strings.SegmentSelected, n)));
    }
}
