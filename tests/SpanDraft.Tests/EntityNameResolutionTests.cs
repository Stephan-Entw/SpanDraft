using System.Globalization;
using SpanDraft.Core.Supports;
using SpanDraft.Core.Units;
using SpanDraft.Desktop.Persistence;
using SpanDraft.Desktop.Presentation;
using SpanDraft.Desktop.Resources;
using SpanDraft.Desktop.State;
using SpanDraft.Desktop.ViewModels;
using Xunit;
using static SpanDraft.Tests.ProjectTestSupport;

namespace SpanDraft.Tests;

/// <summary>Detection, suggestion, validation and atomic application of reserved or long user-defined identifiers.</summary>
public sealed class EntityNameResolutionTests
{
    internal static Guid SupportG => SelfWeightTestProjects.ReservedSupport;
    internal static Guid ForceG => SelfWeightTestProjects.ReservedForce;
    internal static Guid MomentG => SelfWeightTestProjects.ReservedMoment;
    internal static Guid LoadG => SelfWeightTestProjects.ReservedLoad;
    internal static Guid ReleaseG => SelfWeightTestProjects.ReservedRelease;
    internal static Guid LongId => SelfWeightTestProjects.LongName;
    internal static EditorDocument Representative(bool? selfWeight = null, int segments = 1) =>
        SelfWeightTestProjects.ReservedNames(selfWeight, segments);

    [Fact]
    public void ConflictsFollowDocumentOrderAndTheActualEntityType()
    {
        var conflicts = EntityNameResolution.FindConflicts(Representative());
        // The long support name "Left end" is a conflict of its own, between the reserved support and force.
        Assert.Equal([SupportG, LongId, ForceG, MomentG, LoadG, ReleaseG], conflicts.Select(c => c.Id));
        Assert.Equal([AutoNameKind.Support, AutoNameKind.Support, AutoNameKind.Force, AutoNameKind.Moment,
            AutoNameKind.DistributedLoad, AutoNameKind.MomentRelease], conflicts.Select(c => c.Kind));
        Assert.Equal(["g1", "Left end", "g2", "g01", "g99", "g"], conflicts.Select(c => c.Name)); // A bare g only without active weight.
        Assert.Equal([true, false, true, true, true, true], conflicts.Select(c => c.IsReserved));
        Assert.Equal([false, true, false, false, false, false], conflicts.Select(c => c.IsTooLong));
        Assert.Equal([false, true, false, false, false, false], conflicts.Select(c => c.TransfersNameToNote));
        Assert.Equal(M(0), conflicts[4].Start); Assert.Equal(M(2), conflicts[4].End); Assert.Null(conflicts[2].End);
        // F1 is occupied, so the force counter at 1 continues with F2; q1 is skipped by the counter at 2.
        // The namespace is case-insensitive and includes the existing names: g1 and g2 block G1 and G2. The two
        // support conflicts receive distinct suggestions.
        Assert.Equal(["A", "B", "F2", "M1", "q2", "G3"], conflicts.Select(c => c.Suggestion));
    }

    [Theory]
    [InlineData("g", true)] [InlineData("G", true)] [InlineData("g0", true)] [InlineData("g01", true)] [InlineData("g123", true)]
    [InlineData("G1", false)] [InlineData("gA", false)] [InlineData("gx", false)] [InlineData("Ag", false)] [InlineData("q1", false)]
    public void TheReservationCoversBareAndLowercaseNumberedNamesOnly(string name, bool reserved)
    {
        var d = SelfWeightTestProjects.Document();
        d = d.WithLoads([new EditorPointForce(Guid.NewGuid(), M(1), Force.FromNewtons(1), name)]);
        Assert.Equal(reserved, EntityNameResolution.FindConflicts(d).Count == 1);
    }

    [Theory]
    [InlineData(null, 1)] [InlineData(false, 1)] [InlineData(true, 1)] [InlineData(null, 3)] [InlineData(true, 3)]
    public void ConflictsAreFoundWhateverTheSelfWeightAndSegmentCount(bool? selfWeight, int segments)
    {
        // g99 on a single segment is reserved exactly like g1 on several segments.
        Assert.Equal(6, EntityNameResolution.FindConflicts(Representative(selfWeight, segments)).Count);
    }

