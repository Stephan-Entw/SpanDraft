using SpanDraft.Core.Sections.Parametric;
using SpanDraft.Core.Units;
using SpanDraft.Desktop.Libraries;
using SpanDraft.Desktop.Persistence;
using SpanDraft.Desktop.Services;
using Xunit;
using static SpanDraft.Tests.ProjectTestSupport;

namespace SpanDraft.Tests;

public sealed class SectionLibraryServiceTests
{
    private const string Path_ = "sections";

    private static SectionLibraryEntry Entry(string name, double side = .1) => new(name, new AngleSectionGeometry(M(side), M(.2), M(.005), M(0)));

    private static Task<LibraryMutationResult> Add(SectionLibraryService service, SectionLibraryEntry entry) =>
        service.AddAsync(entry.Name, entry.Section);

    // A change of name and definition only, as the editor makes it.
    private static Task<LibraryMutationResult> Replace(SectionLibraryService service, SectionLibraryEntry expected, SectionLibraryEntry replacement) =>
        service.ReplaceDefinitionAsync(expected, replacement.Name, replacement.Section);

    private static SectionLibraryService Create(Files files, params SectionLibraryEntry[] existing)
    {
        if (existing.Length > 0) files.Data[Path_] = SectionLibraryCodec.Serialize(new(existing));
        var service = new SectionLibraryService(new SectionLibraryStore(files, Path_));
        service.LoadAsync().GetAwaiter().GetResult();
        return service;
    }

    [Fact]
    public async Task BeforeTheLoadTheLibraryIsUnavailable()
    {
        var service = new SectionLibraryService(new SectionLibraryStore(new Files(), Path_));
        Assert.Equal(LibraryFailureKind.NotLoaded, service.State.Failure!.Kind);
        Assert.Equal(LibraryMutationOutcome.Unavailable, (await Add(service, Entry("A"))).Outcome);
    }

    [Fact]
    public async Task ADamagedFileMakesTheLibraryUnavailableAndFailsClosed()
    {
        var files = new Files(); var damaged = System.Text.Encoding.UTF8.GetBytes("{");
        files.Data[Path_] = damaged;
        var service = Create(files);
        Assert.False(service.State.IsAvailable); Assert.False(service.CanMutate);
        Assert.Equal(LibraryMutationOutcome.Unavailable, (await Add(service, Entry("A"))).Outcome);
        Assert.Equal(damaged, files.Data[Path_]); Assert.Empty(files.Writes);
    }

    [Fact]
    public async Task ASecurityExceptionWhileLoadingMakesTheLibraryUnavailableInsteadOfFailingTheLoad()
    {
        var files = new Files { BeforeRead = _ => throw new System.Security.SecurityException("denied") };
        var service = Create(files);
        Assert.False(service.State.IsAvailable); Assert.False(service.CanMutate);
        Assert.Equal(LibraryFailureKind.Access, service.State.Failure!.Kind);
        Assert.IsType<System.Security.SecurityException>(service.State.Failure.Cause);
        Assert.Equal(LibraryMutationOutcome.Unavailable, (await Add(service, Entry("A"))).Outcome);
        Assert.Empty(files.Writes);
    }

    [Fact]
    public void TheSharedServicesInitializeWithBothLibrariesUnavailableWhenAccessIsDeniedByTheSecurityPolicy()
    {
        var files = new Files { BeforeRead = path => path is "materials" or Path_ ? throw new System.Security.SecurityException("denied") : Task.CompletedTask };
        var services = TestServices.Create(materialStore: new(files, "materials"), sectionStore: new(files, Path_));
        Assert.False(services.Materials.State.IsAvailable); Assert.False(services.Sections.State.IsAvailable);
        Assert.Equal(LibraryFailureKind.Access, services.Materials.State.Failure!.Kind);
        Assert.Equal(LibraryFailureKind.Access, services.Sections.State.Failure!.Kind);
    }

    [Fact]
    public async Task AddReplaceRenameAndDeleteCommitWithOneChangedEach()
    {
        var files = new Files(); var service = Create(files);
        var revisions = new List<long>(); service.Changed += e => revisions.Add(e.Revision);
        Assert.True((await Add(service, Entry("A"))).Succeeded);
        Assert.True((await Replace(service, service.State.Snapshot!.Find("A")!, Entry("A", .15))).Succeeded);
        Assert.True((await service.RenameAsync(service.State.Snapshot!.Find("A")!, "B")).Succeeded);
        Assert.True((await service.DeleteAsync(service.State.Snapshot!.Find("B")!)).Succeeded);
        Assert.Equal([1, 2, 3, 4], revisions);
        Assert.Empty(service.State.Snapshot!.All);
    }

    [Fact]
    public async Task APublishedSnapshotIsNeverMutated()
    {
        var service = Create(new Files(), Entry("A"));
        var before = service.State.Snapshot!;
        await Add(service, Entry("B"));
        Assert.Single(before.All); Assert.Equal(2, service.State.Snapshot!.All.Count);
    }

    [Fact]
    public async Task StaleChecksAreStructuralNotReferenceBased()
    {
        var service = Create(new Files(), Entry("A"));
        // A different instance with the same name and definition is the same original.
        Assert.True((await Replace(service, Entry("A"), Entry("A", .12))).Succeeded);
        // A different definition under the same name is a changed original.
        var result = await service.DeleteAsync(Entry("A"));
        Assert.Equal(LibraryConflictKind.OriginalChanged, result.Conflict);
        Assert.NotNull(service.State.Snapshot!.Find("A"));
    }

