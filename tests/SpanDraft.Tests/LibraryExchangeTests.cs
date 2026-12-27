using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using SpanDraft.Core.Materials;
using SpanDraft.Core.Sections;
using SpanDraft.Core.Units;
using SpanDraft.Desktop.Libraries;
using SpanDraft.Desktop.Persistence;
using SpanDraft.Desktop.Resources;
using SpanDraft.Desktop.Services;
using SpanDraft.Desktop.ViewModels;
using Xunit;
using static SpanDraft.Tests.LibraryTestSupport;
using static SpanDraft.Tests.ProjectTestSupport;

namespace SpanDraft.Tests;

/// <summary>
/// Passing library entries on: the export holds exactly what was chosen, an import shows every conflict before it writes, never
/// overwrites unasked, and is one change with one save, one version, one revision and one notification, or none at all.
/// </summary>
public sealed class LibraryExchangeTests
{
    private const string Sections = "section-library.json", Materials = "material-library.json", Other = "other.json";
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static ISectionDefinition Shape(int index) => new SpanDraft.Core.Sections.Parametric.RectangleSectionGeometry(M(.01 + index * .001), M(.02));
    private static SectionLibraryEntry Entry(string name, int shape, string? group = null, bool favorite = false, bool automatic = false) => new(name, Shape(shape), group, favorite, automatic);
    private static UserSectionLibrary Library(string[] groups, params SectionLibraryEntry[] entries) => new(entries, groups.Select(g => new SectionLibraryGroup(g)));

    private static async Task<(SectionLibraryService Service, Files Files)> Service(UserSectionLibrary library)
    {
        var files = new Files(); files.Data[Sections] = SectionLibraryCodec.Serialize(library);
        var service = new SectionLibraryService(new SectionLibraryStore(files, Sections));
        await service.LoadAsync();
        return (service, files);
    }

    private static LibraryImportPlan<SectionLibraryEntry> Plan(UserSectionLibrary library, params SectionLibraryEntry?[] offers) =>
        LibraryExchange.Plan(offers.Select((o, i) => new LibraryImportCandidate<SectionLibraryEntry>(o?.Name ?? $"#{i + 1}", o)), library);

    // ---- the plan ---------------------------------------------------------------------------------------------------

    [Fact]
    public void EveryRelationHasItsStateAndOnlySafeOnesAreDecidedAlready()
    {
        var library = Library(["G"], Entry("Same", 1, "G", favorite: true), Entry("Taken", 2), Entry("Twin", 3));
        var plan = Plan(library, Entry("New", 10), Entry("same", 1), Entry("Taken", 20), Entry("Other name", 3), Entry("NEW", 11), Entry("New", 10), null);

        Assert.Equal([LibraryImportState.New, LibraryImportState.Identical, LibraryImportState.NameTaken, LibraryImportState.PossibleDuplicate,
            LibraryImportState.NameRepeated, LibraryImportState.Identical, LibraryImportState.Invalid], plan.Items.Select(i => i.State));
        Assert.Equal([LibraryImportAction.Add, LibraryImportAction.Skip, LibraryImportAction.Undecided, LibraryImportAction.Add,
            LibraryImportAction.Undecided, LibraryImportAction.Skip, LibraryImportAction.Skip], plan.Items.Select(i => i.Action));
        Assert.Equal("Twin", plan.Items[3].Existing!.Name);
        Assert.Throws<InvalidOperationException>(() => plan.Changes());
        // What cannot be meant is no choice: an invalid entry is never added, and only a taken name can be replaced.
        Assert.Throws<ArgumentException>(() => plan.Decide(plan.Items[6], LibraryImportAction.Add));
        Assert.Throws<ArgumentException>(() => plan.Decide(plan.Items[0], LibraryImportAction.Replace));

        plan.Decide(plan.Items[2], LibraryImportAction.Replace);
        plan.Decide(plan.Items[4], LibraryImportAction.Rename);
        Assert.Equal("NEW (2)", plan.Items[4].NewName);
        var changes = plan.Changes();
        Assert.Equal(["New", "Taken", "Other name", "NEW (2)"], changes.Select(c => c.Entry.Name));
        Assert.Same(library.Find("Taken"), changes[1].ExpectedOriginal);
        Assert.All(changes.Where((_, i) => i != 1), c => Assert.Null(c.ExpectedOriginal));
    }

