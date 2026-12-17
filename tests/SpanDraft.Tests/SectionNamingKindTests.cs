using SpanDraft.Core.Beams;
using SpanDraft.Core.Sections;
using SpanDraft.Core.Sections.Parametric;
using SpanDraft.Core.Units;
using SpanDraft.Desktop.Libraries;
using SpanDraft.Desktop.Persistence;
using SpanDraft.Desktop.Presentation;
using SpanDraft.Desktop.Resources;
using SpanDraft.Desktop.Sections;
using SpanDraft.Desktop.Services;
using SpanDraft.Desktop.State;
using SpanDraft.Desktop.ViewModels;
using Xunit;
using static SpanDraft.Tests.ProjectTestSupport;

namespace SpanDraft.Tests;

/// <summary>
/// DEV-98: a library entry is either named automatically (generated from its definition) or by the user. The kind is stored with
/// the entry, survives every operation that does not change it on purpose, and never renames an entry by itself.
/// </summary>
public sealed class SectionNamingKindTests
{
    private const string SectionsPath = "sections";
    private static readonly ResultPresentationOptions Mechanical = new(UnitProfile.MechanicalEngineering, significantDigits: 5);
    private static readonly ResultPresentationOptions UnitedStates = new(UnitProfile.UnitedStates, significantDigits: 5);

    private static RectangleSectionGeometry Rect(double b = .1, double h = .2) => new(M(b), M(h));
    private static string Generated(ISectionDefinition section, ResultPresentationOptions options) => SectionDisplay.Name(section, options);

    private static UserSectionLibrary Stored(Files files) => SectionLibraryCodec.Deserialize(files.Data[SectionsPath]);
    private static int SectionWrites(Files files) => files.Writes.Count(path => path == SectionsPath);

    // ---- entry, codec ---------------------------------------------------------------------------------------------------

    [Fact]
    public void TheKindOfTheNameIsPartOfTheEntryStateButNotOfTheDefinition()
    {
        var section = Rect();
        var generated = new SectionLibraryEntry("A", section, isAutomaticName: true);
        var chosen = new SectionLibraryEntry("A", section, isAutomaticName: false);
        Assert.False(SectionLibraryEntry.SameEntry(generated, chosen));
        Assert.True(SectionLibraryEntry.SameEntry(generated, new("A", Rect(), isAutomaticName: true)));
        Assert.True(SectionLibraryEntry.SameDefinition(generated.Section, chosen.Section));
        Assert.False(new SectionLibraryEntry("A", section).IsAutomaticName);
    }

    [Fact]
    public void TheKindIsWrittenAsABooleanAndReadBackWithoutChangingTheFormatVersion()
    {
        var bytes = SectionLibraryCodec.Serialize(new([new("Generated", Rect(), isAutomaticName: true), new("Chosen", Rect(.3, .4))]));
        var root = System.Text.Json.Nodes.JsonNode.Parse(bytes)!;
        Assert.Equal(2, root["formatVersion"]!.GetValue<int>());
        Assert.True(root["entries"]![0]!["isAutomaticName"]!.GetValue<bool>());
        Assert.False(root["entries"]![1]!["isAutomaticName"]!.GetValue<bool>());
        var loaded = SectionLibraryCodec.Deserialize(bytes);
        Assert.Equal([true, false], loaded.All.Select(e => e.IsAutomaticName));
        Assert.Equal(bytes, SectionLibraryCodec.Serialize(loaded));
    }

    [Fact]
    public void AFileWithoutTheKindReadsEveryNameAsChosenAndIsNotClassifiedByItsText()
    {
        // The name equals what the program generates today; without the stored information it still counts as chosen.
        var section = Rect();
        var root = System.Text.Json.Nodes.JsonNode.Parse(SectionLibraryCodec.Serialize(new([new(Generated(section, Mechanical), section)])))!;
        root["entries"]![0]!.AsObject().Remove("isAutomaticName");
        var loaded = SectionLibraryCodec.Deserialize(System.Text.Encoding.UTF8.GetBytes(root.ToJsonString()));
        Assert.False(Assert.Single(loaded.All).IsAutomaticName);
    }