    [Fact]
    public async Task AddingAnExistingNameAndRenamingOntoOneAreConflicts()
    {
        var service = Create(new Files(), Entry("A"), Entry("B", .12));
        Assert.Equal(LibraryConflictKind.AlreadyExists, (await Add(service, Entry("A", .3))).Conflict);
        Assert.Equal(LibraryConflictKind.TargetNameTaken, (await service.RenameAsync(service.State.Snapshot!.Find("A")!, "B")).Conflict);
        Assert.Equal(0, service.Revision);
    }

    [Fact]
    public async Task AMissingOriginalIsAConflictAndAnIndependentChangeIsNot()
    {
        var service = Create(new Files(), Entry("A"), Entry("B", .12));
        var a = service.State.Snapshot!.Find("A")!;
        await Replace(service, service.State.Snapshot!.Find("B")!, Entry("B", .13));
        Assert.True((await service.DeleteAsync(a)).Succeeded);
        Assert.Equal(LibraryConflictKind.OriginalMissing, (await service.DeleteAsync(a)).Conflict);
    }

    [Fact]
    public async Task AWriteFailureKeepsSnapshotRevisionAndSilence()
    {
        var files = new Files(); var service = Create(files, Entry("A"));
        var before = service.State.Snapshot; int changed = 0; service.Changed += _ => changed++;
        files.FailWritePath = Path_;
        var result = await Add(service, Entry("B"));
        Assert.Equal(LibraryMutationOutcome.PersistFailed, result.Outcome);
        Assert.Same(before, service.State.Snapshot); Assert.Equal(0, service.Revision); Assert.Equal(0, changed);
    }

    [Fact]
    public async Task ATransientServiceCannotBeChanged()
    {
        var service = SectionLibraryService.Transient();
        Assert.True(service.State.IsAvailable); Assert.False(service.CanMutate);
        Assert.Equal(LibraryMutationOutcome.Unavailable, (await Add(service, Entry("A"))).Outcome);
    }

    // ---- Groups, favorites and the transaction contract ---------------------------------------------------------

    private static async Task<(SectionLibraryService Service, Files Files, List<long> Revisions)> Observed(params SectionLibraryEntry[] existing)
    {
        var files = new Files(); var service = Create(files, existing);
        var revisions = new List<long>(); service.Changed += e => revisions.Add(e.Revision);
        await Task.CompletedTask;
        return (service, files, revisions);
    }

    private static UserSectionLibrary Lib(SectionLibraryService service) => service.State.Snapshot!;

    [Fact]
    public async Task AGroupIsCreatedTogetherWithTheAssignmentInOneTransaction()
    {
        var (service, files, revisions) = await Observed();
        var result = await service.AddAsync("W1", Entry("x").Section, new SectionGroupTarget.New("Wellen"));
        Assert.True(result.Succeeded); Assert.Equal([1L], revisions); Assert.Single(files.Writes);
        var library = Lib(service);
        Assert.Equal("Wellen", Assert.Single(library.Groups).Name); Assert.Equal("Wellen", library.Find("W1")!.GroupName);
        Assert.False(library.Find("W1")!.IsFavorite);
        Assert.Equal("Wellen", SectionLibraryCodec.Deserialize(files.Data[Path_]).Groups[0].Name);
    }

    [Fact]
    public async Task AFailedTransactionLeavesNoPartiallyCreatedGroup()
    {
        var (service, files, revisions) = await Observed(Entry("A"));
        var before = Lib(service);
        files.FailWritePath = Path_;
        Assert.Equal(LibraryMutationOutcome.PersistFailed, (await service.AddAsync("W", Entry("x").Section, new SectionGroupTarget.New("Wellen"))).Outcome);
        files.FailWritePath = null;
        Assert.Equal(LibraryMutationOutcome.Invalid, (await service.AddAsync("W", Entry("x").Section, new SectionGroupTarget.New("Favoriten"))).Outcome);
        Assert.Equal(LibraryMutationOutcome.Invalid, (await service.AddAsync("W", Entry("x").Section, new SectionGroupTarget.New(" "))).Outcome);
        Assert.Equal(LibraryConflictKind.AlreadyExists, (await service.AddAsync("a", Entry("x").Section, new SectionGroupTarget.New("Wellen"))).Conflict);
        Assert.Same(before, Lib(service)); Assert.Empty(Lib(service).Groups); Assert.Empty(revisions); Assert.Equal(0, service.Revision);
        Assert.Empty(files.Writes);
    }

    [Fact]
    public async Task FavoritesAndGroupsAreIndependentAndFavoritesKeepTheirGroup()
    {
        var (service, files, revisions) = await Observed(Entry("A"));
        Assert.True((await service.SetFavoriteAsync(Lib(service).Find("A")!, true)).Succeeded);
        Assert.True((await service.AssignGroupAsync(Lib(service).Find("A")!, new SectionGroupTarget.New("G"))).Succeeded);
        var a = Lib(service).Find("A")!; Assert.True(a.IsFavorite); Assert.Equal("G", a.GroupName);
        Assert.True((await service.SetFavoriteAsync(a, false)).Succeeded);
        a = Lib(service).Find("A")!; Assert.False(a.IsFavorite); Assert.Equal("G", a.GroupName);
        Assert.True((await service.AssignGroupAsync(a, SectionGroupTarget.Shape)).Succeeded);
        a = Lib(service).Find("A")!; Assert.Null(a.GroupName); Assert.Single(Lib(service).Groups);   // the group stays, empty
        Assert.Equal([1L, 2L, 3L, 4L], revisions); Assert.Equal(4, files.Writes.Count);
    }