    [Theory]
    [InlineData("", LibraryImportProblem.InvalidName)]
    [InlineData("  ", LibraryImportProblem.InvalidName)]
    [InlineData("TAKEN", LibraryImportProblem.NameTaken)]
    [InlineData("new", LibraryImportProblem.NameUsedTwice)]
    [InlineData(" Free ", LibraryImportProblem.None)]
    public void ANewNameMustBeFreeInTheLibraryAndInTheImport(string name, LibraryImportProblem expected)
    {
        var plan = Plan(Library([], Entry("Taken", 1)), Entry("New", 5), Entry("Taken", 6));
        plan.Decide(plan.Items[1], LibraryImportAction.Rename);
        plan.Rename(plan.Items[1], name);
        Assert.Equal(expected, plan.Problems()[1]);
        if (expected == LibraryImportProblem.None) Assert.Equal(["New", "Free"], plan.Changes().Select(c => c.Entry.Name));
        else Assert.Throws<InvalidOperationException>(() => plan.Changes());
    }

    [Fact]
    public void AfterAChangeOfTheLibraryOnlyDecisionsForTheSameSituationStay()
    {
        var before = Library([], Entry("A", 1), Entry("B", 2));
        var plan = Plan(before, Entry("A", 11), Entry("B", 12), Entry("C", 13));
        foreach (var item in plan.Items.Take(2)) plan.Decide(item, LibraryImportAction.Replace);

        // B was changed and C was created by someone else.
        plan.Compare(Library([], before.All[0], Entry("B", 3), Entry("C", 4)).All);

        Assert.Equal([LibraryImportAction.Replace, LibraryImportAction.Undecided, LibraryImportAction.Undecided], plan.Items.Select(i => i.Action));
    }

    // ---- one change -------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AnImportIsOneSaveOneVersionOneRevisionAndOneNotification(bool withGroups)
    {
        var (service, files) = await Service(Library(["Träger"], Entry("Old", 1, "Träger", favorite: true), Entry("Kept", 2)));
        Assert.True((await service.SetFavoriteAsync(service.State.Snapshot!.Find("Kept")!, true)).Succeeded);
        files.Writes.Clear(); int versions = files.FilesIn(Path.Combine("Backups", "section-library")).Length;
        long revision = service.Revision; int announced = 0; service.Changed += _ => announced++;

        var result = await service.ImportAsync([
            new(service.State.Snapshot!.Find("Old"), Entry("Old", 21, "Neu")), new(null, Entry("N1", 22, "TRÄGER", favorite: true)),
            new(null, Entry("N2", 23, "Neu")), new(null, Entry("N3", 24))], withGroups);

        Assert.True(result.Succeeded);
        Assert.Equal([Sections], files.Writes);
        Assert.Equal(versions + 1, files.FilesIn(Path.Combine("Backups", "section-library")).Length);
        Assert.Equal(revision + 1, service.Revision); Assert.Equal(1, announced);
        var library = SectionLibraryCodec.Deserialize(files.Content(Sections)!);
        Assert.Equal(["Old", "Kept", "N1", "N2", "N3"], library.All.Select(e => e.Name));
        Assert.Equal(withGroups ? ["Träger", "Neu"] : ["Träger"], library.Groups.Select(g => g.Name));
        Assert.Equal(withGroups ? ["Neu", null, "Träger", "Neu", null] : ["Träger", null, null, null, null], library.All.Select(e => e.GroupName));
        // Favorites are personal: the replaced entry keeps its own, nothing else becomes one.
        Assert.Equal([true, true, false, false, false], library.All.Select(e => e.IsFavorite));
        Assert.True(SectionLibraryEntry.SameDefinition(Shape(21), library.Find("Old")!.Section));
    }