    [Fact]
    public void SeveralConflictsOfOneKindReceiveDistinctSuggestionsWithoutConsumingCounters()
    {
        var d = SelfWeightTestProjects.Document().WithLoads([
            new EditorPointForce(Guid.NewGuid(), M(.5), Force.FromNewtons(1), "F1"),
            new EditorPointForce(Guid.NewGuid(), M(.6), Force.FromNewtons(1), "f2"),
            new EditorPointForce(Guid.NewGuid(), M(1), Force.FromNewtons(1), "g1"),
            new EditorPointForce(Guid.NewGuid(), M(2), Force.FromNewtons(1), "g2")], new(nextForceNumber: 3));
        var conflicts = EntityNameResolution.FindConflicts(d);
        Assert.Equal(["F3", "F4"], conflicts.Select(c => c.Suggestion));
        Assert.Equal(3, d.NamingState.NextForceNumber);
        var resolved = EntityNameResolution.Apply(new(d, new()), conflicts.ToDictionary(c => c.Id, c => c.Suggestion!));
        Assert.Equal(d.NamingState, resolved.Document.NamingState);
        // The search skips occupied names case-insensitively: f2 blocks F2.
        var lower = SelfWeightTestProjects.Document().WithLoads(d.Loads, new(nextForceNumber: 2));
        Assert.Equal(["F3", "F4"], EntityNameResolution.FindConflicts(lower).Select(c => c.Suggestion));
    }

    [Fact]
    public void AnExhaustedSequenceOffersNoSuggestionAndDoesNotRestartAtOne()
    {
        var d = SelfWeightTestProjects.Document().WithLoads(
            [new EditorPointForce(Guid.NewGuid(), M(1), Force.FromNewtons(1), "g1")], new(nextForceNumber: 99));
        Assert.Equal("F99", EntityNameResolution.FindConflicts(d).Single().Suggestion);
        d = d.WithLoads(d.Loads, new(nextForceNumber: 100));
        Assert.Null(EntityNameResolution.FindConflicts(d).Single().Suggestion);
    }

    [Theory]
    [InlineData("", ReplacementNameError.Empty)] [InlineData("   ", ReplacementNameError.Empty)]
    [InlineData("g2", ReplacementNameError.Reserved)] [InlineData("g1", ReplacementNameError.Reserved)]
    [InlineData("ABCD", ReplacementNameError.TooLong)] [InlineData("f1", ReplacementNameError.Duplicate)]
    [InlineData("left end", ReplacementNameError.TooLong)] [InlineData(" G1 ", ReplacementNameError.None)]
    [InlineData("F3", ReplacementNameError.None)]
    public void ReplacementsAreValidatedAgainstTheWholeNamespace(string replacement, ReplacementNameError expected)
    {
        var d = Representative();
        var conflicts = EntityNameResolution.FindConflicts(d);
        var mapping = conflicts.ToDictionary(c => c.Id, c => (string?)c.Suggestion);
        mapping[ForceG] = replacement;
        Assert.Equal(expected, EntityNameResolution.Validate(d, conflicts, mapping)[2]);
    }

    [Fact]
    public void DuplicatesBetweenReplacementsAreRejectedCaseInsensitively()
    {
        var d = Representative();
        var conflicts = EntityNameResolution.FindConflicts(d);
        var mapping = conflicts.ToDictionary(c => c.Id, c => (string?)c.Suggestion);
        mapping[ForceG] = "F3"; mapping[MomentG] = "f3";
        var errors = EntityNameResolution.Validate(d, conflicts, mapping);
        Assert.Equal(ReplacementNameError.Duplicate, errors[2]); Assert.Equal(ReplacementNameError.Duplicate, errors[3]);
        Assert.Throws<ArgumentException>(() => EntityNameResolution.Apply(new(d, new()),
            mapping.ToDictionary(p => p.Key, p => p.Value!)));
    }

