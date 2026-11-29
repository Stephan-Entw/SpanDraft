using SpanDraft.Desktop.Activation;
using Xunit;

namespace SpanDraft.Desktop.Tests;

public sealed class DesktopApplicationHostTests
{
    private static LaunchRequest Open(string name) => LaunchRequest.OpenProject(Path.Combine(Path.GetTempPath(), name));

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
