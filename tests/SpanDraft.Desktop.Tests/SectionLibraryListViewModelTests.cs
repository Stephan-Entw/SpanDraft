using SpanDraft.Core.Sections;
using SpanDraft.Core.Sections.Parametric;
using SpanDraft.Core.Units;
using SpanDraft.Desktop.Libraries;
using SpanDraft.Desktop.Resources;
using SpanDraft.Desktop.ViewModels;
using Xunit;
using static SpanDraft.Tests.ProjectTestSupport;

namespace SpanDraft.Tests;

/// <summary>Selection identity, filter follow-up rules and group/favorite operations of the library page.</summary>
[Collection("Avalonia")]
public sealed class SectionLibraryListViewModelTests
{
    private static Length Mm(double v) => Length.FromMillimeters(v);

    private static async Task<(MainWindowViewModel Main, SectionLibraryViewModel Library)> OpenAsync(params string[] names) =>
        await OpenAsync(new Dialogs(), names);

    private static async Task<(MainWindowViewModel Main, SectionLibraryViewModel Library)> OpenAsync(Dialogs dialogs, params string[] names)
    {
        var files = new Files();
        var main = new MainWindowViewModel(files: files, dialogs: dialogs, services: TestServices.Create(materialStore: new(files, "materials"), sectionStore: new(files, "sections")));
        await main.Services.InitializeAsync();
        double size = 10;
        foreach (var name in names) Assert.Null(await main.SaveSectionAsync(new(name, new RectangleSectionGeometry(Mm(size += 10), Mm(size)))));
        main.OpenLibrary(true);
        return (main, Assert.IsType<SectionLibraryViewModel>(main.CurrentViewModel));
    }

    private static void ExpandAll(SectionLibraryViewModel library)
    {
        foreach (var header in library.Rows.Where(r => r.IsHeader && !r.Expanded).ToList()) library.ToggleBlock(header.BlockKey);
    }

    private static SectionListRow Entry(SectionLibraryViewModel library, string name, string? block = null) =>
        library.Rows.First(r => r.Choice is { IsProject: false } c && c.Entry.Name == name && (block is null || r.BlockKey == block));

    [Fact]
    public async Task SelectionSurvivesRefreshAndIsClearedWhenTheEntryIsFilteredOut()
    {
        using var environment = new DesktopControlEnvironment();
        var (_, library) = await OpenAsync("Alpha", "Beta");
        ExpandAll(library);
        library.SelectedRow = Entry(library, "Beta");
        library.Refresh();
        Assert.Equal("Beta", library.Selected!.Entry.Name);
        library.Search = "alpha"; // Beta is no longer listed: nothing else is selected automatically
        Assert.Null(library.Selected);
        Assert.False(library.HasSelection);
        library.Search = "";
        Assert.Null(library.Selected);
    }

    [Fact]
    public async Task TheListControlClearingItsSelectionWhenRowsAreReplacedDoesNotDropTheSelectedEntry()
    {
        var (_, library) = await OpenAsync("A", "B");
        ExpandAll(library);
        library.Selected = Entry(library, "B").Choice;
        Assert.NotNull(library.Selected);
        // What the bound ListBox reports after Rows were replaced by a mutation.
        library.SelectedRow = null;
        Assert.Equal("B", library.Selected?.Entry.Name);
        library.Selected = null; // an explicit clear still works
        Assert.Null(library.Selected);
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("en-US")]
    public async Task FavoriteAppearsInFavoritesAndStaysInItsGroupWithoutChangingTheCount(string language)
    {
        using var environment = new DesktopControlEnvironment();
        using var culture = new UiCultureScope(language);
        var (_, library) = await OpenAsync("Alpha", "Beta");
        ExpandAll(library);
        library.SelectedRow = Entry(library, "Alpha");
        Assert.True(await library.ToggleFavoriteAsync(library.Selected!));
        ExpandAll(library);
        Assert.Equal(2, library.Rows.Count(r => r.Choice is { IsProject: false } c && c.Entry.Name == "Alpha"));
        Assert.Equal("Alpha", library.Selected!.Entry.Name);
        Assert.Equal(string.Format(Strings.SectionLibraryCount, 2), library.CountText);
        Assert.Equal(2, library.Entries.Count);
    }