    [Fact]
    public async Task AssigningToAnExistingGroupNeedsTheCurrentGroupInstance()
    {
        var (service, _, _) = await Observed(Entry("A"), Entry("B", .12));
        await service.AssignGroupAsync(Lib(service).Find("A")!, new SectionGroupTarget.New("G"));
        var group = Lib(service).Groups[0];
        Assert.True((await service.AssignGroupAsync(Lib(service).Find("B")!, new SectionGroupTarget.Existing(group))).Succeeded);
        Assert.Equal("G", Lib(service).Find("B")!.GroupName);
        await service.RenameGroupAsync(group, "H");
        var stale = await service.AssignGroupAsync(Lib(service).Find("B")!, new SectionGroupTarget.Existing(group));
        Assert.Equal(LibraryConflictKind.GroupMissing, stale.Conflict);
        Assert.Equal("H", Lib(service).Find("B")!.GroupName);
    }

    [Fact]
    public async Task RenamingAGroupChangesAllReferencesIncludingACaseOnlyChange()
    {
        var (service, files, revisions) = await Observed(Entry("A"), Entry("B", .12), Entry("C", .13));
        await service.AssignGroupAsync(Lib(service).Find("A")!, new SectionGroupTarget.New("Wellen"));
        await service.AssignGroupAsync(Lib(service).Find("B")!, new SectionGroupTarget.Existing(Lib(service).Groups[0]));
        await service.AssignGroupAsync(Lib(service).Find("C")!, new SectionGroupTarget.New("Achsen"));
        var wellen = Lib(service).Groups[0];
        Assert.True((await service.RenameGroupAsync(wellen, "WELLEN")).Succeeded);
        var library = Lib(service);
        Assert.Equal(new[] { "WELLEN", "Achsen" }, library.Groups.Select(g => g.Name));
        Assert.Equal(new[] { "WELLEN", "WELLEN", "Achsen" }, library.All.Select(e => e.GroupName));
        Assert.Equal(4L, revisions[^1]);
        // Another group's name and reserved names refuse; the old instance is gone.
        Assert.Equal(LibraryConflictKind.GroupAlreadyExists, (await service.RenameGroupAsync(library.Groups[0], "achsen")).Conflict);
        Assert.Equal(LibraryMutationOutcome.Invalid, (await service.RenameGroupAsync(library.Groups[0], "Custom")).Outcome);
        Assert.Equal(LibraryConflictKind.GroupMissing, (await service.RenameGroupAsync(wellen, "X")).Conflict);
        Assert.Equal(4, files.Writes.Count);
    }

    [Fact]
    public async Task GroupsMoveByOnePositionAgainstTheExpectedOrder()
    {
        var (service, _, revisions) = await Observed(Entry("A"), Entry("B", .12), Entry("C", .13));
        foreach (var name in new[] { "A", "B", "C" }) await service.AssignGroupAsync(Lib(service).Find(name)!, new SectionGroupTarget.New("G" + name));
        var order = Lib(service).Groups.ToArray(); revisions.Clear();
        Assert.True((await service.MoveGroupAsync(order[2], SectionGroupMove.Earlier, order)).Succeeded);
        Assert.Equal(new[] { order[0], order[2], order[1] }, Lib(service).Groups);
        // The order moved on: the stale expectation is a conflict, and nothing moves.
        Assert.Equal(LibraryConflictKind.GroupOrderChanged, (await service.MoveGroupAsync(order[0], SectionGroupMove.Later, order)).Conflict);
        Assert.Equal(new[] { order[0], order[2], order[1] }, Lib(service).Groups);
        // The ends are fixed: a move beyond them changes nothing and is no new state.
        var now = Lib(service).Groups.ToArray();
        var edge = await service.MoveGroupAsync(now[0], SectionGroupMove.Earlier, now);
        Assert.True(edge.Succeeded); Assert.Equal(service.Revision, edge.Revision); Assert.Equal([4L], revisions);
    }

    [Fact]
    public async Task DeletingAGroupReturnsMembersToTheirShapeGroupAndKeepsFavorites()
    {
        var (service, _, revisions) = await Observed(Entry("A"), Entry("B", .12));
        await service.AssignGroupAsync(Lib(service).Find("A")!, new SectionGroupTarget.New("G"));
        await service.SetFavoriteAsync(Lib(service).Find("A")!, true);
        var group = Lib(service).Groups[0];
        Assert.True((await service.DeleteGroupAsync(group, ["A"])).Succeeded);
        var a = Lib(service).Find("A")!;
        Assert.Null(a.GroupName); Assert.True(a.IsFavorite); Assert.Empty(Lib(service).Groups); Assert.Equal(2, Lib(service).All.Count);
        Assert.Equal(LibraryConflictKind.GroupMissing, (await service.DeleteGroupAsync(group, [])).Conflict);
        Assert.Equal(3, revisions.Count);
    }

    [Fact]
    public async Task AnEmptyGroupSurvivesAndCanBeDeletedWithNoMembers()
    {
        var (service, _, _) = await Observed(Entry("A"));
        await service.AssignGroupAsync(Lib(service).Find("A")!, new SectionGroupTarget.New("G"));
        await service.DeleteAsync(Lib(service).Find("A")!);
        Assert.Empty(Lib(service).All); Assert.Single(Lib(service).Groups);
        Assert.True((await service.DeleteGroupAsync(Lib(service).Groups[0], [])).Succeeded);
        Assert.Empty(Lib(service).Groups);
    }

