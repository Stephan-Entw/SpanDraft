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
        public ConcurrentQueue<string> Writes { get; } = new();
        public Func<string, byte[], CancellationToken, Task>? BeforeWrite { get; set; }
        public Func<string, Task>? BeforeRead { get; set; }
        public string? FailWritePath { get; set; }
        public bool FailDelete { get; set; }
        public string? FailDeletePath { get; set; }
        public bool HonorWriteCancellation { get; set; } = true;
        public async Task<byte[]?> ReadAsync(string path)
        {
            if (BeforeRead is not null) await BeforeRead(path);
            return Data.TryGetValue(path, out var bytes) ? bytes.ToArray() : null;
        }
        public async Task WriteAtomicAsync(string path, byte[] bytes, CancellationToken cancellationToken = default)
        {
            if (BeforeWrite is not null) await BeforeWrite(path, bytes, cancellationToken);
            if (HonorWriteCancellation) cancellationToken.ThrowIfCancellationRequested();
            if (path == FailWritePath) throw new IOException("Injected write failure.");
            Data[path] = bytes.ToArray();
            Writes.Enqueue(path);
        }
        public Task DeleteAsync(string path)
        {
            if (FailDelete || path == FailDeletePath) throw new IOException("Injected delete failure.");
            Data.TryRemove(path, out _);
            return Task.CompletedTask;
        }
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
