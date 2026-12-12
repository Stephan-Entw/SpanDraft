using SpanDraft.Desktop.Persistence;
using SpanDraft.Desktop.Resources;
using SpanDraft.Desktop.State;
using SpanDraft.Desktop.ViewModels;
using SpanDraft.Desktop.Workspaces;
using Xunit;
using static SpanDraft.Tests.ProjectTestSupport;

namespace SpanDraft.Tests;

/// <summary>
/// At the view model level: the WorkspaceCloseTransaction without a window, RecoveryFaulted and its remediation, and
/// the owner release of the path registry. The window lifecycle on top of it is covered by the desktop WorkspaceCloseTests.
/// </summary>
public sealed class WorkspaceCloseTransactionTests
{
    private sealed class Workspace
    {
        public Files Files { get; }
        public Dialogs Dialogs { get; } = new();
        public Delay Delay { get; } = new();
        public TestRecoveryStorage Storage { get; }
        public WorkspaceRecoveryContext Recovery { get; }
        public MainWindowViewModel Main { get; }
        public List<WindowId> Activations { get; } = [];

        public Workspace(ProjectPathRegistry? registry = null, Files? files = null, TestRecoveryStorage? storage = null)
        {
            Files = files ?? new();
            Storage = storage ?? new();
            Recovery = new(Storage, Delay.Wait, () => Now);
            Main = new(WindowId.Create(), registry ?? new(), Identities, activateWorkspace: Activations.Add,
                files: Files, dialogs: Dialogs, recovery: Recovery);
        }

        public async Task CreateProject()
        {
            Assert.True(await Main.NewAsync());
            CompleteSetup(Main);
            Assert.True(await Main.Setup.ConfirmAsync());
            Assert.True(Main.Session!.IsDirty);
            Assert.NotNull(await Recovery.ReadAsync());
        }

        public string Project(string name)
        {
            string path = TestPath(name + ".spandraft");
            Files.Data[path] = ProjectFileCodec.Serialize(State());
            return path;
        }

        /// <summary>A close that discarded the recovery and is then given up while the storage cannot publish: faulted.</summary>
        public async Task Fault()
        {
            var slot = RecoverySlot.Project(Recovery.ProjectRecoveryId!.Value);
            var close = WorkspaceCloseTransaction.TryBegin(Main, handle: null)!;
            Dialogs.Leave = LeaveDecision.Discard;
            Assert.True(await close.PrepareAsync());
            Assert.DoesNotContain(slot, Storage.Slots());
            Storage.FailWrite = _ => true;
            await close.AbortAsync();
            Assert.True(Main.IsRecoveryFaulted);
        }
    }

    [Fact]
    public async Task ACloseThatIsGivenUpAfterTheDiscardPublishesTheCurrentStateAgain()
    {
        var w = new Workspace(); await w.CreateProject();
        var slot = w.Storage.OnlySlot(RecoverySlotKind.Project); var session = w.Main.Session!; var editor = w.Main.Editor;
        var close = WorkspaceCloseTransaction.TryBegin(w.Main, handle: null)!;
        Assert.True(w.Main.IsWorkspaceBusy); Assert.Null(WorkspaceCloseTransaction.TryBegin(w.Main, handle: null));
        w.Dialogs.Leave = LeaveDecision.Discard;
        Assert.True(await close.PrepareAsync());
        Assert.Equal(slot.FileName, Assert.Single(w.Storage.Discarded)); Assert.Empty(w.Storage.Slots());
        // Nothing visible was released before the commit; the rollback restores the protection under the same id.
        Assert.Same(session, w.Main.Session); Assert.Same(editor, w.Main.Editor);
        await close.AbortAsync();
        Assert.Equal(slot, w.Storage.OnlySlot(RecoverySlotKind.Project));
        Assert.True(session.CurrentRevision.State.ContentEquals((await w.Recovery.ReadAsync())!.State));
        Assert.False(w.Main.IsRecoveryFaulted); Assert.False(w.Main.IsWorkspaceBusy); Assert.False(session.IsBusy);
        Assert.Empty(w.Dialogs.Errors);
    }