    [Fact]
    public async Task DeletingAGroupWithTheSameMemberCountButADifferentMembershipIsAConflict()
    {
        var (service, _, revisions) = await Observed(Entry("A"), Entry("B", .12));
        await service.AssignGroupAsync(Lib(service).Find("A")!, new SectionGroupTarget.New("G"));
        var group = Lib(service).Groups[0];
        // The user confirmed "A"; meanwhile A leaves and B joins: still one member.
        await service.AssignGroupAsync(Lib(service).Find("A")!, SectionGroupTarget.Shape);
        await service.AssignGroupAsync(Lib(service).Find("B")!, new SectionGroupTarget.Existing(group));
        revisions.Clear();
        var result = await service.DeleteGroupAsync(group, ["A"]);
        Assert.Equal(LibraryConflictKind.GroupMembersChanged, result.Conflict);
        Assert.Equal("G", Lib(service).Find("B")!.GroupName); Assert.Single(Lib(service).Groups); Assert.Empty(revisions);
    }

    [Fact]
    public async Task DeletingAGroupAfterAGeometryOrFavoriteChangeOfAMemberSucceedsAndKeepsThatChange()
    {
        var (service, _, _) = await Observed(Entry("A"), Entry("B", .12));
        await service.AssignGroupAsync(Lib(service).Find("A")!, new SectionGroupTarget.New("G"));
        await service.AssignGroupAsync(Lib(service).Find("B")!, new SectionGroupTarget.Existing(Lib(service).Groups[0]));
        var group = Lib(service).Groups[0];
        await service.ReplaceDefinitionAsync(Lib(service).Find("A")!, "A", Entry("x", .3).Section);
        await service.SetFavoriteAsync(Lib(service).Find("B")!, true);
        Assert.True((await service.DeleteGroupAsync(group, ["A", "B"])).Succeeded);
        var a = Lib(service).Find("A")!; var b = Lib(service).Find("B")!;
        Assert.Null(a.GroupName); Assert.Null(b.GroupName); Assert.True(b.IsFavorite);
        Assert.True(SectionLibraryEntry.SameDefinition(Entry("x", .3).Section, a.Section));
    }

    [Fact]
    public async Task DuplicatingIntoAGroupThatWasDeletedAndRecreatedUnderTheSameNameIsAConflict()
    {
        var (service, _, _) = await Observed(Entry("A"));
        await service.AssignGroupAsync(Lib(service).Find("A")!, new SectionGroupTarget.New("G"));
        var oldGroup = Lib(service).Groups[0];
        await service.DeleteGroupAsync(oldGroup, ["A"]);
        await service.AssignGroupAsync(Lib(service).Find("A")!, new SectionGroupTarget.New("G"));
        Assert.Equal("G", Lib(service).Groups[0].Name); Assert.NotSame(oldGroup, Lib(service).Groups[0]);
        var duplicate = await service.AddAsync("A copy", Entry("x").Section, new SectionGroupTarget.Existing(oldGroup));
        Assert.Equal(LibraryConflictKind.GroupMissing, duplicate.Conflict);
        Assert.Null(Lib(service).Find("A copy"));
        Assert.True((await service.AddAsync("A copy", Entry("x").Section, new SectionGroupTarget.Existing(Lib(service).Groups[0]))).Succeeded);
        Assert.Equal("G", Lib(service).Find("A copy")!.GroupName); Assert.False(Lib(service).Find("A copy")!.IsFavorite);
    }

    [Fact]
    public async Task OnlyTheTargetDecidesTheGroupNeverTheEntryThatWasSeen()
    {
        var (service, _, _) = await Observed(Entry("A"));
        await service.AssignGroupAsync(Lib(service).Find("A")!, new SectionGroupTarget.New("G"));
        await service.AssignGroupAsync(Lib(service).Find("A")!, new SectionGroupTarget.New("H"));
        var inG = new SectionLibraryEntry("A", Entry("A").Section, "G");   // what a stale editor may still hold
        Assert.Equal(LibraryConflictKind.OriginalChanged, (await service.ReplaceAsync(inG, "A", Entry("x").Section, SectionGroupTarget.Shape)).Conflict);
        var current = Lib(service).Find("A")!;
        Assert.Equal("H", current.GroupName);
        Assert.True((await service.ReplaceAsync(current, "A", Entry("x").Section, SectionGroupTarget.Shape)).Succeeded);
        Assert.Null(Lib(service).Find("A")!.GroupName);
        Assert.True((await service.ReplaceAsync(Lib(service).Find("A")!, "A", Entry("x").Section, new SectionGroupTarget.Existing(Lib(service).Groups[0]))).Succeeded);
        Assert.Equal("G", Lib(service).Find("A")!.GroupName);
        // Adding by shape never takes a group from anywhere.
        await service.AddAsync("B", Entry("x").Section);
        Assert.Null(Lib(service).Find("B")!.GroupName);
    }

    [Fact]
    public async Task NameRenameAndDefinitionChangesKeepGroupAndFavoriteButAFullEditMayMoveTheGroup()
    {
        var (service, _, _) = await Observed(Entry("A"));
        await service.AssignGroupAsync(Lib(service).Find("A")!, new SectionGroupTarget.New("G"));
        await service.SetFavoriteAsync(Lib(service).Find("A")!, true);
        await service.ReplaceDefinitionAsync(Lib(service).Find("A")!, "A", SectionTestShapes.Shape(2));          // geometry
        Assert.True(Lib(service).Find("A") is { GroupName: "G", IsFavorite: true });
        await service.RenameAsync(Lib(service).Find("A")!, "Renamed");                                           // rename
        Assert.True(Lib(service).Find("Renamed") is { GroupName: "G", IsFavorite: true });
        await service.ReplaceDefinitionAsync(Lib(service).Find("Renamed")!, "Renamed", SectionTestShapes.Shape(3)); // another shape
        Assert.True(Lib(service).Find("Renamed") is { GroupName: "G", IsFavorite: true });
        await service.ReplaceAsync(Lib(service).Find("Renamed")!, "Renamed", SectionTestShapes.Shape(3), SectionGroupTarget.Shape); // full edit
        Assert.True(Lib(service).Find("Renamed") is { GroupName: null, IsFavorite: true });
    }

