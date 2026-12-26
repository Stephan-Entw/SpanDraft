using System.Text;
using System.Text.Json.Nodes;
using SpanDraft.Desktop.Libraries;
using SpanDraft.Desktop.Persistence;
using SpanDraft.Desktop.Resources;
using SpanDraft.Desktop.ViewModels;
using Xunit;
using static SpanDraft.Tests.ProjectTestSupport;

namespace SpanDraft.Tests;

/// <summary>
/// An own group is shown by its name and marked only where it would actually look like a standard group of the current
/// UI. The reservation of names for input is a separate rule and decides nothing about the display.
/// </summary>
public sealed class SectionGroupLabelTests
{
    [Theory]
    [InlineData("de", "Rechteck", true)]
    [InlineData("de", "RECHTECK", true)]
    [InlineData("de", "Konturprofile", true)]
    [InlineData("en", "Konturprofile", false)]
    [InlineData("de", "Favoriten", true)]
    [InlineData("de", "Im Projekt", true)]
    [InlineData("de", "Alle Gruppen", true)]
    [InlineData("de", "Automatisch nach Form", true)]
    [InlineData("de", "Rectangle", false)]
    [InlineData("en", "Rectangle", true)]
    [InlineData("en", "Rechteck", false)]
    [InlineData("en", "favorites", true)]
    [InlineData("de", "Wellen", false)]
    public void OnlyAnActualCollisionWithAShownStandardLabelIsMarked(string culture, string name, bool marked)
    {
        using var scope = new UiCultureScope(culture);
        Assert.Equal(marked, SectionGroupLabels.CollidesWithStandard(name));
        Assert.Equal(marked ? string.Format(Strings.OwnGroupMarked, name) : name, SectionGroupLabels.Own(name));
    }

    [Theory]
    [InlineData("Custom")]
    [InlineData("Manuell A/I/W")]
    [InlineData("Projektsnapshots")]
    public void AReservedNameThatNoStandardGroupShowsIsNotMarked(string name)
    {
        using var scope = new UiCultureScope("de");
        Assert.True(SectionLibraryGroupNames.IsReserved(name));
        Assert.Equal(name, SectionGroupLabels.Own(name));
    }

    [Fact]
    public void EveryStandardLabelOfBothLanguagesIsReservedForInput()
    {
        // Negative control of the separation: the display marks only what input can no longer create.
        foreach (var culture in new[] { "de", "en" })
        {
            using var scope = new UiCultureScope(culture);
            foreach (var label in SectionGroupLabels.Standard().Except([Strings.AllGroups, Strings.GroupAutomaticByShape]))
                Assert.True(SectionLibraryGroupNames.IsReserved(label), culture + ": " + label);
        }
    }

    [Fact]
    public async Task AStoredGroupNamedLikeAStandardGroupIsMarkedInTheListTheFilterAndTheDetail()
    {
        using var scope = new UiCultureScope("de");
        var files = new Files();
        var json = new JsonObject
        {
            ["format"] = SectionLibraryCodec.Format, ["formatVersion"] = 2,
            ["groups"] = new JsonArray(new JsonObject { ["name"] = "Rechteck" }, new JsonObject { ["name"] = "Wellen" }),
            ["entries"] = new JsonArray(
                new JsonObject { ["name"] = "R1", ["group"] = "Rechteck", ["section"] = new JsonObject { ["type"] = "rectangle", ["width"] = .1, ["height"] = .2 } },
                new JsonObject { ["name"] = "R2", ["section"] = new JsonObject { ["type"] = "rectangle", ["width"] = .1, ["height"] = .3 } },
                new JsonObject { ["name"] = "W1", ["group"] = "Wellen", ["section"] = new JsonObject { ["type"] = "circle", ["diameter"] = .03 } })
        };
        files.Data["sections"] = Encoding.UTF8.GetBytes(json.ToJsonString());
        var main = new MainWindowViewModel(files: files, dialogs: new Dialogs(),
            services: TestServices.Create(sectionStore: new(files, "sections")));
        await Task.CompletedTask;

        main.ProfilesCommand.Execute(null);
        var list = Assert.IsType<SectionLibraryViewModel>(main.CurrentViewModel);

        string marked = string.Format(Strings.OwnGroupMarked, "Rechteck");
        var headers = list.Rows.Where(r => r.IsHeader).Select(r => r.Title).ToList();
        Assert.Contains(marked, headers); Assert.Contains("Rechteck", headers); Assert.Contains("Wellen", headers);
        Assert.Contains(list.GroupFilters, f => f.Title == marked);
        Assert.Contains(list.GroupFilters, f => f.Title == "Wellen");
        list.Selected = list.Entries.Single(c => c.Entry.Name == "R1");
        Assert.Equal(marked, list.StorageName);
        list.Selected = list.Entries.Single(c => c.Entry.Name == "W1");
        Assert.Equal("Wellen", list.StorageName);
        // The stored name itself is unchanged.
        Assert.Equal("Rechteck", main.UserSections.Groups[0].Name);
    }
}