    [Fact]
    public async Task RemovingTheLastFavoriteResetsAnActiveFavoritesFilter()
    {
        using var environment = new DesktopControlEnvironment();
        var (_, library) = await OpenAsync("Alpha");
        ExpandAll(library);
        await library.ToggleFavoriteAsync(Entry(library, "Alpha").Choice!);
        library.SelectedGroupFilter = library.GroupFilters.Single(f => f.Key == "favorites");
        ExpandAll(library);
        await library.ToggleFavoriteAsync(Entry(library, "Alpha").Choice!);
        Assert.Null(library.SelectedGroupFilter.Key);
        Assert.Single(library.Entries);
    }

    [Fact]
    public async Task RenamingAFilteredGroupMakesTheFilterAndTheExpansionFollow()
    {
        using var environment = new DesktopControlEnvironment();
        var dialogs = new Dialogs();
        var (_, library) = await OpenAsync(dialogs, "Alpha", "Beta");
        ExpandAll(library);
        await library.MoveToGroupAsync(Entry(library, "Alpha").Choice!, new SectionGroupTarget.New("Erste"));
        await library.MoveToGroupAsync(Entry(library, "Beta").Choice!, new SectionGroupTarget.New("Zweite"));
        library.SelectedGroupFilter = library.GroupFilters.Single(f => f.Key == "user:Erste");
        ExpandAll(library);
        dialogs.GroupNameAnswer = "Erste neu";
        Assert.True(await library.RenameGroupAsync(library.Rows.Single(r => r.IsHeader && r.BlockKey == "user:Erste")));
        Assert.Equal("Erste", Assert.Single(dialogs.GroupNamePrompts).Initial);
        Assert.Equal("user:Erste neu", library.SelectedGroupFilter.Key);
        Assert.True(library.IsExpanded("user:Erste neu"));
        Assert.Equal("Alpha", Assert.Single(library.Entries).Entry.Name);
    }

    [Fact]
    public async Task MovingAFilteredGroupDoesNotChangeTheFilter()
    {
        using var environment = new DesktopControlEnvironment();
        var (_, library) = await OpenAsync("Alpha", "Beta");
        ExpandAll(library);
        await library.MoveToGroupAsync(Entry(library, "Alpha").Choice!, new SectionGroupTarget.New("Erste"));
        await library.MoveToGroupAsync(Entry(library, "Beta").Choice!, new SectionGroupTarget.New("Zweite"));
        library.SelectedGroupFilter = library.GroupFilters.Single(f => f.Key == "user:Zweite");
        Assert.True(await library.MoveGroupAsync(library.Rows.Single(r => r.IsHeader && r.BlockKey == "user:Zweite"), SectionGroupMove.Earlier));
        Assert.Equal("user:Zweite", library.SelectedGroupFilter.Key);
        Assert.Equal(["Zweite", "Erste"], library.OwnGroups.Select(g => g.Name));
    }

    [Fact]
    public async Task DeletingTheFilteredGroupResetsTheFilterAndKeepsTheEntries()
    {
        using var environment = new DesktopControlEnvironment();
        var dialogs = new Dialogs();
        var (main, library) = await OpenAsync(dialogs, "Alpha");
        ExpandAll(library);
        await library.MoveToGroupAsync(Entry(library, "Alpha").Choice!, new SectionGroupTarget.New("Weg"));
        library.SelectedGroupFilter = library.GroupFilters.Single(f => f.Key == "user:Weg");
        var header = library.Rows.Single(r => r.IsHeader && r.BlockKey == "user:Weg");
        dialogs.ConfirmGroupDelete = false;
        Assert.True(await library.DeleteGroupAsync(header)); // declined: nothing happens, no error
        Assert.Single(main.UserSections.Groups);
        Assert.Equal("user:Weg", library.SelectedGroupFilter.Key);
        dialogs.ConfirmGroupDelete = true;
        Assert.True(await library.DeleteGroupAsync(header));
        Assert.Equal(("Weg", 1), dialogs.GroupDeleteQuestions[^1]);
        Assert.Empty(main.UserSections.Groups);
        Assert.Null(library.SelectedGroupFilter.Key);
        Assert.Null(main.UserSections.Find("Alpha")!.GroupName);
    }

