using SpanDraft.Desktop;
using SpanDraft.Desktop.Persistence;
using SpanDraft.Desktop.Presentation;
using SpanDraft.Desktop.Activation;
using SpanDraft.Desktop.Services;
using Xunit;
using static SpanDraft.Tests.ProjectTestSupport;

namespace SpanDraft.Tests;

public sealed class DesktopApplicationHostTests
{
    [Fact]
    public void LifecycleStartsStartingAndFollowsTransitions()
    {
        var host = CreateHost();
        Assert.Equal(DesktopApplicationState.Starting, host.State);
        host.MarkReady();
        Assert.Equal(DesktopApplicationState.Ready, host.State);
        host.BeginQuit();
        Assert.Equal(DesktopApplicationState.QuitInProgress, host.State);
        host.MarkReady();
        Assert.Equal(DesktopApplicationState.QuitInProgress, host.State);
        host.CancelQuit();
        Assert.Equal(DesktopApplicationState.Ready, host.State);
        host.BeginShutdown();
        host.BeginQuit();
        Assert.Equal(DesktopApplicationState.ShuttingDown, host.State);
    }

    [Fact]
    public void CancelQuitRestoresStartingAndKeepsMarkReadyDuringQuit()
    {
        var host = CreateHost();
        host.BeginQuit();
        host.CancelQuit();
        Assert.Equal(DesktopApplicationState.Starting, host.State);

        host.BeginQuit();
        host.MarkReady();
        Assert.Equal(DesktopApplicationState.QuitInProgress, host.State);
        host.CancelQuit();
        Assert.Equal(DesktopApplicationState.Ready, host.State);
    }

    [Fact]
    public void HostOwnsExactlyOneInstanceOfEachSharedServiceBuiltFromTheInjectedStores()
    {
        var files = new Files();
        var settings = new LocalSettingsStore(files, "settings");
        var stores = DesktopStateStores.InDirectory(files, TestPath("state"));
        var host = new DesktopApplicationHost(new DesktopStartupContext(files, settings, UserSettings.Default) { StateStores = stores });
        Assert.Same(files, host.Files);
        Assert.Same(stores, host.StateStores);
        Assert.Same(host.Services.Settings, host.Settings);
        Assert.Same(host.Services.SettingsCoordinator, host.SettingsCoordinator);
        Assert.Same(host.Settings, host.SettingsCoordinator.Settings);
        Assert.Same(host.Services.Materials, host.Materials);
        Assert.Same(host.Services.Sections, host.Sections);
        Assert.Same(host.Services.Recents, host.Recents);
        // Another host is another process in the model: it owns its own instances.
        Assert.NotSame(host.Settings, CreateHost().Settings);
    }

    [Fact]
    public async Task ServicesAreInitializedOnceAndInitializationNeverTouchesTheProcessCulture()
    {
        var files = new Files(); int reads = 0;
        files.BeforeRead = _ => { reads++; return Task.CompletedTask; };
        var host = new DesktopApplicationHost(new DesktopStartupContext(files, new LocalSettingsStore(files, "settings"), UserSettings.Default)
        { StateStores = DesktopStateStores.InDirectory(files, TestPath("state")) });
        Assert.False(host.Materials.State.IsAvailable);
        await Task.WhenAll(host.InitializeServicesAsync(), host.InitializeServicesAsync());
        int afterFirst = reads;
        await host.InitializeServicesAsync();
        Assert.Equal(afterFirst, reads);
        Assert.Equal(3, reads);   // material library, section library, recents: once each
        Assert.True(host.Materials.State.IsAvailable); Assert.True(host.Sections.State.IsAvailable);
        Assert.Null(host.Settings.ProcessCulture);
    }

    [Fact]
    public void ANewHostBuiltFromTheSameStoresReadsNothingUntilItIsInitialized()
    {
        var files = new Files(); int reads = 0;
        files.BeforeRead = _ => { reads++; return Task.CompletedTask; };
        _ = new DesktopApplicationHost(new DesktopStartupContext(files, new LocalSettingsStore(files, "settings"), UserSettings.Default)
        { StateStores = DesktopStateStores.InDirectory(files, TestPath("state")) });
        Assert.Equal(0, reads);
    }

    [Fact]
    public async Task ADisposedWindowModelNoLongerReceivesSettingsOrLibraryEvents()
    {
        var services = TestServices.Create();
        var main = new SpanDraft.Desktop.ViewModels.MainWindowViewModel(services: services);
        var changed = new List<string?>();
        main.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        services.Settings.ApplyRuntimePresentation(UserSettings.Default.WithUnit(QuantityKind.BeamLength, UnitCatalog.Inch).Profile, 4, EngineeringNotation.Off);
        Assert.NotEmpty(changed);
        main.Dispose();
        changed.Clear();
        services.Settings.ApplyRuntimePresentation(UserSettings.Default.Profile, 4, EngineeringNotation.Off);
        Assert.Empty(changed);
        Assert.Equal(SettingsApplyOutcome.Applied, (await services.SettingsCoordinator.ApplyAsync(
            SettingsPatch.From(services.Settings.CurrentSettings) with { SignificantDigits = 5 })).Outcome);
        Assert.Empty(changed);
    }

