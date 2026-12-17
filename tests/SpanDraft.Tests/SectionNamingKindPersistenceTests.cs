using SpanDraft.Core.Sections;
using SpanDraft.Core.Sections.Parametric;
using SpanDraft.Core.Units;
using SpanDraft.Desktop.Libraries;
using SpanDraft.Desktop.Persistence;
using SpanDraft.Desktop.Presentation;
using SpanDraft.Desktop.Resources;
using SpanDraft.Desktop.ViewModels;
using Xunit;
using static SpanDraft.Tests.ProjectTestSupport;

namespace SpanDraft.Tests;

/// <summary>DEV-98: persistence edge cases of the naming kind that the main chains do not reach: failed writes, equal displayed names and manual sections.</summary>
public sealed class SectionNamingKindPersistenceTests
{
    private const string SectionsPath = "sections";

    private sealed class Workspace
    {
        public Files Files { get; }
        public MainWindowViewModel Main { get; }
        public Workspace(Files? files = null) => Main = new(files: Files = files ?? new(), dialogs: new Dialogs(),
            services: TestServices.Create(materialStore: new(Files, "materials"), sectionStore: new(Files, SectionsPath)));
        public async Task LoadAsync() => await Main.Services.InitializeAsync();
        public SectionLibraryViewModel OpenLibrary()
        {
            Main.OpenLibrary(true, false);
            var list = Assert.IsType<SectionLibraryViewModel>(Main.CurrentViewModel);
            foreach (var header in list.Rows.Where(r => r.IsHeader && !r.Expanded).ToList()) list.ToggleBlock(header.BlockKey);
            return list;
        }
    }

    private static UserSectionLibrary Stored(Files files) => SectionLibraryCodec.Deserialize(files.Data[SectionsPath]);
    private static void Commit(SectionDefinitionViewModel vm, string key, string text)
    { var input = vm.Parameters.Single(i => i.Key == key); input.PendingText = text; Assert.True(input.Commit()); }

    [Fact]
    public async Task AFailedWriteKeepsTheLibraryAndTheKindAndTheRetryStoresTheGeneratedNameOfTheEditedDefinition()
    {
        var ws = new Workspace(); await ws.LoadAsync();
        Assert.Null(await ws.Main.SaveSectionAsync(new("Alter Name", new RectangleSectionGeometry(M(.1), M(.2)), isAutomaticName: true)));
        var before = ws.Files.Data[SectionsPath].ToArray();
        var list = ws.OpenLibrary();
        list.Selected = Assert.Single(list.Entries);
        list.EditCommand.Execute(null);
        var editor = list.Editor!;
        Commit(editor, "h", "300");
        string generated = SectionDisplay.Name(new RectangleSectionGeometry(M(.1), M(.3)), ws.Main.ResultPresentation);
        Assert.Equal(generated, editor.DisplayName);

        ws.Files.FailWritePath = SectionsPath;
        Assert.False(await editor.ConfirmAsync());
        Assert.Equal(before, ws.Files.Data[SectionsPath]);
        // The session is still the same open edit: the name is still generated, nothing is chosen on the way.
        Assert.False(editor.HasCustomName); Assert.Equal(generated, editor.DisplayName); Assert.True(editor.HasPendingChanges);

        ws.Files.FailWritePath = null;
        Assert.True(await editor.ConfirmAsync());
        var entry = Assert.Single(Stored(ws.Files).All);
        Assert.Equal((generated, true), (entry.Name, entry.IsAutomaticName));
    }

    // The input text is written in the culture of the run, as a user would type it: the test holds in each of them.
    [Theory]
    [InlineData("de-DE")]
    [InlineData("en-US")]
    public async Task TwoDefinitionsWithTheSameDisplayedGeneratedNameCollideAndAreNeverMergedOrSuffixed(string culture)
    {
        using var _ = new UiCultureScope(culture);
        var ws = new Workspace(); await ws.LoadAsync();
        var original = new RectangleSectionGeometry(M(.10001), M(.2));
        string name = SectionDisplay.Name(original, ws.Main.ResultPresentation);
        Assert.Null(await ws.Main.SaveSectionAsync(new(name, original, isAutomaticName: true)));
        var list = ws.OpenLibrary();
        list.Selected = Assert.Single(list.Entries);
        list.CopyCommand.Execute(null);
        var copy = list.Editor!;
        // A difference far below the displayed precision: another definition, the same generated name.
        Commit(copy, "b", InputQuantityFormatter.FormatExact(.1001, UnitCatalog.Millimeter));
        var changed = Assert.IsType<RectangleSectionGeometry>(copy.Section);
        Assert.NotEqual(original.Width, changed.Width);
        Assert.Equal(name, copy.DisplayName);
        Assert.False(copy.HasCustomName);
        Assert.False(copy.CanConfirm); Assert.False(await copy.ConfirmAsync());
        var entry = Assert.Single(Stored(ws.Files).All);
        Assert.Equal((name, true, original.Width), (entry.Name, entry.IsAutomaticName, ((RectangleSectionGeometry)entry.Section).Width));

        // Only a chosen name resolves it; the first entry keeps its definition and kind.
        copy.BeginNameEdit(); copy.PendingName = "Feiner"; Assert.True(copy.CommitName());
        Assert.True(await copy.ConfirmAsync());
        var entries = Stored(ws.Files).All.OrderBy(e => e.Name, StringComparer.Ordinal).ToList();
        Assert.Equal([("Feiner", false), (name, true)], entries.Select(e => (e.Name, e.IsAutomaticName)));
        Assert.Equal(original.Width, ((RectangleSectionGeometry)entries.Single(e => e.Name == name).Section).Width);
    }

    [Fact]
    public async Task AManualSectionKeepsItsGeneratedKindThroughTheLibraryFileAndTheProject()
    {
        var ws = new Workspace(); await ws.LoadAsync();
        ISectionDefinition manual = new ManualSectionDefinition(Area.FromSquareMeters(.003),
            new ManualSectionAxis(SectionAxisDesignation.Y, SecondMomentOfArea.FromMetersToTheFourth(1e-5), SectionModulus.FromCubicMeters(1e-4)));
        string name = SectionDisplay.Name(manual, ws.Main.ResultPresentation);
        Assert.Null(await ws.Main.SaveSectionAsync(new(name, manual, isAutomaticName: true)));
        Assert.Null(await ws.Main.SaveSectionAsync(new("Eigenes Profil", manual, isAutomaticName: false)));

        var reloaded = new Workspace(ws.Files);
        await reloaded.LoadAsync();
        var entries = Stored(reloaded.Files).All.OrderBy(e => e.Name, StringComparer.Ordinal).ToList();
        Assert.Equal(2, entries.Count);
        Assert.Contains(entries, e => (e.Name, e.IsAutomaticName) == (name, true));
        Assert.Contains(entries, e => (e.Name, e.IsAutomaticName) == ("Eigenes Profil", false));
        Assert.All(entries, e => Assert.IsType<ManualSectionDefinition>(e.Section));

        reloaded.Main.NewCommand.Execute(null);
        foreach (var (entryName, expected) in new[] { (name, (string?)null), ("Eigenes Profil", "Eigenes Profil") })
        {
            Assert.True(reloaded.Main.Setup.PickSection(reloaded.Main.UserSections.Find(entryName)!));
            Assert.Equal(expected, reloaded.Main.Setup.SectionDisplayName);
        }
    }
}