    [Fact]
    public void MissingAndUnexpectedMappingsAreRejected()
    {
        var state = new ProjectState(Representative(), new());
        var valid = EntityNameResolution.FindConflicts(state.Document).ToDictionary(c => c.Id, c => c.Suggestion!);
        var missing = new Dictionary<Guid, string>(valid); missing.Remove(LoadG);
        var extra = new Dictionary<Guid, string>(valid) { [state.Document.Loads[1].Id] = "X" }; // F1 is unaffected.
        var unknown = new Dictionary<Guid, string>(missing) { [Guid.NewGuid()] = "Y" };
        foreach (var mapping in new[] { missing, extra, unknown })
            Assert.Throws<ArgumentException>(() => EntityNameResolution.Apply(state, mapping));
    }

    [Fact]
    public void ApplyingChangesOnlyTheAffectedNamesAndKeepsTheMechanicalModel()
    {
        var document = Representative(selfWeight: true, segments: 2);
        var state = new ProjectState(document, new([new(LoadG, new(5, 6))], false), new ProjectInfo("T", null, null, null));
        var mapping = EntityNameResolution.FindConflicts(document).ToDictionary(c => c.Id, c => c.Suggestion!);
        var resolved = EntityNameResolution.Apply(state, mapping);
        var r = resolved.Document;
        Assert.Same(document, state.Document); // The input is never changed.
        Assert.Equal(["A", "B"], r.Supports.Select(s => s.Name));
        // Only the long name is kept, completely, as the note; short reserved names are simply replaced.
        Assert.Equal([null, "Left end"], r.Supports.Select(s => s.Note));
        Assert.Equal(["F2", "F1", "M1"], r.Loads.Select(l => l.Name));
        Assert.All(r.Loads, l => Assert.Null(l.Note));
        Assert.IsType<EditorPointForce>(r.Loads[0]); Assert.IsType<EditorPointMoment>(r.Loads[2]);
        Assert.Equal(["q2"], r.DistributedLoads.Select(l => l.Name));
        Assert.Equal([mapping[ReleaseG]], r.MomentReleases.Select(m => m.Name)); Assert.StartsWith("G", mapping[ReleaseG]);
        Assert.Equal(document.EntityIds, r.EntityIds);
        Assert.Equal(document.Supports.Select(s => s with { Name = "x", Note = null }), r.Supports.Select(s => s with { Name = "x", Note = null }));
        Assert.Equal(document.Loads.Select(s => s with { Name = "x" }), r.Loads.Select(s => s with { Name = "x" }));
        Assert.Equal(document.DistributedLoads.Select(s => s with { Name = "x" }), r.DistributedLoads.Select(s => s with { Name = "x" }));
        Assert.Equal(document.MomentReleases.Select(s => s with { Name = "x" }), r.MomentReleases.Select(s => s with { Name = "x" }));
        Assert.Equal(document.Segments, r.Segments); Assert.Equal(document.SelfWeight, r.SelfWeight);
        Assert.Equal(document.NamingState, r.NamingState);
        Assert.Same(state.Presentation, resolved.Presentation); Assert.Same(state.Info, resolved.Info);
        Assert.Empty(EntityNameResolution.FindConflicts(r));
        Assert.True(BeamModelMechanicalComparer.AreEquivalent(document.ToBeamModel(), r.ToBeamModel()));
    }

    /// <summary>
    /// A mapping that is valid only in the final namespace: the support takes the uppercase form of the force's
    /// reserved name (and, reciprocally, the force takes the support's). Any sequential application validates an
    /// intermediate document holding both g2 and G2, so only an atomic application accepts it.
    /// </summary>
    internal static Dictionary<Guid, string> Exchanging(EditorDocument document, string supportName, string forceName)
    {
        var mapping = EntityNameResolution.FindConflicts(document).ToDictionary(c => c.Id, c => c.Suggestion!);
        mapping[SupportG] = supportName;
        mapping[ForceG] = forceName;
        mapping[ReleaseG] = "G9";
        return mapping;
    }