    [Fact]
    public async Task ChangingOnlyTheLetterCaseOfAnEntryNameIsARealChange()
    {
        var (service, files, revisions) = await Observed(Entry("Welle"));
        await service.SetFavoriteAsync(Lib(service).Find("Welle")!, true);
        Assert.True((await service.RenameAsync(Lib(service).Find("Welle")!, "WELLE")).Succeeded);
        Assert.Equal("WELLE", Lib(service).All[0].Name); Assert.True(Lib(service).All[0].IsFavorite);
        Assert.Equal([1L, 2L], revisions); Assert.Equal(2, files.Writes.Count);
        Assert.Equal("WELLE", SectionLibraryCodec.Deserialize(files.Data[Path_]).All[0].Name);
        // The old spelling is a different state of the same entry: a stale delete does not match.
        Assert.Equal(LibraryConflictKind.OriginalChanged, (await service.DeleteAsync(Entry("Welle"))).Conflict);
    }

    [Fact]
    public async Task ChangingOnlyTheLetterCaseOfAGroupNameIsARealChange()
    {
        var (service, _, revisions) = await Observed(Entry("A"));
        await service.AssignGroupAsync(Lib(service).Find("A")!, new SectionGroupTarget.New("Wellen"));
        var old = Lib(service).Groups[0];
        Assert.True((await service.RenameGroupAsync(old, "wellen")).Succeeded);
        Assert.Equal("wellen", Lib(service).Groups[0].Name); Assert.Equal("wellen", Lib(service).All[0].GroupName);
        Assert.Equal([1L, 2L], revisions);
        // Renaming to the exact same name is no change.
        var same = await service.RenameGroupAsync(Lib(service).Groups[0], "wellen");
        Assert.True(same.Succeeded); Assert.Equal(2L, same.Revision); Assert.Equal([1L, 2L], revisions);
    }

    [Fact]
    public async Task AnUnchangedOperationCommitsWithoutWriteRevisionOrEvent()
    {
        var (service, files, revisions) = await Observed(Entry("A"));
        await service.SetFavoriteAsync(Lib(service).Find("A")!, true); files.Writes.Clear(); revisions.Clear();
        var before = Lib(service);
        var results = new[]
        {
            await service.SetFavoriteAsync(Lib(service).Find("A")!, true),
            await service.AssignGroupAsync(Lib(service).Find("A")!, SectionGroupTarget.Shape),
            await service.ReplaceDefinitionAsync(Lib(service).Find("A")!, "A", Entry("A").Section),
            await service.ReplaceAsync(Lib(service).Find("A")!, "A", Entry("A").Section, SectionGroupTarget.Shape),
            await service.RenameAsync(Lib(service).Find("A")!, "A")
        };
        Assert.All(results, r => { Assert.Equal(LibraryMutationOutcome.Committed, r.Outcome); Assert.Equal(1L, r.Revision); });
        Assert.Empty(files.Writes); Assert.Empty(revisions); Assert.Same(before, Lib(service)); Assert.Equal(1, service.Revision);
    }

    [Fact]
    public async Task AStaleExpectationIsAConflictBeforeAnythingCanBeAnUnchangedOperation()
    {
        var (service, files, revisions) = await Observed(Entry("A"));
        var stale = Lib(service).Find("A")!;
        await service.SetFavoriteAsync(stale, true); files.Writes.Clear(); revisions.Clear();
        // The change would leave the library as it is, but it was decided on an outdated view.
        var result = await service.SetFavoriteAsync(stale, true);
        Assert.Equal(LibraryMutationOutcome.Conflict, result.Outcome); Assert.Equal(LibraryConflictKind.OriginalChanged, result.Conflict);
        Assert.Equal(LibraryConflictKind.OriginalChanged, (await service.AssignGroupAsync(stale, SectionGroupTarget.Shape)).Conflict);
        Assert.Equal(LibraryConflictKind.OriginalChanged, (await service.ReplaceDefinitionAsync(stale, "A", stale.Section)).Conflict);
        var group = new SectionLibraryGroup("Ghost");
        Assert.Equal(LibraryConflictKind.GroupMissing, (await service.DeleteGroupAsync(group, [])).Conflict);
        Assert.Equal(LibraryConflictKind.GroupMissing, (await service.RenameGroupAsync(group, "Ghost")).Conflict);
        Assert.Empty(files.Writes); Assert.Empty(revisions);
    }

    [Fact]
    public async Task IndependentChangesToDifferentEntriesNeverBlockEachOtherButTheSameEntryDoes()
    {
        var (service, _, _) = await Observed(Entry("A"), Entry("B", .12), Entry("C", .13));
        var a0 = Lib(service).Find("A")!; var b0 = Lib(service).Find("B")!;           // two windows hold the same view
        Assert.True((await service.ReplaceDefinitionAsync(a0, "A", Entry("x", .3).Section)).Succeeded);
        Assert.True((await service.SetFavoriteAsync(b0, true)).Succeeded);            // the revision moved on, B did not
        Assert.True((await service.AssignGroupAsync(Lib(service).Find("C")!, new SectionGroupTarget.New("G"))).Succeeded);
        Assert.Equal(LibraryConflictKind.OriginalChanged, (await service.ReplaceDefinitionAsync(a0, "A", Entry("x", .31).Section)).Conflict);
        Assert.Equal(LibraryConflictKind.OriginalChanged, (await service.SetFavoriteAsync(b0, false)).Conflict);
        Assert.Equal(LibraryConflictKind.OriginalChanged, (await service.RenameAsync(b0, "B2")).Conflict);
        Assert.True(SectionLibraryEntry.SameDefinition(Entry("x", .3).Section, Lib(service).Find("A")!.Section));
        Assert.True(Lib(service).Find("B")!.IsFavorite);
    }

