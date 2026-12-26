using SpanDraft.Desktop.Sections;
using System.Text;
using SpanDraft.Analysis;
using SpanDraft.Core.Beams;
using SpanDraft.Core.Materials;
using SpanDraft.Core.Sections;
using SpanDraft.Core.Sections.Parametric;
using SpanDraft.Core.Units;
using SpanDraft.Desktop.Persistence;
using SpanDraft.Desktop.Presentation;
using SpanDraft.Desktop.Resources;
using SpanDraft.Desktop.ViewModels;
using Xunit;
using static SpanDraft.Tests.ProjectTestSupport;

namespace SpanDraft.Tests;

public sealed class DesktopProjectSetupWorkflowTests
{
    [Fact]
    public async Task AnglePresetStartsOnAPrincipalAxisAndLibrarySelectionCanBeCancelled()
    {
        var f = new Fixture();
        await f.Load();
        Assert.Null(await f.Main.SaveSectionAsync(new("Angle", new AngleSectionGeometry(M(.1), M(.06), M(.008), M(.01)))));
        var setup = f.Main.Setup;
        var original = Rectangle();
        setup.SelectedSection = original;
        setup.AddSegmentCommand.Execute(null);
        setup.SelectedSegmentIndex = 1;
        setup.SelectedSection = new ManualSectionDefinition(Area.FromSquareMeters(.003),
            new ManualSectionAxis(SectionAxisDesignation.Y, SecondMomentOfArea.FromMetersToTheFourth(1e-5),
                SectionModulus.FromCubicMeters(1e-4)));
        setup.SelectedSegmentIndex = 0;
        foreach (bool accept in new[] { false, true })
        {
            f.Main.OpenLibrary(true, forSelection: true);
            var list = Assert.IsType<SectionLibraryViewModel>(f.Main.CurrentViewModel);
            list.Selected = Assert.Single(list.Entries, item => !item.IsProject);
            // The entry can be used; the message only tells that it has to be turned next to the manual section.
            var needed = SectionInstallation.FromPlanarAxis(Assert.IsType<AngleSectionGeometry>(list.Selected.Entry.Section), SectionAxisDesignation.U);
            Assert.Equal(new InstallationAdjustment(SectionInstallation.Zero, needed).Text(Strings.OrientationAdjusted, setup.ResultPresentation), list.Message);
            Assert.True(list.UseCommand.CanExecute(null));
            if (!accept)
            {
                list.BackCommand.Execute(null);
                Assert.Same(original, setup.SelectedSection);
                continue;
            }
            list.UseCommand.Execute(null);
            Assert.True(setup.IsOverview);
            var profile = Assert.IsType<AngleSectionGeometry>(setup.SelectedSection);
            var principal = SectionInstallation.FromPlanarAxis(profile, SectionAxisDesignation.U);
            Assert.Equal(new SegmentBending.InstalledGeometry(principal), setup.Bending);
            var chosen = new SegmentBending.InstalledGeometry(principal.AddQuarterTurns(3));
            setup.Bending = chosen;
            Assert.True(setup.PickSection(profile, "Angle"));
            Assert.Equal(chosen, setup.Bending);
        }
    }

    [Fact]
    public async Task PickingWithoutAndWithALibraryNameStoresDifferentNamesForTheSameGeometry()
    {
        var f = new Fixture();
        await f.Load();
        var setup = f.Main.Setup;
        var entry = new SpanDraft.Desktop.Libraries.SectionLibraryEntry("Mine", Rectangle());
        Assert.True(setup.PickSection(entry.Section, null));
        var unnamed = Assert.Single(setup.Definitions.SectionSnapshots());
        Assert.Null(setup.SectionDisplayName);
        Assert.Null(unnamed.Name);
        Assert.True(setup.PickSection(entry.Section, entry.Name));
        var named = Assert.Single(setup.Definitions.SectionSnapshots());
        Assert.Equal("Mine", setup.SectionDisplayName);
        Assert.Equal("Mine", named.Name);
        Assert.Equal(unnamed.Value, named.Value);
        Assert.Same(entry.Section, named.Value);
    }

    [Fact]
    public async Task SectionLibraryUsesTheCallingDraftAndRetainsTargetAngleAndPendingText()
    {
        var f = new Fixture();
        await f.Load();
        var setup = f.Main.Setup;
        Assert.True(setup.PickSection(Rectangle(), "Same"));
        setup.LengthInput.Begin();
        setup.LengthInput.Text = "-";
        setup.AddSegmentCommand.Execute(null);
        setup.SelectedSegmentIndex = 1;
        Assert.True(setup.PickSection(new RectangleSectionGeometry(M(.3), M(.4)), "Same"));
        var angle = new SegmentBending.InstalledGeometry(SectionInstallation.FromParts(1, .123456789012345));
        setup.Bending = angle;
        f.Main.OpenLibrary(true, forSelection: true);
        var list = Assert.IsType<SectionLibraryViewModel>(f.Main.CurrentViewModel);
        Assert.True(list.IsSelection);
        Assert.Equal(2, list.Entries.Count);
        Assert.Same(list.Entries[1], list.Selected);
        list.Selected = list.Entries[0];
        Assert.False(list.DeleteCommand.CanExecute(null));
        Assert.False(list.EditCommand.CanExecute(null));
        list.UseCommand.Execute(null);
        Assert.Same(setup, f.Main.CurrentViewModel);
        Assert.Same(list.Entries[0].Entry.Section, setup.SelectedSection);
        Assert.Equal(angle, setup.Bending);
        Assert.Equal("-", setup.LengthInput.Text);
        Assert.Empty(f.Main.UserSections.All);
        f.Main.ProfilesCommand.Execute(null);
        list = Assert.IsType<SectionLibraryViewModel>(f.Main.CurrentViewModel);
        Assert.False(list.IsSelection);
        Assert.False(list.UseCommand.CanExecute(null));
        // Project snapshots belong to the selection mode only: the management list shows library entries.
        Assert.Empty(list.Entries);
        Assert.DoesNotContain(list.Rows, row => row.GroupKind == SectionGroupKind.Project);
        Assert.Null(list.Selected);
        Assert.False(list.CopyCommand.CanExecute(null));
        Assert.Null(await f.Main.SaveSectionAsync(new("Same", new RectangleSectionGeometry(M(.3), M(.4)))));
        Assert.Equal(angle, setup.Bending);
        list.Selected = Assert.Single(list.Entries);
        Assert.False(list.Selected!.IsProject);
        list.CopyCommand.Execute(null);
        var copy = Assert.IsType<SectionLibraryViewModel>(f.Main.CurrentViewModel).Editor!;
        Assert.False(await copy.ConfirmAsync());
        copy.BeginNameEdit();
        copy.PendingName = "Other";
        Assert.True(copy.CommitName());
        Assert.True(await copy.ConfirmAsync());
        Assert.Equal(2, f.Main.UserSections.All.Count);
        Assert.Equal("Same", setup.SectionDisplayName);
    }

    [Fact]
    public async Task TemplateManagementKeepsNestedDraftAndRenamesWithoutChangingProjectCopy()
    {
        var f = new Fixture();
        await f.Load();
        Assert.Null(await f.Main.SaveSectionAsync(new("Mine", Rectangle())));
        var setup = f.Main.Setup;
        Assert.True(setup.PickSection(f.Main.UserSections.Find("Mine")!));
        setup.LengthInput.Begin(); setup.LengthInput.Text = "12,";
        f.Main.ProfilesCommand.Execute(null);
        var list = Assert.IsType<SectionLibraryViewModel>(f.Main.CurrentViewModel);
        list.Search = "Mi";
        Assert.DoesNotContain(list.Entries, item => item.IsProject); // management mode: no project snapshots
        list.Selected = Assert.Single(list.Entries);
        list.EditCommand.Execute(null);
        var editor = Assert.IsType<SectionLibraryViewModel>(f.Main.CurrentViewModel).Editor!;
        Assert.False(editor.IsInstalled);
        editor.BeginNameEdit(); editor.PendingName = "Mine 2"; Assert.True(editor.CommitName());
        Assert.False(await f.Main.RequestCloseAsync());
        var question = Assert.Single(f.Dialogs.DraftQuestions);
        Assert.Contains(setup.Title, question);
        Assert.Contains(Strings.MySections, question);
        Assert.Same(editor, Assert.IsType<SectionLibraryViewModel>(f.Main.CurrentViewModel).Editor);
        Assert.Equal("12,", setup.LengthInput.Text);
        Assert.True(await editor.ConfirmAsync());
        Assert.Same(list, f.Main.CurrentViewModel);
        Assert.Equal("Mi", list.Search);
        Assert.Equal("Mine 2", list.Selected!.Entry.Name);
        list.BackCommand.Execute(null);
        Assert.Same(setup, f.Main.CurrentViewModel);
        Assert.Equal("Mine", setup.SectionDisplayName);
        Assert.Null(f.Main.UserSections.Find("Mine"));
    }