    [Fact]
    public async Task StaleGroupInstanceIsReportedAndNothingChanges()
    {
        using var environment = new DesktopControlEnvironment();
        var (main, library) = await OpenAsync("Alpha");
        ExpandAll(library);
        await library.MoveToGroupAsync(Entry(library, "Alpha").Choice!, new SectionGroupTarget.New("Alt"));
        var stale = main.UserSections.Groups[0];
        Assert.Null(await main.RenameSectionGroupAsync(stale, "Neu"));
        Assert.Equal(Desktop.Resources.Strings.GroupChangedConflict, await main.RenameSectionGroupAsync(stale, "Nochmal"));
        Assert.Equal("Neu", main.UserSections.Groups[0].Name);
        Assert.Equal(Desktop.Resources.Strings.GroupOrderChanged, await main.MoveSectionGroupAsync(main.UserSections.Groups[0], SectionGroupMove.Later, [stale]));
    }

    [Fact]
    public async Task DropTargetsAreOwnGroupsAndTheEntrysOwnShapeGroupOnly()
    {
        using var environment = new DesktopControlEnvironment();
        var (_, library) = await OpenAsync("Alpha", "Beta");
        await library.MoveToGroupAsync(Entry(library, "Alpha").Choice!, new SectionGroupTarget.New("Eigen"));
        ExpandAll(library);
        var alpha = Entry(library, "Alpha").Choice!;
        var beta = Entry(library, "Beta").Choice!;
        var own = library.Rows.Single(r => r.IsHeader && r.BlockKey == "user:Eigen");
        var shape = library.Rows.Single(r => r.IsHeader && r.BlockKey == $"shape:{SectionEditorType.Rectangle}");
        Assert.IsType<SectionGroupTarget.Existing>(library.DropTargetFor(beta, own));
        Assert.Null(library.DropTargetFor(alpha, own));                       // already a member
        Assert.Same(SectionGroupTarget.Shape, library.DropTargetFor(alpha, shape)); // removes the assignment
        Assert.Null(library.DropTargetFor(beta, shape));                      // already by shape
        Assert.Null(library.DropTargetFor(beta, library.Rows.FirstOrDefault(r => r.GroupKind == SectionGroupKind.Favorites) ?? own with { GroupKind = SectionGroupKind.Favorites }));
        Assert.True(await library.MoveToGroupAsync(beta, library.DropTargetFor(beta, own)!));
        Assert.Equal("Eigen", Assert.IsType<SectionLibraryViewModel>(library).Entries.Single(c => c.Entry.Name == "Beta").Entry.GroupName);
    }

    [Fact]
    public async Task TheTypedLibrarySavePathSetsNameDefinitionGroupAndFavoriteInOneStepWhileTheOldPathKeepsMetadata()
    {
        var (main, _) = await OpenAsync("A");
        var section = new RectangleSectionGeometry(Mm(55), Mm(66));
        Assert.Null(await main.SaveLibraryEntryAsync("N", section, new SectionGroupTarget.New("G"), isFavorite: true));
        var created = main.UserSections.Find("N")!;
        Assert.True(created.IsFavorite); Assert.Equal("G", created.GroupName);

        // A complete edit changes everything against the original the session started from.
        var changed = new RectangleSectionGeometry(Mm(77), Mm(88));
        Assert.Null(await main.SaveLibraryEntryAsync("N2", changed, SectionGroupTarget.Shape, isFavorite: false, created));
        Assert.Null(main.UserSections.Find("N"));
        var edited = main.UserSections.Find("N2")!;
        Assert.False(edited.IsFavorite); Assert.Null(edited.GroupName);

        // A stale original is a conflict and changes nothing.
        Assert.NotNull(await main.SaveLibraryEntryAsync("N3", changed, SectionGroupTarget.Shape, false, created));
        Assert.Null(main.UserSections.Find("N3"));

        // The definition-only path of existing callers keeps group and favorite.
        Assert.Null(await main.SetSectionFavoriteAsync(edited, true));
        Assert.Null(await main.SaveSectionAsync(new("N2", new RectangleSectionGeometry(Mm(99), Mm(98))), main.UserSections.Find("N2")));
        Assert.True(main.UserSections.Find("N2")!.IsFavorite);
    }

    private static void ChangeHeight(SectionDefinitionViewModel editor, string text)
    {
        var h = editor.Parameters.Single(p => p.Key == "h"); h.PendingText = text; Assert.True(h.Commit());
    }