    [Fact]
    public async Task ADeletedEntryIsMissingForEveryOperation()
    {
        var (service, _, _) = await Observed(Entry("A"), Entry("B", .12));
        var a = Lib(service).Find("A")!;
        await service.DeleteAsync(a);
        Assert.Equal(LibraryConflictKind.OriginalMissing, (await service.SetFavoriteAsync(a, true)).Conflict);
        Assert.Equal(LibraryConflictKind.OriginalMissing, (await service.AssignGroupAsync(a, SectionGroupTarget.Shape)).Conflict);
        Assert.Equal(LibraryConflictKind.OriginalMissing, (await service.ReplaceDefinitionAsync(a, "A", a.Section)).Conflict);
        Assert.Equal(LibraryConflictKind.OriginalMissing, (await service.RenameAsync(a, "Z")).Conflict);
    }

    [Fact]
    public async Task DeletingAndRecreatingAnIdenticalEntryIsTheSameState()
    {
        var (service, _, _) = await Observed(Entry("A"));
        var before = Lib(service).Find("A")!;
        await service.DeleteAsync(before);
        await service.AddAsync("A", Entry("A").Section);
        Assert.True((await service.ReplaceDefinitionAsync(before, "A", Entry("x", .3).Section)).Succeeded);
    }

    [Fact]
    public async Task PublishedSnapshotsAreFrozenAndGroupInstancesSurviveUnrelatedChanges()
    {
        var (service, _, _) = await Observed(Entry("A"));
        await service.AssignGroupAsync(Lib(service).Find("A")!, new SectionGroupTarget.New("G"));
        var snapshot = Lib(service); var group = snapshot.Groups[0];
        Assert.True(snapshot.IsFrozen);
        Assert.Throws<InvalidOperationException>(() => snapshot.Add(Entry("Z")));
        Assert.Throws<InvalidOperationException>(() => snapshot.RemoveGroup(group));
        await service.AddAsync("B", Entry("x").Section);
        await service.SetFavoriteAsync(Lib(service).Find("B")!, true);
        Assert.Same(group, Lib(service).Groups[0]); Assert.NotSame(snapshot, Lib(service)); Assert.True(Lib(service).IsFrozen);
        Assert.Single(snapshot.All); Assert.Equal("G", snapshot.All[0].GroupName);
        Assert.Throws<NotSupportedException>(() => ((IList<SectionLibraryGroup>)snapshot.Groups).RemoveAt(0));
    }

    [Fact]
    public async Task EveryFailedWriteLeavesSnapshotRevisionFileAndEventsUntouched()
    {
        var (service, files, revisions) = await Observed(Entry("A"), Entry("B", .12));
        await service.AssignGroupAsync(Lib(service).Find("A")!, new SectionGroupTarget.New("G"));
        var group = Lib(service).Groups[0]; var snapshot = Lib(service); byte[] file = files.Data[Path_].ToArray(); revisions.Clear();
        files.FailWritePath = Path_;
        var a = Lib(service).Find("A")!; var b = Lib(service).Find("B")!;
        var failed = new[]
        {
            await service.SetFavoriteAsync(b, true), await service.AssignGroupAsync(b, new SectionGroupTarget.Existing(group)),
            await service.AssignGroupAsync(b, new SectionGroupTarget.New("H")), await service.RenameGroupAsync(group, "H"),
            await service.DeleteGroupAsync(group, ["A"]), await service.DeleteAsync(b), await service.RenameAsync(b, "C"),
            await service.AddAsync("N", Entry("x").Section), await service.ReplaceAsync(a, "A", Entry("x").Section, SectionGroupTarget.Shape)
        };
        Assert.All(failed, r => Assert.Equal(LibraryMutationOutcome.PersistFailed, r.Outcome));
        Assert.Same(snapshot, Lib(service)); Assert.Equal(1, service.Revision); Assert.Empty(revisions);
        Assert.Equal(file, files.Data[Path_]); Assert.Equal("G", Lib(service).Find("A")!.GroupName);
    }

    [Fact]
    public async Task EachSuccessfulChangeRaisesExactlyOneChangedEventAfterTheStateIsPublished()
    {
        var files = new Files(); var service = Create(files);
        var seen = new List<(long Revision, int Entries, int Groups)>();
        service.Changed += e => seen.Add((e.Revision, Lib(service).All.Count, Lib(service).Groups.Count));
        await service.AddAsync("A", Entry("x").Section, new SectionGroupTarget.New("G"));
        var group = Lib(service).Groups[0];
        await service.RenameGroupAsync(group, "H");
        await service.DeleteGroupAsync(Lib(service).Groups[0], ["A"]);
        Assert.Equal([(1L, 1, 1), (2L, 1, 1), (3L, 1, 0)], seen);
    }

    [Fact]
    public async Task ATransientServiceCannotChangeGroupsEither()
    {
        var service = SectionLibraryService.Transient();
        Assert.True(Lib(service).IsFrozen);
        Assert.Equal(LibraryMutationOutcome.Unavailable, (await service.AddAsync("A", Entry("x").Section, new SectionGroupTarget.New("G"))).Outcome);
        Assert.Equal(LibraryMutationOutcome.Unavailable, (await service.DeleteGroupAsync(new("G"), [])).Outcome);
    }

    [Fact]
    public async Task ALoadedLibraryIsPublishedFrozenWithItsGroups()
    {
        var files = new Files();
        files.Data[Path_] = SectionLibraryCodec.Serialize(new([new("A", Entry("x").Section, "G", true)], [new SectionLibraryGroup("G"), new("Leer")]));
        var service = Create(files);
        Assert.True(Lib(service).IsFrozen); Assert.Equal(2, Lib(service).Groups.Count); Assert.True(Lib(service).All[0].IsFavorite);
        await Task.CompletedTask;
    }

