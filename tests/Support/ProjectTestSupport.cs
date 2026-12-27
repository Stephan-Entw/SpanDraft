using SpanDraft.Core.Beams;
using System.Collections.Concurrent;
using SpanDraft.Analysis;
using SpanDraft.Core.Materials;
using SpanDraft.Core.Sections;
using SpanDraft.Core.Supports;
using SpanDraft.Core.Units;
using SpanDraft.Desktop;
using SpanDraft.Desktop.Persistence;
using SpanDraft.Desktop.State;
using SpanDraft.Desktop.ViewModels;
using Xunit;

namespace SpanDraft.Tests;

internal static class ProjectTestSupport
{
    /// <summary>A host that holds the initial request exactly as Program hands it over.</summary>
    public static DesktopApplicationHost HostWithLaunchArguments(DesktopStartupContext startup, string[]? args)
    {
        var host = TestHosts.Initialized(new DesktopApplicationHost(startup with { ProjectIdentities = startup.ProjectIdentities ?? Identities }));
        host.SetInitialRequest(SpanDraft.Desktop.Activation.LaunchRequest.FromArguments(args));
        return host;
    }

    private static readonly string VirtualDirectory = Path.Combine(Path.GetTempPath(),
        "SpanDraft-tests", "virtual", Guid.NewGuid().ToString("N"));

    // These paths address only the in-memory store; no directory is created.
    public static string TestPath(string fileName) => Path.GetFullPath(Path.Combine(VirtualDirectory, fileName));

    public static IProjectIdentityResolver Identities { get; } = new TestIdentityResolver();

    public sealed class TestIdentityResolver(Func<string, ProjectIdentity>? resolve = null) : IProjectIdentityResolver
    {
        public ProjectIdentity Resolve(string path) => resolve?.Invoke(path) ?? new(path, caseSensitive: true);
    }

    public static Task WaitFor(Task task) =>
        task.WaitAsync(TimeSpan.FromSeconds(30), Xunit.TestContext.Current.CancellationToken);

    public static Task<T> WaitFor<T>(Task<T> task) =>
        task.WaitAsync(TimeSpan.FromSeconds(30), Xunit.TestContext.Current.CancellationToken);

    public static async Task WaitForCheckpoint(Task checkpoint, Task operation)
    {
        await WaitFor(Task.WhenAny(checkpoint, operation));
        if (!checkpoint.IsCompleted)
        {
            await WaitFor(operation);
            throw new InvalidOperationException("Operation completed before reaching the expected checkpoint.");
        }
        await WaitFor(checkpoint);
    }

