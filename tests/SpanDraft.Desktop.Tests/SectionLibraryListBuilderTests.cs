using SpanDraft.Core.Sections;
using SpanDraft.Core.Sections.Parametric;
using SpanDraft.Core.Units;
using SpanDraft.Desktop.Libraries;
using SpanDraft.Desktop.Presentation;
using SpanDraft.Desktop.Resources;
using SpanDraft.Desktop.ViewModels;
using Xunit;

namespace SpanDraft.Tests;

/// <summary>Grouping, sorting, searching, filtering and counting of the section list projection.</summary>
[Collection("Avalonia")]
public sealed class SectionLibraryListBuilderTests
{
    private static Length Mm(double value) => Length.FromMeters(value / 1000);
    private static SectionLibraryEntry Rect(string name, double b, double h, string? group = null, bool favorite = false) =>
        new(name, new RectangleSectionGeometry(Mm(b), Mm(h)), group, favorite);
    private static SectionListQuery Query(string search = "", string? filter = null, SectionListColumn column = SectionListColumn.Name,
        bool descending = false, params string[] expanded) => new(search, filter, column, descending, expanded.ToHashSet());
    private static SectionListResult Build(UserSectionLibrary library, SectionListQuery query) =>
        SectionLibraryListBuilder.Build(library, [], query, ResultPresentationOptions.Default);

    [Fact]
    public void NaturalOrderComparesDigitRunsByValueWithoutLimit()
    {
        var names = new[] { "Rechteck 100", "rechteck 20", "Rechteck 3", "Rechteck 99999999999999999999999", "Rechteck 100000000000000000000000" };
        var sorted = names.OrderBy(n => n, NaturalComparer.Instance).ToArray();
        Assert.Equal(["Rechteck 3", "rechteck 20", "Rechteck 100", "Rechteck 99999999999999999999999", "Rechteck 100000000000000000000000"], sorted);
        Assert.Equal(0, NaturalComparer.Instance.Compare("A 1", "A 01"));
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("en-US")]
    public void BlocksComeInTheDocumentedOrderAndFavoritesStayInTheirGroup(string language)
    {
        using var culture = new UiCultureScope(language);
        var group = new SectionLibraryGroup("Stahlträger");
        var library = new UserSectionLibrary([Rect("B", 20, 30, favorite: true), Rect("A", 10, 10, "Stahlträger"),
            new("C", new CircleSectionGeometry(Mm(40)))], [group, new SectionLibraryGroup("Leer")]);
        var result = Build(library, Query(expanded: ["favorites", "user:Stahlträger", "user:Leer", $"shape:{SectionEditorType.Rectangle}", $"shape:{SectionEditorType.Circle}"]));
        Assert.Equal([Strings.Favorites, "Stahlträger", "Leer", Strings.ShapeRectangle, Strings.ShapeCircle],
            result.Rows.Where(r => r.IsHeader).Select(r => r.Title).ToArray());
        Assert.Equal(["B", "A", "B", "C"], result.Rows.Where(r => !r.IsHeader).Select(r => r.Choice!.Entry.Name).ToArray());
        Assert.Equal(3, result.VisibleEntries); // B counts once although it appears twice
        Assert.Equal(3, result.TotalEntries);
        Assert.All(result.Rows.Where(r => r.IsHeader && r.Title == "Leer"), r => Assert.Equal(0, r.Count));
    }

    [Fact]
    public void CollapsedBlocksHideRowsButKeepTheirCount()
    {
        var library = new UserSectionLibrary([Rect("A", 1, 2), Rect("B", 2, 3)]);
        var result = Build(library, Query());
        var header = Assert.Single(result.Rows);
        Assert.Equal(2, header.Count);
        Assert.False(header.Expanded);
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("en-US")]
    public void SearchExpandsHitsHidesBlocksWithoutHitsAndMatchesGroupNames(string language)
    {
        using var culture = new UiCultureScope(language);
        var library = new UserSectionLibrary([Rect("Welle", 10, 10, "Frästeile"), Rect("Platte", 5, 5), new("Rohr", new CircleSectionGeometry(Mm(40)))],
            [new SectionLibraryGroup("Frästeile")]);
        var byName = Build(library, Query("platte"));
        Assert.Equal([Strings.ShapeRectangle], byName.Rows.Where(r => r.IsHeader).Select(r => r.Title).ToArray());
        Assert.Equal(["Platte"], byName.Rows.Where(r => !r.IsHeader).Select(r => r.Choice!.Entry.Name).ToArray());
        Assert.Equal(1, byName.VisibleEntries);
        var byGroup = Build(library, Query("fräs"));
        Assert.Equal(["Welle"], byGroup.Rows.Where(r => !r.IsHeader).Select(r => r.Choice!.Entry.Name).ToArray());
    }

    [Fact]
    public void GroupFilterShowsOneBlockAndCountsOnlyItsEntries()
    {
        var library = new UserSectionLibrary([Rect("A", 1, 2, favorite: true), Rect("B", 2, 3), Rect("C", 3, 4, "G")], [new SectionLibraryGroup("G")]);
        var result = Build(library, Query(filter: "user:G", expanded: ["user:G"]));
        Assert.Equal(["C"], result.Rows.Where(r => !r.IsHeader).Select(r => r.Choice!.Entry.Name).ToArray());
        Assert.Equal(1, result.VisibleEntries);
        Assert.Equal(3, result.TotalEntries);
    }

    [Fact]
    public void NumericSortUsesRawValuesWithMissingLast()
    {
        var withAxes = Rect("klein", 10, 10);
        var big = Rect("gross", 100, 100);
        var uv = new SectionLibraryEntry("uv", new ManualSectionDefinition(Area.FromSquareMeters(1e-3),
            new(SectionAxisDesignation.U, SecondMomentOfArea.FromMetersToTheFourth(1e-6), SectionModulus.FromCubicMeters(1e-5))));
        var library = new UserSectionLibrary([uv, big, withAxes]);
        string[] Names(bool descending) => Build(library, Query(column: SectionListColumn.Iy, descending: descending, expanded: [$"shape:{SectionEditorType.Rectangle}", $"shape:{SectionEditorType.Manual}"]))
            .Rows.Where(r => !r.IsHeader && r.GroupKind == SectionGroupKind.Shape && r.Choice!.Type == SectionEditorType.Rectangle).Select(r => r.Choice!.Entry.Name).ToArray();
        Assert.Equal(["klein", "gross"], Names(false));
        Assert.Equal(["gross", "klein"], Names(true));
        var manual = Build(library, Query(expanded: [$"shape:{SectionEditorType.Manual}"])).Rows.Single(r => !r.IsHeader);
        Assert.Null(manual.Iy);
        Assert.Null(manual.Wz);
    }
}
