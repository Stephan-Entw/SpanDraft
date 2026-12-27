using System.Reflection;
using Avalonia.Platform.Storage;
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

    /// <summary>A chosen file. The page reports that it cannot be read; the tests hand over their own section.</summary>
    public class ChosenFile : DispatchProxy
    {
        internal static IStorageFile Create() => DispatchProxy.Create<IStorageFile, ChosenFile>();
        protected override object? Invoke(MethodInfo? method, object?[]? args) => method!.Name switch
        {
            "get_Name" => "8080.dxf",
            nameof(IStorageFile.OpenReadAsync) => Task.FromException<Stream>(new IOException("unreadable")),
            _ => null
        };
    }

    /// <summary>Runs an import that the user finishes with <paramref name="section"/>, or cancels without one.</summary>
    private static async Task Import(MainWindowViewModel main, Dialogs dialogs, Func<Task> start, ContourSectionDefinition? section, string? name = "8080")
    {
        dialogs.Drawing = () => Task.FromResult<IStorageFile?>(ChosenFile.Create());
        var running = start();
        Assert.True(main.IsImportOpen);
        if (section is null) await main.CancelImportAsync(); else main.CadImport!.Adopt!(new(section, name));
        await running;
        Assert.False(main.IsImportOpen);
    }

    [Fact]
    public async Task AnImportedSectionStartsAsADraftWithTheFileNameAndIsStoredOnlyBySaving()
    {
        var (main, list, dialogs, files) = await Library();
        var tube = Tube(60);
        await Import(main, dialogs, list.StartImportAsync, tube);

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
        await Import(main, dialogs, list.StartImportAsync, null);
        Assert.Null(list.Editor);
        Assert.False(main.IsBusy);

        await Import(main, dialogs, list.StartImportAsync, Tube(60));
        await list.Editor!.RequestBack!();
        Assert.NotEmpty(dialogs.DraftQuestions);
        Assert.Null(list.Editor);
        Assert.Equal("A", Assert.Single(main.UserSections.All).Name);
        Assert.Empty(files.Writes);
    }

    [Fact]
    public async Task ATakenNameIsReportedAndAFileWithoutANameGetsTheDesignation()
    {
        using var culture = new UiCultureScope("de-DE");
        var (main, list, dialogs, _) = await Library(new SectionLibraryEntry("8080", new CircleSectionGeometry(Length.FromMillimeters(30))));
        await Import(main, dialogs, list.StartImportAsync, Tube(60));
        Assert.Equal(Strings.LibraryNameTaken, list.Editor!.NameMessage);
        Assert.False(list.Editor.ConfirmCommand.CanExecute(null));
        await list.Editor.RequestBack!();

        await Import(main, dialogs, list.StartImportAsync, Tube(60), name: null);
        Assert.Equal("Konturprofil 60 × 100 mm", list.Editor!.DisplayName);
        Assert.True(list.Editor.CanConfirm && list.Editor.HasPendingChanges);
    }

    [Fact]
    public async Task ACancelledFileChoiceOpensNothingAndTheWindowIsBusyOnlyDuringTheChoice()
    {
        var (main, list, dialogs, _) = await Library();
        var choice = new TaskCompletionSource<IStorageFile?>();
        dialogs.Drawing = () => choice.Task;
        var running = list.StartImportAsync();
        Assert.True(main.IsWorkspaceBusy);
        Assert.False(main.IsImportOpen);
        choice.SetResult(null);
        await running;
        Assert.False(main.IsWorkspaceBusy || main.IsImportOpen);
        Assert.Null(list.Editor);
    }

    [Fact]
    public async Task TheOpenImportIsTheActivePageAndOffersNothingOfTheOthers()
    {
        var (main, list, dialogs, _) = await Library(new SectionLibraryEntry("A", Tube(50)));
        dialogs.Drawing = () => Task.FromResult<IStorageFile?>(ChosenFile.Create());
        var running = list.StartImportAsync();
        Assert.Equal(MainWorkspaceKind.CadImport, main.Workspace);
        // An open page is no running operation: the window can be closed and the application quit, with their own question.
        Assert.False(main.IsWorkspaceBusy);
        Assert.Same(list, main.CurrentViewModel);
        Assert.False(main.CanNewProject || main.CanOpenProject || main.CanSaveProject || main.CanCloseProject || main.CanReport || main.CanUndo || main.CanRedo);
        Assert.False(main.ProfilesCommand.CanExecute(null) || main.MaterialsCommand.CanExecute(null) || main.InformationCommand.CanExecute(null));
        // A second import does not start over the first.
        await list.StartImportAsync();
        Assert.False(running.IsCompleted);

        main.CadImport!.Adopt!(new(Tube(60), "8080"));
        await running;
        Assert.Equal(MainWorkspaceKind.SectionDefinition, main.Workspace);
        Assert.Equal("8080", list.Editor!.DisplayName);
    }

    [Fact]
    public async Task TheEndOfTheWindowEndsAnOpenImportWithoutAResult()
    {
        var (main, list, dialogs, _) = await Library();
        dialogs.Drawing = () => Task.FromResult<IStorageFile?>(ChosenFile.Create());
        var running = list.StartImportAsync();
        main.Dispose();
        await running;
        Assert.Null(list.Editor);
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

                Assert.True(editor.ReimportCommand.CanExecute(null));
        await Import(main, dialogs, editor.ReimportAsync, null);
        Assert.False(editor.HasPendingChanges || editor.CanUndo);

        await Import(main, dialogs, editor.ReimportAsync, corrected, "Ganz anderer Name");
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

        await Import(main, dialogs, editor.ReimportAsync, Tube(62));
        Assert.Equal(turned, editor.PreviewInstallation);
        Assert.True(editor.LoadTemplate(Tube(80), "Other"));
        Assert.Equal(SectionInstallation.Zero, editor.PreviewInstallation);
        // Another section imported in the place of this one follows it, not the opened one.
        await Import(main, dialogs, editor.ReimportAsync, Tube(82));
        Assert.Equal(SectionInstallation.Zero, editor.PreviewInstallation);
        Assert.True(editor.Undo() && editor.Undo());
        Assert.Equal((turned, "8080"), (editor.PreviewInstallation!.Value, editor.DisplayName));

        Assert.True(await editor.ConfirmAsync());
        Assert.Equal(turned, Assert.IsType<SegmentBending.InstalledGeometry>(main.Setup.Bending).Installation);
        Assert.True(ProjectState.SectionContentEquals(Tube(62), main.Setup.SelectedSection!));
        Assert.Equal("8080", main.Setup.SectionDisplayName);
    }

    [Fact]
    public async Task AnImportForASegmentOpensTheEditorAndChangesOnlyThatSegmentWhenConfirmed()
    {
        var (files, dialogs) = (new Files(), new Dialogs());
        var main = new MainWindowViewModel(files: files, dialogs: dialogs, services: TestServices.Create(sectionStore: new(files, "sections")));
        await main.Services.InitializeAsync();
        main.NewCommand.Execute(null);
        var setup = main.Setup;
        var round = new CircleSectionGeometry(Length.FromMillimeters(30));
        setup.SelectedSection = round;
        setup.AddSegmentCommand.Execute(null);
        setup.SelectedSegmentIndex = 1;
        setup.SelectedSection = new RectangleSectionGeometry(Length.FromMillimeters(20), Length.FromMillimeters(40));
        var turned = new SegmentBending.InstalledGeometry(SectionInstallation.QuarterTurn);
        setup.Bending = turned;
        var before = setup.SelectedSection;

        await Import(main, dialogs, setup.ImportSectionAsync, null);
        Assert.True(setup.IsOverview);
        Assert.Same(before, setup.SelectedSection);

        // Leaving the editor also leaves the segment as it was.
        await Import(main, dialogs, setup.ImportSectionAsync, Tube(60));
        Assert.True(setup.IsSectionDefinition);
        Assert.Equal((true, "8080", false), (setup.Definition!.IsContour, setup.Definition.DisplayName, setup.Definition.CanUndo));
        setup.Escape();
        Assert.Same(before, setup.SelectedSection);

        await Import(main, dialogs, setup.ImportSectionAsync, Tube(60));
        Assert.Same(before, setup.SelectedSection);
        Assert.True(await setup.Definition!.ConfirmAsync());
        Assert.True(setup.IsOverview);
        Assert.Equal((1, "8080"), (setup.SelectedSegmentIndex, setup.SectionDisplayName));
        Assert.True(ProjectState.SectionContentEquals(Tube(60), setup.SelectedSection!));
        Assert.Equal(new SegmentBending.InstalledGeometry(SectionInstallation.Zero), setup.Bending);
        setup.SelectedSegmentIndex = 0;
        Assert.Same(round, setup.SelectedSection);
        setup.SelectedSegmentIndex = 1;
        Assert.Empty(main.UserSections.All);

        // The same definition imported once more is no new one and stays installed; another one starts upright.
        setup.Bending = turned;
        await Import(main, dialogs, setup.ImportSectionAsync, Tube(60), "Again");
        Assert.Equal(("Again", turned.Installation), (setup.Definition!.DisplayName, setup.Definition.PreviewInstallation!.Value));
        setup.Escape();
        await Import(main, dialogs, setup.ImportSectionAsync, Tube(62));
        Assert.Equal(SectionInstallation.Zero, setup.Definition!.PreviewInstallation);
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
