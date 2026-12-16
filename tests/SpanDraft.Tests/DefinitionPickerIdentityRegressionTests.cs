using SpanDraft.Core.Sections;
using SpanDraft.Core.Sections.Parametric;
using SpanDraft.Core.Units;
using SpanDraft.Desktop.Libraries;
using SpanDraft.Desktop.Resources;
using SpanDraft.Desktop.ViewModels;
using Xunit;

namespace SpanDraft.Tests;

public sealed class DefinitionPickerIdentityRegressionTests
{
    private static ISectionDefinition Rect(double height = .1) =>
        new RectangleSectionGeometry(Length.FromMeters(.06), Length.FromMeters(height));
    private static ProjectDefinition<ISectionDefinition> Snapshot(string? name, ISectionDefinition section, Guid id) =>
        new(section, name, [id]);
    private static IReadOnlyList<PickerItem> Build(ProjectDefinition<ISectionDefinition>[] snapshots,
        SectionLibraryEntry[] library, Guid target, string autoLabel = "Automatic") =>
        DefinitionPickerModel.Build(snapshots, library, target, _ => "S1", _ => autoLabel);

    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public void AutomaticLabelIsNotAStoredName(bool sameGeometry, bool favorite)
    {
        var target = Guid.NewGuid();
        var snapshot = Snapshot(null, Rect(), target);
        var entry = new SectionLibraryEntry("Automatic", Rect(sameGeometry ? .1 : .12), null, favorite);
        var items = Build([snapshot], [entry], target);
        Assert.Equal(2, items.Count);
        var project = Assert.Single(items, i => i.IsSnapshot);
        var stored = Assert.Single(items, i => !i.IsSnapshot);
        Assert.Null(project.Snapshot!.Name);
        Assert.Equal("Automatic", project.Title);
        Assert.Equal(project.Title, stored.Title);
        Assert.Same(entry, stored.Entry);
        Assert.Equal(favorite ? Strings.Favorites : Strings.MySections, stored.Group);
        Assert.Empty(stored.Details);
        Assert.Same(project, Assert.Single(items, i => i.IsSelected));
        // Changing the automatic display string cannot affect identity.
        var relabeled = Build([snapshot], [entry], target, "Other unit or language");
        Assert.Equal(2, relabeled.Count);
        Assert.Empty(Assert.Single(relabeled, i => !i.IsSnapshot).Details);
    }

    [Theory]
    [InlineData("Profile", true, false)]
    [InlineData("Profile", false, true)]
    [InlineData("profile", true, true)]
    [InlineData("Other", true, true)]
    public void StoredNameAndExactDefinitionDetermineVisibility(string name, bool identical, bool visible)
    {
        var target = Guid.NewGuid();
        var snapshot = Snapshot("Profile", Rect(), target);
        var entry = new SectionLibraryEntry(name, Rect(identical ? .1 : Math.BitIncrement(.1)));
        var items = Build([snapshot], [entry], target);
        Assert.Equal(visible ? 2 : 1, items.Count);
        if (visible)
        {
            var stored = Assert.Single(items, i => !i.IsSnapshot);
            Assert.Equal(name == "Profile" && !identical ? Strings.DefinitionDiffers : "", stored.Details);
            Assert.Same(entry, stored.Entry);
        }
        Assert.Same(snapshot, Assert.Single(items, i => i.IsSelected).Snapshot);
    }

    [Fact]
    public void MatchingAnotherSegmentDoesNotHideTheCurrentDifferentSnapshot()
    {
        var target = Guid.NewGuid();
        var current = Snapshot("Profile", Rect(.12), target);
        var other = Snapshot("Profile", Rect(), Guid.NewGuid());
        var unnamed = Snapshot(null, Rect(), Guid.NewGuid());
        var entry = new SectionLibraryEntry("Profile", Rect(), null, true);
        var items = Build([current, other, unnamed], [entry], target, "Profile");
        Assert.Equal(3, items.Count);
        Assert.All(items, i => Assert.True(i.IsSnapshot));
        Assert.Same(current, Assert.Single(items, i => i.IsSelected).Snapshot);
        Assert.Contains(items, i => ReferenceEquals(i.Snapshot, other));
        Assert.Contains(items, i => ReferenceEquals(i.Snapshot, unnamed));
    }

    [Fact]
    public void ManualAxisDesignationIsPartOfTheDefinition()
    {
        ISectionDefinition Given(SectionAxisDesignation axis) => new ManualSectionDefinition(
            Area.FromSquareMeters(.001), new ManualSectionAxis(axis,
                SecondMomentOfArea.FromMetersToTheFourth(1e-6), SectionModulus.FromCubicMeters(1e-5)));
        var target = Guid.NewGuid();
        var items = Build([Snapshot("Given", Given(SectionAxisDesignation.Y), target)],
            [new SectionLibraryEntry("Given", Given(SectionAxisDesignation.Z))], target);
        Assert.Equal(2, items.Count);
        Assert.Equal(Strings.DefinitionDiffers, Assert.Single(items, i => !i.IsSnapshot).Details);
    }
}
