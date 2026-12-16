using SpanDraft.Core.Sections;
using SpanDraft.Core.Sections.Parametric;
using SpanDraft.Core.Units;
using SpanDraft.Desktop.Libraries;
using SpanDraft.Desktop.Presentation;
using SpanDraft.Desktop.Resources;
using SpanDraft.Desktop.ViewModels;
using Xunit;

namespace SpanDraft.Tests;

[Collection("Avalonia")]
public sealed class SectionLibrarySnapshotIdentityRegressionTests
{
    private static ISectionDefinition Rect(double height) =>
        new RectangleSectionGeometry(Length.FromMeters(.06), Length.FromMeters(height));

    [Theory]
    [InlineData(null, true, false)]
    [InlineData(null, false, false)]
    [InlineData("Named", true, false)]
    [InlineData("Named", false, true)]
    [InlineData("named", false, false)]
    [InlineData("Other", false, false)]
    public void LargeLibraryKeepsSeparateRowsAndMarksOnlyActualNamedDifferences(string? name, bool identical, bool differs)
    {
        var entry = new SectionLibraryEntry("Named", Rect(.1), null, true);
        var definition = Rect(identical ? .1 : .12);
        var snapshot = new ProjectDefinition<ISectionDefinition>(definition, name, [Guid.NewGuid()]);
        var project = new SectionChoice(new SectionLibraryEntry(name ?? "Named", definition),
            SectionEditorType.Rectangle, Strings.PickerProject, "S1") { Snapshot = snapshot };
        var library = new UserSectionLibrary([entry]);
        var result = SectionLibraryListBuilder.Build(library, [project],
            new SectionListQuery("", null, SectionListColumn.Name, false,
                new HashSet<string> { "favorites", "shape:Rectangle" }), ResultPresentationOptions.Default);
        var rows = result.Rows.Where(r => !r.IsHeader).ToArray();
        Assert.Equal(3, rows.Length);
        var snapshotRow = Assert.Single(rows, r => r.Choice!.IsProject);
        Assert.False(snapshotRow.Differs);
        Assert.Same(snapshot, snapshotRow.Choice!.Snapshot);
        var stored = rows.Where(r => !r.Choice!.IsProject).ToArray();
        Assert.Equal(2, stored.Length);
        Assert.All(stored, r =>
        {
            Assert.Same(entry, r.Choice!.Entry);
            Assert.Equal(differs, r.Differs);
            if (differs) Assert.Equal(Strings.DefinitionDiffers, r.Second);
        });
        Assert.Equal(1, result.TotalEntries);
        Assert.Equal(1, result.VisibleEntries);
    }
}