    [Fact]
    public async Task NewProjectMaterialDoesNotTouchTheUserLibrary()
    {
        var f = new Fixture();
        await f.Load();
        f.Main.Setup.EditMaterial(null);
        var editor = Assert.IsType<MaterialEditorViewModel>(f.Main.Setup.MaterialEditor);
        editor.Name = "Local";
        editor.Inputs[0].Text = "210"; editor.Inputs[1].Text = "355"; editor.StrengthType = editor.StrengthTypes[0];
        Assert.True(await editor.ConfirmAsync());
        Assert.True(f.Main.Setup.IsOverview);
        Assert.Equal("Local", f.Main.Setup.SelectedMaterial!.Name);
        Assert.Empty(f.Main.UserMaterials.All);
        Assert.Empty(f.Files.Writes);
    }

    // ---- Library metadata through the existing editing, copying and saving paths ----------------------------------

    private static async Task<Fixture> FixtureWithFullLibrary()
    {
        var f = new Fixture();
        f.Files.Data["sections"] = SpanDraft.Desktop.Persistence.SectionLibraryCodec.Serialize(new(
            [new("Welle", Rectangle(), "Wellen", true), new("Rund", new CircleSectionGeometry(M(.04))), new("Winkel", new AngleSectionGeometry(M(.1), M(.06), M(.008), M(.01)), "Wellen")],
            [new SpanDraft.Desktop.Libraries.SectionLibraryGroup("Wellen"), new("Leer")]));
        await f.Load();
        Assert.Equal(3, f.Main.UserSections.All.Count);
        return f;
    }

    [Fact]
    public async Task EditingRenamingAndChangingTheShapeOfAnEntryKeepsItsGroupAndFavorite()
    {
        var f = await FixtureWithFullLibrary();
        var welle = f.Main.UserSections.Find("Welle")!;
        Assert.Null(await f.Main.SaveSectionAsync(new("Welle", new RectangleSectionGeometry(M(.12), M(.2))), welle));            // geometry
        Assert.True(f.Main.UserSections.Find("Welle") is { GroupName: "Wellen", IsFavorite: true });
        Assert.Null(await f.Main.SaveSectionAsync(new("Welle 2", f.Main.UserSections.Find("Welle")!.Section), f.Main.UserSections.Find("Welle")));   // name
        Assert.True(f.Main.UserSections.Find("Welle 2") is { GroupName: "Wellen", IsFavorite: true });
        Assert.Null(await f.Main.SaveSectionAsync(new("Welle 2", new CircleSectionGeometry(M(.05))), f.Main.UserSections.Find("Welle 2")));       // other shape
        var after = f.Main.UserSections.Find("Welle 2")!;
        Assert.True(after is { GroupName: "Wellen", IsFavorite: true }); Assert.IsType<CircleSectionGeometry>(after.Section);
        Assert.Equal(new[] { "Wellen", "Leer" }, f.Main.UserSections.Groups.Select(g => g.Name));
        Assert.Equal(3, f.Main.UserSections.All.Count);
    }

    [Fact]
    public async Task ADuplicateTakesTheGroupButNotTheFavoriteAndANewSectionStartsInItsShapeGroup()
    {
        var f = await FixtureWithFullLibrary();
        f.Main.ProfilesCommand.Execute(null);
        var list = Assert.IsType<SectionLibraryViewModel>(f.Main.CurrentViewModel);
        list.Selected = Assert.Single(list.Entries, item => !item.IsProject && item.Entry.Name == "Welle");
        list.CopyCommand.Execute(null);
        var copy = Assert.IsType<SectionLibraryViewModel>(f.Main.CurrentViewModel).Editor!;
        copy.BeginNameEdit(); copy.PendingName = "Welle Kopie"; Assert.True(copy.CommitName());
        Assert.True(await copy.ConfirmAsync());
        Assert.True(f.Main.UserSections.Find("Welle Kopie") is { GroupName: "Wellen", IsFavorite: false });
        Assert.True(f.Main.UserSections.Find("Welle") is { GroupName: "Wellen", IsFavorite: true });
        // A copy of an entry that has no own group stays in its shape group.
        list.Selected = Assert.Single(list.Entries, item => !item.IsProject && item.Entry.Name == "Rund");
        list.CopyCommand.Execute(null);
        copy = Assert.IsType<SectionLibraryViewModel>(f.Main.CurrentViewModel).Editor!;
        copy.BeginNameEdit(); copy.PendingName = "Rund Kopie"; Assert.True(copy.CommitName());
        Assert.True(await copy.ConfirmAsync());
        Assert.True(f.Main.UserSections.Find("Rund Kopie") is { GroupName: null, IsFavorite: false });
        // A new section and a project snapshot saved into the library start by shape and are no favorites.
        Assert.Null(await f.Main.SaveSectionAsync(new("Neu", Rectangle())));
        Assert.True(f.Main.UserSections.Find("Neu") is { GroupName: null, IsFavorite: false });
    }

    [Fact]
    public async Task ACopyOfAnEntryWhoseGroupVanishedWhileEditingDoesNotSilentlyLandElsewhere()
    {
        var f = await FixtureWithFullLibrary();
        f.Main.ProfilesCommand.Execute(null);
        var list = Assert.IsType<SectionLibraryViewModel>(f.Main.CurrentViewModel);
        list.Selected = Assert.Single(list.Entries, item => !item.IsProject && item.Entry.Name == "Welle");
        list.CopyCommand.Execute(null);
        var copy = Assert.IsType<SectionLibraryViewModel>(f.Main.CurrentViewModel).Editor!;
        var group = f.Main.UserSections.Groups[0];
        Assert.True((await f.Main.Services.Sections.DeleteGroupAsync(group, ["Welle", "Winkel"])).Succeeded);   // another window
        copy.BeginNameEdit(); copy.PendingName = "Kopie"; Assert.True(copy.CommitName());
        Assert.False(await copy.ConfirmAsync());
        Assert.NotNull(copy.LibraryError); Assert.Null(f.Main.UserSections.Find("Kopie"));
    }

    [Fact]
    public async Task ARenameThroughTheServiceAndADeleteLeaveTheProjectDefinitionAndTheOtherMetadataAlone()
    {
        var f = await FixtureWithFullLibrary();
        var setup = f.Main.Setup;
        Assert.True(setup.PickSection(f.Main.UserSections.Find("Welle")!));
        var section = setup.SelectedSection; string? name = setup.SectionDisplayName;
        Assert.True((await f.Main.Services.Sections.RenameAsync(f.Main.UserSections.Find("Welle")!, "Umbenannt")).Succeeded);
        Assert.True((await f.Main.Services.Sections.DeleteAsync(f.Main.UserSections.Find("Winkel")!)).Succeeded);
        Assert.Same(section, setup.SelectedSection); Assert.Equal(name, setup.SectionDisplayName);
        Assert.True(f.Main.UserSections.Find("Umbenannt") is { GroupName: "Wellen", IsFavorite: true });
        Assert.Equal(new[] { "Wellen", "Leer" }, f.Main.UserSections.Groups.Select(g => g.Name));
    }