    [Theory]
    [InlineData("name")]
    [InlineData("original")]
    [InlineData("write")]
    [InlineData("outside")]
    public async Task AnImportThatCannotBeCompletedChangesNothing(string obstacle)
    {
        var (service, files) = await Service(Library([], Entry("A", 1), Entry("B", 2)));
        var seen = service.State.Snapshot!.Find("A")!;
        switch (obstacle)
        {
            case "name": Assert.True((await service.AddAsync("N2", Shape(9))).Succeeded); break;
            case "original": Assert.True((await service.ReplaceDefinitionAsync(seen, "A", Shape(9))).Succeeded); break;
            case "write": files.FailWritePath = Sections; break;
            default: files.Data[Sections] = SectionLibraryCodec.Serialize(Library([], Entry("Outside", 3))); break;
        }
        byte[] before = files.Content(Sections)!; var published = service.State.Snapshot; files.Writes.Clear();

        var result = await service.ImportAsync([new(null, Entry("N1", 21, "G")), new(seen, Entry("A", 22)), new(null, Entry("N2", 23))], true);

        Assert.False(result.Succeeded);
        Assert.Equal(before, files.Content(Sections)); Assert.Empty(files.Writes); Assert.Same(published, service.State.Snapshot);
    }

    // ---- export -----------------------------------------------------------------------------------------------------

    [Fact]
    public async Task AnExportHoldsTheChosenEntriesWithTheirGroupsAndIsALibraryOfItsOwn()
    {
        var (service, files) = await Service(Library(["Leer", "Träger", "Stützen"], Entry("A", 1, "Träger", favorite: true), Entry("B", 2, "Stützen"), Entry("C", 3, automatic: true)));
        byte[] own = files.Content(Sections)!;

        Assert.Null(await service.ExportAsync(new HashSet<string> { "A", "C" }, Other));
        var part = SectionLibraryCodec.Read(files.Content(Other)!);
        Assert.Null(part.Review);
        Assert.Equal(["A", "C"], part.Library.All.Select(e => e.Name)); Assert.Equal(["Träger"], part.Library.Groups.Select(g => g.Name));
        Assert.Equal([false, false], part.Library.All.Select(e => e.IsFavorite)); Assert.Equal([false, true], part.Library.All.Select(e => e.IsAutomaticName));

        Assert.Null(await service.ExportAsync(new HashSet<string> { "A", "B", "C" }, Other));
        Assert.Equal(["Leer", "Träger", "Stützen"], SectionLibraryCodec.Deserialize(files.Content(Other)!).Groups.Select(g => g.Name));

        // The own library and its versions are never replaced, and no history goes along.
        string version = Path.Combine("Backups", "section-library", "mine.json");
        Assert.IsType<ArgumentException>(await service.ExportAsync(new HashSet<string> { "A" }, Sections));
        Assert.IsType<ArgumentException>(await service.ExportAsync(new HashSet<string> { "A" }, version));
        // Nor is the other library beside it, although this service does not know it.
        Assert.IsType<ArgumentException>(await service.ExportAsync(new HashSet<string> { "A" }, Materials));
        Assert.False(files.Data.ContainsKey(Materials));
        Assert.Equal(own, files.Content(Sections)); Assert.False(files.Data.ContainsKey(version));
        Assert.Empty(files.VersionWrites);
        files.FailWritePath = Other;
        Assert.IsType<IOException>(await service.ExportAsync(new HashSet<string> { "A" }, Other));
    }

    [Fact]
    public async Task ACompleteExportImportedIntoAnEmptyLibraryGivesTheSameEntries()
    {
        var shapes = Enumerable.Range(0, 9).Select(i => new SectionLibraryEntry($"S{i}", SectionTestShapes.Shape(i % 5), i % 2 == 0 ? "G" : null)).ToArray();
        var (source, files) = await Service(Library(["G"], shapes));
        Assert.Null(await source.ExportAsync(shapes.Select(s => s.Name).ToHashSet(), Other));
        var target = new SectionLibraryService(new SectionLibraryStore(files, "target.json"));
        await target.LoadAsync();

        var (candidates, failure) = await target.ReadImportAsync(Other);
        Assert.Null(failure);
        var plan = LibraryExchange.Plan(candidates!, target.State.Snapshot!);
        // The shapes repeat, but duplicates are judged against the library, which is empty.
        Assert.True((await target.ImportAsync(plan.Changes(), true)).Succeeded);

        Assert.Equal(source.State.Snapshot!.All.Count, target.State.Snapshot!.All.Count);
        Assert.All(source.State.Snapshot.All.Zip(target.State.Snapshot.All), pair => Assert.True(SectionLibraryEntry.SameEntry(pair.First, pair.Second)));
        // Imported once more, everything is known and nothing is left to do.
        var again = LibraryExchange.Plan(candidates!, target.State.Snapshot);
        Assert.All(again.Items, i => Assert.Equal(LibraryImportState.Identical, i.State));
        Assert.Empty(again.Changes());
    }