    [Theory]
    [InlineData("null")] [InlineData("\"true\"")] [InlineData("1")] [InlineData("[]")]
    public void AnExplicitNullOrNonBooleanKindIsRejected(string value)
    {
        var root = System.Text.Json.Nodes.JsonNode.Parse(SectionLibraryCodec.Serialize(new([new("A", Rect())])))!;
        root["entries"]![0]!["isAutomaticName"] = System.Text.Json.Nodes.JsonNode.Parse(value);
        Assert.Throws<LibraryFormatException>(() => SectionLibraryCodec.Deserialize(System.Text.Encoding.UTF8.GetBytes(root.ToJsonString())));
    }

    // ---- service --------------------------------------------------------------------------------------------------------

    private static async Task<(Files Files, SectionLibraryService Service)> ServiceAsync(params SectionLibraryEntry[] entries)
    {
        var files = new Files();
        if (entries.Length > 0) files.Data[SectionsPath] = SectionLibraryCodec.Serialize(new(entries));
        var service = new SectionLibraryService(new SectionLibraryStore(files, SectionsPath));
        await service.LoadAsync();
        return (files, service);
    }

    [Fact]
    public async Task AddingStoresTheKindInTheFile()
    {
        var (files, service) = await ServiceAsync();
        Assert.Equal(LibraryMutationOutcome.Committed, (await service.AddAsync("G", Rect(), isAutomaticName: true)).Outcome);
        Assert.Equal(LibraryMutationOutcome.Committed, (await service.AddAsync("C", Rect(.3, .4))).Outcome);
        Assert.Equal([true, false], Stored(files).All.Select(e => e.IsAutomaticName));
    }

    [Fact]
    public async Task ChangingOnlyTheKindOfAnEntryWithTheSameNameAndDefinitionIsARealChangeThatIsSaved()
    {
        var original = new SectionLibraryEntry("Same", Rect());
        var (files, service) = await ServiceAsync(original);
        long revision = service.Revision; int writes = SectionWrites(files);
        var result = await service.ReplaceAsync(original, "Same", Rect(), SectionGroupTarget.Shape, isAutomaticName: true);
        Assert.Equal(LibraryMutationOutcome.Committed, result.Outcome);
        Assert.Equal(revision + 1, service.Revision); Assert.Equal(writes + 1, SectionWrites(files));
        Assert.True(Assert.Single(Stored(files).All).IsAutomaticName);
        // The same request again changes nothing and writes nothing.
        var changed = service.State.Snapshot!.All[0];
        await service.ReplaceAsync(changed, "Same", Rect(), SectionGroupTarget.Shape, isAutomaticName: true);
        Assert.Equal(writes + 1, SectionWrites(files));
    }

    [Fact]
    public async Task AnExpectationWithAnotherKindIsAConflictAndWritesNothing()
    {
        var stored = new SectionLibraryEntry("Same", Rect(), isAutomaticName: true);
        var (files, service) = await ServiceAsync(stored);
        int writes = SectionWrites(files);
        var stale = new SectionLibraryEntry("Same", Rect(), isAutomaticName: false);
        var result = await service.SetFavoriteAsync(stale, true);
        Assert.Equal(LibraryMutationOutcome.Conflict, result.Outcome);
        Assert.Equal(LibraryConflictKind.OriginalChanged, result.Conflict);
        Assert.Equal(writes, SectionWrites(files));
    }

