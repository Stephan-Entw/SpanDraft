using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using SpanDraft.Analysis;
using SpanDraft.Core.Sections;
using SpanDraft.Core.Units;
using SpanDraft.Desktop;
using SpanDraft.Desktop.Persistence;
using SpanDraft.Desktop.Presentation;
using SpanDraft.Desktop.Resources;
using SpanDraft.Desktop.Services;
using SpanDraft.Desktop.State;
using SpanDraft.Desktop.ViewModels;
using SpanDraft.Desktop.Views;
using SpanDraft.Desktop.Workspaces;
using Xunit;
using static SpanDraft.Tests.ProjectTestSupport;

namespace SpanDraft.Tests;

/// <summary>The Recovery Center as a workspace mode: entry points, start-slot counting, restore targets and structural layout.</summary>
[Collection("Avalonia")]
public sealed class RecoveryCenterWorkspaceTests
{
    private static DesktopApplicationHost Host(Files files, TestRecoveryStorage storage) =>
        new(new DesktopStartupContext(files, new LocalSettingsStore(files, "settings"), UserSettings.Default)
        { StateStores = DesktopStateStores.Local(files) with { Recovery = storage }, ProjectIdentities = Identities });

    private static RecoverySlot Seed(TestRecoveryStorage storage, string? originalPath = null, int variant = 1, DateTimeOffset? at = null)
    {
        var slot = RecoverySlot.Project(RecoveryId.New());
        storage.Put(slot, ProjectRecovery.Encode(new(State(variant), originalPath, at ?? Now)));
        return slot;
    }

    private static WorkspaceWindowHandle Start(DesktopApplicationHost host)
    {
        var handle = host.Workspaces.CreateInitial();
        DesktopControlEnvironment.ShowInitialized(handle.Window);
        return handle;
    }

    private static T Run<T>(Func<Task<T>> action)
    {
        T result = default!;
        DesktopControlEnvironment.RunOnDispatcher(async () => result = await action());
        Dispatcher.UIThread.RunJobs();
        return result;
    }

    private static void Flush() => Dispatcher.UIThread.RunJobs();

    private static RecoveryCenterViewModel Center(WorkspaceWindowHandle handle) =>
        Assert.IsType<RecoveryCenterViewModel>(handle.Model!.CurrentViewModel);

    private static void ShowCenter(WorkspaceWindowHandle handle)
    {
        Assert.True(handle.Model!.ShowRecoveryCommand.CanExecute(null));
        handle.Model.ShowRecoveryCommand.Execute(null);
        Flush();
    }

    [Fact]
    public void ARestoreThatTakesItsClaimDuringSettingsApplyReturnsItWithoutTakingATarget()
    {
        using var environment = new DesktopControlEnvironment();
        var files = new Files();
        var storage = new TestRecoveryStorage();
        string path = TestPath("settings-restore.spandraft");
        var project = Seed(storage, path);
        storage.Put(RecoverySlot.Setup(project.Id!.Value), ProjectSetupRecovery.Encode(new(new ProjectSetupDraft(), Now)));
        var host = Host(files, storage);
        var source = Start(host);
        var candidate = Assert.Single(host.Recovery.Undecided);
        ShowCenter(source);
        var center = Center(source);

        var deletionEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var deletion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        storage.BeforeDelete = slot =>
        {
            Assert.Equal(RecoverySlotKind.Setup, slot.Kind);
            deletionEntered.SetResult();
            return deletion.Task;
        };
        Task<bool> restoring = null!;
        DesktopControlEnvironment.RunOnDispatcher(async () =>
        {
            restoring = host.Workspaces.RestoreRecoveryAsync(candidate.CandidateId, source);
            await WaitForCheckpoint(deletionEntered.Task, restoring);
        });
        var write = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        files.BeforeWrite = (file, _, _) => file == "settings" ? write.Task : Task.CompletedTask;
        Task<SettingsApplyResult> applying = null!;
        DesktopControlEnvironment.RunOnDispatcher(() =>
        {
            applying = host.SettingsCoordinator.ApplyAsync(SettingsPatch.From(host.Settings.CurrentSettings) with { SignificantDigits = 5 });
            return Task.CompletedTask;
        });
        Assert.NotNull(host.SettingsCoordinator.ActiveApply);
        Assert.Null(Run(() => host.Workspaces.ShowRecoveryCenterAsync(source, candidate.CandidateId)));
        Assert.False(Run(() => host.Workspaces.RestoreRecoveryAsync(candidate.CandidateId, source)));

        deletion.SetResult();
        Assert.False(Run(() => restoring));
        Assert.Same(source, Assert.Single(host.Workspaces.Handles));
        Assert.Same(center, source.Model!.RecoveryCenter);
        Assert.Null(source.Model.Session);
        Assert.Contains(project, storage.Slots());
        Assert.Equal(ProjectPathState.RecoveryPending, host.ProjectPaths.StateOf(Identities.Resolve(path)));
        Assert.Equal(candidate.CandidateId, Assert.Single(host.Recovery.Undecided).CandidateId);

        write.SetResult();
        Assert.Equal(SettingsApplyOutcome.Applied, Run(() => applying).Outcome);
        Assert.True(Run(() => center.RestoreAsync(candidate.CandidateId)));
        Assert.Same(source, Assert.Single(host.Workspaces.Handles));
        Assert.Equal(path, source.Model.Session!.FilePath);
        Assert.Equal(ProjectPathState.Open, host.ProjectPaths.StateOf(Identities.Resolve(path)));
        Assert.Equal(5, source.Model.Editor!.ResultPresentation.SignificantDigits);
    }

