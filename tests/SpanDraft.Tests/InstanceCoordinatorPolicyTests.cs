using SpanDraft.Desktop.Activation;
using Xunit;

namespace SpanDraft.Tests;

/// <summary>
/// The Secondary-side policy of <see cref="InstanceCoordinator"/> with controlled broker replies and virtual time. The
/// real election lock and metadata in an isolated directory only bring the coordinator into its Secondary branch; the
/// election itself is verified in SpanDraft.Platform.Tests.
/// </summary>
public sealed class InstanceCoordinatorPolicyTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "spandraft-activation-" + Guid.NewGuid().ToString("N"));
    private static readonly InstanceCoordinatorOptions Fast = new()
    {
        InitialBackoff = TimeSpan.FromMilliseconds(5), MaxBackoff = TimeSpan.FromMilliseconds(20),
        ConnectTimeout = TimeSpan.FromSeconds(2), BootstrapTimeout = TimeSpan.FromMilliseconds(400)
    };

    private DataScope Scope() => new(_root);

    public void Dispose()
    {
        try { Directory.Delete(_root, true); } catch (IOException) { }
    }

    [Fact]
    public void SecondaryMetadataReadNeverCreatesFilesOrReadsOtherData()
    {
        Assert.Null(InstanceMetadata.TryRead(Scope()));
        Assert.False(Directory.Exists(_root));
    }

    [Fact]
    public async Task RetryKeepsTheSecondaryWaitingWithoutTimeoutAndNeverCreatesASecondPrimary()
    {
        var scope = Scope();
        using var primary = PrimaryInstance.TryAcquire(scope)!;
        var request = LaunchRequest.OpenProject(Path.Combine(_root, "retry.spandraft"));
        var beyondBootstrap = Fast.BootstrapTimeout + TimeSpan.FromTicks(1);
        await AssertBrokerResolutionAsync(scope, primary, request, InstanceOutcomeKind.Forwarded,
            (BrokerStatus.Retry, TimeSpan.Zero), (BrokerStatus.Retry, beyondBootstrap),
            (BrokerStatus.Retry, TimeSpan.Zero), (BrokerStatus.Retry, TimeSpan.Zero),
            (BrokerStatus.Accepted, TimeSpan.Zero));

        using var unexpectedAfterForwarding = PrimaryInstance.TryAcquire(scope);
        Assert.Null(unexpectedAfterForwarding);
    }

    [Fact]
    public async Task RetryDuringConfirmationLetsTheNextFailureStartAFreshUnreachablePeriod()
    {
        var scope = Scope();
        using var primary = PrimaryInstance.TryAcquire(scope)!;
        var backoff = TimeSpan.FromMilliseconds(1);
        // After Retry, the next failed attempt uses the entire fresh period before the following failure can expire it.
        await AssertBrokerResolutionAsync(scope, primary, LaunchRequest.Activate, InstanceOutcomeKind.Forwarded,
            new AdvancingBackoffTime(), backoff,
            (null, Fast.BootstrapTimeout + backoff), (BrokerStatus.Retry, TimeSpan.Zero),
            (null, Fast.BootstrapTimeout), (null, TimeSpan.Zero), (BrokerStatus.Accepted, TimeSpan.Zero));
    }

    [Fact]
    public async Task RejectedEndsTheAttemptWithoutBecomingPrimary()
    {
        var scope = Scope();
        using var primary = PrimaryInstance.TryAcquire(scope)!;
        await AssertBrokerResolutionAsync(scope, primary, LaunchRequest.Activate, InstanceOutcomeKind.Rejected,
            (BrokerStatus.Rejected, TimeSpan.Zero));
    }

    [Theory]
    [InlineData(null, InstanceOutcomeKind.CommunicationFailure)]
    [InlineData(BrokerStatus.Accepted, InstanceOutcomeKind.Forwarded)]
    [InlineData(BrokerStatus.Rejected, InstanceOutcomeKind.Rejected)]
    public async Task BootstrapExpiryUsesAStrictBoundaryAndMakesOneConfirmationAttempt(
        BrokerStatus? confirmation, InstanceOutcomeKind expected)
    {
        var scope = Scope();
        using var primary = PrimaryInstance.TryAcquire(scope)!;
        var tick = TimeSpan.FromTicks(1);
        // Measure the boundary from the start of the first failed attempt, including its elapsed tick.
        await AssertBrokerResolutionAsync(scope, primary, LaunchRequest.Activate, expected,
            (null, tick), (null, Fast.BootstrapTimeout - tick), (null, tick), (confirmation, TimeSpan.Zero));
    }

    private static Task AssertBrokerResolutionAsync(DataScope scope, PrimaryInstance primary, LaunchRequest request,
        InstanceOutcomeKind expected, params (BrokerStatus? Status, TimeSpan Elapsed)[] replies) =>
        AssertBrokerResolutionAsync(scope, primary, request, expected, new ActivationTime(), TimeSpan.Zero, replies);

    private static async Task AssertBrokerResolutionAsync(DataScope scope, PrimaryInstance primary, LaunchRequest request,
        InstanceOutcomeKind expected, ActivationTime time, TimeSpan backoff,
        params (BrokerStatus? Status, TimeSpan Elapsed)[] replies)
    {
        var options = Fast with { InitialBackoff = backoff, MaxBackoff = backoff, Time = time };
        int attempts = 0;
        var outcome = await InstanceCoordinator.ResolveAsync(scope, request, options, TestContext.Current.CancellationToken,
            (metadata, received, _, _) =>
            {
                Assert.True(attempts < replies.Length, $"Unexpected broker attempt {attempts + 1}.");
                Assert.Equal(primary.Metadata, metadata);
                Assert.Equal(request, received);
                using var unexpectedPrimary = PrimaryInstance.TryAcquire(scope);
                Assert.Null(unexpectedPrimary);
                var reply = replies[attempts++];
                time.Advance(reply.Elapsed);
                return Task.FromResult(reply.Status);
            });
        using var unexpectedOutcomePrimary = outcome.Primary;
        Assert.Equal(expected, outcome.Kind);
        Assert.Equal(replies.Length, attempts);
        Assert.Null(outcome.Primary);
    }

    private class ActivationTime : TimeProvider
    {
        private long _ticks;
        public override DateTimeOffset GetUtcNow() => DateTimeOffset.UnixEpoch.AddTicks(Interlocked.Read(ref _ticks));
        public void Advance(TimeSpan elapsed) => Interlocked.Add(ref _ticks, elapsed.Ticks);
    }

    private sealed class AdvancingBackoffTime : ActivationTime
    {
        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            // Complete the delay in virtual time and return an unarmed timer for Task.Delay to dispose.
            Advance(dueTime);
            callback(state);
            return new Timer(callback);
        }
    }
}