    [Theory]
    [InlineData("G2", "F2")] // The support adopts the force's name; the force moves elsewhere.
    [InlineData("G2", "G1")] // Reciprocal: no application order avoids a temporary duplicate.
    public void ReplacementsValidOnlyInTheFinalNamespaceAreAppliedAtomically(string supportName, string forceName)
    {
        var document = Representative(selfWeight: true, segments: 2);
        var state = new ProjectState(document, new([new(LoadG, new(5, 6))], false), new ProjectInfo("T", null, null, null));
        var conflicts = EntityNameResolution.FindConflicts(document);
        var mapping = Exchanging(document, supportName, forceName);
        Assert.All(EntityNameResolution.Validate(document, conflicts,
            mapping.ToDictionary(p => p.Key, p => (string?)p.Value)), e => Assert.Equal(ReplacementNameError.None, e));

        var resolved = EntityNameResolution.Apply(state, mapping);
        var r = resolved.Document;
        Assert.Equal([supportName, "B"], r.Supports.Select(s => s.Name));
        Assert.Equal([null, "Left end"], r.Supports.Select(s => s.Note));
        Assert.Equal([forceName, "F1", "M1"], r.Loads.Select(l => l.Name));
        Assert.IsType<EditorPointForce>(r.Loads[0]); Assert.IsType<EditorPointForce>(r.Loads[1]);
        Assert.IsType<EditorPointMoment>(r.Loads[2]);
        Assert.Equal(["G9"], r.MomentReleases.Select(m => m.Name));
        Assert.Equal(document.EntityIds, r.EntityIds);
        Assert.Equal(document.Supports.Select(s => s with { Name = "x", Note = null }), r.Supports.Select(s => s with { Name = "x", Note = null }));
        Assert.Equal(document.Loads.Select(s => s with { Name = "x" }), r.Loads.Select(s => s with { Name = "x" }));
        Assert.Equal(document.DistributedLoads.Select(s => s with { Name = "x" }), r.DistributedLoads.Select(s => s with { Name = "x" }));
        Assert.Equal(document.MomentReleases.Select(s => s with { Name = "x" }), r.MomentReleases.Select(s => s with { Name = "x" }));
        Assert.Equal(document.Segments, r.Segments); Assert.Equal(document.SelfWeight, r.SelfWeight);
        Assert.Equal(document.Mechanics, r.Mechanics);
        Assert.Equal(document.NamingState, r.NamingState);
        Assert.Same(state.Presentation, resolved.Presentation); Assert.Same(state.Info, resolved.Info);
        Assert.DoesNotContain(r.NamedEntities, e => EntityNaming.IsReserved(e.Name));
        Assert.Empty(EntityNameResolution.FindConflicts(r));
        Assert.True(BeamModelMechanicalComparer.AreEquivalent(document.ToBeamModel(), r.ToBeamModel()));
    }
}

/// <summary>The temporary state of the reserved-name dialog.</summary>
public sealed class EntityNamesResolutionViewModelTests
{
    private static EntityNamesResolutionViewModel Model(EditorDocument? document = null,
        EntityNameResolutionContext context = EntityNameResolutionContext.Open)
    {
        document ??= EntityNameResolutionTests.Representative();
        return new(document, EntityNameResolution.FindConflicts(document), ResultPresentationOptions.Default, context);
    }

    [Fact]
    public void SuggestionsArePrefilledAndConfirmable()
    {
        var model = Model();
        Assert.Equal(EntityNameResolution.FindConflicts(EntityNameResolutionTests.Representative())
            .Select(c => c.Suggestion), model.Rows.Select(r => r.Replacement));
        Assert.True(model.CanConfirm); Assert.All(model.Rows, r => Assert.False(r.HasError));
        var mapping = model.Confirm()!;
        Assert.Equal(model.Rows.Select(r => r.Id), mapping.Keys);
        Assert.Equal("F2", mapping[EntityNameResolutionTests.ForceG]);
    }

    [Fact]
    public void EditingOneRowRevalidatesTheOthers()
    {
        var model = Model();
        model.Rows[3].Replacement = "f2";
        Assert.True(model.Rows[2].HasError); Assert.True(model.Rows[3].HasError); Assert.False(model.CanConfirm);
        Assert.Null(model.Confirm());
        model.Rows[3].Replacement = "M1";
        Assert.False(model.Rows[2].HasError); Assert.True(model.CanConfirm);
        model.Rows[0].Replacement = "g5"; Assert.Equal(Strings.ReservedEntityName, model.Rows[0].Error);
        model.Rows[0].Replacement = "ABCD"; Assert.Equal(Strings.EntityNameTooLong, model.Rows[0].Error);
        model.Rows[0].Replacement = " "; Assert.Equal(Strings.EmptyEntityName, model.Rows[0].Error);
        Assert.False(model.CanConfirm);
    }