    [Fact]
    public async Task LeavingAnEditingSessionAsksOnceOnlyWhenTheDraftChangedAndNeverWhileSaving()
    {
        var dialogs = new Dialogs { DiscardDraft = false };
        var (main, library) = await OpenAsync(dialogs, "A", "B");
        ExpandAll(library);
        library.Selected = Entry(library, "A").Choice;

        // Unchanged draft: leaving needs no question.
        main.EditTemplate(library.Selected!.Entry);
        Assert.True(library.IsEditing);
        Assert.True(await library.TryLeaveEditAsync());
        Assert.False(library.IsEditing); Assert.Empty(dialogs.DraftQuestions);

        // Changed draft: one question; "no" keeps the session and the draft.
        main.EditTemplate(library.Selected!.Entry);
        var editor = library.Editor!;
        ChangeHeight(editor, "77");
        Assert.False(await library.TryLeaveEditAsync());
        Assert.Single(dialogs.DraftQuestions); Assert.Same(editor, library.Editor);
        Assert.True(editor.HasPendingChanges);

        // Closing the library goes through the same question; "yes" ends session and library.
        dialogs.DiscardDraft = true;
        Assert.True(await main.CloseLibraryAsync());
        Assert.Equal(2, dialogs.DraftQuestions.Count);
        Assert.False(main.IsLibraryOpen);
    }

    [Fact]
    public async Task ChangingTheEntryOrStartingNewDuringASessionLeavesItFirstAndKeepsItOnRefusal()
    {
        var dialogs = new Dialogs { DiscardDraft = false };
        var (main, library) = await OpenAsync(dialogs, "A", "B");
        ExpandAll(library);
        library.Selected = Entry(library, "A").Choice;
        main.EditTemplate(library.Selected!.Entry);
        ChangeHeight(library.Editor!, "77");

        library.SelectedRow = Entry(library, "B");
        await Task.Yield();
        Assert.Equal("A", library.Selected!.Entry.Name);       // refused: nothing moved
        Assert.True(library.IsEditing);

        dialogs.DiscardDraft = true;
        library.SelectedRow = Entry(library, "B");
        await Task.Delay(50, TestContext.Current.CancellationToken);
        Assert.Equal("B", library.Selected!.Entry.Name);
        Assert.False(library.IsEditing);
        Assert.Equal(2, dialogs.DraftQuestions.Count);
    }

    [Fact]
    public async Task AnExternalChangeNeverReplacesTheDraftAndTheSessionKeepsItsExpectedOriginal()
    {
        var (main, library) = await OpenAsync("A");
        ExpandAll(library);
        var original = Entry(library, "A").Choice!.Entry;
        library.Selected = Entry(library, "A").Choice;
        main.EditTemplate(original);
        ChangeHeight(library.Editor!, "77");
        Assert.Null(await main.SetSectionFavoriteAsync(original, true));       // someone else changes the entry meanwhile
        Assert.Same(original, library.Session!.Original);
        Assert.True(library.Editor!.HasPendingChanges);
        Assert.Equal(.077, library.Editor.Parameters.Single(p => p.Key == "h").ConfirmedValue!.Value, 9);
        // Saving against the expected original is now a conflict and the editor stays open.
        Assert.False(await library.Editor.ConfirmAsync());
        Assert.True(library.IsEditing);
    }

    private static void SetDimension(SectionDefinitionViewModel editor, string key, string text)
    {
        var input = editor.Parameters.Single(p => p.Key == key); input.PendingText = text; Assert.True(input.Commit());
    }

    [Fact]
    public async Task WhileASessionIsOpenNewMutationsAndSortChangesAreLockedButSearchAndFiltersWork()
    {
        var (main, library) = await OpenAsync("A", "B");
        ExpandAll(library);
        library.Selected = Entry(library, "A").Choice;
        var choice = library.Selected!;
        main.EditTemplate(choice.Entry);
        Assert.False(library.NewCommand.CanExecute(null)); Assert.False(library.CreateCommand.CanExecute(null));
        Assert.False(library.EditCommand.CanExecute(null)); Assert.False(library.CopyCommand.CanExecute(null)); Assert.False(library.DeleteCommand.CanExecute(null));
        Assert.False(library.CanMutate);
        Assert.False(await library.ToggleFavoriteAsync(choice));
        Assert.False(await library.MoveToGroupAsync(choice, new SectionGroupTarget.New("X")));
        Assert.Null(library.DropTargetFor(choice, library.Rows.First(r => r.IsHeader)));
        var column = library.SortColumn; library.SortBy(SectionListColumn.Iy);
        Assert.Equal(column, library.SortColumn);
        Assert.Empty(main.UserSections.Groups); Assert.False(main.UserSections.Find("A")!.IsFavorite);
        library.Search = "B"; library.Search = "";                  // browsing stays possible
        library.StartNew(SectionEditorType.Circle);                // a second session cannot start
        Assert.Equal(choice.Entry.Name, library.Session!.Original!.Name);
    }