    [Fact]
    public async Task TheListShowsEveryEntryOfAFullVersion2LibraryAndSelectionStillWorks()
    {
        var f = await FixtureWithFullLibrary();
        f.Main.ProfilesCommand.Execute(null);
        var list = Assert.IsType<SectionLibraryViewModel>(f.Main.CurrentViewModel);
        Assert.Equal(new[] { "Rund", "Welle", "Winkel" }.Order(), list.Entries.Where(i => !i.IsProject).Select(i => i.Entry.Name).Order());
        Assert.Equal(3, SectionChoice.List(f.Main).Count());
        Assert.Single(SectionChoice.List(f.Main, "Winkel"));
    }

    [Fact]
    public async Task SelectionModeShowsProjectSnapshotsWithoutMenuAndMarksADifferingDefinitionOfTheSameName()
    {
        var f = new Fixture(); await f.Load();
        Assert.Null(await f.Main.SaveSectionAsync(new("Profil", new RectangleSectionGeometry(M(.1), M(.2)))));
        f.Main.Setup.SelectedSection = new RectangleSectionGeometry(M(.05), M(.06));
        f.Main.OpenLibrary(true, forSelection: true);
        var list = Assert.IsType<SectionLibraryViewModel>(f.Main.CurrentViewModel);
        var snapshot = Assert.Single(list.Entries, item => item.IsProject);
        Assert.DoesNotContain(list.Rows, r => r.Differs);                           // no library entry of that name
        list.Selected = snapshot;
        Assert.False(list.ShowDetailMenu); Assert.False(list.ShowManagementActions);   // snapshots have no menu or actions
        list.Selected = Assert.Single(list.Entries, item => !item.IsProject);
        Assert.True(list.ShowDetailMenu);                                               // library entries keep theirs
        list.BackCommand.Execute(null);
        // The label generated for an unnamed snapshot is not its name: an entry that happens to carry it does not differ.
        Assert.Null(await f.Main.SaveSectionAsync(new(SectionDisplay.Name(new RectangleSectionGeometry(M(.05), M(.06))), new RectangleSectionGeometry(M(.1), M(.1)))));
        f.Main.OpenLibrary(true, forSelection: true);
        list = Assert.IsType<SectionLibraryViewModel>(f.Main.CurrentViewModel);
        foreach (var header in list.Rows.Where(r => r.IsHeader && !r.Expanded).ToList()) list.ToggleBlock(header.BlockKey);
        Assert.Contains(list.Rows, r => r.Choice is { IsProject: false });
        Assert.DoesNotContain(list.Rows, r => r.Differs);
        list.BackCommand.Execute(null);
        // The same stored name with another definition in the library is reported on the library entry.
        Assert.True(f.Main.Setup.PickSection(new RectangleSectionGeometry(M(.05), M(.06)), "Stored"));
        Assert.Null(await f.Main.SaveSectionAsync(new("Stored", new RectangleSectionGeometry(M(.1), M(.1)))));
        f.Main.OpenLibrary(true, forSelection: true);
        list = Assert.IsType<SectionLibraryViewModel>(f.Main.CurrentViewModel);
        foreach (var header in list.Rows.Where(r => r.IsHeader && !r.Expanded).ToList()) list.ToggleBlock(header.BlockKey);
        var differing = Assert.Single(list.Rows, r => r.Differs);                      // the library entry says it differs, the snapshot does not
        Assert.Equal(Strings.DefinitionDiffers, differing.Second);
        Assert.False(differing.Choice!.IsProject);
        Assert.DoesNotContain(Strings.DefinitionDiffers, Assert.Single(list.Rows, r => r.Choice is { IsProject: true }).Second);
        // The management mode never lists project snapshots.
        list.BackCommand.Execute(null);
    }

    private sealed class Fixture
    {
        public Files Files { get; } = new();
        public Dialogs Dialogs { get; } = new();
        public MainWindowViewModel Main { get; }
        public int Analyses { get; private set; }
        public Fixture(bool brokenCatalog = false)
        {
            Main = new(b => { Analyses++; return BeamAnalysis.Analyze(b, allowInstalledGeometry: true); }, Files, Dialogs, projectIdentities: Identities, services: TestServices.Create(materialStore: new(Files, "materials"), sectionStore: new(Files, "sections"), catalogLoader: brokenCatalog ? () => throw new LibraryFormatException("Injected") : null, load: false));
            Main.NewCommand.Execute(null);
        }
        public async Task Load() => await Main.Services.InitializeAsync();
        public void Create() => Main.Setup.ApplyCommand.Execute(null);
    }
    private static Material Entry(string name = "Mine") => new Material(name, Pressure.FromPascals(210e9), Pressure.FromMegapascals(355), MaterialStrengthType.Re,
            MassDensity.FromKilogramsPerCubicMeter(7800), PoissonRatio.FromValue(.3),
        MaterialCategory.AlloySteel, "1.2345", ["Alt A", "Alt B"]);
    private static ISectionDefinition Rectangle() => new RectangleSectionGeometry(M(.1), M(.2));
    private static MaterialSelectionViewModel Materials(Fixture f)
    { f.Main.Setup.ShowMaterials(); return Assert.IsType<MaterialSelectionViewModel>(f.Main.Setup.CurrentStep); }
    private static SectionDefinitionViewModel Sections(Fixture f)
    { f.Main.Setup.ShowSections(); return Assert.IsType<SectionDefinitionViewModel>(f.Main.Setup.CurrentStep); }
    private static MaterialEditorViewModel NewMaterial(Fixture f)
    {
        Materials(f).NewCommand.Execute(null);
        var e = Assert.IsType<MaterialEditorViewModel>(Assert.IsType<MaterialSelectionViewModel>(f.Main.Setup.CurrentStep).Editor);
        e.Name = "One-off";
        e.Inputs[0].Text = "210"; e.Inputs[1].Text = "355"; e.StrengthType = e.StrengthTypes[0];
        return e;
    }
    private static SectionDefinitionViewModel NewSection(Fixture f)
    {
        var e = Sections(f); e.SelectForm(SectionEditorType.Rectangle);
        Fill(e); return e;
    }
    private static void Fill(SectionDefinitionViewModel editor)
    {
        foreach (var input in editor.Parameters)
        {
            input.PendingText = input.Key switch
            {
                "b" => "100", "h" => "200", "d" or "D" => "100", "t" or "tw" => "5", "tf" => "10", "r" => "0",
                "A" => "1000", _ when input.Key.StartsWith('I') => "1000000", _ => "20000"
            };
            input.Commit();
        }
        if (editor.RequiresAxisSelection) editor.SelectedAxis = editor.AvailableAxes[0].Value;
    }

    [Fact]
    public async Task NewProjectStartsWithoutModelDataEvenAfterLibrariesLoad()
    {
        var f = new Fixture(); await f.Load(); var setup = f.Main.Setup;
        Assert.Null(setup.SelectedLength); Assert.Empty(setup.LengthInput.Text); Assert.False(setup.HasLengthError);
        Assert.Null(setup.SelectedSection); Assert.Null(setup.SelectedMaterial); Assert.False(setup.CanApply);
        Assert.False(setup.ApplyCommand.CanExecute(null)); Assert.Null(f.Main.Editor); Assert.Null(f.Main.Session);
        Assert.Null(Materials(f).CurrentEntry); f.Main.Setup.Escape();
        Assert.True(Sections(f).IsChoosingForm); f.Main.Setup.Escape();
        Assert.False(await setup.ConfirmAsync()); Assert.Equal(0, f.Analyses);
    }