    [Fact]
    public void AMissingSuggestionLeavesTheFieldEmptyAndBlocksConfirmation()
    {
        var d = SelfWeightTestProjects.Document().WithLoads(
            [new EditorPointForce(Guid.NewGuid(), M(1), Force.FromNewtons(1), "g1")], new(nextForceNumber: 100));
        var model = Model(d);
        Assert.Equal("", model.Rows[0].Replacement); Assert.False(model.CanConfirm);
        model.Rows[0].Replacement = "Fx";
        Assert.True(model.CanConfirm);
    }

    [Theory]
    [InlineData("de-DE", EntityNameResolutionContext.Open, "Aktualisieren und öffnen", "Punktkraft")]
    [InlineData("en-US", EntityNameResolutionContext.Restore, "Update and restore", "Point Force")]
    public void PresentationIsLocalizedAndPositionsComeFromTheConflict(string culture, EntityNameResolutionContext context,
        string confirm, string force)
    {
        var previous = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = new(culture);
        try
        {
            var model = Model(context: context);
            Assert.Equal(confirm, model.ConfirmLabel);
            Assert.Equal("g2 · " + force, model.Rows[2].Heading);
            Assert.Equal(Strings.EntityNamesTitle, model.Title);
            Assert.Equal(Strings.EntityNamesReasonReserved, model.Rows[0].Reason);
            Assert.False(model.Rows[0].TransfersNameToNote);
            Assert.Equal(Strings.EntityNamesReasonTooLong, model.Rows[1].Reason);
            Assert.True(model.Rows[1].TransfersNameToNote);
            Assert.Equal(Strings.EntityNamesNoteTransfer, model.Rows[1].NoteTransfer);
            var unit = ResultPresentationOptions.Default.Profile[QuantityKind.BeamLength];
            Assert.Equal(QuantityFormatter.FormatInputNumber(1.25, unit, ResultPresentationOptions.Default) + "\u00A0" + unit.Symbol,
                model.Rows[2].Position);
            Assert.Equal(QuantityFormatter.FormatInputNumber(0, unit, ResultPresentationOptions.Default) + " … "
                + QuantityFormatter.FormatInputNumber(2, unit, ResultPresentationOptions.Default) + "\u00A0" + unit.Symbol,
                model.Rows[4].Position);
        }
        finally { CultureInfo.CurrentUICulture = previous; }
    }
}

/// <summary>Opening and saving a project whose names are reserved now.</summary>
public sealed class ReservedEntityNameOpenTests
{
    private static (App App, string Path, byte[] Bytes, ProjectState State) Conflicting(bool create = false)
    {
        var app = new App(create);
        var state = new ProjectState(EntityNameResolutionTests.Representative(selfWeight: true, segments: 2), new());
        string path = TestPath("Legacy.spandraft");
        var bytes = ProjectFileCodec.Serialize(state);
        app.Files.Data[path] = bytes;
        app.Dialogs.OpenPath = path;
        return (app, path, bytes, state);
    }

    [Fact]
    public async Task AnUnaffectedProjectOpensCleanWithoutTheDialog()
    {
        var app = new App(create: false);
        string path = TestPath("Clean.spandraft");
        app.Files.Data[path] = ProjectFileCodec.Serialize(State());
        app.Dialogs.OpenPath = path;
        Assert.True(await app.Main.OpenAsync());
        Assert.Empty(app.Dialogs.NameResolutions);
        Assert.False(app.Main.Session!.IsDirty); Assert.False(app.HasRecovery);
    }