    public static readonly Guid SupportId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    public static readonly Guid LoadId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
    public static readonly DateTimeOffset Now = new(2026, 10, 7, 10, 0, 0, TimeSpan.Zero);
    public static Length M(double value) => Length.FromMeters(value);
    public static ProjectState State(int section = 0)
    {
        Section profile = section switch
        {
            0 => new RectangleSection(M(.1), M(.2)),
            1 => new RectangularHollowSection(M(.11), M(.22), M(.003)),
            2 => new CircleSection(M(.12345678901234567)),
            3 => new CircularHollowSection(M(.123), M(.004)),
            _ => new CustomSection(Area.FromSquareMeters(.000123456789),
                SecondMomentOfArea.FromMetersToTheFourth(1.23456789e-9), SectionModulus.FromCubicMeters(1.23456789e-6))
        };
        var document = new EditorDocument(M(1.0000000000000002),
            new Material("Test steel", Pressure.FromPascals(210e9), Pressure.FromPascals(235e6), MaterialStrengthType.Re), profile,
            [new(SupportId, M(0), SupportType.Fixed, "A"),
                new(Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccccc"), M(.5), SupportType.Pinned, "B"),
                new(Guid.Parse("dddddddd-dddd-dddd-dddd-dddddddddddd"), M(1), SupportType.Roller, "C")],
            [new EditorPointMoment(LoadId, M(0), Moment.FromNewtonMeters(0), "M5"),
                new EditorPointForce(Guid.Parse("eeeeeeee-eeee-eeee-eeee-eeeeeeeeeeee"), M(.25), Force.FromNewtons(-1234.5678901234567), "F7")],
            new(10, 11, 12, 13),
            [new(Guid.Parse("ffffffff-ffff-ffff-ffff-ffffffffffff"), M(0), M(.75), ForcePerLength.FromNewtonsPerMeter(0), "q8")]);
        return new(document, new([new(SupportId, new(12.345678901234567, -75)), new(LoadId, new(0, 0))]));
    }

    public static ProjectState Regular(ProjectState state) => state.Document.Mechanics == BeamMechanics.GlobalBending
        ? state : ProjectFileCodec.MigrateToCurrent(state);

    /// <summary>
    /// Rewrites a current project document into the shape of a historical format version: distributed loads
    /// carry one intensity again. Only constant loads can be expressed that way.
    /// </summary>
    public static System.Text.Json.Nodes.JsonNode AsHistorical(System.Text.Json.Nodes.JsonNode root, int version)
    {
        root["formatVersion"] = version;
        var document = root["document"]!;
        if (version < 6)
        {
            foreach (var segment in (document["furtherSegments"]?.AsArray() ?? []).Prepend(document))
            {
                if (segment!["installation"] is { } installation)
                {
                    if (installation["quarterTurns"]!.GetValue<int>() != 0 ||
                        installation["offsetRadians"]!.GetValue<double>() != 0)
                        throw new InvalidOperationException("Historical fixture needs an explicit planar axis.");
                    segment.AsObject().Remove("installation");
                    segment["bendingAxis"] = "y";
                }
                if (segment["installationAngleRadians"] is not null)
                    throw new InvalidOperationException("A historical format cannot hold installed geometry.");
            }
        }
        // Linear loads (start and end intensity) exist from V5 on.
        if (version >= 5) return root;
        foreach (var load in root["document"]!["distributedLoads"]!.AsArray())
        {
            var entry = load!.AsObject();
            double start = entry["startIntensity"]!.GetValue<double>(), end = entry["endIntensity"]!.GetValue<double>();
            if (start != end) throw new InvalidOperationException("A historical format cannot hold a linear load.");
            entry.Remove("startIntensity");
            entry.Remove("endIntensity");
            entry["intensity"] = start;
        }
        return root;
    }

    public static void CompleteSetup(MainWindowViewModel main)
    {
        var setup = main.Setup;
        CompleteProjectInfo(setup);
        if (setup.SelectedLength is null)
        {
            setup.LengthInput.Begin();
            setup.LengthInput.Text = SpanDraft.Desktop.Presentation.InputQuantityFormatter.FormatExact(1,
                setup.ResultPresentation.Profile[SpanDraft.Desktop.Presentation.QuantityKind.BeamLength]);
            if (!setup.LengthInput.Confirm()) throw new InvalidOperationException(setup.LengthInput.ErrorText);
        }
        setup.SelectedSection ??= new SpanDraft.Core.Sections.Parametric.RectangularHollowSectionGeometry(
            M(.1), M(.1), M(.005), M(0));
        setup.SelectedMaterial ??= main.BuiltInMaterials!.Find("S235JR")!;
    }

    public static void CompleteProjectInfo(ProjectSetupViewModel setup)
    {
        if (setup.CalculationTitleInput.ConfirmedValue is null)
        { setup.CalculationTitleInput.Text = "Test calculation"; setup.CalculationTitleInput.Confirm(); }
        if (setup.AuthorInput.ConfirmedValue is null)
        { setup.AuthorInput.Text = "Test author"; setup.AuthorInput.Confirm(); }
    }

    public sealed class Files : IProjectFileStore
    {
        public ConcurrentDictionary<string, byte[]> Data { get; } = new();
        /// <summary>Completed writes of files outside a folder of library versions (<c>Backups</c>): the files themselves.</summary>
        public ConcurrentQueue<string> Writes { get; } = new();
        /// <summary>Completed writes and renames of library versions, which every library write adds.</summary>
        public ConcurrentQueue<string> VersionWrites { get; } = new();
        private void Written(string path) =>
            (path.Split('/', '\\').Contains("Backups") ? VersionWrites : Writes).Enqueue(path);
        public Func<string, byte[], CancellationToken, Task>? BeforeWrite { get; set; }
        public Func<string, Task>? BeforeRead { get; set; }
        public string? FailWritePath { get; set; }
        public bool FailDelete { get; set; }
        public string? FailDeletePath { get; set; }
        public bool HonorWriteCancellation { get; set; } = true;
        /// <summary>The current content of a file, or null: what a writer that read it now expects.</summary>
        public byte[]? Content(string path) => Data.TryGetValue(path, out var bytes) ? bytes.ToArray() : null;
        public async Task<byte[]?> ReadAsync(string path)
        {
            if (BeforeRead is not null) await BeforeRead(path);
            return Data.TryGetValue(path, out var bytes) ? bytes.ToArray() : null;
        }
        public async Task WriteAtomicAsync(string path, byte[] bytes, CancellationToken cancellationToken = default)
        {
            if (BeforeWrite is not null) await BeforeWrite(path, bytes, cancellationToken);
            if (HonorWriteCancellation) cancellationToken.ThrowIfCancellationRequested();
            if (path == FailWritePath || (FailWritePrefix is { } prefix && path.StartsWith(prefix, StringComparison.Ordinal)))
                throw new IOException("Injected write failure.");
            var stored = bytes.ToArray();
            if (CorruptWritePrefix is { } corrupt && path.StartsWith(corrupt, StringComparison.Ordinal) && stored.Length > 0) stored[0] ^= 0xFF;
            Data[path] = stored;
            Written(path);
        }
        /// <summary>Every write to a path that starts with this prefix fails.</summary>
        public string? FailWritePrefix { get; set; }
        /// <summary>Every write to a path that starts with this prefix stores different bytes than it was given.</summary>
        public string? CorruptWritePrefix { get; set; }
        /// <summary>Negative control: writers are not serialized, as if the writer lock did not exist.</summary>
        public bool WithoutWriterLock { get; set; }
        private readonly ConcurrentDictionary<string, SemaphoreSlim> _locks = new();
        public Func<string, Task>? BeforeLock { get; set; }
        /// <summary>The writer lock of this store instance: one store stands for one file system shared by several services.</summary>
        public async Task<IAsyncDisposable> LockExclusiveAsync(string path, CancellationToken cancellationToken = default)
        {
            if (BeforeLock is not null) await BeforeLock(path);
            if (WithoutWriterLock) return new Unlock(null);
            var gate = _locks.GetOrAdd(path, _ => new SemaphoreSlim(1, 1));
            await gate.WaitAsync(cancellationToken);
            return new Unlock(gate);
        }
        private readonly InProcessFileHolds _holds = new();
        public Task<IAsyncDisposable?> TryHoldAsync(string path, bool exclusive) => Task.FromResult(_holds.TryAcquire(path, exclusive));
        private sealed class Unlock(SemaphoreSlim? gate) : IAsyncDisposable
        {
            public ValueTask DisposeAsync() { gate?.Release(); return ValueTask.CompletedTask; }
        }
        public async Task DeleteAsync(string path)
        {
            if (BeforeDelete is not null) await BeforeDelete(path);
            if (FailDelete || path == FailDeletePath) throw new IOException("Injected delete failure.");
            Data.TryRemove(path, out _);
        }
        public Func<string, Task>? BeforeDelete { get; set; }
        /// <summary>Directories that exist without files, such as an empty folder of versions.</summary>
        public HashSet<string> Directories { get; } = new(StringComparer.Ordinal);
        /// <summary>Listing a directory that is in this set fails as an access failure.</summary>
        public HashSet<string> FailListDirectories { get; } = new(StringComparer.Ordinal);
        public Task<IReadOnlyList<string>?> ListFilesAsync(string directory)
        {
            if (FailListDirectories.Contains(directory)) throw new UnauthorizedAccessException("Injected list failure.");
            var names = Data.Keys.Where(k => (Path.GetDirectoryName(k) ?? "") == directory).Select(Path.GetFileName).OfType<string>().ToArray();
            return Task.FromResult<IReadOnlyList<string>?>(names.Length == 0 && !Directories.Contains(directory) ? null : names);
        }
        public Task CreateDirectoryAsync(string directory) { Directories.Add(directory); return Task.CompletedTask; }
        /// <summary>What the location tells about its free space; null when it does not.</summary>
        public long? AvailableSpace { get; set; }
        public Task<long?> AvailableSpaceAsync(string directory) => Task.FromResult(AvailableSpace);
        public Func<string, string, Task>? BeforeMove { get; set; }
        /// <summary>Every rename whose source starts with this prefix fails.</summary>
        public string? FailMovePrefix { get; set; }
        public async Task<bool> TryMoveNewAsync(string source, string destination, CancellationToken cancellationToken = default)
        {
            if (BeforeMove is not null) await BeforeMove(source, destination);
            if (FailMovePrefix is { } prefix && source.StartsWith(prefix, StringComparison.Ordinal)) throw new IOException("Injected rename failure.");
            if (Data.ContainsKey(destination)) return false;
            if (!Data.TryRemove(source, out var bytes)) throw new FileNotFoundException("Injected missing source.", source);
            Data[destination] = bytes;
            Written(destination);
            return true;
        }
        public Func<string, Task>? BeforeSync { get; set; }
        public bool FailSync { get; set; }
        public List<string> Syncs { get; } = [];
        public async Task SyncDirectoryAsync(string directory)
        {
            if (BeforeSync is not null) await BeforeSync(directory);
            if (FailSync) throw new IOException("Injected sync failure.");
            Syncs.Add(directory);
        }
        /// <summary>The paths below a directory, for assertions on the versions of a library.</summary>
        public string[] FilesIn(string directory) =>
            Data.Keys.Where(k => (Path.GetDirectoryName(k) ?? "") == directory).OrderBy(k => k, StringComparer.Ordinal).ToArray();
    }

    public sealed class Delay(bool honorCancellation = true)
    {
        public List<TaskCompletionSource> Waiters { get; } = [];
        public Task Wait(TimeSpan duration, CancellationToken token)
        {
            if (duration != TimeSpan.FromSeconds(1)) throw new InvalidOperationException("Unexpected debounce duration.");
            var waiter = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            Waiters.Add(waiter);
            if (honorCancellation) token.Register(() => waiter.TrySetCanceled(token));
            return waiter.Task;
        }
        public void ReleaseAll() { foreach (var waiter in Waiters) waiter.TrySetResult(); }
    }

    public sealed class Dialogs : IProjectDialogs
    {
        public string? OpenPath { get; set; }
        public string? SavePath { get; set; } = TestPath("Beam01.spandraft");
        public LeaveDecision Leave { get; set; } = LeaveDecision.Cancel;
        public bool RetryRecovery { get; set; }
        public List<string> RecoveryRetryReasons { get; } = [];
        public List<string> Errors { get; } = [];
        public int LeaveQuestions { get; private set; }
        public bool RemoveMissingRecent { get; set; }
        public List<string> MissingRecentPaths { get; } = [];
        public Task<bool> ConfirmRemoveMissingRecentAsync(string path)
        { MissingRecentPaths.Add(path); return Task.FromResult(RemoveMissingRecent); }
        public int SaveQuestions { get; private set; }
        public Func<Task<LeaveDecision>>? LeaveHook { get; set; }
        public Func<Task<string?>>? SaveHook { get; set; }
        public Task<string?> PickOpenPathAsync() => Task.FromResult(OpenPath);
        public string? SuggestedFileName { get; private set; }
        public Task<string?> PickSavePathAsync(string? currentFilePath, string? calculationTitle)
        {
            SuggestedFileName = ProjectSaveFileName.Suggest(currentFilePath, calculationTitle, SpanDraft.Desktop.Resources.Strings.Untitled);
            SaveQuestions++; return SaveHook?.Invoke() ?? Task.FromResult(SavePath);
        }
        public bool DiscardDraft { get; set; }
        public List<string> DraftQuestions { get; } = [];
        public Func<Task<bool>>? DiscardHook { get; set; }
        public Task<bool> ConfirmDiscardDraftAsync(string names)
        {
            DraftQuestions.Add(names);
            return DiscardHook?.Invoke() ?? Task.FromResult(DiscardDraft);
        }
        /// <summary>The file the CAD import opens; null cancels the choice.</summary>
        public Func<Task<Avalonia.Platform.Storage.IStorageFile?>>? Drawing { get; set; }
        public Task<Avalonia.Platform.Storage.IStorageFile?> PickDrawingAsync() =>
            Drawing?.Invoke() ?? Task.FromResult<Avalonia.Platform.Storage.IStorageFile?>(null);
        public Func<ProjectInfoEditor, bool>? EditInfo { get; set; }
        public Task<bool> EditInformationAsync(ProjectInfoEditor editor) => Task.FromResult(EditInfo?.Invoke(editor) == true);
        public Task<LeaveDecision> ConfirmLeaveAsync(string projectFileName)
        { LeaveQuestions++; return LeaveHook?.Invoke() ?? Task.FromResult(Leave); }
        public Task<bool> ConfirmRecoveryRetryAsync(string reason)
        { RecoveryRetryReasons.Add(reason); return Task.FromResult(RetryRecovery); }
        public Task ShowErrorAsync(string message) { Errors.Add(message); return Task.CompletedTask; }
        public bool ConfirmLibraryDelete { get; set; } = true;
        public string? GroupNameAnswer { get; set; }
        public List<(string Title, string Initial)> GroupNamePrompts { get; } = [];
        public Task<string?> PromptGroupNameAsync(string title, string initial)
        { GroupNamePrompts.Add((title, initial)); return Task.FromResult(GroupNameAnswer); }
        public bool ConfirmGroupDelete { get; set; } = true;
        public List<(string Name, int Members)> GroupDeleteQuestions { get; } = [];
        public Task<bool> ConfirmGroupDeleteAsync(string name, int memberCount)
        { GroupDeleteQuestions.Add((name, memberCount)); return Task.FromResult(ConfirmGroupDelete); }
        public Func<MaterialEditorViewModel, Task>? MaterialEditorHook { get; set; }
        public MaterialNameConflictDecision MaterialConflict { get; set; }
        public bool ConfirmMaterialReplace { get; set; }
        public int MaterialConflictQuestions { get; private set; }
        public int MaterialReplaceQuestions { get; private set; }
        public string? MaterialConflictDisplayName { get; private set; }
        public string? MaterialReplaceDisplayName { get; private set; }
        public string? MaterialDeleteDisplayName { get; private set; }
        public Task ShowMaterialEditorAsync(MaterialEditorViewModel editor) => MaterialEditorHook?.Invoke(editor) ?? Task.CompletedTask;
        public Task<MaterialNameConflictDecision> ResolveMaterialNameConflictAsync(string displayName)
        { MaterialConflictDisplayName = displayName; MaterialConflictQuestions++; return Task.FromResult(MaterialConflict); }
        public Task<bool> ConfirmMaterialReplaceAsync(string displayName)
        { MaterialReplaceDisplayName = displayName; MaterialReplaceQuestions++; return Task.FromResult(ConfirmMaterialReplace); }
        public Task<bool> ConfirmMaterialDeleteAsync(string displayName)
        { MaterialDeleteDisplayName = displayName; return Task.FromResult(ConfirmLibraryDelete); }
        public Task<bool> ConfirmSectionDeleteAsync(string name) => Task.FromResult(ConfirmLibraryDelete);
        /// <summary>The reserved-name dialogs shown, with their suggestions. The default answer cancels.</summary>
        public List<EntityNamesResolutionViewModel> NameResolutions { get; } = [];
        /// <summary>Answers a reserved-name dialog; null (the default) cancels it.</summary>
        public Func<EntityNamesResolutionViewModel, Task<IReadOnlyDictionary<Guid, string>?>>? NameResolutionHook { get; set; }
        /// <summary>Confirms every reserved-name dialog with its prefilled suggestions.</summary>
        public void ConfirmNameSuggestions() => NameResolutionHook = m => Task.FromResult(m.Confirm());
        public Task<IReadOnlyDictionary<Guid, string>?> ResolveEntityNamesAsync(EntityNamesResolutionViewModel resolution)
        {
            NameResolutions.Add(resolution);
            return NameResolutionHook?.Invoke(resolution) ?? Task.FromResult<IReadOnlyDictionary<Guid, string>?>(null);
        }
        // ---- library files --------------------------------------------------------------------------------------
        public List<SectionLibraryReviewModel> Reviews { get; } = [];
        public bool ConfirmRepair { get; set; }
        public Task<bool> ConfirmLibraryRepairAsync(SectionLibraryReviewModel review) { Reviews.Add(review); return Task.FromResult(ConfirmRepair); }
        public List<(string Question, string Detail, string Label)> FileActionQuestions { get; } = [];
        public bool ConfirmFileAction { get; set; }
        /// <summary>Runs while a file action question is open, before it is answered.</summary>
        public Func<Task>? FileActionHook { get; set; }
        public async Task<bool> ConfirmLibraryFileActionAsync(string question, string detail, string confirmLabel)
        {
            FileActionQuestions.Add((question, detail, confirmLabel));
            if (FileActionHook is not null) await FileActionHook();
            return ConfirmFileAction;
        }
        public List<LibraryVersionHistoryModel> Histories { get; } = [];
        /// <summary>Answers the version history; may select an item first. Default: close.</summary>
        public Func<LibraryVersionHistoryModel, LibraryHistoryChoice>? HistoryAnswer { get; set; }
        /// <summary>Runs when the history opened, before its versions are checked completely.</summary>
        public Func<LibraryVersionHistoryModel, Task>? HistoryOpened { get; set; }
        public async Task<LibraryHistoryChoice> ShowLibraryHistoryAsync(LibraryVersionHistoryModel history)
        {
            Histories.Add(history);
            if (HistoryOpened is not null) await HistoryOpened(history);
            await history.Checking;
            return HistoryAnswer?.Invoke(history) ?? LibraryHistoryChoice.Close;
        }
        public string? LibraryCopyPath { get; set; }
        public List<(string Title, string Directory)> LibraryCopyPicks { get; } = [];
        public Task<string?> PickLibraryCopyAsync(string title, string directory)
        { LibraryCopyPicks.Add((title, directory)); return Task.FromResult(LibraryCopyPath); }
        /// <summary>Answers the import preview after deciding; null (the default) cancels.</summary>
        public Func<LibraryImportModel, Task<bool>>? ImportAnswer { get; set; }
        public List<LibraryImportModel> Imports { get; } = [];
        public Task<bool> ConfirmLibraryImportAsync(LibraryImportModel import) { Imports.Add(import); return ImportAnswer?.Invoke(import) ?? Task.FromResult(false); }
        public Func<LibraryExportModel, bool>? ExportAnswer { get; set; }
        public Task<bool> ChooseLibraryExportAsync(LibraryExportModel export) => Task.FromResult(ExportAnswer?.Invoke(export) ?? false);
        public string? ExportPath { get; set; }
        public Task<string?> PickLibraryExportPathAsync(string title, string suggestedName) => Task.FromResult(ExportPath);
        public IReadOnlyList<Avalonia.Platform.Storage.IStorageFile> Drawings { get; set; } = [];
        public Task<IReadOnlyList<Avalonia.Platform.Storage.IStorageFile>> PickDrawingsAsync() => Task.FromResult(Drawings);
        public string? LibraryFolderAnswer { get; set; }
        /// <summary>Answers of the folder picker one after the other, before <see cref="LibraryFolderAnswer"/>.</summary>
        public Queue<string?> LibraryFolderAnswers { get; } = new();
        public List<string> LibraryFolderStarts { get; } = [];
        public Task<string?> PickLibraryFolderAsync(string title, string current)
        { LibraryFolderStarts.Add(current); return Task.FromResult(LibraryFolderAnswers.Count > 0 ? LibraryFolderAnswers.Dequeue() : LibraryFolderAnswer); }
        public List<string> OpenedFolders { get; } = [];
        public bool FolderOpens { get; set; } = true;
        public Task<bool> OpenFolderAsync(string directory) { OpenedFolders.Add(directory); return Task.FromResult(FolderOpens); }
        public List<string> Information { get; } = [];
        public Task ShowInformationAsync(string message) { Information.Add(message); return Task.CompletedTask; }
    }

    public sealed class App
    {
        public Files Files { get; } = new();
        public TestRecoveryStorage Storage { get; } = new();
        public Dialogs Dialogs { get; } = new();
        public Delay Delay { get; } = new();
        public WorkspaceRecoveryContext Recovery { get; }
        public ProjectPathRegistry Registry { get; } = new();
        /// <summary>The project slot of the workspace; it exists as soon as the workspace has a project recovery.</summary>
        public RecoverySlot Slot => RecoverySlot.Project(Recovery.ProjectRecoveryId!.Value);
        public bool HasRecovery => Storage.Slots(RecoverySlotKind.Project).Count > 0;
        public byte[] RecoveryBytes => Storage.Data[Storage.OnlySlot(RecoverySlotKind.Project)].ToArray();
        /// <summary>The decoded content of the stored project slot, or null while there is none.</summary>
        public RecoverySnapshot? ProjectSnapshot() =>
            HasRecovery ? ProjectRecovery.Decode(Storage.Data[Storage.OnlySlot(RecoverySlotKind.Project)]) : null;
        public MainWindowViewModel Main { get; }
        public int Analyses { get; private set; }
        public App(bool create = true)
        {
            Recovery = new(Storage, Delay.Wait, () => Now);
            Main = new(WindowId.Create(), Registry, Identities, analyze: b => { Analyses++; return BeamAnalysis.Analyze(b, allowInstalledGeometry: true); },
                files: Files, dialogs: Dialogs, recovery: Recovery);
            if (create) { Main.NewCommand.Execute(null); CompleteSetup(Main); Main.Setup.ApplyCommand.Execute(null); }
        }
        /// <summary>
        /// Restores a snapshot like the restore transaction does: a preferred restore first publishes RecoveryPending for the
        /// original path, a detached one never touches the registry.
        /// </summary>
        public RecoverySlot Restore(RecoverySnapshot snapshot, bool detached = false, RecoverySlot? slot = null)
        {
            var target = slot ?? RecoverySlot.Project(RecoveryId.New());
            Guid? candidate = null;
            if (!detached && snapshot.OriginalFilePath is { } path)
            {
                candidate = Guid.NewGuid();
                Assert.True(Registry.UpdateRecovery(Identities.Resolve(path), null, candidate));
            }
            Main.RestoreProject(snapshot, target, candidate);
            return target;
        }

        public void ChangeLength(double meters = 1.5)
        {
            var input = Main.Editor!.DimensionLength;
            input.Begin();
            input.Text = SpanDraft.Desktop.Presentation.InputQuantityFormatter.FormatExact(meters, SpanDraft.Desktop.Presentation.UnitCatalog.Millimeter);
            if (!input.Confirm()) throw new InvalidOperationException(input.ErrorText);
        }
    }
}
