using SpanDraft.Desktop.Libraries;
using SpanDraft.Desktop.Resources;
using SpanDraft.Desktop.Sections;

namespace SpanDraft.Desktop.ViewModels;

public sealed record SectionChoice(SectionLibraryEntry Entry, SectionEditorType Type, string Group, string Summary)
{
    internal ProjectDefinition<Core.Sections.ISectionDefinition>? Snapshot { get; init; }
    public bool IsCurrent { get; init; }
    public bool HasGeometry => Type != SectionEditorType.Manual;
    public string Origin => IsProject ? $"{Strings.PickerProject} · {Summary}" + (IsCurrent ? $" · {Strings.CurrentDefinition}" : "") : Strings.MySections;
    public string Metrics { get; init; } = "";
    public bool IsProject => Snapshot is not null;
    public SectionPreviewGeometry? Profile => SetupSegmentCard.Preview(Entry.Section, Type);

    internal static IEnumerable<SectionChoice> List(MainWindowViewModel main, string search = "")
    {
        var labels = SectionDefinitionViewModel.AvailableForms().ToDictionary(f => f.Value, f => f.Label);
        labels[SectionEditorType.Manual] = Strings.ShapeManual;
        foreach (var group in main.UserSections.All.GroupBy(item => ProjectSetupViewModel.SectionTypeOf(item.Section)).OrderBy(g => g.Key))
            foreach (var entry in group.OrderBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase))
            {
                var summary = SectionDisplay.Name(entry.Section, main.ResultPresentation);
                if ($"{labels[group.Key]} {entry.Name} {summary}".Contains(search.Trim(), StringComparison.CurrentCultureIgnoreCase))
                    yield return new(entry, group.Key, labels[group.Key], summary);
            }
    }
}