    [Theory]
    [InlineData(SectionEditorType.Rectangle, "b,h")]
    [InlineData(SectionEditorType.ISection, "h,b,tw,tf,r")]
    [InlineData(SectionEditorType.Angle, "b,h,t,r")]
    [InlineData(SectionEditorType.Circle, "d")]
    public async Task ANewSectionShowsTheTemplateSketchWithAllDimensionsAndNoValuesUntilItsFirstValidState(SectionEditorType form, string keys)
    {
        var (_, library) = await OpenAsync("A");
        library.StartNew(form);
        // Before any valid geometry: the form is drawn (editor drawing with every dimension), the value table stays out.
        Assert.True(library.ShowDrawing); Assert.False(library.ShowDetailValues);
        var sketch = Assert.IsAssignableFrom<SpanDraft.Desktop.Sections.SectionPreviewGeometry>(library.DetailGeometry);
        Assert.Equal(keys.Split(','), sketch.Dimensions.Keys.OrderBy(k => Array.IndexOf(keys.Split(','), k)).ToArray());
        Assert.All(sketch.Dimensions.Values, d => Assert.False(d.IsConfirmed));
        // First valid state: the sketch and the values take over; the values appear, the drawing stays the editor drawing.
        var editor = library.Editor!;
        foreach (var key in keys.Split(',').Where(k => k is "b" or "h" or "d")) SetDimension(editor, key, "40");
        if (form == SectionEditorType.ISection) { SetDimension(editor, "tw", "5"); SetDimension(editor, "tf", "8"); SetDimension(editor, "r", "0"); }
        if (form == SectionEditorType.Angle) { SetDimension(editor, "t", "5"); SetDimension(editor, "r", "0"); }
        Assert.NotNull(editor.DraftSection);
        Assert.True(library.ShowDrawing); Assert.True(library.ShowDetailValues);
    }

    [Fact]
    public async Task ANewEntryIsListedAsDraftAtTheEndOfItsGroupAndSavedWithGroupAndFavoriteInOneStep()
    {
        var (main, library) = await OpenAsync("A");
        ExpandAll(library);
        library.StartNew(SectionEditorType.Rectangle);
        var draft = library.Rows.Single(r => r.IsDraft);
        Assert.Equal(SpanDraft.Desktop.Resources.Strings.NewNotSaved, draft.Second);
        Assert.Equal("draft", library.SelectedRow!.EntryKey);          // the new entry is the selection
        var block = library.Rows.Where(r => r.BlockKey == draft.BlockKey).ToList();
        Assert.True(block[^1].IsDraft);                                // last row of its group
        var editor = library.Editor!;
        SetDimension(editor, "h", "50"); SetDimension(editor, "b", "30");
        Assert.True(editor.SetGroupTarget(new SectionGroupTarget.New("Frästeile")));
        Assert.True(editor.SetFavorite(true));
        Assert.True(await editor.ConfirmAsync());
        Assert.False(library.IsEditing);
        var saved = main.UserSections.All.Single(e => e.Name != "A");
        Assert.Equal("Frästeile", saved.GroupName); Assert.True(saved.IsFavorite);
        Assert.Equal($"library:{saved.Name}", library.SelectedRow!.EntryKey);   // selected after the save
    }

    [Fact]
    public async Task CancellingANewEntryRestoresThePreviousSelectionAndTheListIsNamesOnlyBelow720()
    {
        var (main, library) = await OpenAsync("A", "B");
        ExpandAll(library);
        library.Selected = Entry(library, "B").Choice;
        library.ListWidth = 600; Assert.True(library.ShowValueColumns);                 // not editing: all columns at any width
        library.StartNew(SectionEditorType.Circle);
        library.ListWidth = 719; Assert.False(library.ShowValueColumns);                // editing: the measured list width decides
        library.ListWidth = 720; Assert.True(library.ShowValueColumns);
        library.ListWidth = 719;
        Assert.True(await library.TryLeaveEditAsync());
        Assert.Equal("B", library.Selected!.Entry.Name);
        Assert.DoesNotContain(library.Rows, r => r.IsDraft);
        Assert.True(library.ShowValueColumns);                                          // leaving the session restores the columns
    }

