using SpanDraft.Desktop.Libraries;
using SpanDraft.Desktop.Resources;
using SpanDraft.Desktop.Sections;

namespace SpanDraft.Desktop.ViewModels;

public sealed record SectionChoice(SectionLibraryEntry Entry, SectionEditorType Type, string Group, string Summary)
{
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