    [Fact]
    public async Task ACommittedSaveIsNeverUndoneByALaterAbort()
    {
        var w = new Workspace(); await w.CreateProject();
        var close = WorkspaceCloseTransaction.TryBegin(w.Main, handle: null)!;
        w.Dialogs.Leave = LeaveDecision.Save;
        Assert.True(await close.PrepareAsync());
        await close.AbortAsync();
        Assert.False(w.Main.Session!.IsDirty); Assert.True(w.Files.Data.ContainsKey(w.Dialogs.SavePath!));
        Assert.Empty(w.Storage.Discarded);
    }

    [Fact]
    public async Task AFaultedProjectLocksMutationsAndShowsWhyOnce()
    {
        var w = new Workspace(); await w.CreateProject(); await w.Fault();
        var session = w.Main.Session!; var revision = session.CurrentRevision;
        Assert.Contains(w.Dialogs.Errors, e => e.StartsWith(Strings.RecoveryFaultedError, StringComparison.Ordinal));
        Assert.False(session.Commit(State(9))); Assert.Same(revision, session.CurrentRevision);
        Assert.False(w.Main.CanNewProject); Assert.False(await w.Main.NewAsync());
        Assert.False(w.Main.CanOpenProject); Assert.False(w.Main.CanUndo);
        w.Main.EditProject(); Assert.Equal(MainViewMode.Editor, w.Main.Mode);
        Assert.False(w.Main.IsWorkspaceEditable); Assert.False(w.Main.IsWorkspaceBusy);
        Assert.True(w.Main.CanSaveProject); Assert.True(w.Main.RestoreRecoveryProtectionCommand.CanExecute(null));
    }