    [Fact]
    public void StartPageShowsAPermanentHintWhileUndecidedRecoveryExistsAndHidesItAfterwards()
    {
        using var environment = new DesktopControlEnvironment();
        var storage = new TestRecoveryStorage();
        Seed(storage);
        var host = Host(new Files(), storage);
        var handle = Start(host);
        handle.Window.UpdateLayout(); Flush();
        var start = handle.Model!.StartPage;
        Assert.True(start.HasRecovery);
        Assert.Equal(Strings.RecoveryHintOne, start.RecoveryHint);
        var names = string.Join(",", handle.Window.GetVisualDescendants().OfType<Control>().Where(c => c.Name is not null).Select(c => c.Name));
        var notice = handle.Window.GetVisualDescendants().OfType<Border>().SingleOrDefault(b => b.Name == "RecoveryNotice");
        Assert.True(notice is not null, names);
        Assert.True(notice.IsEffectivelyVisible);
        Assert.True(handle.Model.HasRecovery);
        Assert.True(handle.Window.FindControl<MenuItem>("RecoveryMenuItem")!.IsVisible);

        var candidate = Assert.Single(host.Recovery.Candidates);
        Assert.True(Run(() => host.Recovery.DiscardAsync(candidate.CandidateId)));
        Flush(); handle.Window.UpdateLayout();
        Assert.False(start.HasRecovery);
        Assert.False(notice.IsEffectivelyVisible);
        Assert.False(handle.Window.FindControl<MenuItem>("RecoveryMenuItem")!.IsVisible);
    }

    [Fact]
    public void MenuEntryUsesTheIdleStartWorkspaceAndKeepsItsStartSlot()
    {
        using var environment = new DesktopControlEnvironment();
        var storage = new TestRecoveryStorage();
        Seed(storage);
        var host = Host(new Files(), storage);
        var handle = Start(host);
        ShowCenter(handle);

        Assert.Single(host.Workspaces.Handles);
        Assert.Equal(MainViewMode.RecoveryCenter, handle.Model!.Mode);
        Assert.Equal(WorkspaceKind.RecoveryCenter, handle.Kind);
        Assert.Equal(1, host.Workspaces.StartSlotCount);
        Assert.Equal(DesktopApplicationState.Ready, host.State);
        Assert.Empty(handle.Window.OwnedWindows);

        // Back is only leaving: nothing is decided and the application does not quit.
        Assert.True(Center(handle).BackCommand.CanExecute(null));
        Center(handle).BackCommand.Execute(null); Flush();
        Assert.Equal(MainViewMode.Start, handle.Model.Mode);
        Assert.Single(host.Workspaces.Handles);
        Assert.Equal(1, host.Workspaces.StartSlotCount);
        Assert.True(host.Recovery.HasUndecided);
        Assert.Equal(DesktopApplicationState.Ready, host.State);
    }

    [Fact]
    public void MenuEntryFromTheEditorOpensASeparateWorkspaceWithoutTouchingTheEditor()
    {
        using var environment = new DesktopControlEnvironment();
        var storage = new TestRecoveryStorage();
        Seed(storage);
        var files = new Files();
        string path = TestPath("editor.spandraft");
        files.Data[path] = ProjectFileCodec.Serialize(State(2));
        var host = Host(files, storage);
        var editor = Start(host);
        Assert.True(Run(() => editor.Model!.OpenAsync(path)));
        Assert.Equal(0, host.Workspaces.StartSlotCount);
        var session = editor.Model!.Session;

        ShowCenter(editor);
        Assert.Equal(2, host.Workspaces.Handles.Count);
        var center = host.Workspaces.Handles.Single(h => h != editor);
        Assert.Equal(WorkspaceKind.RecoveryCenter, center.Kind);
        Assert.Equal(MainViewMode.RecoveryCenter, center.Model!.Mode);
        Assert.Same(session, editor.Model.Session);
        Assert.Equal(0, host.Workspaces.StartSlotCount);

        // A second request focuses the one Recovery Center instead of creating another.
        ShowCenter(editor);
        Assert.Equal(2, host.Workspaces.Handles.Count);

        // Leaving the center of a workspace made for it falls back to the start page, which then holds the one start slot.
        Center(center).BackCommand.Execute(null); Flush();
        Assert.True(host.Workspaces.StartSlotCount <= 1);
        Assert.Equal(1, host.Workspaces.StartSlotCount);
        Assert.Same(session, editor.Model.Session);
    }

    [Fact]
    public void RestoringTheLastUndecidedCandidateInThePlaceHostingTheCenterOpensItThere()
    {
        using var environment = new DesktopControlEnvironment();
        var storage = new TestRecoveryStorage();
        var slot = Seed(storage);
        var host = Host(new Files(), storage);
        var handle = Start(host);
        ShowCenter(handle);
        var item = Assert.Single(Center(handle).Items);

        Assert.True(Run(() => Center(handle).RestoreAsync(item.CandidateId)));
        Flush();
        Assert.Single(host.Workspaces.Handles);
        Assert.Equal(MainViewMode.Editor, handle.Model!.Mode);
        Assert.NotNull(handle.Model.Session);
        Assert.True(handle.Model.Session!.IsDirty);
        Assert.False(host.Recovery.HasUndecided);
        Assert.Equal(0, host.Workspaces.StartSlotCount);
        // The restored project keeps writing into its own slot.
        Assert.True(storage.Data.ContainsKey(slot));
    }