    [Fact]
    public async Task ConfirmedNamesOpenDirtyWithoutUndoAndAreSavedOnlyOnSave()
    {
        var (app, path, bytes, _) = Conflicting();
        app.Dialogs.ConfirmNameSuggestions();
        Assert.True(await app.Main.OpenAsync());
        Assert.Single(app.Dialogs.NameResolutions);
        var session = app.Main.Session!;
        Assert.Equal(path, session.FilePath);
        Assert.True(session.IsDirty); Assert.False(session.CanUndo); Assert.False(session.CanRedo);
        Assert.Empty(EntityNameResolution.FindConflicts(session.CurrentRevision.State.Document));
        Assert.Empty(app.Files.Writes); Assert.Equal(bytes, app.Files.Data[path]);
        // Opening alone schedules recovery for the renamed project: no edit, flush or save prepares it.
        app.Delay.ReleaseAll();
        await WaitFor(app.Recovery.DrainAsync());
        Assert.True(app.HasRecovery);
        app.Storage.OnlySlot(RecoverySlotKind.Project);
        var snapshot = app.ProjectSnapshot()!;
        Assert.Equal(path, snapshot.OriginalFilePath);
        Assert.Equal(session.CurrentRevision.State.Document.NamedEntities, snapshot.State.Document.NamedEntities);
        Assert.Equal(ProjectFileCodec.Serialize(session.CurrentRevision.State), ProjectFileCodec.Serialize(snapshot.State));
        Assert.Equal("F2", snapshot.State.Document.Loads[0].Name);
        // The long historical support name is kept as the note in the opened session and in the written snapshot.
        Assert.Equal("Left end", session.CurrentRevision.State.Document.Supports[1].Note);
        Assert.Equal("Left end", snapshot.State.Document.Supports[1].Note);
        Assert.Empty(app.Files.Writes); Assert.Equal(bytes, app.Files.Data[path]);
        // A later edit is undoable, but Undo never restores the reserved names.
        app.Main.Editor!.ToggleSelfWeightVisibility();
        Assert.True(session.CanUndo);
        Assert.True(app.Main.Undo()); Assert.False(session.CanUndo); Assert.True(session.IsDirty);
        Assert.Equal("F2", session.CurrentRevision.State.Document.Loads[0].Name);
        Assert.True(await app.Main.SaveAsync());
        Assert.False(session.IsDirty);
        var saved = ProjectFileCodec.Deserialize(app.Files.Data[path]);
        Assert.Equal("F2", saved.Document.Loads[0].Name);
        Assert.Empty(EntityNameResolution.FindConflicts(saved.Document));

        var reopen = new App(create: false);
        reopen.Files.Data[path] = app.Files.Data[path]; reopen.Dialogs.OpenPath = path;
        Assert.True(await reopen.Main.OpenAsync());
        Assert.Empty(reopen.Dialogs.NameResolutions); Assert.False(reopen.Main.Session!.IsDirty);
        Assert.Equal(("B", "Left end"), (reopen.Main.Session.CurrentRevision.State.Document.Supports[1].Name,
            reopen.Main.Session.CurrentRevision.State.Document.Supports[1].Note));
    }

    [Fact]
    public async Task AReciprocalMappingFromTheDialogOpensTheProject()
    {
        var (app, path, bytes, state) = Conflicting();
        app.Dialogs.NameResolutionHook = _ => Task.FromResult<IReadOnlyDictionary<Guid, string>?>(
            EntityNameResolutionTests.Exchanging(state.Document, "G2", "G1"));
        Assert.True(await app.Main.OpenAsync());
        var session = app.Main.Session!;
        var document = session.CurrentRevision.State.Document;
        Assert.Equal(path, session.FilePath);
        Assert.Equal(["G2", "B"], document.Supports.Select(s => s.Name));
        Assert.Equal([null, "Left end"], document.Supports.Select(s => s.Note));
        Assert.Equal(["G1", "F1", "M1"], document.Loads.Select(l => l.Name));
        Assert.Equal(["G9"], document.MomentReleases.Select(m => m.Name));
        Assert.True(session.IsDirty); Assert.False(session.CanUndo); Assert.False(session.CanRedo);
        Assert.Empty(app.Files.Writes); Assert.Equal(bytes, app.Files.Data[path]);
    }