    [Fact]
    public async Task MaterialsKeepEveryPropertyAndAHistoricalOneIsExportedButNotAdded()
    {
        var note = new MaterialNote("Default", new Dictionary<string, string> { ["de"] = "Hinweis" });
        var full = new Material("Full", Pressure.FromPascals(210e9), Pressure.FromPascals(355e6), MaterialStrengthType.Re, MassDensity.FromKilogramsPerCubicMeter(7850),
            PoissonRatio.FromValue(.3), MaterialCategory.AlloySteel, "1.7225", ["42CrMo4"], note);
        var historical = JsonNode.Parse(MaterialLibraryCodec.Serialize(new([full, MaterialEntry("Old")])))!;
        historical["entries"]![1]!["material"]!.AsObject().Remove("strengthType");
        var files = new Files(); files.Data[Materials] = Encoding.UTF8.GetBytes(historical.ToJsonString());
        var source = new MaterialLibraryService(new MaterialLibraryStore(files, Materials)); await source.LoadAsync();
        var target = new MaterialLibraryService(new MaterialLibraryStore(files, "target.json")); await target.LoadAsync();

        Assert.Null(await source.ExportAsync(new HashSet<string> { "Full", "Old" }, Other));
        var (candidates, _) = await target.ReadImportAsync(Other);
        var plan = LibraryExchange.Plan(candidates!, target.State.Snapshot!);
        Assert.Equal([LibraryImportState.New, LibraryImportState.Invalid], plan.Items.Select(i => i.State));
        Assert.Equal("Old", plan.Items[1].Candidate.Name);
        Assert.True((await target.ImportAsync(plan.Changes())).Succeeded);

        var imported = Assert.Single(target.State.Snapshot!.All);
        Assert.Equal(note, imported.Note); Assert.Equal("1.7225", imported.MaterialNumber); Assert.Equal(["42CrMo4"], imported.OtherStandards);
        Assert.Equal(full.Density, imported.Density); Assert.Equal(MaterialStrengthType.Re, imported.StrengthType);
        // Under another name the same values are pointed out as a possible duplicate.
        var twin = LibraryExchange.Plan([new("Copy", LibraryExchange.WithName(full, "Copy"))], target.State.Snapshot);
        Assert.Equal(LibraryImportState.PossibleDuplicate, twin.Items[0].State);
    }

    // ---- files that are offered -------------------------------------------------------------------------------------

    [Fact]
    public async Task AnInvalidEntryKeepsNoOtherFromBeingImported()
    {
        var (service, files) = await Service(Library([]));
        files.Data[Other] = Encoding.UTF8.GetBytes("""
            { "format": "SpanDraft.SectionLibrary", "formatVersion": 2, "groups": [], "entries": [
              { "name": "Good", "group": "Lost group", "favorite": true, "section": { "type": "circle", "diameter": 0.03 } },
              { "name": "Bad size", "section": { "type": "circle", "diameter": -1 } },
              { "name": "Contour in version 2", "section": { "type": "contour", "geometry": { "outer": { "start": [0, 0], "elements": [] } } } },
              { "section": { "type": "circle", "diameter": 0.03 } }, 7, { "name": " spaced ", "section": { "type": "circle", "diameter": 0.03 } } ] }
            """);

        var (candidates, failure) = await service.ReadImportAsync(Other);

        Assert.Null(failure);
        Assert.Equal(["Good", "Bad size", "Contour in version 2", "#4", "#5", " spaced "], candidates!.Select(c => c.Name));
        Assert.Equal([true, false, false, false, false, false], candidates!.Select(c => c.Entry is not null));
        Assert.Equal("Lost group", candidates![0].Entry!.GroupName);
    }