    [Fact]
    public async Task MetadataChangesAndGroupOperationsKeepNameAndKindOfEveryEntry()
    {
        var generated = new SectionLibraryEntry("Generated", Rect(), isAutomaticName: true);
        var chosen = new SectionLibraryEntry("Chosen", Rect(.3, .4));
        var (files, service) = await ServiceAsync(generated, chosen);
        void Check() => Assert.Equal([("Generated", true), ("Chosen", false)], Stored(files).All.Select(e => (e.Name, e.IsAutomaticName)));

        await service.SetFavoriteAsync(service.State.Snapshot!.Find("Generated")!, true); Check();
        await service.AssignGroupAsync(service.State.Snapshot!.Find("Generated")!, new SectionGroupTarget.New("Wellen")); Check();
        await service.AssignGroupAsync(service.State.Snapshot!.Find("Chosen")!, new SectionGroupTarget.Existing(service.State.Snapshot!.Groups[0])); Check();
        await service.RenameGroupAsync(service.State.Snapshot!.Groups[0], "Achsen"); Check();
        await service.MoveGroupAsync(service.State.Snapshot!.Groups[0], SectionGroupMove.Later, service.State.Snapshot!.Groups.ToArray()); Check();
        await service.DeleteGroupAsync(service.State.Snapshot!.Groups[0], ["Generated", "Chosen"]); Check();
        Assert.True(Stored(files).Find("Generated")!.IsFavorite);
    }

    [Fact]
    public async Task ARenameIsAChosenNameButAnUnchangedNameKeepsItsKind()
    {
        var generated = new SectionLibraryEntry("Generated", Rect(), isAutomaticName: true);
        var (files, service) = await ServiceAsync(generated);
        Assert.Equal(LibraryMutationOutcome.Committed, (await service.ReplaceDefinitionAsync(generated, "Generated", Rect(.3, .4))).Outcome);
        Assert.True(Stored(files).Find("Generated")!.IsAutomaticName);
        Assert.Equal(LibraryMutationOutcome.Committed, (await service.RenameAsync(service.State.Snapshot!.Find("Generated")!, "Mine")).Outcome);
        Assert.False(Assert.Single(Stored(files).All).IsAutomaticName);
    }

    // ---- editor: the stored generated name ---------------------------------------------------------------------------------

    private sealed class Saved { public SectionLibraryEntry? Entry; }

    private static SectionDefinitionViewModel LibraryEditor(SectionLibraryEntry original, Saved saved, ResultPresentationOptions options,
        bool copy = false) => new(options, showLibraryOption: false,
        initialState: new(original.Section, new SegmentBending.PlanarAxis(SectionAxisDesignation.Y),
            original.IsAutomaticName ? null : original.Name, original.IsAutomaticName ? original.Name : null),
        saveTemplate: entry => { saved.Entry = entry; return Task.FromResult<string?>(null); }, mode: SectionEditorMode.LibraryEntry);

    private static SectionLibraryEntry GeneratedEntry(ResultPresentationOptions options, string? name = null)
    {
        var section = Rect();
        return new(name ?? Generated(section, options), section, isAutomaticName: true);
    }

    private static void Commit(SectionDefinitionViewModel vm, string key, string text)
    { var input = vm.Parameters.Single(i => i.Key == key); input.PendingText = text; Assert.True(input.Commit()); }

    private static void Rename(SectionDefinitionViewModel vm, string name)
    { vm.BeginNameEdit(); vm.PendingName = name; Assert.True(vm.CommitName()); }

    [Theory]
    [InlineData("en-US", "de-DE")]
    [InlineData("de-DE", "en-US")]
    public async Task OpeningAndSavingAGeneratedEntryUnderOtherLanguageAndUnitsKeepsItsNameAndKind(string storedLanguage, string openedLanguage)
    {
        SectionLibraryEntry entry;
        using (new UiCultureScope(storedLanguage)) entry = GeneratedEntry(UnitedStates);
        using var culture = new UiCultureScope(openedLanguage);
        Assert.NotEqual(entry.Name, Generated(entry.Section, Mechanical));
        var saved = new Saved();
        var vm = LibraryEditor(entry, saved, Mechanical);
        Assert.Equal(entry.Name, vm.DisplayName); Assert.False(vm.HasCustomName); Assert.False(vm.HasPendingChanges);
        // A pure display change does not rename it either.
        vm.ApplyResultPresentation(UnitedStates); vm.ApplyResultPresentation(Mechanical);
        Assert.Equal(entry.Name, vm.DisplayName); Assert.False(vm.HasPendingChanges);
        Assert.True(await vm.ConfirmAsync());
        Assert.Equal(entry.Name, saved.Entry!.Name); Assert.True(saved.Entry.IsAutomaticName);
    }