    [Fact]
    public async Task ProjectSnapshotKeepsItsOwnRowAndAllMetadataInTheEditor()
    {
        var f = new Fixture();
        var builtIn = f.Main.BuiltInMaterials!.Find("S235JR")!;
        f.Files.Data["materials"] = MaterialLibraryCodec.Serialize(new([builtIn]));
        f.Files.Data["sections"] = SectionLibraryCodec.Serialize(new([new("Same geometry", Rectangle())]));
        await f.Load();
        var state = Regular(State()) with { Document = State().Document.WithSection(Rectangle(), SectionAxisDesignation.Z) with { Material = builtIn } };
        var path = TestPath("matching.spandraft"); f.Files.Data[path] = ProjectFileCodec.Serialize(state); f.Dialogs.OpenPath = path;
        Assert.True(await f.Main.OpenAsync()); var snapshot = f.Main.Editor!.Document;
        f.Main.EditProject(); var selection = Materials(f);
        Assert.Same(snapshot.Material, selection.CurrentEntry!.Material);
        Assert.True(selection.CurrentEntry.IsProject); Assert.Equal(8, selection.BuiltInEntries.Count);
        Assert.Single(selection.UserEntries);
        selection.SelectedEntry = selection.CurrentEntry; selection.EditSelectedCommand.Execute(null);
        var editor = Assert.IsType<MaterialEditorViewModel>(Assert.IsType<MaterialSelectionViewModel>(f.Main.Setup.CurrentStep).Editor);
        Assert.Equal(builtIn.Category, editor.Category!.Value);
        Assert.Equal(builtIn.MaterialNumber, editor.MaterialNumber); Assert.Empty(editor.OtherStandards);
        Assert.Equal(snapshot.Material.Density, editor.Draft!.Density);
        f.Main.Setup.Escape(); Assert.Equal(ProjectSetupPage.MaterialSelection, f.Main.Setup.Page);
        f.Main.Setup.Escape(); Assert.Equal(ProjectSetupPage.Overview, f.Main.Setup.Page);
        f.Main.Setup.Escape(); Assert.Equal(ProjectSetupPage.Overview, f.Main.Setup.Page);
        f.Main.Setup.CancelCommand.Execute(null); Assert.Same(snapshot, f.Main.Editor.Document);
    }

    [Fact]
    public async Task BuiltInCopySavesIndependentUserMaterialAndPreservesCatalog()
    {
        var f = new Fixture(); await f.Load(); var selection = Materials(f);
        var row = selection.BuiltInEntries.Single(r => r.Material.Name == "X5CrNi18-10");
        Assert.Equal("X5CrNi18-10", row.Name); Assert.Equal("1.4301", row.MaterialNumber); Assert.Equal("AISI 304", row.OtherStandards);
        selection.SelectedEntry = row; Assert.True(row.IsBuiltIn); Assert.False(selection.DeleteSelectedCommand.CanExecute(null));
        var original = row.Material;
        selection.SelectedEntry = row; selection.EditSelectedCommand.Execute(null); var editor = Assert.IsType<MaterialEditorViewModel>(Assert.IsType<MaterialSelectionViewModel>(f.Main.Setup.CurrentStep).Editor);
        Assert.Equal("1.4301", editor.MaterialNumber); Assert.Equal("AISI 304", editor.OtherStandards);
        Assert.NotSame(original, editor.Draft!); editor.Inputs[0].Text = "190";
        Assert.True(await editor.ConfirmAsync()); Assert.Null(f.Main.Setup.SelectedMaterial); Assert.Equal(190e9, selection.SelectedEntry!.Material.YoungsModulus.Pascals);
        Assert.Equal(200e9, original.YoungsModulus.Pascals); Assert.Single(f.Main.UserMaterials.All);
        selection = Materials(f); selection.SelectedFilter = selection.BuiltInFilter; row = selection.BuiltInEntries.Single(r => r.Material.Name == original.Name);
        selection.SelectedEntry = row; selection.UseSelectedCommand.Execute(null); Assert.Same(original, f.Main.Setup.SelectedMaterial);
        Assert.Equal(original.Density, f.Main.Setup.SelectedMaterial!.Density);
        Assert.Equal(original.PoissonRatio, f.Main.Setup.SelectedMaterial.PoissonRatio);
    }

    [Theory]
    [InlineData("de-DE", "210,125", "0,3")]
    [InlineData("en-US", "210.125", "0.3")]
    public async Task CustomMaterialUsesCultureOptionalValuesAndSemicolonMetadata(string culture, string eText, string nuText)
    {
        using var scope = new UiCultureScope(culture);
        var f = new Fixture(); await f.Load(); var editor = NewMaterial(f);
        editor.Inputs[0].Text = eText; editor.Inputs[3].Text = nuText;
        editor.OtherStandards = " AISI 304 ; ; UNS S30400; ";
        Assert.Equal(new[] { "AISI 304", "UNS S30400" }, editor.Draft!.OtherStandards);
        Assert.Null(editor.Draft.Density); Assert.Equal(.3, editor.Draft.PoissonRatio!.Value.Value);
        Assert.True(await editor.ConfirmAsync()); Materials(f).UseSelected(); Assert.Equal(210.125e9, f.Main.Setup.SelectedMaterial!.YoungsModulus.Pascals);
        Assert.Single(f.Main.UserMaterials.All); Assert.Single(f.Files.Writes);
        Assert.False(f.Main.Setup.HasDensity); Assert.True(f.Main.Setup.HasPoissonRatio);
    }

    [Theory]
    [InlineData("-1", false)] [InlineData("0.5", false)] [InlineData("NaN", false)]
    [InlineData("0", true)] [InlineData("-0.5", true)] [InlineData("", true)]
    public async Task PoissonValidationUsesDomainIncludingZeroAndUnknown(string text, bool valid)
    {
        using var scope = new UiCultureScope("en-US");
        var f = new Fixture(); await f.Load(); var editor = NewMaterial(f); editor.Inputs[3].Text = text;
        Assert.Equal(valid, editor.CanConfirm);
        if (!valid) { Assert.False(await editor.ConfirmAsync()); Assert.True(editor.HasError); }
    }

    [Fact]
    public async Task MaterialSaveIsPersistentBeforeUseAndSurvivesSetupCancel()
    {
        var f = new Fixture(); await f.Load(); CompleteSetup(f.Main); f.Create(); var document = f.Main.Editor!.Document;
        f.Main.EditProject(); var editor = NewMaterial(f);
        Assert.True(await editor.ConfirmAsync()); Assert.Null(Assert.IsType<MaterialSelectionViewModel>(f.Main.Setup.CurrentStep).Editor);
        Assert.Same(document.Material, f.Main.Setup.SelectedMaterial); Materials(f).UseSelected();
        Assert.Equal("One-off", Assert.Single(MaterialLibraryCodec.Deserialize(f.Files.Data["materials"]).All).Name);
        Assert.Equal("One-off", f.Main.Setup.SelectedMaterial!.Name);
        f.Main.Setup.CancelCommand.Execute(null); Assert.Same(document, f.Main.Editor.Document);
        Assert.Single(f.Main.UserMaterials.All);
    }

    [Fact]
    public async Task MaterialLibraryEditAndDeleteRequireExplicitProjectUse()
    {
        var f = new Fixture(); f.Files.Data["materials"] = MaterialLibraryCodec.Serialize(new([Entry()])); await f.Load(); CompleteSetup(f.Main); f.Create();
        var snapshot = f.Main.Editor!.Document; f.Main.EditProject();
        var selection = Materials(f); selection.SelectedEntry = selection.UserEntries.Single(); selection.EditSelectedCommand.Execute(null);
        var editor = Assert.IsType<MaterialEditorViewModel>(Assert.IsType<MaterialSelectionViewModel>(f.Main.Setup.CurrentStep).Editor);
        Assert.True(editor.IsLibraryEdit); editor.Name = "Renamed"; editor.Inputs[1].Text = "400";
        Assert.True(await editor.ConfirmAsync()); Assert.Equal(ProjectSetupPage.MaterialSelection, f.Main.Setup.Page);
        Assert.Same(snapshot.Material, f.Main.Setup.SelectedMaterial); Assert.Same(snapshot, f.Main.Editor.Document);
        selection = Assert.IsType<MaterialSelectionViewModel>(f.Main.Setup.CurrentStep);
        Assert.Equal("Renamed", selection.UserEntries.Single().Material.Name);
        selection.SelectedEntry = selection.UserEntries.Single(); selection.UseSelectedCommand.Execute(null);
        Assert.Equal(400e6, f.Main.Setup.SelectedMaterial!.YieldStrength.Pascals);
        selection = Materials(f); f.Dialogs.ConfirmLibraryDelete = false; selection.SelectedEntry = selection.UserEntries.Single(); await selection.DeleteSelectedAsync();
        Assert.Single(f.Main.UserMaterials.All);
        f.Dialogs.ConfirmLibraryDelete = true; await selection.DeleteSelectedAsync();
        Assert.Empty(f.Main.UserMaterials.All); Assert.Same(snapshot, f.Main.Editor.Document);
        Assert.Equal("Renamed", f.Main.Setup.SelectedMaterial!.Name);
    }