    // ---- Overlapping mutations: the first write is held, the second mutation starts meanwhile -----------------------

    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(20);

    /// <summary>Holds only the first write before the atomic store, so an unprotected second mutation would pass it.</summary>
    private sealed class FirstWriteGate
    {
        private readonly TaskCompletionSource _reached = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _calls;
        public int WriteAttempts => Volatile.Read(ref _calls);
        public Task Reached => _reached.Task.WaitAsync(Limit);
        public void Release() => _release.TrySetResult();
        /// <summary>Counts and holds writes of the library file itself; its versions are written before it, under the same lock.</summary>
        public Task Hook(string path, byte[] bytes, CancellationToken token)
        {
            if (path != Path_) return Task.CompletedTask;
            if (Interlocked.Increment(ref _calls) != 1) return Task.CompletedTask;
            _reached.TrySetResult();
            return _release.Task.WaitAsync(Limit, token);
        }
    }

    public static IEnumerable<object[]> OverlappingScenarios() =>
        new[] { "SameGroupCreated", "DifferentEntries", "SameEntryEditedDifferently", "SameEntryDeleted" }.Select(name => new object[] { name });

    [Theory]
    [MemberData(nameof(OverlappingScenarios))]
    public async Task OverlappingMutationsAreSerializedByTheWriteLock(string scenario)
    {
        var files = new Files(); var gate = new FirstWriteGate(); files.BeforeWrite = gate.Hook;
        var service = Create(files, Entry("A"), Entry("B", .12));
        var a = Lib(service).Find("A")!; var b = Lib(service).Find("B")!; var before = Lib(service);
        byte[] original = files.Data[Path_].ToArray();
        var events = new List<long>(); service.Changed += e => events.Add(e.Revision);
        var changed = Entry("x", .3).Section;
        (Func<Task<LibraryMutationResult>> First, Func<Task<LibraryMutationResult>> Second, LibraryConflictKind? Conflict) plan = scenario switch
        {
            "SameGroupCreated" => (() => service.AssignGroupAsync(a, new SectionGroupTarget.New("Wellen")),
                () => service.AssignGroupAsync(b, new SectionGroupTarget.New("WELLEN")), LibraryConflictKind.GroupAlreadyExists),
            "DifferentEntries" => (() => service.SetFavoriteAsync(a, true),
                () => service.ReplaceDefinitionAsync(b, "B", changed), null),
            "SameEntryEditedDifferently" => (() => service.SetFavoriteAsync(a, true),
                () => service.ReplaceDefinitionAsync(a, "A", changed), LibraryConflictKind.OriginalChanged),
            _ => (() => service.DeleteAsync(a), () => service.DeleteAsync(a), LibraryConflictKind.OriginalMissing)
        };
        Task<LibraryMutationResult>? first = null, second = null;
        try
        {
            first = plan.First();
            await gate.Reached;
            second = plan.Second();
            // The first mutation sits in front of the atomic write. The second must neither finish nor reach the store:
            // without the lock it would run straight through, because it hits no hook.
            Assert.False(first.IsCompleted); Assert.False(second.IsCompleted);
            Assert.Equal(1, gate.WriteAttempts); Assert.Empty(files.Writes);
            Assert.Same(before, Lib(service)); Assert.Equal(0, service.Revision); Assert.Empty(events);
            Assert.Equal(original, files.Data[Path_]);
        }
        finally { gate.Release(); }
        var token = TestContext.Current.CancellationToken;
        var firstResult = await first!.WaitAsync(Limit, token); var secondResult = await second!.WaitAsync(Limit, token);
        var persisted = SectionLibraryCodec.Deserialize(files.Data[Path_]);
        Assert.True(firstResult.Succeeded); Assert.Equal(1L, firstResult.Revision);
        if (plan.Conflict is { } conflict)
        {
            Assert.Equal(LibraryMutationOutcome.Conflict, secondResult.Outcome); Assert.Equal(conflict, secondResult.Conflict);
            Assert.Single(files.Writes); Assert.Equal(1, service.Revision); Assert.Equal([1L], events);
            Assert.Equal(1, gate.WriteAttempts);
        }
        else
        {
            Assert.True(secondResult.Succeeded); Assert.Equal(2L, secondResult.Revision);
            Assert.Equal(2, files.Writes.Count); Assert.Equal(2, service.Revision); Assert.Equal([1L, 2L], events);
        }
        Assert.Equal(SectionLibraryCodec.Serialize(Lib(service)), files.Data[Path_]);
        Assert.Equal(SectionLibraryCodec.Serialize(persisted), files.Data[Path_]);
        switch (scenario)
        {
            case "SameGroupCreated":
                Assert.Equal("Wellen", Assert.Single(Lib(service).Groups).Name);
                Assert.Equal("Wellen", Lib(service).Find("A")!.GroupName); Assert.Null(Lib(service).Find("B")!.GroupName); break;
            case "DifferentEntries":
                Assert.True(Lib(service).Find("A")!.IsFavorite);
                Assert.True(SectionLibraryEntry.SameDefinition(changed, Lib(service).Find("B")!.Section)); break;
            case "SameEntryEditedDifferently":
                Assert.True(Lib(service).Find("A")!.IsFavorite);
                Assert.True(SectionLibraryEntry.SameDefinition(a.Section, Lib(service).Find("A")!.Section)); break;
            default:
                Assert.Null(Lib(service).Find("A")); Assert.NotNull(Lib(service).Find("B")); break;
        }
    }