    [Theory]
    [InlineData("{ broken", LibraryFailureKind.Damaged)]
    [InlineData("""{ "format": "SpanDraft.MaterialLibrary", "formatVersion": 1, "entries": [] }""", LibraryFailureKind.ForeignFormat)]
    [InlineData("""{ "format": "SpanDraft.SectionLibrary", "formatVersion": 99 }""", LibraryFailureKind.NewerVersion)]
    [InlineData(null, LibraryFailureKind.Access)]
    public async Task AFileThatIsNoSectionLibraryIsRefusedWithItsReason(string? content, LibraryFailureKind expected)
    {
        var (service, files) = await Service(Library([]));
        if (content is not null) files.Data[Other] = Encoding.UTF8.GetBytes(content);
        var (candidates, failure) = await service.ReadImportAsync(Other);
        Assert.Null(candidates); Assert.Equal(expected, failure!.Kind);
    }

    // ---- the actions of the page ------------------------------------------------------------------------------------

    private static async Task<(MainWindowViewModel Main, Files Files, Dialogs Dialogs)> Open(UserSectionLibrary library)
    {
        var files = new Files(); files.Data[Sections] = SectionLibraryCodec.Serialize(library);
        var dialogs = new Dialogs();
        var main = new MainWindowViewModel(files: files, dialogs: dialogs, services: TestServices.Create(
            materialStore: new(files, Materials), sectionStore: new(files, Sections)));
        await main.Services.InitializeAsync();
        main.OpenLibrary(true);
        return (main, files, dialogs);
    }

    [Fact]
    public async Task TheImportShowsConflictsFirstAndWaitsForEveryDecision()
    {
        var (main, files, dialogs) = await Open(Library([], Entry("A", 1), Entry("B", 2)));
        files.Data[Other] = SectionLibraryCodec.Serialize(Library(["G"], Entry("New", 5, "G"), Entry("A", 6), Entry("B", 7)));
        dialogs.LibraryCopyPath = Other;
        dialogs.ImportAnswer = model =>
        {
            Assert.Equal(["A", "B", "New"], model.Rows.Select(r => r.Name));
            Assert.False(model.CanImport); Assert.True(model.HasGroups); Assert.True(model.HasConflicts);
            Assert.Contains(string.Format(CultureInfo.CurrentCulture, Strings.LibraryImportOpen, 2), model.Summary, StringComparison.Ordinal);
            model.AllConflicts = model.ConflictChoices.Single(c => c.Action == LibraryImportAction.Rename);
            Assert.Equal(["A (2)", "B (2)"], model.Rows.Take(2).Select(r => r.NewName));
            model.Rows[0].NewName = "B"; Assert.True(model.Rows[0].HasProblem); Assert.False(model.CanImport);
            model.Rows[0].Choice = model.Rows[0].Choices.Single(c => c.Action == LibraryImportAction.Replace);
            Assert.True(model.CanImport);
            return Task.FromResult(true);
        };

        await main.ImportLibraryAsync(true);

        Assert.Empty(dialogs.Errors); Assert.Single(dialogs.Information);
        Assert.Equal(["A", "B", "New", "B (2)"], main.UserSections.All.Select(e => e.Name));
        Assert.True(SectionLibraryEntry.SameDefinition(Shape(6), main.UserSections.Find("A")!.Section));
        Assert.True(SectionLibraryEntry.SameDefinition(Shape(2), main.UserSections.Find("B")!.Section));
        Assert.Equal("G", main.UserSections.Find("New")!.GroupName);
    }

    [Fact]
    public async Task ACancelledPreviewWritesNothing()
    {
        var (main, files, dialogs) = await Open(Library([], Entry("A", 1)));
        files.Data[Other] = SectionLibraryCodec.Serialize(Library([], Entry("New", 5)));
        dialogs.LibraryCopyPath = Other;
        await main.ImportLibraryAsync(true);
        Assert.Single(dialogs.Imports); Assert.Empty(files.Writes); Assert.Empty(files.VersionWrites); Assert.Empty(dialogs.Information);
    }