    [Theory]
    [InlineData("confirm")] [InlineData("cancel")] [InlineData("error")]
    public async Task SectionEditorDeleteUsesConfirmationAndAtomicStorageWithoutChangingTheProject(string outcome)
    {
        var f = new Fixture();
        f.Files.Data["sections"] = SectionLibraryCodec.Serialize(new([new("Mine", Rectangle())]));
        await f.Load();
        var entry = Assert.Single(f.Main.UserSections.All);
        var vm = Sections(f); vm.SelectForm(SectionEditorType.Rectangle); vm.LoadPreset(entry);
        Assert.True(await vm.ConfirmAsync());
        var installation = SectionInstallation.FromRadians(Math.PI / 2);
        f.Main.Setup.Bending = new SegmentBending.InstalledGeometry(installation);
        CompleteSetup(f.Main); f.Create();
        var session = f.Main.Session!; var revision = session.CurrentRevision; var document = f.Main.Editor!.Document;
        var undo = session.UndoHistory.ToArray(); var redo = session.RedoHistory.ToArray(); bool dirty = session.IsDirty;
        f.Main.EditProject(); vm = Sections(f);
        Assert.Equal(installation, vm.PreviewInstallation);
        var draft = vm.Section; var preview = vm.Preview; var bytes = f.Files.Data["sections"].ToArray();
        f.Dialogs.ConfirmLibraryDelete = outcome != "cancel";
        if (outcome == "error") f.Files.FailWritePath = "sections";

        await vm.DeletePresetAsync(entry);

        Assert.Same(draft, vm.Section); Assert.Same(preview, vm.Preview);
        Assert.Equal("Mine", vm.DisplayName); Assert.Equal(installation, vm.PreviewInstallation);
        Assert.Same(document, f.Main.Editor.Document); Assert.Same(revision, session.CurrentRevision);
        Assert.Equal(undo, session.UndoHistory); Assert.Equal(redo, session.RedoHistory); Assert.Equal(dirty, session.IsDirty);
        if (outcome == "confirm")
        {
            Assert.Empty(f.Main.UserSections.All); Assert.Empty(vm.LibraryEntries); Assert.Null(vm.LibraryError);
            Assert.Empty((await new SectionLibraryStore(f.Files, "sections").LoadAsync()).All);
            Assert.Single(f.Files.Writes);
            Assert.True(await vm.SaveLibraryAsync()); Assert.Equal("Mine", Assert.Single(f.Main.UserSections.All).Name);
        }
        else
        {
            Assert.Same(entry, Assert.Single(f.Main.UserSections.All)); Assert.Single(vm.LibraryEntries);
            Assert.Equal(bytes, f.Files.Data["sections"]); Assert.Empty(f.Files.Writes);
            Assert.Equal(outcome == "error" ? Strings.LibrarySaveFailed : null, vm.LibraryError);
        }
        Assert.True(await vm.ConfirmAsync()); Assert.True(await f.Main.Setup.ConfirmAsync());
        Assert.Equal(document.Section.Area, f.Main.Editor.Document.Section.Area);
        Assert.Equal(document.Segments[0].Bending, f.Main.Editor.Document.Segments[0].Bending);
    }

    [Theory]
    [InlineData(true, "add")] [InlineData(true, "replace")] [InlineData(true, "remove")]
    [InlineData(false, "add")] [InlineData(false, "replace")] [InlineData(false, "remove")]
    public async Task AllLibraryWriteFailuresPreserveActiveStateAndPersistedBytes(bool material, string operation)
    {
        var f = new Fixture();
        f.Files.Data["materials"] = MaterialLibraryCodec.Serialize(new([Entry()]));
        f.Files.Data["sections"] = SectionLibraryCodec.Serialize(new([new("Mine", Rectangle())]));
        await f.Load();
        var oldMaterials = f.Main.UserMaterials; var oldSections = f.Main.UserSections;
        string path = material ? "materials" : "sections"; var bytes = f.Files.Data[path].ToArray();
        f.Files.FailWritePath = path;
        string? error = material ? operation switch
        {
            "add" => await f.Main.SaveMaterialAsync(Entry("Added")),
            "replace" => await f.Main.SaveMaterialAsync(Entry("Renamed"), f.Main.UserMaterials.Find("Mine")),
            _ => await f.Main.DeleteMaterialAsync(f.Main.UserMaterials.Find("Mine")!)
        } : operation switch
        {
            "add" => await f.Main.SaveSectionAsync(new("Added", Rectangle())),
            "replace" => await f.Main.SaveSectionAsync(new("Renamed", Rectangle()), f.Main.UserSections.Find("Mine")),
            _ => await f.Main.DeleteSectionAsync(f.Main.UserSections.Find("Mine")!)
        };
        Assert.NotNull(error); Assert.Same(oldMaterials, f.Main.UserMaterials); Assert.Same(oldSections, f.Main.UserSections);
        Assert.Equal(bytes, f.Files.Data[path]); Assert.Empty(f.Files.Writes); Assert.False(f.Main.IsBusy);
    }

    [Theory]
    [InlineData(true)] [InlineData(false)]
    public async Task SaveFailureRetainsDraftAndCanBeCancelled(bool material)
    {
        var f = new Fixture(); await f.Load();
        f.Files.FailWritePath = material ? "materials" : "sections";
        if (material)
        {
            var editor = NewMaterial(f); var draft = editor.Draft;
            Assert.False(await editor.ConfirmAsync()); Assert.Same(editor, Assert.IsType<MaterialSelectionViewModel>(f.Main.Setup.CurrentStep).Editor);
            Assert.Same(draft, editor.Draft); Assert.True(editor.HasFormError); Assert.Empty(f.Main.UserMaterials.All); editor.CancelCommand.Execute(null); f.Main.Setup.ShowOverview();
        }
        else
        {
            var editor = NewSection(f); var draft = editor.Section;
            Assert.False(await editor.SaveLibraryAsync()); Assert.Same(editor, f.Main.Setup.CurrentStep);
            Assert.Same(draft, editor.Section); Assert.True(editor.HasLibraryError); Assert.Empty(f.Main.UserSections.All);
            Assert.True(await editor.ConfirmAsync());
        }
        Assert.Equal(ProjectSetupPage.Overview, f.Main.Setup.Page); Assert.Empty(f.Files.Writes);
    }

    [Theory]
    [InlineData(true)] [InlineData(false)]
    public async Task PendingWriteKeepsOldStateAndBlocksNavigationAndDuplicateActions(bool material)
    {
        var f = new Fixture(); await f.Load(); var entered = new TaskCompletionSource(); var release = new TaskCompletionSource();
        f.Files.BeforeWrite = (_, _, _) => { entered.TrySetResult(); return release.Task; };
        var old = material ? (object)f.Main.UserMaterials : f.Main.UserSections;
        Task<bool> pending;
        if (material) { var e = NewMaterial(f); pending = e.ConfirmAsync(); }
        else { var e = NewSection(f); pending = e.SaveLibraryAsync(); }
        try
        {
            await WaitFor(entered.Task);
            Assert.True(f.Main.IsBusy); Assert.Same(old, material ? (object)f.Main.UserMaterials : f.Main.UserSections);
            var page = f.Main.Setup.Page; f.Main.Setup.Escape(); Assert.Equal(page, f.Main.Setup.Page);
            Assert.False(await f.Main.NewAsync()); Assert.False(await f.Main.Setup.ConfirmAsync());
            Assert.NotNull(material ? await f.Main.SaveSectionAsync(new("Concurrent", Rectangle())) : await f.Main.SaveMaterialAsync(Entry("Concurrent")));
        }
        finally { release.TrySetResult(); }
        Assert.True(await WaitFor(pending)); Assert.False(f.Main.IsBusy);
        Assert.Equal(material ? ProjectSetupPage.MaterialSelection : ProjectSetupPage.SectionDefinition, f.Main.Setup.Page);
    }

