using SpanDraft.Core.Sections;
using SpanDraft.Core.Sections.Parametric;
using SpanDraft.Core.Units;
using SpanDraft.Desktop.Libraries;
using SpanDraft.Desktop.Resources;
using SpanDraft.Desktop.ViewModels;
using Xunit;

namespace SpanDraft.Tests;

/// <summary>Grouping and de-duplication of the section picker (DD): each definition appears once, the current one is marked once.</summary>
public sealed class DefinitionPickerModelTests
{
    private static Length Mm(double v) => Length.FromMillimeters(v);
    private static ISectionDefinition Rect(double b, double h) => new RectangleSectionGeometry(Mm(b), Mm(h));
    private static SectionLibraryEntry Entry(string name, ISectionDefinition s, bool favorite = false) => new(name, s, null, favorite);
    private static ProjectDefinition<ISectionDefinition> Snapshot(string? name, ISectionDefinition s, params Guid[] segments) => new(s, name, [.. segments]);
    private static IReadOnlyList<PickerItem> Build(ProjectDefinition<ISectionDefinition>[] snapshots, SectionLibraryEntry[] library, Guid target) =>
        DefinitionPickerModel.Build(snapshots, library, target, ids => $"S{ids.Count}", _ => "auto");

    [Fact]
    public void ALibraryEntryWithTheSameNameAndDefinitionAsASnapshotIsHiddenAndTheSnapshotIsMarked()
    {
        var current = Guid.NewGuid();
        var items = Build([Snapshot("A", Rect(10, 20), current)], [Entry("A", Rect(10, 20))], current);
        var only = Assert.Single(items);
        Assert.True(only.IsSnapshot); Assert.True(only.IsSelected); Assert.Equal(Strings.PickerProject, only.Group);
    }

    [Fact]
    public void TheSameNameWithAnotherDefinitionKeepsBothAndTheLibraryEntryCarriesTheDifferenceMark()
    {
        var current = Guid.NewGuid();
        var items = Build([Snapshot("A", Rect(10, 30), current)], [Entry("A", Rect(10, 20))], current);
        Assert.Equal(2, items.Count);
        var library = Assert.Single(items, i => !i.IsSnapshot);
        Assert.Equal(Strings.DefinitionDiffers, library.Details);
        var snapshot = Assert.Single(items, i => i.IsSnapshot);
        Assert.DoesNotContain(Strings.DefinitionDiffers, snapshot.Details);
        Assert.True(snapshot.IsSelected); Assert.False(library.IsSelected);
    }

    [Fact]
    public void TheSameDefinitionUnderAnotherNameIsListedTwiceWithoutADifferenceMark()
    {
        var current = Guid.NewGuid();
        var items = Build([Snapshot("Mein A", Rect(10, 20), current)], [Entry("A", Rect(10, 20))], current);
        Assert.Equal(2, items.Count);
        Assert.All(items, i => Assert.DoesNotContain(Strings.DefinitionDiffers, i.Details));
        Assert.False(Assert.Single(items, i => !i.IsSnapshot).IsSelected);
    }

    [Fact]
    public void FavoritesAppearOnlyUnderFavoritesAndGroupsComeInOrder()
    {
        var current = Guid.NewGuid();
        var items = Build([Snapshot("P", Rect(1, 2), current)],
            [Entry("A", Rect(10, 20)), Entry("B", Rect(11, 21), favorite: true), Entry("C", Rect(12, 22))], current);
        Assert.Equal(["P", "B", "A", "C"], items.Select(i => i.Title));
        Assert.Equal([Strings.PickerProject, Strings.Favorites, Strings.MySections, Strings.MySections], items.Select(i => i.Group));
        Assert.Single(items, i => i.Title == "B");
    }

    [Fact]
    public void ExactlyOneRowIsMarkedAsCurrent()
    {
        var current = Guid.NewGuid(); var other = Guid.NewGuid();
        var items = Build([Snapshot("A", Rect(10, 20), current), Snapshot("Q", Rect(5, 5), other)],
            [Entry("A", Rect(10, 20), favorite: true), Entry("B", Rect(1, 1))], current);
        var marked = Assert.Single(items, i => i.IsSelected);
        Assert.Equal("A", marked.Title); Assert.Equal(Strings.PickerProject, marked.Group);
        Assert.DoesNotContain(items, i => i.Group == Strings.Favorites && i.Title == "A");   // the identical favorite is hidden
    }

    [Fact]
    public void ASnapshotWithoutAStoredNameDoesNotHideANamedLibraryEntry()
    {
        var current = Guid.NewGuid();
        var items = DefinitionPickerModel.Build([Snapshot(null, Rect(10, 20), current)], [Entry("auto", Rect(10, 20))], current, _ => "", _ => "auto");
        Assert.Equal(2, items.Count);
        Assert.Single(items, i => i.IsSnapshot);
        Assert.Empty(Assert.Single(items, i => !i.IsSnapshot).Details);
    }
}