    [Fact]
    public void ARealChangeOfTheDefinitionGeneratesTheNameAndUndoingItRestoresTheStoredKey()
    {
        var entry = GeneratedEntry(UnitedStates);
        var vm = LibraryEditor(entry, new(), Mechanical);
        Commit(vm, "h", "300");
        var changed = Assert.IsType<RectangleSectionGeometry>(vm.Section);
        Assert.Equal(Generated(changed, Mechanical), vm.DisplayName); Assert.NotEqual(entry.Name, vm.DisplayName);
        Assert.False(vm.HasCustomName); Assert.True(vm.HasPendingChanges);
        Assert.True(vm.Undo());
        Assert.Equal(entry.Name, vm.DisplayName); Assert.False(vm.HasPendingChanges);
        Assert.True(vm.Redo()); Assert.Equal(Generated(changed, Mechanical), vm.DisplayName);
        // Typing the original value back (not yet confirmed) shows the stored name too.
        vm.Parameters.Single(i => i.Key == "h").PendingText = "200";
        Assert.Equal(entry.Name, vm.DisplayName);
    }

    [Fact]
    public async Task TheExplicitReturnToTheAutomaticNameGeneratesItAfreshAndIsUndoable()
    {
        var entry = GeneratedEntry(UnitedStates);
        var saved = new Saved();
        var vm = LibraryEditor(entry, saved, Mechanical);
        vm.ResetName();
        string fresh = Generated(entry.Section, Mechanical);
        Assert.Equal(fresh, vm.DisplayName); Assert.False(vm.HasCustomName); Assert.True(vm.HasPendingChanges);
        Assert.True(vm.Undo());
        Assert.Equal(entry.Name, vm.DisplayName); Assert.False(vm.HasPendingChanges);
        Assert.True(vm.Redo());
        Assert.True(await vm.ConfirmAsync());
        Assert.Equal(fresh, saved.Entry!.Name); Assert.True(saved.Entry.IsAutomaticName);
    }

    [Fact]
    public async Task OnlyARealTextChangeSwitchesToAChosenNameAndUndoRestoresNameAndKindTogether()
    {
        var entry = GeneratedEntry(UnitedStates);
        var saved = new Saved();
        var vm = LibraryEditor(entry, saved, Mechanical);
        // Opening and confirming the unchanged name changes nothing.
        vm.BeginNameEdit(); Assert.True(vm.CommitName());
        Assert.False(vm.HasCustomName); Assert.False(vm.CanUndo); Assert.False(vm.HasPendingChanges);
        Rename(vm, "Träger");
        Assert.True(vm.HasCustomName); Assert.Equal("Träger", vm.DisplayName);
        Commit(vm, "h", "300");
        Assert.Equal("Träger", vm.DisplayName);
        Assert.True(vm.Undo()); Assert.True(vm.Undo());
        Assert.Equal(entry.Name, vm.DisplayName); Assert.False(vm.HasCustomName); Assert.False(vm.HasPendingChanges);
        Assert.True(vm.Redo()); Assert.Equal("Träger", vm.DisplayName); Assert.True(vm.HasCustomName);
        Assert.True(await vm.ConfirmAsync());
        Assert.Equal("Träger", saved.Entry!.Name); Assert.False(saved.Entry.IsAutomaticName);
    }

    [Fact]
    public async Task AChosenNameStaysChosenWhenTheGeometryChanges()
    {
        var entry = new SectionLibraryEntry("Mein Träger", Rect());
        var saved = new Saved();
        var vm = LibraryEditor(entry, saved, Mechanical);
        Assert.True(vm.HasCustomName);
        Commit(vm, "b", "150");
        Assert.Equal("Mein Träger", vm.DisplayName);
        Assert.True(await vm.ConfirmAsync());
        Assert.Equal("Mein Träger", saved.Entry!.Name); Assert.False(saved.Entry.IsAutomaticName);
        // The technical designation is available independently of the chosen name.
        Assert.Equal(Generated(vm.Section!, Mechanical), SectionDisplay.Name(vm.Section!, Mechanical));
    }