    private static DesktopApplicationHost CreateHost()
    {
        var files = new Files();
        return new(new DesktopStartupContext(files, new LocalSettingsStore(files, "settings"), UserSettings.Default)
        {
            StateStores = DesktopStateStores.InDirectory(files, TestPath("state"))
        });
    }

    private static LaunchRequest Open(string name) => LaunchRequest.OpenProject(Path.Combine(Path.GetTempPath(), name));

    [Fact]
    public void ShutdownCommitFailsWithoutSideEffectsWhileAnUnconfirmedOpenRequestWaits()
    {
        var host = CreateHost();
        var confirmed = Open("a.spandraft");
        host.SubmitPlatformActivation(confirmed);
        host.SubmitPlatformActivation(LaunchRequest.OpenUri("spandraft://open/late"));
        Assert.False(host.TryCommitShutdown(new HashSet<LaunchRequest>(ReferenceEqualityComparer.Instance) { confirmed }));
        Assert.Equal(DesktopApplicationState.Starting, host.State);
        Assert.Equal(2, host.Activation.Count);
        Assert.True(host.SubmitPlatformActivation(Open("b.spandraft")));
    }

    [Fact]
    public void InitialRequestJoinsTheQueueFirstOnlyWhenReadyIsReallyEntered()
    {
        var host = CreateHost();
        var initial = Open("initial.spandraft");
        host.SetInitialRequest(initial);
        var platform = Open("platform.spandraft");
        host.SubmitPlatformActivation(platform);
        Assert.Equal(1, host.Activation.Count);

        // MarkReady during a pending quit only remembers Ready; the initial request stays held.
        host.BeginQuit();
        host.MarkReady();
        Assert.Equal(1, host.Activation.Count);
        host.CancelQuit();
        Assert.Equal(DesktopApplicationState.Ready, host.State);
        Assert.Equal([initial, platform], host.Activation.PendingOpenRequests());

        // A startup that ends before Ready drops its own request.
        var cancelled = CreateHost();
        cancelled.SetInitialRequest(initial);
        Assert.True(cancelled.TryCommitShutdown(new HashSet<LaunchRequest>()));
        cancelled.MarkReady();
        Assert.Equal(0, cancelled.Activation.Count);
    }