    [Fact]
    public async Task ALibraryChangedDuringThePreviewIsComparedAgainBeforeAnythingIsWritten()
    {
        var (main, files, dialogs) = await Open(Library([], Entry("A", 1)));
        files.Data[Other] = SectionLibraryCodec.Serialize(Library([], Entry("New", 5)));
        dialogs.LibraryCopyPath = Other;
        dialogs.ImportAnswer = async model =>
        {
            if (dialogs.Imports.Count == 1)
            {
                // Another window saves an entry of the same name while the preview is open.
                Assert.True((await main.Services.Sections.AddAsync("New", Shape(9))).Succeeded);
                return true;
            }
            Assert.Equal(Strings.LibraryImportChanged, model.Notice);
            Assert.Equal(Strings.LibraryImportNameTaken, model.Rows[0].State); Assert.False(model.CanImport);
            model.Rows[0].Choice = model.Rows[0].Choices.Single(c => c.Action == LibraryImportAction.Rename);
            return true;
        };

        await main.ImportLibraryAsync(true);

        Assert.Equal(["A", "New", "New (2)"], main.UserSections.All.Select(e => e.Name));
        Assert.True(SectionLibraryEntry.SameDefinition(Shape(9), main.UserSections.Find("New")!.Section));
    }

    [Fact]
    public async Task TheExportOffersGroupsAndSingleEntries()
    {
        var (main, files, dialogs) = await Open(Library(["G"], Entry("A", 1, "G"), Entry("B", 2, "G"), Entry("C", 3)));
        dialogs.ExportPath = Other;
        dialogs.ExportAnswer = model =>
        {
            Assert.True(model.AllSelected); Assert.True(model.CanExport);
            Assert.Equal([true, false, false, true, false], model.Rows.Select(r => r.IsGroup));
            model.AllSelected = false; Assert.False(model.CanExport);
            model.Rows[0].IsSelected = true; Assert.Null(model.AllSelected); Assert.Equal(["A", "B"], model.Selected.Order());
            model.Rows[1].IsSelected = false; Assert.Null(model.Rows[0].IsSelected);
            return true;
        };
        await main.ExportLibraryAsync(true);
        Assert.Single(dialogs.Information);
        Assert.Equal(["B"], SectionLibraryCodec.Deserialize(files.Content(Other)!).All.Select(e => e.Name));
        Assert.Equal([Other], files.Writes);
    }

    private static LibraryExportModel Export(string? chosen, params (string Group, string[] Names)[] groups) => new("Export",
        groups.Select(g => (g.Group, (IReadOnlyList<LibraryExportEntry>)g.Names.Select(n => new LibraryExportEntry(n, $"{g.Group} {n}")).ToArray())), chosen, (selected, all) => $"{selected}/{all}");

    [Fact]
    public void TheSearchOfTheExportChangesWhatIsListedAndNeverWhatIsHidden()
    {
        var model = Export(null, ("G", ["Alpha", "Beta", "Alpine"]), ("H", ["Gamma", "Alp"]), ("I", ["Delta"]));
        string[] Listed() => model.VisibleRows.Select(r => r.Title).ToArray();
        Assert.Equal(["G", "H", "I"], Listed());
        model.SetExpanded(model.Rows[0], true); Assert.Equal(["G", "Alpha", "Beta", "Alpine", "H", "I"], Listed());

        model.Search = " alp ";
        Assert.Equal(["G", "Alpha", "Alpine", "H", "Alp"], Listed());
        Assert.False(model.Rows[0].CanCollapse); model.SetExpanded(model.Rows[0], false); Assert.Equal(5, model.VisibleRows.Count);
        // Boxes speak for the hits, the numbers for everything.
        model.AllSelected = false;
        Assert.Equal(["Beta", "Delta", "Gamma"], model.Selected.Order()); Assert.False(model.AllSelected); Assert.False(model.Rows[0].IsSelected);
        Assert.Equal("3/6", model.Summary); Assert.Equal(string.Format(CultureInfo.CurrentCulture, Strings.LibraryExportCount, 1, 3), model.Rows[0].Count);
        model.Rows[0].IsSelected = true; Assert.Null(model.AllSelected); Assert.Equal(["Alpha", "Alpine", "Beta", "Delta", "Gamma"], model.Selected.Order());

        // The name of a group finds its entries. Afterwards the groups are as the user left them.
        model.Search = "nothing"; Assert.Empty(model.VisibleRows); Assert.False(model.HasHits); Assert.True(model.CanExport);
        model.Search = "";
        Assert.Equal(["G", "Alpha", "Beta", "Alpine", "H", "I"], Listed()); Assert.True(model.Rows[0].IsSelected); Assert.Null(model.AllSelected);
        model.SetExpanded(model.Rows[0], false); Assert.Equal(["G", "H", "I"], Listed());
    }