    [Fact]
    public void AFormChangeDropsTheStoredNameAndComingBackToTheStoredDefinitionRestoresIt()
    {
        var entry = GeneratedEntry(UnitedStates);
        var vm = LibraryEditor(entry, new(), Mechanical);
        vm.SelectForm(SectionEditorType.Circle);
        Assert.NotEqual(entry.Name, vm.DisplayName); Assert.False(vm.HasCustomName);
        vm.SelectForm(SectionEditorType.Rectangle);
        Assert.Equal(entry.Name, vm.DisplayName);
    }

    [Fact]
    public void AStoredNameExcludesAChosenOneAndMustBeTrimmed()
    {
        var state = new SectionDefinitionInitialState(Rect(), new SegmentBending.PlanarAxis(SectionAxisDesignation.Y));
        Assert.Throws<ArgumentException>(() => new SectionDefinitionViewModel(initialState: state with { DisplayName = "A", StoredAutomaticName = "B" }));
        Assert.Throws<ArgumentException>(() => new SectionDefinitionViewModel(initialState: state with { StoredAutomaticName = " B" }));
    }

    // ---- editor: project definition saved to the library --------------------------------------------------------------------

    private sealed class FakeLibrary(params SectionLibraryEntry[] entries) : ISectionDefinitionLibrary
    {
        public List<SectionLibraryEntry> Items { get; } = [.. entries];
        public List<SectionLibraryEntry> Saves { get; } = [];
        public IReadOnlyList<SectionLibraryEntry> Entries => Items;
        public bool CanSave => true;
        public string? Error => null;
        public bool ContainsName(string name) => Items.Any(e => string.Equals(e.Name, name, StringComparison.Ordinal));
        public Task<string?> SaveAsync(SectionLibraryEntry entry) { Saves.Add(entry); Items.Add(entry); return Task.FromResult<string?>(null); }
        public Task<string?> DeleteAsync(SectionLibraryEntry entry) { Items.Remove(entry); return Task.FromResult<string?>(null); }
    }

    private static SectionDefinitionViewModel ProjectEditor(FakeLibrary library, string? displayName = null) => new(Mechanical, library,
        initialState: new(Rect(), new SegmentBending.PlanarAxis(SectionAxisDesignation.Y), displayName));

    [Fact]
    public async Task SavingAnAutomaticallyNamedProjectSectionStoresAGeneratedNameAndAChosenOneStoresAChosenName()
    {
        var library = new FakeLibrary();
        var vm = ProjectEditor(library);
        Assert.True(await vm.SaveLibraryAsync());
        var generated = Assert.Single(library.Saves);
        Assert.Equal(Generated(Rect(), Mechanical), generated.Name); Assert.True(generated.IsAutomaticName);

        var named = ProjectEditor(library, "Welle 80");
        Assert.True(await named.SaveLibraryAsync());
        Assert.Equal(("Welle 80", false), (library.Saves[1].Name, library.Saves[1].IsAutomaticName));

        // A name typed in the field counts as chosen as soon as it differs from the shown one.
        var typed = ProjectEditor(library);
        typed.BeginNameEdit(); typed.PendingName = "Eigener Name";
        Assert.True(await typed.SaveLibraryAsync());
        Assert.Equal(("Eigener Name", false), (library.Saves[2].Name, library.Saves[2].IsAutomaticName));
    }