    [Fact]
    public void RestoringWhileOthersRemainUndecidedKeepsTheCenterAndOpensANewWorkspace()
    {
        using var environment = new DesktopControlEnvironment();
        var storage = new TestRecoveryStorage();
        Seed(storage, variant: 1, at: Now);
        Seed(storage, variant: 2, at: Now.AddMinutes(-5));
        var host = Host(new Files(), storage);
        var start = Start(host);
        ShowCenter(start);
        var center = Center(start);
        Assert.Equal(2, center.Items.Count);

        Assert.True(Run(() => center.RestoreAsync(center.Items[0].CandidateId)));
        Flush();
        Assert.Equal(2, host.Workspaces.Handles.Count);
        Assert.Equal(MainViewMode.RecoveryCenter, start.Model!.Mode);
        var restored = host.Workspaces.Handles.Single(h => h != start);
        Assert.Equal(WorkspaceKind.Project, restored.Kind);
        Assert.Equal(1, host.Workspaces.StartSlotCount);
        Assert.Single(Center(start).Items);

        // Decide the last one: the center has nothing left and goes back to the start page by itself.
        Assert.True(Run(() => center.DiscardAsync(center.Items[0].CandidateId)));
        Flush();
        Assert.Equal(MainViewMode.Start, start.Model.Mode);
        Assert.Single(storage.Discarded);
        Assert.Equal(1, host.Workspaces.StartSlotCount);
    }

    [Fact]
    public void RestoreAllRestoresEveryReadableCandidateAndDiscardUnreadableKeepsTheRest()
    {
        using var environment = new DesktopControlEnvironment();
        var storage = new TestRecoveryStorage();
        Seed(storage, variant: 1);
        Seed(storage, variant: 2);
        var damaged = RecoverySlot.Project(RecoveryId.New());
        storage.Put(damaged, System.Text.Encoding.UTF8.GetBytes("{"));
        var host = Host(new Files(), storage);
        var start = Start(host);
        ShowCenter(start);
        var center = Center(start);
        Assert.True(center.HasUnreadable);

        RunBulk(center.DiscardUnreadableCommand, () => host.Recovery.Candidates.All(candidate => candidate.Slot != damaged));
        Assert.False(storage.Data.ContainsKey(damaged));
        Assert.Equal(2, Center(start).Items.Count);

        RunBulk(center.RestoreAllCommand, () => host.Recovery.Candidates.Count(candidate => candidate.State == RecoveryCandidateState.Claimed) == 2);
        Assert.False(host.Recovery.HasUndecided);
        Assert.Equal(2, host.Workspaces.Handles.Count(h => h.Kind == WorkspaceKind.Project));
        Assert.True(host.Workspaces.StartSlotCount <= 1);

        void RunBulk(AsyncActionCommand command, Func<bool> reached)
        {
            var completed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            void OnChanged()
            {
                if (reached()) completed.TrySetResult();
            }

            host.Recovery.Changed += OnChanged;
            try
            {
                DesktopControlEnvironment.RunOnDispatcher(() =>
                {
                    Assert.True(command.CanExecute(null));
                    command.Execute(null);
                    return completed.Task;
                });
                Flush();
            }
            finally { host.Recovery.Changed -= OnChanged; }
        }
    }

    private static BeamAnalysisOutcome FailSelectedAnalysis(SpanDraft.Core.Beams.BeamModel model, Type sectionType)
    {
        if (model.Segments[0].Section.GetType() == sectionType)
            throw new ArgumentOutOfRangeException(nameof(model), "Injected analysis failure.");
        return BeamAnalysis.Analyze(model, allowInstalledGeometry: true);
    }

    private static (RecoverySlot Slot, byte[] Bytes) SeedState(TestRecoveryStorage storage, ProjectState state, string originalPath)
    {
        var slot = RecoverySlot.Project(RecoveryId.New());
        var bytes = ProjectRecovery.Encode(new(state, originalPath, Now));
        storage.Put(slot, bytes);
        return (slot, bytes);
    }

    // Starts a restore that is expected to stop at its error dialog; nothing here waits without a bound.
    private static Task<bool> BeginRestore(Func<Task<bool>> restore)
    {
        Task<bool> pending = null!;
        var previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(new AvaloniaSynchronizationContext());
        try { pending = restore(); }
        finally { SynchronizationContext.SetSynchronizationContext(previous); }
        Flush(); Flush();
        return pending;
    }

    private static void ConfirmError(WorkspaceWindowHandle owner)
    {
        var dialog = Assert.Single(owner.Window.OwnedWindows);
        dialog.GetVisualDescendants().OfType<Button>().Single(b => Equals(b.Content, Strings.OK))
            .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Flush(); Flush();
    }

    private static RecoveryCandidate CandidateFor(DesktopApplicationHost host, string path) =>
        host.Recovery.Candidates.Single(c => c.OriginalFilePath == path);

    private static void AssertStillOffered(DesktopApplicationHost host, TestRecoveryStorage storage,
        (RecoverySlot Slot, byte[] Bytes) seeded, string path)
    {
        Assert.Equal(seeded.Bytes, storage.Data[seeded.Slot]);
        Assert.Equal(RecoveryCandidateState.Orphaned, CandidateFor(host, path).State);
        Assert.Equal(ProjectPathState.RecoveryPending, host.ProjectPaths.StateOf(Identities.Resolve(path)));
    }