    [Theory]
    [InlineData(0)] [InlineData(1)] [InlineData(2)] [InlineData(3)]
    [InlineData(4)] [InlineData(5)] [InlineData(6)] [InlineData(7)]
    public async Task EveryParametricShapeCanBeConstructedFromDraftAndDomainRejectsInvalidCombination(int kind)
    {
        var f = new Fixture(); await f.Load(); var editor = Sections(f);
        editor.SelectForm((SectionEditorType)kind); Fill(editor);
        Assert.True(editor.HasValidSection); Assert.IsAssignableFrom<IParametricSectionDefinition>(editor.Section);
        Assert.Equal(2, editor.Section!.Axes.Count); Assert.NotEmpty(editor.Area);
        if (editor.Parameters.Any(p => p.Key == "t"))
        {
            var input = editor.Parameters.Single(p => p.Key == "t"); input.PendingText = "500"; input.Commit();
            Assert.False(editor.HasValidSection); Assert.False(await editor.ConfirmAsync());
            input.PendingText = "5"; input.Commit();
            if (editor.RequiresAxisSelection) editor.SelectedAxis = editor.AvailableAxes[0].Value;
        }
        Assert.True(await editor.ConfirmAsync()); Assert.Equal(ProjectSetupPage.Overview, f.Main.Setup.Page);
        Assert.Empty(f.Main.UserSections.All); Assert.Empty(f.Files.Writes);
    }

    [Theory]
    [InlineData(ManualAxisConfiguration.Y)] [InlineData(ManualAxisConfiguration.Z)]
    [InlineData(ManualAxisConfiguration.U)] [InlineData(ManualAxisConfiguration.V)]
    [InlineData(ManualAxisConfiguration.YZ)] [InlineData(ManualAxisConfiguration.UV)]
    public async Task ManualConfigurationsHaveCanonicalAxesAndExactlyOneW(ManualAxisConfiguration config)
    {
        var f = new Fixture(); await f.Load(); var editor = Sections(f);
        editor.SelectForm(SectionEditorType.Manual);
        editor.Configuration = editor.Configurations.Single(c => c.Value == config); Fill(editor);
        var section = Assert.IsType<ManualSectionDefinition>(editor.Section);
        Assert.Equal(config is ManualAxisConfiguration.YZ or ManualAxisConfiguration.UV ? 2 : 1, section.Axes.Count);
        Assert.All(section.Axes, a => Assert.Equal(a.PositiveSectionModulus, a.NegativeSectionModulus));
        Assert.Equal(section.Axes.OrderBy(a => a.AxisDesignation), section.Axes);
        Assert.Equal(6, editor.Configurations.Count);
        var previous = editor.Configuration;
        editor.Configuration = new((ManualAxisConfiguration)99, "invalid");
        Assert.Same(previous, editor.Configuration); Assert.True(await editor.ConfirmAsync());
        Assert.Equal(new SegmentBending.PlanarAxis(section.Axes[0].AxisDesignation), f.Main.Setup.Bending);
    }

    [Fact]
    public void SectionSwitchPreservesAvailableAxisAndFallsBackBeforeReadingProperties()
    {
        // Choosing an axis of a geometric section is the legacy planar contract, which the historical factory still builds.
        var setup = new ProjectSetupViewModel(ProjectSetupMode.Create, null,
            new SegmentBending.PlanarAxis(SectionAxisDesignation.Y), null, _ => { }, () => { });
        setup.Bending = new SegmentBending.PlanarAxis(SectionAxisDesignation.Z); setup.SelectedSection = Rectangle();
        Assert.Equal(new SegmentBending.PlanarAxis(SectionAxisDesignation.Z), setup.Bending);
        setup.SelectedSection = new AngleSectionGeometry(M(.1), M(.2), M(.005), M(0));
        Assert.Equal(new SegmentBending.PlanarAxis(SectionAxisDesignation.U), setup.Bending);
        setup.Bending = new SegmentBending.PlanarAxis(SectionAxisDesignation.V); var old = setup.Inertia;
        setup.SelectedSection = Rectangle(); Assert.Equal(new SegmentBending.PlanarAxis(SectionAxisDesignation.Y), setup.Bending);
        Assert.NotEqual(old, setup.Inertia); Assert.NotEmpty(setup.Modulus);
        setup.SelectedSection = new TSectionGeometry(M(.2), M(.1), M(.005), M(.01), M(0));
        Assert.True(setup.IsAsymmetric); Assert.NotEqual(setup.PositiveModulus, setup.NegativeModulus);
        Assert.Contains("W+ =", setup.Modulus); Assert.Contains("W− =", setup.Modulus);
    }

    [Fact]
    public async Task SectionPresetSaveAndSelectionOnlyChangeProjectOnExplicitApply()
    {
        var f = new Fixture(); await f.Load(); CompleteSetup(f.Main); f.Create(); var snapshot = f.Main.Editor!.Document;
        f.Main.EditProject(); var editor = NewSection(f);
        editor.BeginNameEdit(); editor.PendingName = "My preset"; Assert.True(editor.CommitName());
        Assert.True(await editor.SaveLibraryAsync()); Assert.Single(SectionLibraryCodec.Deserialize(f.Files.Data["sections"]).All);
        Assert.Same(snapshot, f.Main.Editor.Document); Assert.NotEqual("My preset", f.Main.Setup.SectionDisplayName);
        editor.CancelCommand.Execute(null); Assert.Same(snapshot.Section, f.Main.Setup.SelectedSection);
        editor = NewSection(f); editor.LoadPreset(f.Main.UserSections.All.Single());
        Assert.True(await editor.ConfirmAsync()); Assert.Equal("My preset", f.Main.Setup.SectionDisplayName);
        Assert.Same(snapshot, f.Main.Editor.Document);
        Assert.True(await f.Main.Setup.ConfirmAsync()); Assert.Equal("My preset", f.Main.Editor.Document.SectionDisplayName);
        Assert.Contains("My preset", Encoding.UTF8.GetString(ProjectFileCodec.Serialize(f.Main.Session!.CurrentRevision.State)));
    }

    [Theory]
    [InlineData(true)] [InlineData(false)]
    public async Task DamagedLibrariesAreIndependentAndNeverOverwritten(bool material)
    {
        var f = new Fixture(); var corrupt = Encoding.UTF8.GetBytes("{");
        string path = material ? "materials" : "sections"; f.Files.Data[path] = corrupt;
        f.Files.Data[material ? "sections" : "materials"] = material
            ? SectionLibraryCodec.Serialize(new([new("Usable", Rectangle())]))
            : MaterialLibraryCodec.Serialize(new([Entry()]));
        await f.Load();
        Assert.Equal(!material, f.Main.CanSaveMaterials); Assert.Equal(material, f.Main.CanSaveSections);
        if (material)
        {
            // The failure is shown in the file band of the page, by its kind (here: damaged), with its ways out.
            Assert.True(Materials(f).FileNotice!.IsVisible); Assert.True(Materials(f).FileNotice!.IsError);
            Assert.StartsWith(string.Format(SpanDraft.Desktop.Resources.Strings.LibraryDamaged, SpanDraft.Desktop.Resources.Strings.LibraryNounMaterials),
                Materials(f).FileNotice!.Message);
            Assert.Equal(8, Materials(f).BuiltInEntries.Count);
            Assert.Single(f.Main.UserSections.All); var browser = Materials(f); Assert.False(browser.NewCommand.CanExecute(null));
            browser.SelectedEntry = browser.BuiltInEntries[0]; browser.UseSelected();
        }
        else
        {
            Assert.Single(f.Main.UserMaterials.All);
            var e = NewSection(f); Assert.False(await e.SaveLibraryAsync()); Assert.True(e.HasLibraryError); Assert.True(await e.ConfirmAsync());
        }
        Assert.Equal(corrupt, f.Files.Data[path]); Assert.Empty(f.Files.Writes);
    }