    [Fact]
    public async Task AnEntryWithTheSameNameAndSectionButAnotherKindIsNeitherReportedAsSavedNorChanged()
    {
        string name = Generated(Rect(), Mechanical);
        var chosenInLibrary = new SectionLibraryEntry(name, Rect());
        var library = new FakeLibrary(chosenInLibrary);
        var vm = ProjectEditor(library);
        Assert.False(vm.IsInLibrary); Assert.True(vm.HasLibraryNameConflict);
        Assert.Equal(Strings.LibraryNameKindDiffers, vm.LibraryMessage); Assert.False(vm.CanSaveLibrary);
        Assert.False(await vm.SaveLibraryAsync());
        Assert.Empty(library.Saves); Assert.Same(chosenInLibrary, Assert.Single(library.Items));
        // The same section with the same kind is "in the library".
        var same = new FakeLibrary(new SectionLibraryEntry(name, Rect(), isAutomaticName: true));
        var inLibrary = ProjectEditor(same);
        Assert.True(inLibrary.IsInLibrary); Assert.False(inLibrary.HasLibraryNameConflict); Assert.Null(inLibrary.LibraryMessage);
        // Another definition under the name stays the ordinary name conflict.
        var other = new FakeLibrary(new SectionLibraryEntry(name, Rect(.5, .5), isAutomaticName: true));
        var conflict = ProjectEditor(other);
        Assert.Equal(Strings.LibraryNameTaken, conflict.LibraryMessage);
    }

    [Fact]
    public void TakingOverALibraryEntryIntoAProjectDefinitionKeepsAGeneratedNameGeneratedAndAChosenNameChosen()
    {
        var library = new FakeLibrary();
        var vm = ProjectEditor(library, "Start");
        var generated = new SectionLibraryEntry("Name aus anderer Sprache", Rect(.3, .4), isAutomaticName: true);
        Assert.True(vm.LoadTemplate(generated.Section, generated.IsAutomaticName ? null : generated.Name));
        Assert.False(vm.HasCustomName); Assert.Equal(Generated(generated.Section, Mechanical), vm.DisplayName);
        var preset = new SectionLibraryEntry("Preset", Rect(.5, .5));
        library.Items.Add(preset);
        vm.LoadPreset(preset);
        Assert.True(vm.HasCustomName); Assert.Equal("Preset", vm.DisplayName);
        Assert.True(vm.Undo());
        Assert.False(vm.HasCustomName);
    }

    // ---- workflows through the main window ----------------------------------------------------------------------------------

    private sealed class Workspace
    {
        public Files Files { get; } = new();
        public MainWindowViewModel Main { get; }
        public Workspace() => Main = new(files: Files, dialogs: new Dialogs(),
            services: TestServices.Create(materialStore: new(Files, "materials"), sectionStore: new(Files, SectionsPath)));
        public async Task LoadAsync() => await Main.Services.InitializeAsync();
        public SectionLibraryViewModel OpenLibrary(bool forSelection = false)
        {
            Main.OpenLibrary(true, forSelection);
            var list = Assert.IsType<SectionLibraryViewModel>(Main.CurrentViewModel);
            foreach (var header in list.Rows.Where(r => r.IsHeader && !r.Expanded).ToList()) list.ToggleBlock(header.BlockKey);
            return list;
        }
    }

    [Fact]
    public async Task OpeningAndConfirmingAGeneratedLibraryEntryWithoutChangesWritesNothingEvenWithOtherDisplaySettings()
    {
        var ws = new Workspace(); await ws.LoadAsync();
        var section = Rect();
        string stored = Generated(section, UnitedStates);
        Assert.Null(await ws.Main.SaveSectionAsync(new(stored, section, isAutomaticName: true)));
        Assert.NotEqual(stored, Generated(section, ws.Main.ResultPresentation));
        int writes = SectionWrites(ws.Files);
        var list = ws.OpenLibrary();
        list.Selected = Assert.Single(list.Entries, e => !e.IsProject);
        list.EditCommand.Execute(null);
        var editor = list.Editor!;
        Assert.Equal(stored, editor.DisplayName); Assert.False(editor.HasCustomName); Assert.False(editor.HasPendingChanges);
        Assert.True(await editor.ConfirmAsync());
        Assert.Equal(writes, SectionWrites(ws.Files));
        var entry = Assert.Single(Stored(ws.Files).All);
        Assert.Equal((stored, true), (entry.Name, entry.IsAutomaticName));
        Assert.Equal(stored, list.Selected!.Entry.Name);
    }