    [Fact]
    public void TheExportOpensWhatIsSelectedInPart()
    {
        var model = Export("Beta", ("G", ["Alpha", "Beta"]), ("H", ["Gamma"]));
        Assert.Equal(["Beta"], model.Selected); Assert.Equal(["G", "Alpha", "Beta", "H"], model.VisibleRows.Select(r => r.Title));
        // An entry that is not offered, and a single group.
        Assert.Equal(3, Export("Unknown", ("G", ["Alpha", "Beta"]), ("H", ["Gamma"])).Selected.Count);
        Assert.Equal(["G", "Alpha"], Export(null, ("G", ["Alpha"])).VisibleRows.Select(r => r.Title));
    }

    [Fact]
    public async Task OnlyAnEntryTheUserChoseIsSelectedAloneForTheExport()
    {
        var (main, _, dialogs) = await Open(Library(["G"], Entry("A", 1, "G"), Entry("B", 2, "G"), Entry("C", 3)));
        string[]? offered = null;
        dialogs.ExportAnswer = model => { offered = model.Selected.Order().ToArray(); return false; };
        async Task<string[]> OfferedAsync() { await main.ExportLibraryAsync(true); return Assert.IsType<string[]>(offered); }
        var page = Assert.IsType<SectionLibraryViewModel>(main.CurrentViewModel);
        // The page selects its first entry by itself; that is no choice.
        Assert.Equal("A", page.Selected!.Entry.Name); Assert.Equal(["A", "B", "C"], await OfferedAsync());
        page.Search = "a"; page.Search = ""; Assert.Equal(["A", "B", "C"], await OfferedAsync());
        page.Selected = page.Entries.Single(e => e.Entry.Name == "B"); Assert.Equal(["B"], await OfferedAsync());
        page.Selected = page.Entries.Single(e => e.Entry.Name == "A"); Assert.Equal(["A"], await OfferedAsync());
        page.Selected = null; Assert.Equal(["A", "B", "C"], await OfferedAsync());
    }

    [Fact]
    public async Task OnlyAMaterialTheUserChoseIsSelectedAloneForTheExport()
    {
        var files = new Files(); files.Data[Materials] = MaterialLibraryCodec.Serialize(new([MaterialEntry("M1"), MaterialEntry("M2"), MaterialEntry("M3")]));
        var dialogs = new Dialogs();
        var main = new MainWindowViewModel(files: files, dialogs: dialogs, services: TestServices.Create(materialStore: new(files, Materials), sectionStore: new(files, Sections)));
        await main.Services.InitializeAsync();
        main.OpenLibrary(false);
        string[]? offered = null;
        dialogs.ExportAnswer = model => { offered = model.Selected.Order().ToArray(); return false; };
        var page = Assert.IsType<MaterialSelectionViewModel>(main.CurrentViewModel);
        async Task<string[]> OfferedAsync() { await main.ExportLibraryAsync(false); return Assert.IsType<string[]>(offered); }
        Assert.Equal(["M1", "M2", "M3"], await OfferedAsync());
        // A built-in material is no entry of the library.
        page.SelectedEntry = page.VisibleEntries.First(e => e.IsBuiltIn); Assert.Equal(["M1", "M2", "M3"], await OfferedAsync());
        page.SelectedEntry = page.VisibleEntries.Single(e => e.Name == "M1"); Assert.Equal(["M1"], await OfferedAsync());
        // After a deletion the page goes to the neighbor by itself.
        Assert.True(await page.DeleteSelectedAsync()); Assert.Equal("M2", page.SelectedEntry!.Name);
        Assert.Equal(["M2", "M3"], await OfferedAsync());
    }
}