    [Fact]
    public void EnqueuedIsNeverRaisedWhileTheLifecycleGateIsHeld()
    {
        var host = CreateHost();
        host.SetInitialRequest(Open("initial.spandraft"));
        var gate = typeof(DesktopApplicationHost).GetField("_gate", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(host)!;
        var heldDuringNotification = new List<bool>();
        host.Activation.Enqueued += () =>
        {
            // Another thread can take the gate only if the notifying thread does not hold it.
            heldDuringNotification.Add(!Task.Run(() =>
            {
                bool taken = Monitor.TryEnter(gate, TimeSpan.FromSeconds(1));
                if (taken) Monitor.Exit(gate);
                return taken;
            }).GetAwaiter().GetResult());
        };
        host.SubmitPlatformActivation(Open("platform.spandraft"));
        host.MarkReady();
        host.HandleBrokerRequest(Open("broker.spandraft"));
        host.BeginQuit();
        host.CancelQuit();
        Assert.Equal([false, false, false], heldDuringNotification);
    }

    [Fact]
    public void HostOnlyAcceptsExternalRequestsWhenReady()
    {
        var host = new DesktopApplicationHost();
        int retryServed = 0;
        host.RetryServed += () => retryServed++;
        var request = LaunchRequest.Activate;
        Assert.Equal(BrokerStatus.Retry, host.HandleBrokerRequest(request));
        Assert.Equal(0, host.Activation.Count);
        Assert.Equal(1, retryServed);

        host.MarkReady();
        Assert.Equal(BrokerStatus.Accepted, host.HandleBrokerRequest(request));
        Assert.Equal(1, host.Activation.Count);

        host.BeginQuit();
        Assert.Equal(BrokerStatus.Retry, host.HandleBrokerRequest(request));
        Assert.Equal(1, host.Activation.Count);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    public async Task AcceptedRequestsNeverSlipPastBeginQuit(int acceptedBeforeRace)
    {
        const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        var lifecycleLock = typeof(DesktopApplicationHost).GetField("_gate", flags)!;
        var queueLock = typeof(ActivationDispatcher).GetField("_gate", flags)!;
        var host = new DesktopApplicationHost();
        host.MarkReady();
        for (int i = 0; i < acceptedBeforeRace; i++)
            Assert.Equal(BrokerStatus.Accepted, host.HandleBrokerRequest(LaunchRequest.Activate));

        using var started = new ManualResetEventSlim();
        using var enqueued = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var cancellation = TestContext.Current.CancellationToken;
        host.Activation.Enqueued += () =>
        {
            enqueued.Set();
            if (!release.Wait(TimeSpan.FromSeconds(5), cancellation))
                throw new TimeoutException("BeginQuit did not release the in-flight broker request.");
        };
        var lifecycleGate = lifecycleLock.GetValue(host)!;
        var queueGate = queueLock.GetValue(host.Activation)!;
        Task<(BrokerStatus, BrokerStatus)>? producer = null;
        int queuedAtQuit;
        try
        {
            // Block the queue write and check that it is still inside the lifecycle transaction.
            lock (queueGate)
            {
                producer = Task.Factory.StartNew(() =>
                {
                    started.Set();
                    var inFlight = host.HandleBrokerRequest(LaunchRequest.Activate);
                    var afterQuit = host.HandleBrokerRequest(LaunchRequest.Activate);
                    return (inFlight, afterQuit);
                }, cancellation, TaskCreationOptions.LongRunning, TaskScheduler.Default);
                Assert.True(started.Wait(TimeSpan.FromSeconds(5), cancellation), "The broker producer must start.");
                Assert.True(SpinWait.SpinUntil(() =>
                {
                    cancellation.ThrowIfCancellationRequested();
                    if (!Monitor.TryEnter(lifecycleGate)) return true;
                    Monitor.Exit(lifecycleGate);
                    return false;
                }, TimeSpan.FromSeconds(5)), "The broker must hold the lifecycle gate while waiting to enqueue.");
            }
            Assert.True(enqueued.Wait(TimeSpan.FromSeconds(5), cancellation), "The broker must reach the enqueued checkpoint.");
            Assert.False(producer.IsCompleted);
            host.BeginQuit();
            queuedAtQuit = host.Activation.Count;
        }
        finally
        {
            release.Set();
            if (producer is not null) await producer.WaitAsync(TimeSpan.FromSeconds(5), CancellationToken.None);
        }
        var (inFlight, afterQuit) = await producer;
        Assert.Equal(BrokerStatus.Accepted, inFlight);
        Assert.Equal(BrokerStatus.Retry, afterQuit);
        Assert.Equal(acceptedBeforeRace + 1, host.Activation.Count);
        Assert.Equal(queuedAtQuit, host.Activation.Count);
        Assert.Equal(BrokerStatus.Retry, host.HandleBrokerRequest(LaunchRequest.Activate));
    }

    [Fact]
    public async Task RequestAcceptedBeforeQuitIsProcessedAfterCancelQuitAndNothingIsAcceptedDuringShutdown()
    {
        var host = new DesktopApplicationHost();
        host.MarkReady();
        var request = Open("q.spandraft");
        Assert.Equal(BrokerStatus.Accepted, host.HandleBrokerRequest(request));
        host.BeginQuit();
        Assert.Equal(BrokerStatus.Retry, host.HandleBrokerRequest(LaunchRequest.Activate));
        host.CancelQuit();
        var seen = new List<LaunchRequest>();
        host.Activation.SetConsumer(r => { seen.Add(r); return Task.FromResult(true); });
        await host.Activation.PumpAsync();
        Assert.Equal([request], seen);
        host.BeginShutdown();
        Assert.Equal(BrokerStatus.Retry, host.HandleBrokerRequest(LaunchRequest.Activate));
        Assert.Equal(0, host.Activation.Count);
    }

    [Fact]
    public void CommittedShutdownDropsConfirmedRequestsAndAcceptsNothingAfterwards()
    {
        var host = new DesktopApplicationHost();
        var confirmed = Open("confirmed.spandraft");
        Assert.True(host.SubmitPlatformActivation(confirmed));
        Assert.True(host.SubmitPlatformActivation(LaunchRequest.Activate));
        bool consumed = false;
        host.Activation.SetConsumer(_ => { consumed = true; return Task.FromResult(true); });

        Assert.True(host.TryCommitShutdown(new HashSet<LaunchRequest>(ReferenceEqualityComparer.Instance) { confirmed }));
        Assert.Equal(DesktopApplicationState.ShuttingDown, host.State);
        Assert.Equal(0, host.Activation.Count);
        Assert.False(host.SubmitPlatformActivation(Open("late.spandraft")));
        Assert.Equal(BrokerStatus.Retry, host.HandleBrokerRequest(Open("late.spandraft")));
        Assert.Equal(0, host.Activation.Count);
        Assert.True(host.Activation.PumpAsync().IsCompletedSuccessfully);
        Assert.False(consumed);
    }
}