    [Fact]
    public async Task EditingTheGeometryOfAGeneratedEntryStoresTheNewGeneratedNameUnderTheNewKeyAndKeepsTheKind()
    {
        var ws = new Workspace(); await ws.LoadAsync();
        Assert.Null(await ws.Main.SaveSectionAsync(new("Alter Name", Rect(), isAutomaticName: true)));
        var list = ws.OpenLibrary();
        list.Selected = Assert.Single(list.Entries);
        list.EditCommand.Execute(null);
        Commit(list.Editor!, "h", "300");
        string expected = Generated(Assert.IsType<RectangleSectionGeometry>(list.Editor!.Section), ws.Main.ResultPresentation);
        Assert.True(await list.Editor!.ConfirmAsync());
        var entry = Assert.Single(Stored(ws.Files).All);
        Assert.Equal((expected, true), (entry.Name, entry.IsAutomaticName));
        Assert.Equal(expected, list.Selected!.Entry.Name);
    }

    [Fact]
    public async Task DuplicatingKeepsTheKindAndTheNameConflictIsLeftToTheUser()
    {
        var ws = new Workspace(); await ws.LoadAsync();
        Assert.Null(await ws.Main.SaveSectionAsync(new("Generiert", Rect(), isAutomaticName: true)));
        var list = ws.OpenLibrary();
        list.Selected = Assert.Single(list.Entries);
        list.CopyCommand.Execute(null);
        var copy = list.Editor!;
        Assert.Equal("Generiert", copy.DisplayName); Assert.False(copy.HasCustomName);
        // The identical copy collides with its source: nothing is renamed or suffixed on its own.
        Assert.False(copy.CanConfirm); Assert.False(await copy.ConfirmAsync());
        Assert.Single(Stored(ws.Files).All);
        // Changing the definition generates a new name; the copy stays automatic and the source untouched.
        Commit(copy, "b", "150");
        Assert.True(await copy.ConfirmAsync());
        var entries = Stored(ws.Files).All;
        Assert.Equal(2, entries.Count); Assert.All(entries, e => Assert.True(e.IsAutomaticName));
        Assert.Contains(entries, e => e.Name == "Generiert");
    }

    [Fact]
    public async Task DuplicatingAndRenamingMakesTheCopyChosenWhileTheSourceKeepsItsKind()
    {
        var ws = new Workspace(); await ws.LoadAsync();
        Assert.Null(await ws.Main.SaveSectionAsync(new("Generiert", Rect(), isAutomaticName: true)));
        var list = ws.OpenLibrary();
        list.Selected = Assert.Single(list.Entries);
        list.CopyCommand.Execute(null);
        Rename(list.Editor!, "Kopie");
        Assert.True(await list.Editor!.ConfirmAsync());
        Assert.Equal([("Generiert", true), ("Kopie", false)], Stored(ws.Files).All.OrderBy(e => e.Name, StringComparer.Ordinal).Select(e => (e.Name, e.IsAutomaticName)));
    }

    [Fact]
    public async Task FavoriteAndGroupChangesFromTheLibraryPageNeitherRenameNorChangeTheKind()
    {
        var ws = new Workspace(); await ws.LoadAsync();
        Assert.Null(await ws.Main.SaveSectionAsync(new("Generiert", Rect(), isAutomaticName: true)));
        var list = ws.OpenLibrary();
        var choice = Assert.Single(list.Entries);
        Assert.True(await list.ToggleFavoriteAsync(choice));
        Assert.True(await list.MoveToGroupAsync(list.Entries[0], new SectionGroupTarget.New("Wellen")));
        var entry = Assert.Single(Stored(ws.Files).All);
        Assert.Equal(("Generiert", true, true, "Wellen"), (entry.Name, entry.IsAutomaticName, entry.IsFavorite, entry.GroupName));
    }