    [Fact]
    public async Task TheListHintsDistinguishAnEmptyLibraryNoSearchHitsAndAnUnavailableLibrary()
    {
        var (_, empty) = await OpenAsync();
        Assert.Equal(Strings.EmptySectionLibrary, empty.ListHint);                       // Z1: hint and the menu button
        Assert.True(empty.ListHintHasAction); Assert.False(empty.ListHintIsError);

        var (_, library) = await OpenAsync("A", "B");
        Assert.Null(library.ListHint);                                                  // entries listed: no hint
        library.Search = "no such section";
        Assert.Equal(Strings.PickerEmpty, library.ListHint);                            // Z2: hint without the menu button
        Assert.False(library.ListHintHasAction); Assert.False(library.ListHintIsError);
        library.Search = "";
        Assert.Null(library.ListHint);

        var files = new Files();
        files.Data["sections"] = System.Text.Encoding.UTF8.GetBytes("{");
        var main = new MainWindowViewModel(files: files, dialogs: new Dialogs(), services: TestServices.Create(materialStore: new(files, "materials"), sectionStore: new(files, "sections")));
        await main.Services.InitializeAsync();
        main.OpenLibrary(true);
        var unavailable = Assert.IsType<SectionLibraryViewModel>(main.CurrentViewModel);
        Assert.Equal(Strings.SectionLibraryUnavailableShort, unavailable.ListHint);     // Z3: error hint, library not offered for editing
        // The file band names the kind of failure and offers its way out (here: a damaged file).
        Assert.True(unavailable.FileNotice.IsError);
        Assert.StartsWith(string.Format(Strings.LibraryDamaged, Strings.LibraryNounSections), unavailable.FileNotice.Message);
        Assert.True(unavailable.FileNotice.ShowStartEmpty); Assert.False(unavailable.FileNotice.ShowRestore);
        Assert.True(unavailable.ListHintIsError); Assert.False(unavailable.ListHintHasAction);
        Assert.False(unavailable.NewCommand.CanExecute(null)); Assert.False(unavailable.CanStartNew);
        Assert.True(library.CanStartNew);
    }

    [Fact]
    public async Task AFailedSaveKeepsTheEditorOpenAndOperable()
    {
        var files = new Files();
        var main = new MainWindowViewModel(files: files, dialogs: new Dialogs(), services: TestServices.Create(materialStore: new(files, "materials"), sectionStore: new(files, "sections")));
        await main.Services.InitializeAsync();
        Assert.Null(await main.SaveSectionAsync(new("A", new RectangleSectionGeometry(Mm(20), Mm(20)))));
        main.OpenLibrary(true);
        var library = Assert.IsType<SectionLibraryViewModel>(main.CurrentViewModel);
        ExpandAll(library);
        library.Selected = Entry(library, "A").Choice;
        library.EditCommand.Execute(null);
        await Task.Yield();
        var editor = library.Editor!;
        var width = editor.Parameters.First(p => p.Key == "b");
        width.PendingText = "30"; Assert.True(width.Commit());
        var editableAtNotification = new List<bool>();
        files.FailWritePath = "sections";
        main.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(MainWindowViewModel.IsWorkspaceEditable)) editableAtNotification.Add(main.IsWorkspaceEditable); };
        Assert.False(await editor.ConfirmAsync());
        Assert.NotNull(editor.LibraryError);
        Assert.False(editor.IsBusy); Assert.False(main.IsBusy); Assert.True(main.IsWorkspaceEditable);
        // What the page binds to: the last announcement of the workspace state must say "editable" (the editor's own write flag is cleared by then).
        Assert.True(editableAtNotification.Count > 0 && editableAtNotification[^1]);
        
        Assert.True(editor.CancelCommand.CanExecute(null));
        Assert.True(library.BackCommand.CanExecute(null));
        Assert.Single(main.UserSections.All);
        files.FailWritePath = null;
        Assert.True(editor.CanConfirm);
    }
}