    private static void AssertDiscards(DesktopApplicationHost host, TestRecoveryStorage storage, RecoveryCenterViewModel center,
        RecoverySlot slot, string path)
    {
        Assert.True(Run(() => center.DiscardAsync(CandidateFor(host, path).CandidateId)));
        Flush();
        Assert.False(storage.Data.ContainsKey(slot));
        Assert.Equal(ProjectPathState.Free, host.ProjectPaths.StateOf(Identities.Resolve(path)));
    }

    [Fact]
    public async Task AFailedRestoreIntoANewWorkspaceIsRolledBackCompletely()
    {
        using var environment = new DesktopControlEnvironment();
        var storage = new TestRecoveryStorage();
        string goodPath = TestPath("rollback-a.spandraft"), badPath = TestPath("rollback-b.spandraft");
        SeedState(storage, State(1), goodPath);
        var bad = SeedState(storage, State(2), badPath);
        SeedState(storage, State(3), TestPath("rollback-c.spandraft"));
        var host = Host(new Files(), storage);
        bool armed = false;
        int handlesAtFailure = 0;
        host.AnalyzeProject = model =>
        {
            if (!armed) return BeamAnalysis.Analyze(model);
            handlesAtFailure = host.Workspaces.Handles.Count;
            throw new ArgumentOutOfRangeException(nameof(model), "Injected analysis failure.");
        };
        var source = Start(host);
        ShowCenter(source);
        var center = Center(source);
        Assert.True(Run(() => center.RestoreAsync(CandidateFor(host, goodPath).CandidateId)));
        Flush();
        var project = Assert.Single(host.Workspaces.Handles, h => h != source);
        var session = project.Model!.Session!;
        var revision = session.CurrentRevision;
        var editor = project.Model.Editor;
        var handles = host.Workspaces.Handles.ToArray();

        armed = true;
        var restoring = BeginRestore(() => center.RestoreAsync(CandidateFor(host, badPath).CandidateId));
        Assert.False(restoring.IsFaulted, restoring.Exception?.GetBaseException().ToString());
        ConfirmError(source);
        Assert.True(restoring.IsCompletedSuccessfully);
        Assert.False(await restoring);

        // A workspace was made for the restore and is gone again.
        Assert.Equal(handles.Length + 1, handlesAtFailure);
        Assert.Equal(handles, host.Workspaces.Handles);
        AssertStillOffered(host, storage, bad, badPath);
        Assert.Same(session, project.Model.Session);
        Assert.Equal(revision, session.CurrentRevision);
        Assert.True(session.IsDirty);
        Assert.Same(editor, project.Model.Editor);
        Assert.Equal(MainViewMode.Editor, project.Model.Mode);
        Assert.Equal(Identities.Resolve(goodPath), host.ProjectPaths.IdentityOwnedBy(project.WindowId));

        armed = false;
        AssertDiscards(host, storage, center, bad.Slot, badPath);
    }

    [Fact]
    public async Task AFailedRestoreOfTheLastCandidateLeavesTheRecoveryCenterWindowUsable()
    {
        using var environment = new DesktopControlEnvironment();
        var storage = new TestRecoveryStorage();
        string path = TestPath("unanalyzable.spandraft");
        var state = State(4);
        var seeded = SeedState(storage, state, path);
        var host = Host(new Files(), storage);
        host.AnalyzeProject = model => FailSelectedAnalysis(model, typeof(ManualSectionDefinition));
        var window = Start(host);
        ShowCenter(window);
        var center = Center(window);

        var restoring = BeginRestore(() => center.RestoreAsync(CandidateFor(host, path).CandidateId));
        Assert.False(restoring.IsFaulted, restoring.Exception?.GetBaseException().ToString());
        ConfirmError(window);
        Assert.True(restoring.IsCompletedSuccessfully);
        Assert.False(await restoring);

        Assert.Same(window, Assert.Single(host.Workspaces.Handles));
        var model = window.Model!;
        Assert.Equal(MainViewMode.Start, model.Mode);
        Assert.False(model.IsWorkspaceBusy);
        Assert.True(model.CanNewProject);
        Assert.True(model.CanOpenProject);
        Assert.True(model.NewCommand.CanExecute(null));
        Assert.True(model.OpenCommand.CanExecute(null));
        Assert.True(model.ShowRecoveryCommand.CanExecute(null));
        Assert.Equal(1, host.Workspaces.StartSlotCount);
        Assert.Null(model.Session);
        AssertStillOffered(host, storage, seeded, path);
        Assert.Null(host.ProjectPaths.IdentityOwnedBy(window.WindowId));

        ShowCenter(window);
        var reopened = Center(window);
        Assert.NotSame(center, reopened);
        Assert.Equal(path, Assert.Single(reopened.Items).Candidate.OriginalFilePath);
        AssertDiscards(host, storage, reopened, seeded.Slot, path);
        Assert.True(Run(() => model.NewAsync()));
    }