    [Fact]
    public async Task BrokenCatalogHasNoFallbackButAllowsOneOffAndOpeningProjects()
    {
        var f = new Fixture(brokenCatalog: true); await f.Load();
        Assert.Null(f.Main.Setup.SelectedMaterial); Assert.True(f.Main.Setup.HasStartupError);
        Assert.False(f.Main.Setup.CanApply); f.Create(); Assert.Null(f.Main.Editor);
        Assert.True(await NewMaterial(f).ConfirmAsync()); Materials(f).UseSelected(); CompleteSetup(f.Main); f.Create(); Assert.NotNull(f.Main.Editor);
        var path = TestPath("independent.spandraft"); f.Files.Data[path] = ProjectFileCodec.Serialize(Regular(State())); f.Dialogs.OpenPath = path;
        f.Dialogs.Leave = LeaveDecision.Discard;
        Assert.True(await f.Main.OpenAsync()); Assert.Equal("Test steel", f.Main.Editor!.Document.Material.Name);
    }

    [Fact]
    public async Task CancelPreservesDocumentDirtyHistoryAndAnalysisWhileApplyCommitsTogether()
    {
        var f = new Fixture(); await f.Load(); CompleteSetup(f.Main); f.Create(); var session = f.Main.Session!;
        session.Commit(session.CurrentRevision.State with { Document = f.Main.Editor!.Document with { Length = M(2) } });
        session.Undo();
        var document = f.Main.Editor!.Document; var revision = session.CurrentRevision;
        var undo = session.UndoHistory.ToArray(); var redo = session.RedoHistory.ToArray();
        var dirty = session.IsDirty; var presentation = f.Main.Editor.Presentation; int calls = f.Analyses;
        f.Main.EditProject(); var setup = f.Main.Setup;
        setup.SelectedMaterial = Entry(); setup.SelectedSection = new AngleSectionGeometry(M(.1), M(.2), M(.005), M(0));
        var turned = new SegmentBending.InstalledGeometry(SectionInstallation.FromRadians(.7));
        setup.Bending = turned; setup.CancelCommand.Execute(null);
        Assert.Same(document, f.Main.Editor.Document); Assert.Same(revision, session.CurrentRevision);
        Assert.Equal(undo, session.UndoHistory); Assert.Equal(redo, session.RedoHistory);
        Assert.Equal(dirty, session.IsDirty); Assert.Same(presentation, f.Main.Editor.Presentation); Assert.Equal(calls, f.Analyses);
        f.Main.EditProject(); setup = f.Main.Setup; setup.SelectedMaterial = Entry();
        setup.SelectedSection = new AngleSectionGeometry(M(.1), M(.2), M(.005), M(0)); setup.Bending = turned;
        Assert.Equal(calls, f.Analyses); setup.ApplyCommand.Execute(null);
        Assert.Same(setup.SelectedMaterial, f.Main.Editor.Document.Material); Assert.Same(setup.SelectedSection, f.Main.Editor.Document.Section);
        Assert.Equal(turned, f.Main.Editor.Document.Segments[0].Bending); Assert.Equal(calls + 1, f.Analyses);
        Assert.Equal(undo.Length + 1, session.UndoHistory.Count); Assert.Empty(session.RedoHistory);
        Assert.True(f.Main.Undo()); Assert.True(revision.State.ContentEquals(session.CurrentRevision.State));
    }

    [Fact]
    public async Task SavedProjectLoadsAndAnalyzesWhenAllLibrariesAndCatalogAreUnavailable()
    {
        var f = new Fixture(); await f.Load(); CompleteSetup(f.Main); f.Create();
        var state = Regular(State()) with { Document = State().Document.WithSection(Rectangle(), SectionAxisDesignation.Z) with { Length = M(1), Material = Entry() } };
        f.Main.Session!.Commit(state); Assert.True(await f.Main.SaveAsync()); var path = f.Main.Session.FilePath!;
        Assert.True(await f.Main.RequestCloseAsync());
        var reopened = new Fixture(brokenCatalog: true);
        reopened.Files.Data["materials"] = Encoding.UTF8.GetBytes("{"); reopened.Files.Data["sections"] = Encoding.UTF8.GetBytes("{");
        reopened.Files.Data[path] = f.Files.Data[path]; reopened.Dialogs.OpenPath = path; await reopened.Load();
        Assert.True(await reopened.Main.OpenAsync()); Assert.True(Regular(state).ContentEquals(reopened.Main.Session!.CurrentRevision.State));
        Assert.True(reopened.Main.Editor!.Presentation.IsSuccess);
        string json = Encoding.UTF8.GetString(reopened.Files.Data[path]);
        foreach (var key in new[] { "presetName", "libraryId", "provenance" })
            Assert.DoesNotContain("\"" + key + "\"", json);
    }

    [Fact]
    public async Task OpenSectionEditorRejectsAffectedUnitChangesAndRetainsTextOnPresentationChange()
    {
        var f = new Fixture(); await f.Load(); var editor = NewSection(f); editor.Parameters[0].PendingText = "100,";
        Assert.False(f.Main.SetResultPresentation(UnitProfile.UnitedStates, 3));
        Assert.Same(editor, f.Main.Setup.CurrentStep); Assert.Equal("100,", editor.Parameters[0].PendingText);
        Assert.True(f.Main.SetResultPresentation(UnitProfile.Default, 5));
        Assert.Equal("100,", editor.Parameters[0].PendingText);
        f.Main.Setup.Escape(); Assert.True(f.Main.SetResultPresentation(UnitProfile.UnitedStates, 3));
    }

    [Theory]
    [InlineData("de-DE", 0)] [InlineData("de-DE", 1)] [InlineData("de-DE", 2)]
    [InlineData("en-US", 0)] [InlineData("en-US", 1)] [InlineData("en-US", 2)]
    public async Task UnchangedInputBuffersPreserveExactSnapshotSiAcrossCulturesAndUnitProfiles(string culture, int profile)
    {
        using var scope = new UiCultureScope(culture);
        var f = new Fixture(); await f.Load();
        Assert.True(f.Main.SetResultPresentation(profile switch { 0 => UnitProfile.Default, 1 => UnitProfile.StructuralEngineering, _ => UnitProfile.UnitedStates }, 3));
        var material = new Material(" Precise ", Pressure.FromPascals(210123456789.12345), Pressure.FromPascals(355123456.78912345), MaterialStrengthType.Re,
            MassDensity.FromKilogramsPerCubicMeter(7800.123456789), PoissonRatio.FromValue(.31234567890123456));
        var manual = new ManualSectionDefinition(Area.FromSquareMeters(.0012345678901234567),
            new(SectionAxisDesignation.U, SecondMomentOfArea.FromMetersToTheFourth(1.2345678901234567e-6), SectionModulus.FromCubicMeters(2.3456789012345678e-5)),
            new(SectionAxisDesignation.V, SecondMomentOfArea.FromMetersToTheFourth(3.4567890123456789e-6), SectionModulus.FromCubicMeters(4.567890123456789e-5)));
        f.Main.Setup.SelectedMaterial = material; f.Main.Setup.SelectedSection = manual; CompleteSetup(f.Main); f.Create(); f.Main.EditProject();
        var selection = Materials(f); Assert.True(selection.SelectedEntry!.IsProject); selection.EditSelectedCommand.Execute(null);
        var materialEditor = Assert.IsType<MaterialEditorViewModel>(Assert.IsType<MaterialSelectionViewModel>(f.Main.Setup.CurrentStep).Editor);
        Assert.Equal(material.Name, materialEditor.Name);
        Assert.Equal(material.YoungsModulus, materialEditor.Draft!.YoungsModulus);
        Assert.Equal(material.YieldStrength, materialEditor.Draft.YieldStrength);
        Assert.Equal(material.Density, materialEditor.Draft.Density); Assert.Equal(material.PoissonRatio, materialEditor.Draft.PoissonRatio);
        Assert.True(await materialEditor.ConfirmAsync()); selection.UseSelected();
        var sectionEditor = Sections(f);
        Assert.Equal(manual.Area, sectionEditor.Section!.Area); Assert.Equal(manual.Axes, sectionEditor.Section.Axes);
        Assert.True(await sectionEditor.ConfirmAsync());
        f.Main.Setup.SelectedSection = new RectangleSection(M(.12345678901234567), M(.23456789012345678));
        Assert.True(await f.Main.Setup.ConfirmAsync()); f.Main.EditProject();
        var geometry = Assert.IsType<RectangleSectionGeometry>(Sections(f).Section);
        Assert.Equal(.12345678901234567, geometry.Width.Meters); Assert.Equal(.23456789012345678, geometry.Height.Meters);
    }