    [Fact]
    public async Task RestoringTheProtectionIsARemediationAndAFailedRetryKeepsTheFault()
    {
        var w = new Workspace(); await w.CreateProject(); await w.Fault();
        Assert.False(await w.Main.RestoreRecoveryProtectionAsync());
        Assert.True(w.Main.IsRecoveryFaulted);
        w.Storage.FailWrite = null;
        Assert.True(await w.Main.RestoreRecoveryProtectionAsync());
        Assert.False(w.Main.IsRecoveryFaulted); Assert.True(w.Main.IsWorkspaceEditable);
        Assert.NotNull(await w.Recovery.ReadAsync());
        Assert.True(w.Main.Session!.Commit(State(9)));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SavingIsARemediationEvenWhileTheRecoveryStorageStillFails(bool saveAs)
    {
        var w = new Workspace(); await w.CreateProject(); await w.Fault();
        Assert.True(await w.Main.SaveAsync(saveAs));
        Assert.False(w.Main.Session!.IsDirty); Assert.True(w.Files.Data.ContainsKey(w.Dialogs.SavePath!));
        Assert.False(w.Main.IsRecoveryFaulted); Assert.True(w.Main.Session.Commit(State(9)));
    }

    [Fact]
    public async Task AFailedSaveKeepsTheFault()
    {
        var w = new Workspace(); await w.CreateProject(); await w.Fault();
        w.Files.FailWritePath = w.Dialogs.SavePath;
        Assert.False(await w.Main.SaveAsync());
        Assert.True(w.Main.IsRecoveryFaulted); Assert.True(w.Main.Session!.IsDirty);
        // A protective flush that happens to succeed inside the failed save does not clear the fault either.
        w.Storage.FailWrite = null;
        Assert.False(await w.Main.SaveAsync());
        Assert.True(w.Main.IsRecoveryFaulted);
    }

    [Fact]
    public async Task AFaultedWorkspaceCanBeClosedAgainAndOtherWorkspacesStayUnaffected()
    {
        var registry = new ProjectPathRegistry(); var storage = new TestRecoveryStorage();
        var a = new Workspace(registry, storage: storage); var b = new Workspace(registry, storage: storage);
        await a.CreateProject(); await b.CreateProject(); await a.Fault();
        storage.FailWrite = null;
        Assert.False(b.Main.IsRecoveryFaulted); Assert.True(b.Main.IsWorkspaceEditable); Assert.True(b.Main.Session!.Commit(State(9)));
        a.Dialogs.Leave = LeaveDecision.Discard;
        Assert.True(await a.Main.RequestCloseAsync());
        Assert.False(a.Main.IsRecoveryFaulted);
        Assert.Equal(b.Recovery.ProjectRecoveryId, Assert.Single(storage.Slots()).Id);
    }

    [Fact]
    public async Task AFaultedDraftLocksTheSetupAndNoSaveClearsIt()
    {
        var w = new Workspace();
        Assert.True(await w.Main.NewAsync()); CompleteSetup(w.Main);
        w.Delay.ReleaseAll(); await WaitFor(w.Recovery.DrainAsync());
        Assert.Single(w.Storage.Slots(RecoverySlotKind.Setup));
        var close = WorkspaceCloseTransaction.TryBegin(w.Main, handle: null)!;
        w.Dialogs.DiscardDraft = true;
        Assert.True(await close.PrepareAsync()); Assert.Single(w.Dialogs.DraftQuestions);
        Assert.Empty(w.Storage.Slots()); w.Storage.FailWrite = _ => true;
        await close.AbortAsync();
        Assert.Equal(RecoveryFault.Draft, w.Recovery.Fault); Assert.True(w.Main.IsRecoveryFaulted);
        Assert.Equal(MainViewMode.ProjectSetup, w.Main.Mode); Assert.False(w.Main.IsWorkspaceEditable);
        Assert.False(w.Main.CanSaveProject); Assert.False(await w.Main.Setup.ConfirmAsync());
        w.Storage.FailWrite = null;
        Assert.True(await w.Main.RestoreRecoveryProtectionAsync());
        Assert.False(w.Main.IsRecoveryFaulted); Assert.Single(w.Storage.Slots(RecoverySlotKind.Setup));
    }

    [Theory]
    [InlineData(LeaveDecision.Discard, true)]
    [InlineData(LeaveDecision.Save, false)]
    public async Task CloseProjectTombstonesOnlyADeliberateDiscard(LeaveDecision decision, bool tombstone)
    {
        var w = new Workspace(); await w.CreateProject();
        w.Dialogs.Leave = decision;
        Assert.True(await w.Main.CloseProjectAsync());
        Assert.Equal(MainViewMode.Start, w.Main.Mode); Assert.Empty(w.Storage.Slots());
        Assert.Equal(tombstone ? 1 : 0, w.Storage.Discarded.Count);
    }

    // ---- owner release ------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AnOpenOfAPathWhoseOwnerClosesWaitsAndIsDecidedAgainAfterCommitOrRollback(bool commit)
    {
        var registry = new ProjectPathRegistry(); var files = new Files();
        var a = new Workspace(registry, files); var b = new Workspace(registry, files);
        string path = a.Project("owned"); string other = a.Project("other");
        Assert.True(await a.Main.OpenAsync(path));
        var close = WorkspaceCloseTransaction.TryBegin(a.Main, handle: null)!;
        var open = b.Main.OpenAsync(path);
        Assert.False(open.IsCompleted);                       // no AlreadyOpen for a workspace that is closing
        Assert.True(await WaitFor(b.Main.OpenAsync(other)));   // an independent path is not held back
        Assert.True(await close.PrepareAsync());
        if (commit)
        {
            await close.Commit(closeWindow: true);
            Assert.False(open.IsCompleted);                   // the ownership is released only by the final cleanup
            a.Main.Dispose(); close.FinishClosed();
            Assert.True(await WaitFor(open));
            Assert.Equal(Identities.Resolve(path).CanonicalPath, b.Main.Session!.FilePath); Assert.Empty(b.Activations);
        }
        else
        {
            await close.AbortAsync();
            Assert.True(await WaitFor(open));
            Assert.Equal([a.Main.WindowId], b.Activations);
            Assert.Equal(Identities.Resolve(other).CanonicalPath, b.Main.Session!.FilePath);
        }
    }

    [Fact]
    public async Task SaveAsCannotTakeThePathOfAClosingOwner()
    {
        var registry = new ProjectPathRegistry(); var files = new Files();
        var a = new Workspace(registry, files); var b = new Workspace(registry, files);
        string path = a.Project("closing-owner");
        Assert.True(await a.Main.OpenAsync(path)); await b.CreateProject();
        var close = WorkspaceCloseTransaction.TryBegin(a.Main, handle: null)!;
        Assert.True(await close.PrepareAsync()); await close.Commit(closeWindow: true);
        b.Dialogs.SavePath = path;
        Assert.False(await b.Main.SaveAsync(saveAs: true));
        Assert.Contains(b.Dialogs.Errors, e => e.Contains(Strings.ProjectFileInUse, StringComparison.Ordinal));
        a.Main.Dispose(); close.FinishClosed();
        Assert.True(await b.Main.SaveAsync(saveAs: true));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task APathTakenOverBySaveAsDuringTheCloseStaysProtectedUntilCommitOrRollback(bool commit)
    {
        var registry = new ProjectPathRegistry(); var files = new Files(); var storage = new TestRecoveryStorage();
        var a = new Workspace(registry, files, storage); var b = new Workspace(registry, files);
        await a.CreateProject();
        string target = a.Dialogs.SavePath!;
        var close = WorkspaceCloseTransaction.TryBegin(a.Main, handle: null)!;
        a.Dialogs.Leave = LeaveDecision.Save;
        // Synchronization point between the Save As commit and the close commit: the recovery cleanup after the save.
        Task<bool>? open = null;
        storage.BeforeDelete = slot =>
        {
            if (slot.Kind == RecoverySlotKind.Project && open is null)
            {
                Assert.Equal(ProjectPathState.Open, registry.StateOf(Identities.Resolve(target)));
                open = b.Main.OpenAsync(target);
            }
            return Task.CompletedTask;
        };
        Assert.True(await close.PrepareAsync());
        Assert.NotNull(open); Assert.False(open.IsCompleted);
        if (commit)
        {
            await close.Commit(closeWindow: true); a.Main.Dispose(); close.FinishClosed();
            Assert.True(await WaitFor(open));
            Assert.Equal(Identities.Resolve(target).CanonicalPath, b.Main.Session!.FilePath);
        }
        else
        {
            await close.AbortAsync();
            Assert.True(await WaitFor(open));
            Assert.Equal([a.Main.WindowId], b.Activations); Assert.Null(b.Main.Session);
        }
    }

    [Fact]
    public void AnOwnershipChangeDuringTheReleaseServesTheOldPathAndKeepsTheNewOneWaiting()
    {
        var registry = new ProjectPathRegistry(); var window = WindowId.Create();
        var old = Identities.Resolve(TestPath("old.spandraft")); var next = Identities.Resolve(TestPath("next.spandraft"));
        var opening = registry.ArbitrateOpen(old).Reservation!;
        Assert.True(registry.TryCommitOpen(opening, window));
        var token = registry.BeginOwnerRelease(window)!;
        Assert.Null(registry.BeginOwnerRelease(window));
        var waitOld = registry.ArbitrateOpen(old).OwnerRelease!;
        var session = ProjectSession.Open(State(), old.CanonicalPath);
        Assert.Equal(SaveTargetDecision.Reserved, registry.ArbitrateSave(next, window, out var reservation));
        Assert.True(registry.TryCommitSave(reservation!, session.PrepareSave(session.CurrentRevision, next.CanonicalPath)));
        // The Save As pulses the release: the old path is free now, the new one is protected by the same running release.
        Assert.True(waitOld.IsCompleted);
        Assert.Equal(ProjectPathState.Free, registry.StateOf(old));
        var waitNext = registry.ArbitrateOpen(next).OwnerRelease!;
        Assert.False(waitNext.IsCompleted);
        registry.EndOwnerRelease(token);
        Assert.True(waitNext.IsCompleted);
        Assert.Null(registry.ArbitrateOpen(next).OwnerRelease);
        Assert.Equal(ProjectPathState.Open, registry.StateOf(next));
    }

    // ---- open arbitration: joined flights and owners that close ------------------------------------------------

    /// <summary>A workspace as the open coordinator sees it; what it does on activation is recorded.</summary>
    private sealed class OpenTarget : IProjectOpenRequest
    {
        private bool _canContinue = true;
        public WindowId WindowId { get; } = WindowId.Create();
        /// <summary>Called whenever the coordinator checks the workspace: a checkpoint of where the open is.</summary>
        public Action? Checked { get; set; }
        public bool CanContinue { get { Checked?.Invoke(); return _canContinue; } set => _canContinue = value; }
        public Func<Func<Task<ProjectOpenResult>>, Task<ProjectOpenResult>> Run { get; set; } = transaction => transaction();
        public List<WindowId> Activated { get; } = [];
        public List<Guid> Recoveries { get; } = [];
        public Task<ProjectOpenResult> RunOpenAsync(Func<Task<ProjectOpenResult>> transaction, bool afterSave) => Run(transaction);
        public Task<ProjectOpenStatus> ActivateProjectAsync(ProjectState state, string path, Action<WindowId, Action> commit)
        {
            commit(WindowId, () => { });
            return Task.FromResult(ProjectOpenStatus.Opened);
        }
        public bool ActivateExisting(WindowId owner) { Activated.Add(owner); return true; }
        public Task<bool> ActivateRecoveryAsync(Guid candidate) { Recoveries.Add(candidate); return Task.FromResult(true); }
    }

    [Theory]
    [InlineData("commit")]
    [InlineData("successor")]
    [InlineData("rollback")]
    [InlineData("gone")]
    public async Task AnOpenThatJoinedASuccessfulFlightDecidesOnTheCurrentOwnershipWhenTheOwnerStartsClosing(string outcome)
    {
        var files = new Files(); var registry = new ProjectPathRegistry(); var coordinator = new ProjectOpenCoordinator(files, Identities, registry);
        string path = TestPath("joined-flight.spandraft"); files.Data[path] = ProjectFileCodec.Serialize(State());
        var identity = Identities.Resolve(path); var candidate = Guid.NewGuid();
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var owner = new OpenTarget { Run = async transaction => { await gate.Task; return await transaction(); } };
        var joiner = new OpenTarget(); var context = new ManualSynchronizationContext();
        var first = coordinator.OpenAsync(path, owner);
        var second = context.Start(() => coordinator.OpenAsync(path, joiner));
        Assert.Equal(ProjectPathState.Opening, registry.StateOf(identity));
        // Checkpoint: the joined open has the flight's result and checks its workspace again; what follows up to its next
        // wait runs in the same continuation.
        var resumed = new TaskCompletionSource();
        joiner.Checked = () => resumed.TrySetResult();
        gate.SetResult();
        Assert.Equal(ProjectOpenStatus.Opened, (await WaitFor(first)).Status);
        // The flight succeeded, but before the joined open continues its owner begins to close.
        var release = registry.BeginOwnerRelease(owner.WindowId)!;
        if (outcome == "successor") registry.RecoverySuccessor = id => id.Equals(identity) ? candidate : null;
        if (outcome == "gone") joiner.CanContinue = false;
        context.RunUntil(resumed.Task);
        if (outcome != "gone")
        {
            Assert.False(second.IsCompleted); Assert.Empty(joiner.Activated);   // no activation of a closing owner
            if (outcome != "rollback") Assert.True(registry.ReleaseOwner(owner.WindowId));
            registry.EndOwnerRelease(release);
        }
        context.RunUntil(second);
        var result = await WaitFor(second);
        switch (outcome)
        {
            case "commit":
                Assert.Equal(ProjectOpenStatus.Opened, result.Status); Assert.Equal(joiner.WindowId, result.Owner);
                Assert.Equal(identity, registry.IdentityOwnedBy(joiner.WindowId)); Assert.Empty(joiner.Activated);
                break;
            case "successor":
                Assert.Equal(ProjectOpenStatus.RecoveryPending, result.Status); Assert.Equal([candidate], joiner.Recoveries);
                break;
            case "rollback":
                // The owner keeps the path: the single-flight result stands and the owner is activated.
                Assert.Equal(ProjectOpenStatus.Opened, result.Status); Assert.Equal(owner.WindowId, result.Owner);
                Assert.Equal([owner.WindowId], joiner.Activated);
                break;
            case "gone":
                Assert.Equal(ProjectOpenStatus.Unavailable, result.Status); Assert.Empty(joiner.Activated);
                registry.EndOwnerRelease(release);
                break;
        }
        // Every reservation taken on the way was run or released.
        Assert.NotEqual(ProjectPathState.Opening, registry.StateOf(identity));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AFlightRefusedBeforeItsTransactionPassesUnavailableOnAndLosesNoRequest(bool joinerCanContinue)
    {
        var registry = new ProjectPathRegistry(); var files = new Files(); var coordinator = new ProjectOpenCoordinator(files, Identities, registry);
        var b = new Workspace(registry, files); string path = b.Project("refused-flight"); var identity = Identities.Resolve(path);
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var refusing = new OpenTarget { Run = async _ => { await gate.Task; return ProjectOpenResult.Unavailable; } };
        var first = coordinator.OpenAsync(path, refusing);
        var request = b.Main.OpenPathResultAsync(path, fromRecent: false);
        var observer = registry.ArbitrateOpen(identity).Flight!;
        Assert.False(request.IsCompleted);
        if (!joinerCanContinue) b.Main.CanRouteHandler = () => false;
        gate.SetResult();
        Assert.Equal(ProjectOpenStatus.Unavailable, (await WaitFor(first)).Status);
        Assert.Equal(ProjectOpenStatus.Unavailable, (await WaitFor(observer)).Status);   // not Cancelled
        // Only the refusing workspace was unavailable: b decides anew and opens it, or keeps its request unprocessed.
        Assert.Equal(joinerCanContinue ? ProjectOpenStatus.Opened : ProjectOpenStatus.Unavailable, (await WaitFor(request)).Status);
        if (joinerCanContinue) Assert.Equal(identity.CanonicalPath, b.Main.Session!.FilePath);
        else Assert.Null(b.Main.Session);
        Assert.NotEqual(ProjectPathState.Opening, registry.StateOf(identity));
    }

    [Theory]
    [InlineData(nameof(ProjectOpenStatus.Missing))]
    [InlineData(nameof(ProjectOpenStatus.Failed))]
    [InlineData(nameof(ProjectOpenStatus.Cancelled))]
    public async Task AFailedFlightIsNoResultForAJoinedWorkspaceThatWentAwayMeanwhile(string status)
    {
        var failure = Enum.Parse<ProjectOpenStatus>(status);
        var registry = new ProjectPathRegistry(); var files = new Files(); var coordinator = new ProjectOpenCoordinator(files, Identities, registry);
        var b = new Workspace(registry, files); string path = b.Project("failed-flight"); var identity = Identities.Resolve(path);
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        if (failure == ProjectOpenStatus.Missing) files.Data.TryRemove(path, out _);
        if (failure == ProjectOpenStatus.Failed) files.BeforeRead = _ => throw new IOException("Injected read failure.");
        // The opening workspace runs the real transaction; Cancelled stands for its user declining the leave question.
        var failing = new OpenTarget
        {
            Run = async transaction =>
            {
                await gate.Task;
                return failure == ProjectOpenStatus.Cancelled ? ProjectOpenResult.Cancelled : await transaction();
            }
        };
        var first = coordinator.OpenAsync(path, failing);
        var request = b.Main.OpenPathResultAsync(path, fromRecent: false);
        Assert.False(request.IsCompleted);
        b.Main.CanRouteHandler = () => false;                         // b starts closing while it waits
        gate.SetResult();
        Assert.Equal(failure, (await WaitFor(first)).Status);
        // The failure belongs to the opening workspace: b neither presents it nor counts the request as processed.
        Assert.Equal(ProjectOpenStatus.Unavailable, (await WaitFor(request)).Status);
        Assert.Empty(b.Dialogs.Errors); Assert.Null(b.Main.Session);
        Assert.NotEqual(ProjectPathState.Opening, registry.StateOf(identity));
    }
}
