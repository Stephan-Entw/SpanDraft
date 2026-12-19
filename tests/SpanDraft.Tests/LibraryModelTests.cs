using SpanDraft.Core.Materials;
using SpanDraft.Core.Units;
using SpanDraft.Desktop.Libraries;
using SpanDraft.Desktop.Resources;
using Xunit;
using static SpanDraft.Tests.LibraryTestSupport;

namespace SpanDraft.Tests;

public sealed class LibraryModelTests
{
    [Fact]
    public void MaterialCrudUsesLocalCaseInsensitiveNamesAndKeepsOrder()
    {
        var first = MaterialEntry(); var second = MaterialEntry("Fixture B");
        var library = new UserMaterialLibrary();
        Assert.Empty(library.All); Assert.Null(library.Find("absent")); Assert.False(library.Remove("absent"));
        library.Add(first); library.Add(second);
        Assert.Same(first, library.Find("fIXTURE a"));
        Assert.Throws<ArgumentException>(() => library.Add(MaterialEntry("fixture A")));
        Assert.Throws<ArgumentException>(() => library.Replace("Fixture A", MaterialEntry("fixture b")));
        Assert.Throws<KeyNotFoundException>(() => library.Replace("absent", first));
        Assert.Equal(new[] { first, second }, library.All);
        var replacement = MaterialEntry("Fixture A", 345678901);
        library.Replace("fixture a", replacement);
        Assert.Same(replacement, library.All[0]);
        var renamed = MaterialEntry("Renamed", 345678901);
        library.Replace("Fixture A", renamed);
        Assert.Null(library.Find("Fixture A")); Assert.Same(renamed, library.All[0]);
        var casing = MaterialEntry("RENAMED");
        library.Replace("renamed", casing);
        Assert.Equal(new[] { casing, second }, library.All);
        Assert.True(library.Remove("rEnAmEd")); Assert.False(library.Remove("RENAMED"));
        Assert.Same(second, Assert.Single(library.All));
        var view = Assert.IsAssignableFrom<IList<Material>>(library.All);
        Assert.Throws<NotSupportedException>(() => view.Clear());
        Assert.Throws<NotSupportedException>(() => view[0] = first);
    }

    [Fact]
    public void SectionCrudUsesLocalCaseInsensitiveNamesAndKeepsOrder()
    {
        var first = new SectionLibraryEntry("Fixture A", SectionTestShapes.Shape(0));
        var second = new SectionLibraryEntry("Fixture B", SectionTestShapes.Shape(1));
        var library = new UserSectionLibrary();
        Assert.Empty(library.All); Assert.Null(library.Find("absent")); Assert.False(library.Remove("absent"));
        library.Add(first); library.Add(second);
        Assert.Same(first, library.Find("fIXTURE a"));
        Assert.Throws<ArgumentException>(() => library.Add(new("fixture A", first.Section)));
        Assert.Throws<ArgumentException>(() => library.Replace("Fixture A", new("fixture b", first.Section)));
        Assert.Throws<KeyNotFoundException>(() => library.Replace("absent", first));
        Assert.Equal(new[] { first, second }, library.All);
        var replacement = new SectionLibraryEntry("Fixture A", SectionTestShapes.Shape(2));
        library.Replace("fixture a", replacement);
        Assert.Same(replacement, library.All[0]);
        var renamed = new SectionLibraryEntry("Renamed", replacement.Section);
        library.Replace("Fixture A", renamed);
        Assert.Null(library.Find("Fixture A")); Assert.Same(renamed, library.All[0]);
        var casing = new SectionLibraryEntry("RENAMED", replacement.Section);
        library.Replace("renamed", casing);
        Assert.Equal(new[] { casing, second }, library.All);
        Assert.True(library.Remove("rEnAmEd")); Assert.False(library.Remove("RENAMED"));
        Assert.Same(second, Assert.Single(library.All));
        var view = Assert.IsAssignableFrom<IList<SectionLibraryEntry>>(library.All);
        Assert.Throws<NotSupportedException>(() => view.Clear());
        Assert.Throws<NotSupportedException>(() => view[0] = first);
    }

    [Fact]
    public void BuiltInCatalogIsReadOnlyAndDoesNotReserveUserNames()
    {
        var builtIn = MaterialEntry();
        var source = new[] { builtIn };
        var catalog = new BuiltInMaterialCatalog(source);
        source[0] = MaterialEntry("changed source");
        Assert.Same(builtIn, catalog.Find("FIXTURE A")); Assert.Null(catalog.Find("absent"));
        var user = MaterialEntry("fixture a", 987654321);
        var library = new UserMaterialLibrary([user]);
        Assert.Same(user, library.Find(builtIn.Name));
        Assert.NotEqual(builtIn.YoungsModulus, user.YoungsModulus);
        var view = Assert.IsAssignableFrom<IList<Material>>(catalog.All);
        Assert.Throws<NotSupportedException>(() => view.Add(user));
        Assert.Throws<NotSupportedException>(() => view[0] = user);
        Assert.DoesNotContain(typeof(BuiltInMaterialCatalog).GetMethods(), method =>
            method.Name is "Add" or "Replace" or "Remove");
    }