    [Fact]
    public void RestoreAllContinuesPastACandidateThatCannotBeAnalyzed()
    {
        using var environment = new DesktopControlEnvironment();
        var storage = new TestRecoveryStorage();
        string first = TestPath("all-a.spandraft"), second = TestPath("all-b.spandraft"), third = TestPath("all-c.spandraft");
        SeedState(storage, State(1), first);
        var bad = SeedState(storage, State(2), second);
        SeedState(storage, State(3), third);
        var host = Host(new Files(), storage);
        host.AnalyzeProject = model => FailSelectedAnalysis(model, typeof(SpanDraft.Core.Sections.Parametric.CircleSectionGeometry));
        var source = Start(host);
        ShowCenter(source);
        var center = Center(source);
        Assert.Equal(new[] { first, second, third }, center.Items.Select(i => i.Candidate.OriginalFilePath));

        DesktopControlEnvironment.RunOnDispatcher(() =>
        {
            Assert.True(center.RestoreAllCommand.CanExecute(null));
            center.RestoreAllCommand.Execute(null);
            return Task.CompletedTask;
        });
        Flush(); Flush();
        ConfirmError(source);
        Assert.False(center.IsBusy);

        Assert.Equal(3, host.Workspaces.Handles.Count);
        Assert.Equal(new[] { first, third }.Order(),
            host.Workspaces.Handles.Where(h => h != source).Select(h => h.Model!.Session!.RecoveryOriginPath ?? h.Model.Session.FilePath!).Order());
        Assert.Equal(MainViewMode.RecoveryCenter, source.Model!.Mode);
        AssertStillOffered(host, storage, bad, second);
        Assert.Equal(second, Assert.Single(center.Items).Candidate.OriginalFilePath);
        AssertDiscards(host, storage, center, bad.Slot, second);
    }

    [Fact]
    public void ARestoredOlderVariantIsDetachedFromTheOriginalPathAndNeverSavesOverIt()
    {
        using var environment = new DesktopControlEnvironment();
        var storage = new TestRecoveryStorage();
        var files = new Files();
        string original = TestPath("variants.spandraft");
        files.Data[original] = ProjectFileCodec.Serialize(State(9));
        Seed(storage, original, variant: 1, at: Now);
        Seed(storage, original, variant: 2, at: Now.AddMinutes(-10));
        var host = Host(files, storage);
        var start = Start(host);
        ShowCenter(start);
        var center = Center(start);
        var newest = center.Items.Single(i => !i.IsOlderVariant);
        var older = center.Items.Single(i => i.IsOlderVariant);
        var identity = Identities.Resolve(original);
        Assert.Equal(ProjectPathState.RecoveryPending, host.ProjectPaths.StateOf(identity));

        Assert.True(Run(() => center.RestoreAsync(older.CandidateId)));
        Flush();
        var restored = host.Workspaces.Handles.Single(h => h.Kind == WorkspaceKind.Project);
        Assert.Null(restored.Model!.Session!.FilePath);
        Assert.Equal(original, restored.Model.Session.RecoveryOriginPath);
        Assert.Equal(ProjectPathState.RecoveryPending, host.ProjectPaths.StateOf(identity));

        Assert.True(Run(() => center.RestoreAsync(newest.CandidateId)));
        Flush();
        Assert.Equal(ProjectPathState.Open, host.ProjectPaths.StateOf(identity));
    }

    [Theory]
    [InlineData("menu-or-recent")] [InlineData("macos")] [InlineData("shell-or-ipc")]
    public void EveryOpenEntryPointOnARecoveryPendingPathShowsTheCenterWithoutReadingTheDisk(string entry)
    {
        using var environment = new DesktopControlEnvironment();
        var previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(new AvaloniaSynchronizationContext());
        try
        {
            var files = new Files();
            var storage = new TestRecoveryStorage();
            string path = TestPath("entry-" + entry + ".spandraft");
            files.Data[path] = ProjectFileCodec.Serialize(State(5));
            Seed(storage, path);
            var host = Host(files, storage);
            var handle = Start(host);
            int reads = 0;
            files.BeforeRead = p => { if (p == path) reads++; return Task.CompletedTask; };

            switch (entry)
            {
                case "menu-or-recent": Assert.False(Run(() => handle.Model!.OpenAsync(path))); break;
                case "macos": Assert.True(host.SubmitPlatformActivation(SpanDraft.Desktop.Activation.LaunchRequest.OpenProject(path))); break;
                default: Assert.Equal(SpanDraft.Desktop.Activation.BrokerStatus.Accepted, host.HandleBrokerRequest(SpanDraft.Desktop.Activation.LaunchRequest.OpenProject(path))); break;
            }
            Flush();
            Assert.Equal(MainViewMode.RecoveryCenter, handle.Model!.Mode);
            Assert.Null(handle.Model.Session);
            Assert.Equal(0, reads);
            Assert.Equal(1, host.Workspaces.StartSlotCount);
            Assert.True(Center(handle).Items.Single().IsFocused);
            Assert.Equal(0, host.Activation.Count);
        }
        finally { SynchronizationContext.SetSynchronizationContext(previous); }
    }