    [Theory]
    [InlineData(0, "0")] [InlineData(1, "-1")] [InlineData(2, "0")] [InlineData(0, "NaN")]
    public async Task InvalidRequiredMaterialValuesCannotBeUsed(int input, string text)
    {
        var f = new Fixture(); await f.Load(); var editor = NewMaterial(f); editor.Inputs[input].Text = text;
        Assert.False(editor.CanConfirm); Assert.True(editor.HasError); Assert.False(await editor.ConfirmAsync());
        Assert.Equal(text, editor.Inputs[input].Text); Assert.Empty(f.Files.Writes);
    }

    [Fact]
    public async Task DuplicateNamesBlockNewMaterialAndPreserveSectionDraft()
    {
        var f = new Fixture(); f.Files.Data["materials"] = MaterialLibraryCodec.Serialize(new([Entry("One-off")]));
        f.Files.Data["sections"] = SectionLibraryCodec.Serialize(new([new("Mine", Rectangle())])); await f.Load();
        var m = NewMaterial(f); m.Name = "one-OFF";
        m.CompleteNameInput(); Assert.True(m.ShowNameError); Assert.False(await m.ConfirmAsync());
        Assert.False(m.CanConfirm); m.CancelCommand.Execute(null); f.Main.Setup.ShowOverview();
        var s = NewSection(f); s.BeginNameEdit(); s.PendingName = "mINE"; s.CommitName();
        Assert.False(s.CanSaveLibrary); Assert.False(await s.SaveLibraryAsync()); Assert.False(s.HasLibraryError);
        Assert.True(await s.ConfirmAsync()); Assert.Empty(f.Files.Writes);
    }

    [Fact]
    public async Task CatalogAndUserLibraryFailuresDoNotPreventRecovery()
    {
        var files = new Files(); var dialogs = new Dialogs();
        var state = State(2) with { Document = State(2).Document with { Length = M(1) } };
        files.Data["materials"] = Encoding.UTF8.GetBytes("{"); files.Data["sections"] = Encoding.UTF8.GetBytes("{");
        var main = new MainWindowViewModel(files: files, dialogs: dialogs, recovery: new(new TestRecoveryStorage()), services: TestServices.Create(materialStore: new(files, "materials"), sectionStore: new(files, "sections"), catalogLoader: () => throw new LibraryFormatException("Injected"))); main.NewCommand.Execute(null);
        await main.Services.InitializeAsync(); main.RestoreProject(new(state, null, Now), RecoverySlot.Project(RecoveryId.New()), null);
        Assert.True(state.ContentEquals(main.Session!.CurrentRevision.State)); Assert.True(main.Editor!.Presentation.IsSuccess);
        Assert.NotNull(main.BuiltInError); Assert.NotNull(main.MaterialLibraryError); Assert.NotNull(main.SectionLibraryError);
        Assert.Equal("{", Encoding.UTF8.GetString(files.Data["materials"])); Assert.Equal("{", Encoding.UTF8.GetString(files.Data["sections"]));
    }

    [Fact]
    public async Task ManualInputUnitsAreProtectedAndTypeSwitchUsesCurrentDimensionUnits()
    {
        var f = new Fixture(); await f.Load(); CompleteSetup(f.Main); var editor = Sections(f);
        editor.SelectForm(SectionEditorType.Manual);
        var profile = UnitProfile.Default.WithUnit(QuantityKind.SectionDimension, UnitCatalog.Inch);
        // The loaded parametric draft also retains input buffers; protect all affected units.
        Assert.False(f.Main.SetResultPresentation(profile, 3));
        Assert.False(f.Main.SetResultPresentation(UnitProfile.Default.WithUnit(QuantityKind.Area, UnitCatalog.SquareInch), 3));
        editor.CancelCommand.Execute(null);
        Assert.True(f.Main.SetResultPresentation(profile, 3));
        editor = Sections(f); editor.SelectForm(SectionEditorType.Rectangle);
        Assert.All(editor.Parameters, p => Assert.Equal(UnitCatalog.Inch, p.Unit));
        Assert.False(f.Main.SetResultPresentation(UnitProfile.Default, 3));
    }

    [Fact]
    public async Task ManualConfigurationChangesPreserveIncompleteAndHiddenAxisBuffers()
    {
        var f = new Fixture(); await f.Load(); var editor = Sections(f);
        editor.SelectForm(SectionEditorType.Manual);
        var area = editor.Parameters.Single(p => p.Key == "A"); area.PendingText = "unfinished";
        var inertia = editor.Parameters.Single(p => p.Key == "IY"); inertia.PendingText = "1e";
        editor.Configuration = editor.Configurations.Single(c => c.Value == ManualAxisConfiguration.YZ);
        Assert.Same(area, editor.Parameters.Single(p => p.Key == "A")); Assert.Same(inertia, editor.Parameters.Single(p => p.Key == "IY"));
        editor.Configuration = editor.Configurations.Single(c => c.Value == ManualAxisConfiguration.UV);
        editor.Configuration = editor.Configurations.Single(c => c.Value == ManualAxisConfiguration.Y);
        Assert.Equal("unfinished", area.PendingText); Assert.Equal("1e", editor.Parameters.Single(p => p.Key == "IY").PendingText);
        Assert.False(editor.CanConfirm); Assert.False(await editor.ConfirmAsync());
    }

    [Theory]
    [InlineData("de-DE", 0)] [InlineData("en-US", 0)]
    [InlineData("de-DE", 1)] [InlineData("en-US", 1)]
    [InlineData("de-DE", 2)] [InlineData("en-US", 2)]
    public void CardAxisSummaryKeepsManualZSelectionAndOnlyMarksEquivalentFullProperties(string culture, int kind)
    {
        using var scope = new UiCultureScope(culture);
        var inertia = SecondMomentOfArea.FromMetersToTheFourth(8e-6);
        var modulus = SectionModulus.FromCubicMeters(.0002);
        var section = new ManualSectionDefinition(Area.FromSquareMeters(.003), new(SectionAxisDesignation.Z, inertia, modulus),
            kind == 0 ? null : new(SectionAxisDesignation.Y, inertia, kind == 1 ? modulus : SectionModulus.FromCubicMeters(.0003)));
        var setup = new ProjectSetupViewModel(ProjectSetupMode.Edit, section, new SegmentBending.PlanarAxis(SectionAxisDesignation.Z), ProjectTemplates.Material, _ => Task.FromResult(true), () => { });
        Assert.Equal(Strings.BendingAxis + " z-z" + (kind == 1 ? " · " + Strings.SectionDefinitionEquivalent : ""), setup.AxisSummary);
        Assert.Equal(new SegmentBending.PlanarAxis(SectionAxisDesignation.Z), setup.Bending);
        setup.ShowSections();
        Assert.Equal(kind == 1, setup.Definition!.AxesEquivalent);
        Assert.Equal(SectionAxisDesignation.Z, setup.Definition.ResultAxis);
        setup.Escape(); Assert.Same(section, setup.SelectedSection); Assert.Equal(new SegmentBending.PlanarAxis(SectionAxisDesignation.Z), setup.Bending);
    }
}