    [Fact]
    public void MetadataBelongsToTheImmutableMaterialSnapshot()
    {
        string[] standards = [" Standard A ", "", " ", "Standard B"];
        var entry = LibraryTestSupport.WithMetadata(MaterialEntry(), MaterialCategory.StainlessSteel, " 1.2345 ", standards);
        standards[0] = "Changed";
        Assert.Equal("1.2345", entry.MaterialNumber);
        Assert.Equal(new[] { "Standard A", "Standard B" }, entry.OtherStandards);
        var view = Assert.IsAssignableFrom<IList<string>>(entry.OtherStandards);
        Assert.Throws<NotSupportedException>(() => view.Add("Changed"));
        var empty = LibraryTestSupport.WithMetadata(entry, MaterialCategory.Other, " ", []);
        Assert.Null(empty.MaterialNumber); Assert.Empty(empty.OtherStandards);
        Assert.Equal(entry.YoungsModulus, empty.YoungsModulus);
        Assert.Contains(typeof(Material).GetProperties(), p => p.Name == "Category");
        Assert.DoesNotContain(typeof(Material).GetProperties(), p => p.Name is "Id" or "Designation");
        Assert.DoesNotContain(typeof(SectionLibraryEntry).GetProperties(), p => p.Name is "Id" or "BendingAxis");
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData(" A ")]
    public void LibraryNamesMustBeNonEmptyAndAlreadyTrimmed(string name)
    {
        Assert.Throws<ArgumentException>(() => new UserMaterialLibrary([
            new Material(name, Pressure.FromPascals(1), Pressure.FromPascals(1), MaterialStrengthType.Re)]));
        Assert.Throws<ArgumentException>(() => new SectionLibraryEntry(name, SectionTestShapes.Shape(0)));
    }

    [Fact]
    public void ConstructorsRejectDuplicateNamesNullEntriesAndUnknownCategories()
    {
        var entry = MaterialEntry();
        Assert.Throws<ArgumentException>(() => new UserMaterialLibrary([entry, MaterialEntry("fixture a")]));
        Assert.Throws<ArgumentException>(() => new BuiltInMaterialCatalog([entry, MaterialEntry("fixture a")]));
        var section = new SectionLibraryEntry("A", SectionTestShapes.Shape(0));
        Assert.Throws<ArgumentException>(() => new UserSectionLibrary([section, new("a", section.Section)]));
        Assert.Throws<ArgumentNullException>(() => new UserMaterialLibrary([null!]));
        Assert.Throws<ArgumentNullException>(() => new UserSectionLibrary([null!]));
        Assert.Throws<ArgumentNullException>(() => LibraryTestSupport.WithMetadata(null!, MaterialCategory.Other));
        Assert.Throws<ArgumentNullException>(() => new SectionLibraryEntry("A", null!));
        Assert.Throws<ArgumentOutOfRangeException>(() => LibraryTestSupport.WithMetadata(entry, (MaterialCategory)123));
    }

    // ---- Groups, favorites, reserved names, published snapshots, equality ----------------------------------------

    private static SectionLibraryEntry Entry(string name, int shape = 0, string? group = null, bool favorite = false) =>
        new(name, SectionTestShapes.Shape(shape), group, favorite);

    [Fact]
    public void EntriesDefaultToTheShapeGroupAndNoFavoriteAndValidateTheirGroupName()
    {
        var entry = Entry("A");
        Assert.Null(entry.GroupName); Assert.False(entry.IsFavorite);
        Assert.Throws<ArgumentException>(() => Entry("A", group: ""));
        Assert.Throws<ArgumentException>(() => Entry("A", group: " G"));
        Assert.Equal("G", Entry("A", group: "G").GroupName);
    }

    [Fact]
    public void GroupsAreAFlatOrderedListWithUniqueCaseInsensitiveNamesAndKeepEmptyGroups()
    {
        var a = new SectionLibraryGroup("Wellen"); var b = new SectionLibraryGroup("Achsen");
        var library = new UserSectionLibrary([Entry("E1", group: "Wellen")], [a, b]);
        Assert.Equal(new[] { a, b }, library.Groups);
        Assert.Empty(library.MembersOf(b)); Assert.Same(b, library.FindGroup("aCHSEN"));
        Assert.Throws<ArgumentException>(() => new UserSectionLibrary(null, [a, new SectionLibraryGroup("WELLEN")]));
        Assert.Throws<ArgumentNullException>(() => new UserSectionLibrary(null, [null!]));
        Assert.Throws<NotSupportedException>(() => ((IList<SectionLibraryGroup>)library.Groups).Add(new("X")));
        Assert.Throws<NotSupportedException>(() => ((IList<SectionLibraryGroup>)library.Groups).Clear());
        Assert.IsNotType<List<SectionLibraryGroup>>(library.Groups);
    }