    [Fact]
    public void RecoveryCenterViewKeepsItsRowsContainedAlignedAndUnclipped()
    {
        using var environment = new DesktopControlEnvironment();
        var storage = new TestRecoveryStorage();
        Seed(storage, TestPath("a-very-long-name-for-a-recoverable-project-file.spandraft"), 1);
        Seed(storage, null, 2);
        storage.Put(RecoverySlot.Project(RecoveryId.New()), System.Text.Encoding.UTF8.GetBytes("{"));
        var host = Host(new Files(), storage);
        var start = Start(host);
        ShowCenter(start);
        var window = start.Window;
        window.Width = 1100; window.Height = 650;
        Flush();
        var view = window.GetVisualDescendants().OfType<RecoveryCenterView>().Single();
        var list = view.GetVisualDescendants().OfType<ItemsControl>().Single(c => c.Name == "RecoveryList");
        var rows = list.GetVisualDescendants().OfType<Border>().Where(b => b.Classes.Contains("recoveryRow")).ToArray();
        Assert.Equal(3, rows.Length);
        var listBounds = new Rect(list.TranslatePoint(default, view)!.Value, list.Bounds.Size);
        foreach (var row in rows)
        {
            var origin = row.TranslatePoint(default, view)!.Value;
            // Contained in the list and as wide as it; no clipping or overflow of buttons or text.
            Assert.True(origin.X >= listBounds.X - .5 && origin.X + row.Bounds.Width <= listBounds.Right + .5);
            Assert.Equal(list.Bounds.Width, row.Bounds.Width, 1);
            foreach (var button in row.GetVisualDescendants().OfType<Button>())
            {
                var topLeft = button.TranslatePoint(default, row)!.Value;
                Assert.True(topLeft.X >= -.5 && topLeft.X + button.Bounds.Width <= row.Bounds.Width + .5);
                Assert.True(topLeft.Y >= -.5 && topLeft.Y + button.Bounds.Height <= row.Bounds.Height + .5);
            }
            foreach (var text in row.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible && !string.IsNullOrEmpty(t.Text)))
            {
                var topLeft = text.TranslatePoint(default, row)!.Value;
                Assert.True(topLeft.X + text.Bounds.Width <= row.Bounds.Width + .5);
            }
        }
        // The per-row actions line up across rows.
        var restoreButtons = rows.Select(r => r.GetVisualDescendants().OfType<Button>().First(b => Equals(b.Content is TextBlock t ? t.Text : null, Strings.Restore)))
            .Select(b => b.TranslatePoint(default, view)!.Value.X).ToArray();
        Assert.All(restoreButtons, x => Assert.Equal(restoreButtons[0], x, 1));
        var back = view.FindControl<Button>("RecoveryBackButton")!;
        Assert.True(back.TranslatePoint(default, view)!.Value.X + back.Bounds.Width <= listBounds.X);
        var buttonHeights = new[] { view.FindControl<Button>("RestoreAllButton")!, view.FindControl<Button>("DiscardUnreadableButton")! }
            .Select(b => b.Bounds.Height).Distinct().ToArray();
        Assert.Single(buttonHeights);
    }

    [Fact]
    public void ALegacyNumberedNameIsResolvedInTheRecoveryCenterBeforeATargetIsTaken()
    {
        using var environment = new DesktopControlEnvironment();
        var files = new Files();
        var storage = new TestRecoveryStorage();
        string path = TestPath("legacy-names.spandraft");
        var legacy = new ProjectState(SelfWeightTestProjects.ReservedNames(selfWeight: true, segments: 2), new());
        var seeded = SeedState(storage, legacy, path);
        files.Data[path] = ProjectFileCodec.Serialize(State(9)); // The saved file differs from the recovered state.;
        var original = files.Data[path].ToArray();
        var delay = new Delay();
        var host = Host(files, storage);
        host.RecoveryDelay = delay.Wait; // Before the first workspace, so its recovery context debounces through it.
        var source = Start(host);
        var candidate = Assert.Single(host.Recovery.Undecided); // Readable, not damaged.
        ShowCenter(source);
        var center = Center(source);

        // Cancelling the last candidate keeps it, its data and the Recovery Center.
        var cancelled = BeginRestore(() => center.RestoreAsync(candidate.CandidateId));
        var dialog = Assert.IsType<EntityNamesResolutionWindow>(Assert.Single(source.Window.OwnedWindows));
        Assert.Equal(Strings.EntityNamesUpdateAndRestore, dialog.FindControl<Button>("ConfirmNameResolutionButton")!.Content);
        dialog.FindControl<Button>("CancelNameResolutionButton")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Flush(); Flush();
        Assert.False(Run(() => cancelled));
        Assert.Same(source, Assert.Single(host.Workspaces.Handles));
        Assert.Same(center, source.Model!.RecoveryCenter); Assert.Null(source.Model.Session);
        AssertStillOffered(host, storage, seeded, path);

        // Confirming restores the renamed state into the preferred path.
        Assert.True(ConfirmRestore(source, center, candidate.CandidateId));
        var session = source.Model.Session!;
        Assert.Equal(path, session.FilePath); Assert.True(session.IsDirty);
        Assert.Empty(EntityNameResolution.FindConflicts(session.CurrentRevision.State.Document));
        Assert.Equal("Left end", session.CurrentRevision.State.Document.Supports.Single(x => x.Id == SelfWeightTestProjects.LongName).Note);
        Assert.Equal(ProjectPathState.Open, host.ProjectPaths.StateOf(Identities.Resolve(path)));
        Assert.DoesNotContain(host.Recovery.Undecided, c => c.CandidateId == candidate.CandidateId);
        AssertResolvedSlotRewritten(storage, delay, seeded, session, path);
        Assert.Equal(original, files.Data[path]); Assert.DoesNotContain(path, files.Writes);
    }

    [Fact]
    public void ADetachedVariantWithLegacyNamesRewritesOnlyItsOwnAdoptedSlot()
    {
        using var environment = new DesktopControlEnvironment();
        var files = new Files();
        var storage = new TestRecoveryStorage();
        string path = TestPath("legacy-variants.spandraft");
        var legacy = new ProjectState(SelfWeightTestProjects.ReservedNames(selfWeight: true, segments: 2), new());
        files.Data[path] = ProjectFileCodec.Serialize(State(9));
        var original = files.Data[path].ToArray();
        var preferred = SeedState(storage, State(1), path);
        var older = RecoverySlot.Project(RecoveryId.New());
        var olderBytes = ProjectRecovery.Encode(new(legacy, path, Now.AddMinutes(-10)));
        storage.Put(older, olderBytes);
        var delay = new Delay();
        var host = Host(files, storage);
        host.RecoveryDelay = delay.Wait;
        var source = Start(host);
        ShowCenter(source);
        var center = Center(source);
        var variant = center.Items.Single(i => i.IsOlderVariant);
        var identity = Identities.Resolve(path);

        Assert.True(ConfirmRestore(source, center, variant.CandidateId));
        Flush();
        var restored = host.Workspaces.Handles.Single(h => h.Kind == WorkspaceKind.Project);
        var session = restored.Model!.Session!;
        Assert.Null(session.FilePath);
        Assert.Equal(path, session.RecoveryOriginPath);
        Assert.Empty(EntityNameResolution.FindConflicts(session.CurrentRevision.State.Document));
        Assert.DoesNotContain(host.Recovery.Undecided, c => c.CandidateId == variant.CandidateId);
        // The preferred candidate keeps the path and its data.
        Assert.Equal(ProjectPathState.RecoveryPending, host.ProjectPaths.StateOf(identity));
        Assert.Contains(host.Recovery.Undecided, c => c.Slot == preferred.Slot);
        Assert.Equal(preferred.Bytes, storage.Data[preferred.Slot]);

        int scheduled = delay.Waiters.Count;
        Assert.True(scheduled > 0); // Restoring scheduled the rewrite; nothing forced it.
        Assert.Equal(olderBytes, storage.Data[older]);
        delay.ReleaseAll(); Flush();
        var updated = ProjectRecovery.Decode(storage.Data[older]);
        Assert.Equal(path, updated.OriginalFilePath);
        Assert.Equal("Left end", session.CurrentRevision.State.Document.Supports.Single(x => x.Id == SelfWeightTestProjects.LongName).Note);
        Assert.Equal("Left end", updated.State.Document.Supports.Single(x => x.Id == SelfWeightTestProjects.LongName).Note);
        Assert.Equal(ProjectFileCodec.Serialize(session.CurrentRevision.State), ProjectFileCodec.Serialize(updated.State));
        Assert.Equal(2, storage.Slots(RecoverySlotKind.Project).Count); // Only the two variants; no new slot.
        Assert.Equal(preferred.Bytes, storage.Data[preferred.Slot]);
        Assert.Equal(ProjectPathState.RecoveryPending, host.ProjectPaths.StateOf(identity));
        Assert.Equal(original, files.Data[path]); Assert.DoesNotContain(path, files.Writes);
    }

    [Fact]
    public void ASourceThatBecomesUnavailableWhileNamesAreResolvedRestoresNothing()
    {
        using var environment = new DesktopControlEnvironment();
        var (host, storage, source, center, other, legacy, seeded, path) = LegacyBesideAnotherWorkspace();
        int handles = host.Workspaces.Handles.Count;

        var restoring = BeginRestore(() => center.RestoreAsync(legacy.CandidateId));
        var dialog = Assert.IsType<EntityNamesResolutionWindow>(Assert.Single(source.Window.OwnedWindows));
        source.IsClosing = true; // The source stops being routable while the dialog is pending.
        dialog.FindControl<Button>("ConfirmNameResolutionButton")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Flush(); Flush();
        Assert.False(Run(() => restoring));
        source.IsClosing = false;

        AssertNothingRestored(host, storage, source, center, other, handles, seeded, path);
        Assert.True(ConfirmRestore(source, center, legacy.CandidateId)); // Still available afterwards.
    }

    [Fact]
    public void ASourceThatBecomesUnavailableWhileTheTargetInitializesRestoresNothing()
    {
        using var environment = new DesktopControlEnvironment();
        var (host, storage, source, center, other, legacy, seeded, path) = LegacyBesideAnotherWorkspace();
        int handles = host.Workspaces.Handles.Count;
        var known = host.Workspaces.Handles.Select(h => h.Window).ToHashSet();
        Window? created = null;
        // The new target's window opens during the target acquisition; the source stops being routable right then.
        using (Window.WindowOpenedEvent.AddClassHandler<SpanDraft.Desktop.MainWindow>((window, _) =>
               {
                   if (known.Contains(window) || created is not null) return;
                   created = window;
                   source.IsClosing = true;
               }))
        {
            var restoring = BeginRestore(() => center.RestoreAsync(legacy.CandidateId));
            var dialog = Assert.IsType<EntityNamesResolutionWindow>(Assert.Single(source.Window.OwnedWindows));
            dialog.FindControl<Button>("ConfirmNameResolutionButton")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Flush(); Flush();
            Assert.False(Run(() => restoring));
        }
        Assert.NotNull(created);
        source.IsClosing = false;
        Flush();

        Assert.DoesNotContain(host.Workspaces.Handles, h => ReferenceEquals(h.Window, created)); // The unused target is gone.
        AssertNothingRestored(host, storage, source, center, other, handles, seeded, path);
        Assert.True(ConfirmRestore(source, center, legacy.CandidateId));
    }

    [Fact]
    public void ADirectInternalRestoreWithLegacyNamesOpensNoDialogAndKeepsTheCandidate()
    {
        using var environment = new DesktopControlEnvironment();
        var files = new Files();
        var storage = new TestRecoveryStorage();
        string path = TestPath("legacy-direct.spandraft");
        var seeded = SeedState(storage, new ProjectState(SelfWeightTestProjects.ReservedNames(selfWeight: true, segments: 2), new()), path);
        var host = Host(files, storage);
        var source = Start(host); // A start workspace, not a Recovery Center.
        var candidate = Assert.Single(host.Recovery.Undecided);
        Assert.NotEqual(MainViewMode.RecoveryCenter, source.Model!.Mode);

        var restoring = BeginRestore(() => host.Workspaces.RestoreRecoveryAsync(candidate.CandidateId, source));
        Assert.Empty(source.Window.OwnedWindows); // No dialog from an unsuitable workspace.
        Assert.False(Run(() => restoring));
        Assert.Same(source, Assert.Single(host.Workspaces.Handles));
        Assert.Null(source.Model.Session);
        Assert.Equal(candidate.CandidateId, Assert.Single(host.Recovery.Undecided).CandidateId); // The claim was returned.
        AssertStillOffered(host, storage, seeded, path);
    }

    // A Recovery Center beside another restored project workspace, with one legacy candidate and one more plain candidate
    // left undecided, so restoring the legacy one needs a new target.
    private static (DesktopApplicationHost Host, TestRecoveryStorage Storage, WorkspaceWindowHandle Source,
        RecoveryCenterViewModel Center, WorkspaceWindowHandle Other, RecoveryCandidate Legacy, (RecoverySlot Slot, byte[] Bytes) Seeded,
        string Path) LegacyBesideAnotherWorkspace()
    {
        var storage = new TestRecoveryStorage();
        string path = TestPath("legacy-lifetime.spandraft");
        string plain = TestPath("plain-lifetime.spandraft");
        var seeded = SeedState(storage, new ProjectState(SelfWeightTestProjects.ReservedNames(selfWeight: true, segments: 2), new()), path);
        SeedState(storage, State(2), plain);
        SeedState(storage, State(3), TestPath("waiting-lifetime.spandraft"));
        var host = Host(new Files(), storage);
        var source = Start(host);
        ShowCenter(source);
        var center = Center(source);
        // An ordinary restore succeeds and leaves another valid workspace.
        Assert.True(Run(() => center.RestoreAsync(CandidateFor(host, plain).CandidateId)));
        Flush();
        var other = host.Workspaces.Handles.Single(h => h.Kind == WorkspaceKind.Project);
        Assert.Equal(plain, other.Model!.Session!.FilePath);
        return (host, storage, source, center, other, CandidateFor(host, path), seeded, path);
    }

    private static void AssertNothingRestored(DesktopApplicationHost host, TestRecoveryStorage storage, WorkspaceWindowHandle source,
        RecoveryCenterViewModel center, WorkspaceWindowHandle other, int handles, (RecoverySlot Slot, byte[] Bytes) seeded, string path)
    {
        Assert.Equal(handles, host.Workspaces.Handles.Count);
        Assert.Same(center, source.Model!.RecoveryCenter); Assert.Null(source.Model.Session);
        Assert.Equal(MainViewMode.RecoveryCenter, source.Model.Mode);
        Assert.DoesNotContain(host.Workspaces.Handles, h => h.Model?.Session?.RecoveryOriginPath == path || h.Model?.Session?.FilePath == path);
        Assert.NotNull(other.Model!.Session); Assert.True(host.Workspaces.CanUseTarget(other));
        Assert.Contains(host.Recovery.Undecided, c => c.Slot == seeded.Slot); // The claim was returned.
        AssertStillOffered(host, storage, seeded, path);
    }

    private static bool ConfirmRestore(WorkspaceWindowHandle source, RecoveryCenterViewModel center, Guid candidateId)
    {
        var restoring = BeginRestore(() => center.RestoreAsync(candidateId));
        var dialog = Assert.IsType<EntityNamesResolutionWindow>(Assert.Single(source.Window.OwnedWindows));
        dialog.FindControl<Button>("ConfirmNameResolutionButton")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Flush(); Flush();
        return Run(() => restoring);
    }

    // The restore itself scheduled the rewrite of the adopted slot; only the debounce is released here.
    private static void AssertResolvedSlotRewritten(TestRecoveryStorage storage, Delay delay, (RecoverySlot Slot, byte[] Bytes) seeded,
        ProjectSession session, string path)
    {
        Assert.NotEmpty(delay.Waiters);
        Assert.Equal(seeded.Bytes, storage.Data[seeded.Slot]); // Not yet written.
        delay.ReleaseAll(); Flush();
        Assert.Equal(seeded.Slot, storage.OnlySlot(RecoverySlotKind.Project)); // Same slot and recovery id, no second one.
        var updated = ProjectRecovery.Decode(storage.Data[seeded.Slot]);
        Assert.Equal(path, updated.OriginalFilePath);
        Assert.Empty(EntityNameResolution.FindConflicts(updated.State.Document));
        Assert.Equal(ProjectFileCodec.Serialize(session.CurrentRevision.State), ProjectFileCodec.Serialize(updated.State));
        // The long historical support name survives as the note in the automatically written snapshot.
        Assert.Equal("Left end", updated.State.Document.Supports.Single(x => x.Id == SelfWeightTestProjects.LongName).Note);
    }
}
