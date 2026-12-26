using SpanDraft.Core.Beams;
using SpanDraft.Core.Sections;
using SpanDraft.Core.Sections.Parametric;
using SpanDraft.Core.Units;
using SpanDraft.Desktop.Libraries;
using SpanDraft.Desktop.Resources;
using SpanDraft.Desktop.Sections;
using SpanDraft.Desktop.State;
using SpanDraft.Desktop.ViewModels;
using Xunit;
using static SpanDraft.Tests.ProjectTestSupport;

namespace SpanDraft.Tests;

/// <summary>
/// docs/DESKTOP.md#importing-a-cad-section: what happens around the import window. It only hands a finished section over; a new
/// entry, its name and every stored change belong to the editor that asked for it.
/// </summary>
public sealed class ContourImportWorkflowTests
{
    private static ContourSectionDefinition Tube(double width) => new(new RectangularHollowSectionGeometry(Length.FromMillimeters(width),
        Length.FromMillimeters(100), Length.FromMillimeters(4), Length.FromMillimeters(6)).Geometry);

    private static async Task<(MainWindowViewModel Main, SectionLibraryViewModel List, Dialogs Dialogs, Files Files)> Library(params SectionLibraryEntry[] entries)
    {
        var (files, dialogs) = (new Files(), new Dialogs { DiscardDraft = true });
        var main = new MainWindowViewModel(files: files, dialogs: dialogs, services: TestServices.Create(sectionStore: new(files, "sections")));
        await main.Services.InitializeAsync();
        foreach (var entry in entries) Assert.Null(await main.SaveSectionAsync(entry));
        files.Writes.Clear();
        main.OpenLibrary(true);
        return (main, Assert.IsType<SectionLibraryViewModel>(main.CurrentViewModel), dialogs, files);
    }

    private static void Answer(Dialogs dialogs, ContourSectionDefinition? section, string? name = "8080") =>
        dialogs.Import = () => Task.FromResult(section is null ? null : new ImportedSection(section, name));

    [Fact]
    public async Task AnImportedSectionStartsAsADraftWithTheFileNameAndIsStoredOnlyBySaving()
    {
        var (main, list, dialogs, files) = await Library();
        var tube = Tube(60);
        Answer(dialogs, tube);
        await list.StartImportAsync();

        var editor = list.Editor!;
        Assert.True(editor.IsContour && list.IsLibraryDraft);
        Assert.Same(tube, editor.Section);
        Assert.Equal(("8080", true), (editor.DisplayName, editor.HasCustomName));
        Assert.Equal((Strings.CadImportExtent, "60 × 100 mm", "1"), (Strings.CadImportExtent, editor.ContourExtent!.Replace(SectionDisplay.NoBreakSpace, " "), editor.ContourHoles));
        // The section exists nowhere else, so leaving must ask; there is no earlier state to return to.
        Assert.True(editor.HasPendingChanges);
        Assert.False(editor.CanUndo);
        Assert.Empty(files.Writes);
        Assert.Empty(main.UserSections.All);

        editor.SetFavorite(true);
        Assert.True(await editor.ConfirmAsync());
        var entry = Assert.Single(main.UserSections.All);
        Assert.Equal(("8080", true, false), (entry.Name, entry.IsFavorite, entry.IsAutomaticName));
        Assert.True(ProjectState.SectionContentEquals(tube, entry.Section));
        Assert.Null(list.Editor);
    }

    [Fact]
    public async Task ACancelledImportOrDraftLeavesTheLibraryAsItWas()
    {
        var (main, list, dialogs, files) = await Library(new SectionLibraryEntry("A", new CircleSectionGeometry(Length.FromMillimeters(30))));
        Answer(dialogs, null);
        await list.StartImportAsync();
        Assert.Null(list.Editor);
        Assert.False(main.IsBusy);

        Answer(dialogs, Tube(60));
        await list.StartImportAsync();
        list.Editor!.RequestBack!();
        Assert.NotEmpty(dialogs.DraftQuestions);
        Assert.Null(list.Editor);
        Assert.Equal("A", Assert.Single(main.UserSections.All).Name);
        Assert.Empty(files.Writes);
    }

    [Fact]
    public async Task ATakenNameIsReportedAndAFileWithoutANameGetsTheDesignation()
    {
        using var culture = new UiCultureScope("de-DE");
        var (_, list, dialogs, _) = await Library(new SectionLibraryEntry("8080", new CircleSectionGeometry(Length.FromMillimeters(30))));
        Answer(dialogs, Tube(60));
        await list.StartImportAsync();
        Assert.Equal(Strings.LibraryNameTaken, list.Editor!.NameMessage);
        Assert.False(list.Editor.ConfirmCommand.CanExecute(null));
        list.Editor.RequestBack!();

        Answer(dialogs, Tube(60), name: null);
        await list.StartImportAsync();
        Assert.Equal("Konturprofil 60 × 100 mm", list.Editor!.DisplayName);
        Assert.True(list.Editor.CanConfirm && list.Editor.HasPendingChanges);
    }