    [Fact]
    public void EntryGroupReferencesMustNameAnExistingGroupInItsCanonicalSpelling()
    {
        var group = new SectionLibraryGroup("Wellen");
        Assert.Throws<ArgumentException>(() => new UserSectionLibrary([Entry("E", group: "Wellen")]));
        Assert.Throws<ArgumentException>(() => new UserSectionLibrary([Entry("E", group: "wellen")], [group]));
        var library = new UserSectionLibrary([Entry("E", group: "Wellen")], [group]);
        Assert.Same(group, library.GroupOf(library.All[0]));
        var work = library.CreateWorkingCopy();
        Assert.Throws<ArgumentException>(() => work.Add(Entry("F", group: "WELLEN")));
        Assert.Throws<ArgumentException>(() => work.Replace("E", Entry("E", group: "Other")));
        Assert.Single(work.All);
    }

    [Theory]
    [InlineData("")] [InlineData(" ")] [InlineData(" G")] [InlineData("G ")]
    public void GroupNamesMustBeNonEmptyAndTrimmed(string name) => Assert.Throws<ArgumentException>(() => new SectionLibraryGroup(name));

    public static IEnumerable<object[]> ReservedNames() => SectionLibraryGroupNames.All.Select(name => new object[] { name });

    [Theory]
    [MemberData(nameof(ReservedNames))]
    public void ReservedGroupNamesAreRefusedAsInputInAnyLetterCaseAndAnyUiLanguageButCanBeStored(string name)
    {
        // The reservation is an input rule (new and renamed groups); stored groups keep any valid name, see
        // SectionLibraryCodecTests.ReservedGroupNamesInTheFileAreReadUnchanged.
        foreach (var culture in new[] { "en-US", "de-DE", "tr-TR", "invariant" })
        {
            var previous = (System.Globalization.CultureInfo.CurrentCulture, System.Globalization.CultureInfo.CurrentUICulture);
            try
            {
                var info = culture == "invariant" ? System.Globalization.CultureInfo.InvariantCulture : new(culture);
                System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.CurrentUICulture = info;
                Assert.Throws<ArgumentException>(() => SectionLibraryGroupNames.ValidateEntered(name));
                Assert.Throws<ArgumentException>(() => SectionLibraryGroupNames.ValidateEntered(name.ToUpperInvariant()));
                Assert.Throws<ArgumentException>(() => SectionLibraryGroupNames.ValidateEntered(name.ToLowerInvariant()));
                Assert.Equal(name, new SectionLibraryGroup(name).Name);
            }
            finally { (System.Globalization.CultureInfo.CurrentCulture, System.Globalization.CultureInfo.CurrentUICulture) = previous; }
        }
    }

    [Fact]
    public void TheReservedListCoversEveryCurrentShapeAndFutureGroupLabelInBothLanguages()
    {
        var previous = System.Globalization.CultureInfo.CurrentUICulture;
        try
        {
            foreach (var culture in new[] { "en", "de" })
            {
                System.Globalization.CultureInfo.CurrentUICulture = new(culture);
                var labels = new[] { Strings.ShapeRectangle, Strings.ShapeRectangularHollow, Strings.ShapeCircle,
                    Strings.ShapeCircularHollow, Strings.SectionDefinitionShapeI, Strings.ShapeU, Strings.ShapeT,
                    Strings.ShapeAngle, Strings.ShapeManual, Strings.SectionDefinitionManualChoice,
                    Strings.PickerProject };
                foreach (var label in labels) Assert.True(SectionLibraryGroupNames.IsReserved(label), culture + ": " + label);
            }
        }
        finally { System.Globalization.CultureInfo.CurrentUICulture = previous; }
        foreach (var name in new[] { "Favoriten", "Favorites", "Projektsnapshots", "Project snapshots", "Benutzerdefiniert", "Custom" })
            Assert.True(SectionLibraryGroupNames.IsReserved(name), name);
        Assert.False(SectionLibraryGroupNames.IsReserved("Wellen"));
    }