    // ---- Moving groups ---------------------------------------------------------------------------------------------

    private static async Task<(SectionLibraryService Service, Files Files, List<long> Events, SectionLibraryGroup[] Order)> ThreeGroups()
    {
        var files = new Files();
        var service = Create(files, Entry("A"), Entry("B", .12), Entry("C", .13));
        foreach (var name in new[] { "A", "B", "C" }) await service.AssignGroupAsync(Lib(service).Find(name)!, new SectionGroupTarget.New("G" + name));
        await service.SetFavoriteAsync(Lib(service).Find("B")!, true);
        var events = new List<long>(); service.Changed += e => events.Add(e.Revision);
        return (service, files, events, Lib(service).Groups.ToArray());
    }

    [Fact]
    public async Task AFailedMoveOfAGroupLeavesNothingBehindAndTheSameMoveSucceedsAfterwards()
    {
        var (service, files, events, order) = await ThreeGroups();
        var snapshot = Lib(service); byte[] file = files.Data[Path_].ToArray(); long revision = service.Revision;
        var entries = snapshot.All.ToArray();
        files.Writes.Clear(); events.Clear();
        files.FailWritePath = Path_;
        var failed = await service.MoveGroupAsync(order[1], SectionGroupMove.Earlier, order);
        Assert.Equal(LibraryMutationOutcome.PersistFailed, failed.Outcome);
        Assert.Same(snapshot, Lib(service));
        Assert.Equal(order, Lib(service).Groups); Assert.True(order.Zip(Lib(service).Groups).All(p => ReferenceEquals(p.First, p.Second)));
        Assert.Equal(entries.Select(e => (e.Name, e.GroupName, e.IsFavorite)), Lib(service).All.Select(e => (e.Name, e.GroupName, e.IsFavorite)));
        Assert.True(entries.Zip(Lib(service).All).All(p => ReferenceEquals(p.First, p.Second)));
        Assert.Equal(file, files.Data[Path_]); Assert.Equal(revision, service.Revision);
        Assert.Empty(events); Assert.Empty(files.Writes);

        files.FailWritePath = null;
        var retried = await service.MoveGroupAsync(order[1], SectionGroupMove.Earlier, order);
        Assert.True(retried.Succeeded); Assert.Equal(revision + 1, retried.Revision);
        Assert.Equal(new[] { order[1], order[0], order[2] }, Lib(service).Groups);
        Assert.Equal(entries.Select(e => (e.Name, e.GroupName, e.IsFavorite)), Lib(service).All.Select(e => (e.Name, e.GroupName, e.IsFavorite)));
        Assert.Single(files.Writes); Assert.Equal([revision + 1], events);
        Assert.Equal(new[] { "GB", "GA", "GC" }, SectionLibraryCodec.Deserialize(files.Data[Path_]).Groups.Select(g => g.Name));
    }

    public static IEnumerable<object[]> InvalidMoves() =>
        from index in new[] { 0, 1, 2 }
        from value in new[] { -1, 2, 3, int.MinValue, int.MaxValue }
        select new object[] { index, value };

    [Theory]
    [MemberData(nameof(InvalidMoves))]
    public async Task AnUndefinedMoveDirectionIsInvalidAndChangesNothing(int index, int value)
    {
        var (service, files, events, order) = await ThreeGroups();
        var snapshot = Lib(service); byte[] file = files.Data[Path_].ToArray(); long revision = service.Revision;
        files.Writes.Clear(); events.Clear();
        var result = await service.MoveGroupAsync(order[index], (SectionGroupMove)value, order);
        Assert.Equal(LibraryMutationOutcome.Invalid, result.Outcome);
        Assert.IsType<ArgumentOutOfRangeException>(result.Failure);
        Assert.Same(snapshot, Lib(service)); Assert.Equal(order, Lib(service).Groups);
        Assert.Equal(file, files.Data[Path_]); Assert.Equal(revision, service.Revision);
        Assert.Empty(files.Writes); Assert.Empty(events);
        // A defined direction at the same place still works, so the test does not pass for the wrong reason.
        Assert.Equal(LibraryMutationOutcome.Committed, (await service.MoveGroupAsync(order[index], SectionGroupMove.Later, order)).Outcome);
    }

    [Fact]
    public async Task AddingWithFavoriteAndNewGroupIsOneAtomicTransactionAndTheDefaultStaysNoFavorite()
    {
        var (service, files, revisions) = await Observed(Entry("A"));
        Assert.True((await service.AddAsync("Plain", Entry("x").Section)).Succeeded);
        Assert.False(Lib(service).Find("Plain")!.IsFavorite);
        revisions.Clear();
        Assert.True((await service.AddAsync("W", Entry("y").Section, new SectionGroupTarget.New("Wellen"), isFavorite: true)).Succeeded);
        var w = Lib(service).Find("W")!;
        Assert.True(w.IsFavorite); Assert.Equal("Wellen", w.GroupName);
        Assert.Single(revisions);
        var stored = SectionLibraryCodec.Deserialize(files.Data[Path_]);
        Assert.True(stored.Find("W")!.IsFavorite); Assert.Equal("Wellen", stored.Find("W")!.GroupName);
    }

    [Fact]
    public async Task AFailedAddWithFavoriteAndNewGroupLeavesNeitherEntryNorGroup()
    {
        var (service, files, revisions) = await Observed(Entry("A"));
        var before = Lib(service);
        files.FailWritePath = Path_;
        Assert.Equal(LibraryMutationOutcome.PersistFailed,
            (await service.AddAsync("W", Entry("y").Section, new SectionGroupTarget.New("Wellen"), isFavorite: true)).Outcome);
        Assert.Same(before, Lib(service)); Assert.Empty(revisions);
    }
}