    [Fact]
    public async Task CancellingKeepsTheOpenProjectAndReportsNoError()
    {
        var (app, path, bytes, _) = Conflicting(create: true);
        app.ChangeLength(2.5);
        var before = app.Main.Session!;
        var revision = before.CurrentRevision;
        await app.Recovery.FlushAsync(revision.State, null);
        var recovery = app.RecoveryBytes;
        Assert.False(await app.Main.OpenAsync()); // The test dialog cancels by default.
        Assert.Single(app.Dialogs.NameResolutions);
        Assert.Same(before, app.Main.Session); Assert.Same(revision, before.CurrentRevision);
        Assert.Equal(0, app.Dialogs.LeaveQuestions);
        Assert.Empty(app.Dialogs.Errors); Assert.Equal(recovery, app.RecoveryBytes);
        Assert.Equal(bytes, app.Files.Data[path]); Assert.Empty(app.Files.Writes);
        Assert.DoesNotContain(app.Main.StartPage.RecentProjects, r => r.FilePath == path);
    }

    [Fact]
    public async Task AnInvalidMappingFromTheDialogCannotActivateTheProject()
    {
        var (app, _, _, _) = Conflicting();
        app.Dialogs.NameResolutionHook = m =>
            Task.FromResult<IReadOnlyDictionary<Guid, string>?>(m.Rows.ToDictionary(r => r.Id, _ => "X"));
        Assert.False(await app.Main.OpenAsync());
        Assert.Null(app.Main.Session); Assert.False(app.HasRecovery);
    }

    [Fact]
    public async Task ClosingTheWorkspaceWhileTheDialogIsOpenPublishesNoEditor()
    {
        var (app, _, _, _) = Conflicting();
        var answer = new TaskCompletionSource<IReadOnlyDictionary<Guid, string>?>();
        app.Dialogs.NameResolutionHook = _ => answer.Task;
        var open = app.Main.OpenAsync();
        app.Main.Dispose();
        answer.SetResult(app.Dialogs.NameResolutions.Single().Confirm());
        Assert.False(await open);
        Assert.Null(app.Main.Session);
    }

    [Theory]
    [InlineData(false)] [InlineData(true)]
    public async Task AResolvedRestoreRewritesItsAdoptedSlotOnlyOnceCommitted(bool detached)
    {
        var app = new App(create: false);
        var legacy = new ProjectState(EntityNameResolutionTests.Representative(selfWeight: true, segments: 2), new());
        string path = TestPath("Recovered.spandraft");
        app.Dialogs.ConfirmNameSuggestions();
        var resolution = await app.Main.ResolveEntityNamesAsync(legacy, EntityNameResolutionContext.Restore);
        Assert.True(resolution.Renamed);
        Assert.Equal(EntityNameResolutionContext.Restore, app.Dialogs.NameResolutions.Single().Context);
        var slot = RecoverySlot.Project(RecoveryId.New());
        app.Storage.Put(slot, ProjectRecovery.Encode(new(legacy, path, Now)));
        var original = app.Storage.Data[slot].ToArray();
        app.Restore(new(resolution.State!, path, Now), detached, slot);
        Assert.Equal(original, app.Storage.Data[slot]); // Nothing is written before the restore is committed.
        Assert.Equal(detached ? null : path, app.Main.Session!.FilePath);
        app.Main.ScheduleResolvedRecovery();
        app.Delay.ReleaseAll(); await WaitFor(app.Recovery.DrainAsync());
        Assert.Equal(slot, app.Storage.OnlySlot(RecoverySlotKind.Project));
        var updated = ProjectRecovery.Decode(app.Storage.Data[slot]);
        Assert.Equal(path, updated.OriginalFilePath);
        Assert.Empty(EntityNameResolution.FindConflicts(updated.State.Document));
        Assert.Equal(resolution.State!.Document.NamedEntities, updated.State.Document.NamedEntities);
    }

    [Fact]
    public async Task AnUnaffectedRestoreNeedsNoDialogAndWritesNothing()
    {
        var app = new App(create: false);
        var resolution = await app.Main.ResolveEntityNamesAsync(State(), EntityNameResolutionContext.Restore);
        Assert.False(resolution.Renamed); Assert.False(resolution.Cancelled);
        Assert.Empty(app.Dialogs.NameResolutions);
        var slot = app.Restore(new(resolution.State!, TestPath("Plain.spandraft"), Now));
        Assert.False(app.Storage.Data.ContainsKey(slot));
    }
}