    [Fact]
    public void APublishedLibraryCannotBeChangedAndAWorkingCopyIsIndependent()
    {
        var group = new SectionLibraryGroup("G"); var entry = Entry("A", group: "G");
        var published = new UserSectionLibrary([entry], [group]); published.Freeze();
        Assert.True(published.IsFrozen);
        Assert.Throws<InvalidOperationException>(() => published.Add(Entry("B")));
        Assert.Throws<InvalidOperationException>(() => published.Replace("A", Entry("A", 1)));
        Assert.Throws<InvalidOperationException>(() => published.Remove("A"));
        Assert.Throws<InvalidOperationException>(() => published.AddGroup(new("H")));
        Assert.Throws<InvalidOperationException>(() => published.RenameGroup(group, "H"));
        Assert.Throws<InvalidOperationException>(() => published.MoveGroup(group, 1));
        Assert.Throws<InvalidOperationException>(() => published.RemoveGroup(group));
        var work = published.CreateWorkingCopy();
        Assert.False(work.IsFrozen); Assert.Same(entry, work.All[0]); Assert.Same(group, work.Groups[0]);
        work.Add(Entry("B")); work.RemoveGroup(group);
        Assert.Single(published.All); Assert.Single(published.Groups); Assert.Equal("G", published.All[0].GroupName);
        Assert.Equal(2, work.All.Count); Assert.Empty(work.Groups); Assert.Null(work.Find("A")!.GroupName);
        Assert.Throws<NotSupportedException>(() => ((IList<SectionLibraryEntry>)published.All).Clear());
    }

    [Fact]
    public void RenamingAGroupReplacesTheInstanceAndMovesMembersAlongIncludingACaseOnlyChange()
    {
        var group = new SectionLibraryGroup("Wellen"); var other = new SectionLibraryGroup("Achsen");
        var library = new UserSectionLibrary([Entry("E1", group: "Wellen", favorite: true), Entry("E2", group: "Achsen")], [group, other]);
        var renamed = library.RenameGroup(group, "WELLEN");
        Assert.NotSame(group, renamed); Assert.Equal(new[] { renamed, other }, library.Groups);
        Assert.Equal("WELLEN", library.All[0].GroupName); Assert.True(library.All[0].IsFavorite);
        Assert.Throws<KeyNotFoundException>(() => library.RenameGroup(group, "X"));
        Assert.Throws<ArgumentException>(() => library.RenameGroup(renamed, "achsen"));
        Assert.Throws<ArgumentException>(() => library.RenameGroup(renamed, "Favoriten"));
        Assert.Equal("WELLEN", library.Groups[0].Name);
    }

    [Fact]
    public void GroupsMoveByOnePositionStayInRangeAndReturnMembersToTheirShapeWhenRemoved()
    {
        var a = new SectionLibraryGroup("A"); var b = new SectionLibraryGroup("B"); var c = new SectionLibraryGroup("C");
        var library = new UserSectionLibrary([Entry("E", group: "B", favorite: true)], [a, b, c]);
        library.MoveGroup(b, -1); Assert.Equal(new[] { b, a, c }, library.Groups);
        library.MoveGroup(b, -1); Assert.Equal(new[] { b, a, c }, library.Groups);
        library.MoveGroup(c, 1); Assert.Equal(new[] { b, a, c }, library.Groups);
        library.RemoveGroup(b);
        Assert.Equal(new[] { a, c }, library.Groups); Assert.Null(library.All[0].GroupName); Assert.True(library.All[0].IsFavorite);
        Assert.Throws<KeyNotFoundException>(() => library.RemoveGroup(b));
    }

    [Fact]
    public void ThreeComparisonsStayApart()
    {
        var circle = new SpanDraft.Core.Sections.Parametric.CircleSectionGeometry(Length.FromMeters(.04));
        var sameCircle = new SpanDraft.Core.Sections.Parametric.CircleSectionGeometry(Length.FromMeters(.04));
        var other = new SpanDraft.Core.Sections.Parametric.CircleSectionGeometry(Length.FromMeters(.041));
        // 1. Name keys ignore letter case; 2. definitions ignore names; 3. entries are exact.
        Assert.NotNull(new UserSectionLibrary([new("Abc", circle)]).Find("aBC"));
        Assert.True(SectionLibraryEntry.SameDefinition(circle, sameCircle)); Assert.False(SectionLibraryEntry.SameDefinition(circle, other));
        var a = new SectionLibraryEntry("Abc", circle, "G", true);
        Assert.True(SectionLibraryEntry.SameEntry(a, new("Abc", sameCircle, "G", true)));
        Assert.False(SectionLibraryEntry.SameEntry(a, new("ABC", sameCircle, "G", true)));
        Assert.False(SectionLibraryEntry.SameEntry(a, new("Abc", sameCircle, "g", true)));
        Assert.False(SectionLibraryEntry.SameEntry(a, new("Abc", sameCircle, null, true)));
        Assert.False(SectionLibraryEntry.SameEntry(a, new("Abc", sameCircle, "G", false)));
        Assert.False(SectionLibraryEntry.SameEntry(a, new("Abc", other, "G", true)));
        Assert.False(SectionLibraryEntry.SameEntry(a, null)); Assert.True(SectionLibraryEntry.SameEntry(null, null));
    }
}