    [Fact]
    public async Task UsingALibraryEntryInTheProjectStoresNoDisplayNameForAGeneratedEntryAndTheNameForAChosenOne()
    {
        var ws = new Workspace(); await ws.LoadAsync();
        ws.Main.NewCommand.Execute(null);
        Assert.Null(await ws.Main.SaveSectionAsync(new("Generiert", Rect(.1, .2), isAutomaticName: true)));
        Assert.Null(await ws.Main.SaveSectionAsync(new("Eigener Name", Rect(.3, .4))));
        foreach (var (name, expected) in new[] { ("Generiert", (string?)null), ("Eigener Name", "Eigener Name") })
        {
            var list = ws.OpenLibrary(forSelection: true);
            list.Selected = Assert.Single(list.Entries, e => !e.IsProject && e.Entry.Name == name);
            list.UseCommand.Execute(null);
            Assert.Equal(expected, ws.Main.Setup.SectionDisplayName);
        }
    }

    [Fact]
    public async Task ASnapshotOfAnAutomaticallyNamedProjectSectionIsSavedAsAGeneratedEntryAndAChosenOneAsAChosenEntry()
    {
        var ws = new Workspace(); await ws.LoadAsync();
        ws.Main.NewCommand.Execute(null);
        var setup = ws.Main.Setup;
        Assert.True(setup.PickSection(Rect(.1, .2), null));
        var list = ws.OpenLibrary(forSelection: true);
        list.Selected = Assert.Single(list.Entries, e => e.IsProject);
        list.CopyCommand.Execute(null);
        string expected = Generated(Rect(.1, .2), ws.Main.ResultPresentation);
        Assert.Equal(expected, list.Editor!.DisplayName); Assert.False(list.Editor.HasCustomName);
        Assert.True(await list.Editor.ConfirmAsync());
        Assert.Equal((expected, true), (Stored(ws.Files).All[0].Name, Stored(ws.Files).All[0].IsAutomaticName));

        ws.Main.CloseLibrary();
        Assert.True(setup.PickSection(Rect(.3, .4), "Welle 80"));
        list = ws.OpenLibrary(forSelection: true);
        list.Selected = Assert.Single(list.Entries, e => e.IsProject && e.Entry.Name == "Welle 80");
        list.CopyCommand.Execute(null);
        Assert.True(list.Editor!.HasCustomName);
        Assert.True(await list.Editor.ConfirmAsync());
        Assert.Equal(("Welle 80", false), (Stored(ws.Files).Find("Welle 80")!.Name, Stored(ws.Files).Find("Welle 80")!.IsAutomaticName));
    }

    [Fact]
    public async Task ChangingTheLibraryLaterDoesNotTouchSectionsAlreadyTakenIntoTheProject()
    {
        var ws = new Workspace(); await ws.LoadAsync();
        ws.Main.NewCommand.Execute(null);
        Assert.Null(await ws.Main.SaveSectionAsync(new("Generiert", Rect(), isAutomaticName: true)));
        var list = ws.OpenLibrary(forSelection: true);
        list.Selected = Assert.Single(list.Entries, e => !e.IsProject);
        list.UseCommand.Execute(null);
        var before = ws.Main.Setup.SectionDisplayName;
        Assert.Null(await ws.Main.SetSectionFavoriteAsync(ws.Main.UserSections.Find("Generiert")!, true));
        Assert.Null(await ws.Main.AssignSectionGroupAsync(ws.Main.UserSections.Find("Generiert")!, new SectionGroupTarget.New("Wellen")));
        Assert.Equal(before, ws.Main.Setup.SectionDisplayName);
    }

    // ---- project file ------------------------------------------------------------------------------------------------------

    [Fact]
    public void EachSegmentKeepsItsOwnKindOfNameThroughTheProjectFile()
    {
        var steel = State().Document.Material;
        var basis = State().Document;
        var document = new EditorDocument(M(2), [M(1)], [
            new EditorSegment(steel, Rect(), SectionAxisDesignation.Y, null),
            new EditorSegment(steel, Rect(.3, .4), SectionAxisDesignation.Y, "Welle 80")],
            basis.Supports, basis.Loads, basis.NamingState, basis.DistributedLoads);
        var state = State() with { Document = document };
        var loaded = ProjectFileCodec.Deserialize(ProjectFileCodec.Serialize(state));
        Assert.Equal([null, "Welle 80"], loaded.Document.Segments.Select(s => s.SectionDisplayName));
        Assert.True(Regular(state).ContentEquals(loaded));
    }
}