    [Fact]
    public async Task TheWindowIsLockedWhileTheImportIsOpen()
    {
        var (main, list, dialogs, _) = await Library(new SectionLibraryEntry("A", Tube(50)));
        var open = new TaskCompletionSource<ImportedSection?>();
        int imports = 0;
        dialogs.Import = () => { imports++; return open.Task; };
        var running = list.StartImportAsync();
        // Busy is what a second import, another page, closing the window and quitting the application all check.
        Assert.True(main.IsWorkspaceBusy);
        Assert.False(list.CanStartNew);
        await list.StartImportAsync();
        main.CloseLibrary();
        Assert.Equal(1, imports);
        Assert.Same(list, main.CurrentViewModel);

        open.SetResult(new(Tube(60), "8080"));
        await running;
        Assert.False(main.IsWorkspaceBusy);
        Assert.Equal("8080", list.Editor!.DisplayName);
    }

    [Fact]
    public async Task ImportingAgainReplacesOnlyTheGeometryOfAnEntryAsOneStep()
    {
        var (main, list, dialogs, _) = await Library(new SectionLibraryEntry("Schiene", Tube(60)));
        var original = main.UserSections.Find("Schiene")!;
        Assert.True((await main.Services.Sections.SetFavoriteAsync(original, true)).Succeeded);
        main.EditTemplate(main.UserSections.Find("Schiene"));
        var editor = list.Editor!;
        var corrected = Tube(62);

        Answer(dialogs, null);
        Assert.True(editor.ReimportCommand.CanExecute(null));
        await editor.ReimportAsync();
        Assert.False(editor.HasPendingChanges || editor.CanUndo);

        Answer(dialogs, corrected, "Ganz anderer Name");
        await editor.ReimportAsync();
        Assert.Same(corrected, editor.Section);
        Assert.Equal(.062, editor.Preview!.Width, 12);
        Assert.Equal(("Schiene", true, true), (editor.DisplayName, editor.IsFavorite, editor.HasPendingChanges));
        Assert.True(editor.Undo());
        Assert.True(ProjectState.SectionContentEquals(Tube(60), editor.Section!));
        Assert.False(editor.CanUndo || editor.HasPendingChanges);
        Assert.True(editor.Redo());
        Assert.Same(corrected, editor.Section);

        // The library changes with the save, not before.
        Assert.True(ProjectState.SectionContentEquals(Tube(60), main.UserSections.Find("Schiene")!.Section));
        Assert.True(await editor.ConfirmAsync());
        var saved = Assert.Single(main.UserSections.All);
        Assert.Equal(("Schiene", true), (saved.Name, saved.IsFavorite));
        Assert.True(ProjectState.SectionContentEquals(corrected, saved.Section));
    }

    [Fact]
    public async Task ImportingAgainInAProjectKeepsTheInstallationThatAnotherSectionLoses()
    {
        var dialogs = new Dialogs();
        var main = new MainWindowViewModel(dialogs: dialogs);
        main.NewCommand.Execute(null);
        Assert.True(main.Setup.PickSection(Tube(60), "8080"));
        var turned = SectionInstallation.FromParts(1, .1234567890123);
        main.Setup.Bending = new SegmentBending.InstalledGeometry(turned);
        main.Setup.ShowSections();
        var editor = main.Setup.Definition!;

        Answer(dialogs, Tube(62));
        await editor.ReimportAsync();
        Assert.Equal(turned, editor.PreviewInstallation);
        Assert.True(editor.LoadTemplate(Tube(80), "Other"));
        Assert.Equal(SectionInstallation.Zero, editor.PreviewInstallation);
        // Another section imported in the place of this one follows it, not the opened one.
        Answer(dialogs, Tube(82));
        await editor.ReimportAsync();
        Assert.Equal(SectionInstallation.Zero, editor.PreviewInstallation);
        Assert.True(editor.Undo() && editor.Undo());
        Assert.Equal((turned, "8080"), (editor.PreviewInstallation!.Value, editor.DisplayName));

        Assert.True(await editor.ConfirmAsync());
        Assert.Equal(turned, Assert.IsType<SegmentBending.InstalledGeometry>(main.Setup.Bending).Installation);
        Assert.True(ProjectState.SectionContentEquals(Tube(62), main.Setup.SelectedSection!));
        Assert.Equal("8080", main.Setup.SectionDisplayName);
    }

    [Fact]
    public void OnlyAContourCanBeImportedAgain()
    {
        var editor = new SectionDefinitionViewModel { ImportSection = () => Task.FromResult<ImportedSection?>(new(Tube(60), "A")) };
        editor.SelectForm(SectionEditorType.Rectangle);
        Assert.False(editor.ReimportCommand.CanExecute(null));
        Assert.False(editor.ReplaceContour(Tube(60)));
        Assert.Null(editor.ContourExtent);
        Assert.True(editor.LoadTemplate(Tube(60), "A"));
        Assert.True(editor.ReimportCommand.CanExecute(null));
    }
}
