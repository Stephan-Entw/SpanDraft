using Avalonia.Controls.ApplicationLifetimes;
using SpanDraft.Desktop.Activation;
using SpanDraft.Desktop.Examples;
using Xunit;
using static SpanDraft.Tests.ProjectTestSupport;

namespace SpanDraft.Tests;

public sealed class ActivationPolicyTests
{
    [Fact]
    public void ArgumentsBecomeOneOfTheThreeRequestTypes()
    {
        string path = TestPath("a.spandraft");
        Assert.Equal(LaunchRequest.Activate, LaunchRequest.FromArguments(null));
        Assert.Equal(LaunchRequest.Activate, LaunchRequest.FromArguments([]));
        Assert.Equal(LaunchRequest.Activate, LaunchRequest.FromArguments(["notes.txt"]));
        Assert.Equal(LaunchRequest.OpenProject(path), LaunchRequest.FromArguments([path]));
        Assert.Equal(LaunchRequest.OpenUri("spandraft://open/x"), LaunchRequest.FromArguments(["spandraft://open/x"]));
        Assert.True(LaunchRequest.FromArguments(["rel.spandraft"]).IsValid);
    }

    [Fact]
    public void RequestValidationRejectsMalformedAndOversizedPayloads()
    {
        Assert.True(LaunchRequest.Activate.IsValid);
        Assert.False(new LaunchRequest(LaunchRequestType.Activate, "x").IsValid);
        Assert.False(LaunchRequest.OpenProject("relative.spandraft").IsValid);
        Assert.False(LaunchRequest.OpenProject(TestPath(new string('a', 5000))).IsValid);
        Assert.False(LaunchRequest.OpenUri("https://example.com").IsValid);
        Assert.False(new LaunchRequest((LaunchRequestType)99).IsValid);
    }

    [Fact]
    public void ProtocolRoundTripsAndChecksVersionAndScope()
    {
        var request = LaunchRequest.OpenProject(TestPath("p.spandraft"));
        string line = BrokerProtocol.EncodeRequest("scope1", request);
        Assert.Equal(request, BrokerProtocol.DecodeRequest(line, "scope1"));
        Assert.Null(BrokerProtocol.DecodeRequest(line, "other"));
        Assert.Null(BrokerProtocol.DecodeRequest(line.Replace("\"V\":1", "\"V\":2"), "scope1"));
        Assert.Null(BrokerProtocol.DecodeRequest("not json", "scope1"));
        Assert.Null(BrokerProtocol.DecodeRequest(BrokerProtocol.EncodeRequest("scope1", new((LaunchRequestType)7)), "scope1"));
        foreach (var status in Enum.GetValues<BrokerStatus>())
        {
            Assert.Equal(status, BrokerProtocol.DecodeResponse(BrokerProtocol.EncodeResponse(status, "scope1"), "scope1"));
            Assert.Null(BrokerProtocol.DecodeResponse(BrokerProtocol.EncodeResponse(status, "scope1"), "other"));
        }
    }

    [Fact]
    public async Task DispatcherKeepsRequestsQueuedUntilTheConsumerCanTakeThem()
    {
        var dispatcher = new ActivationDispatcher();
        var a = LaunchRequest.OpenProject(TestPath("a.spandraft"));
        var b = LaunchRequest.OpenProject(TestPath("b.spandraft"));
        dispatcher.Enqueue(a); dispatcher.Enqueue(b);
        await dispatcher.PumpAsync();
        Assert.Equal(2, dispatcher.Count);

        bool available = false;
        var seen = new List<LaunchRequest>();
        dispatcher.SetConsumer(r => { if (!available) return Task.FromResult(false); seen.Add(r); return Task.FromResult(true); });
        await dispatcher.PumpAsync();
        Assert.Equal(2, dispatcher.Count);
        available = true;
        await dispatcher.PumpAsync();
        Assert.Equal([a, b], seen);
        Assert.Equal(0, dispatcher.Count);
    }

    [Fact]
    public async Task DispatcherRejectsInvalidRequestsAndDropsAFailedRequestOnlyOnce()
    {
        var dispatcher = new ActivationDispatcher();
        Assert.Throws<ArgumentException>(() => dispatcher.Enqueue(LaunchRequest.OpenProject("rel")));
        dispatcher.Enqueue(LaunchRequest.Activate); dispatcher.Enqueue(LaunchRequest.Activate);
        int calls = 0;
        dispatcher.SetConsumer(_ => ++calls == 1 ? throw new InvalidOperationException() : Task.FromResult(true));
        await Assert.ThrowsAsync<InvalidOperationException>(dispatcher.PumpAsync);
        Assert.Equal(1, dispatcher.Count);
        await dispatcher.PumpAsync();
        Assert.Equal(0, dispatcher.Count);
    }

    [Fact]
    public async Task PumpTriggeredDuringProcessingIsNotLost()
    {
        var dispatcher = new ActivationDispatcher();
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var seen = new List<LaunchRequest>();
        dispatcher.SetConsumer(async r => { seen.Add(r); await gate.Task; return true; });
        dispatcher.Enqueue(LaunchRequest.Activate);
        var pump = dispatcher.PumpAsync();
        var repump = Task.CompletedTask;
        try
        {
            dispatcher.Enqueue(LaunchRequest.Activate);
            repump = dispatcher.PumpAsync();
            await WaitFor(repump);
        }
        finally
        {
            gate.TrySetResult();
            await Task.WhenAll(pump, repump).WaitAsync(TimeSpan.FromSeconds(5), CancellationToken.None);
        }
        Assert.Equal(2, seen.Count);
        Assert.Equal(0, dispatcher.Count);
    }

    [Fact]
    public void MacActivationMapsToTheSharedRequestModel()
    {
        Assert.Equal([LaunchRequest.Activate], MacActivationSource.ToRequests(new ActivatedEventArgs(ActivationKind.Reopen)));
        Assert.Empty(MacActivationSource.ToRequests(new ActivatedEventArgs(ActivationKind.Background)));
        Assert.Equal([LaunchRequest.OpenUri("spandraft://open/x")],
            MacActivationSource.ToRequests(new ProtocolActivatedEventArgs(new Uri("spandraft://open/x"))));
        Assert.Empty(MacActivationSource.ToRequests(new ProtocolActivatedEventArgs(new Uri("https://example.com"))));
    }

    // Every source hands the spandraft:// string on unchanged, so only ExampleCatalog decides on the original text;
    // what the OS or a browser delivers is covered by the native packaging checks, not here.
    [Theory]
    [InlineData("spandraft://beispiel/kragarm", ExampleRouteStatus.Example)]
    [InlineData("SpanDraft://Beispiel/kragarm", ExampleRouteStatus.Example)]
    [InlineData("spandraft://beispiel/Kragarm", ExampleRouteStatus.UnknownExample)]
    [InlineData("spandraft://beispiel/unbekannt", ExampleRouteStatus.UnknownExample)]
    [InlineData("spandraft://beispiel/%65infeldtraeger", ExampleRouteStatus.InvalidLink)]
    [InlineData("spandraft://beispiel/./einfeldtraeger", ExampleRouteStatus.InvalidLink)]
    [InlineData("spandraft://beispiel/other/../einfeldtraeger", ExampleRouteStatus.InvalidLink)]
    [InlineData("spandraft://beispiel/%2e%2e/einfeldtraeger", ExampleRouteStatus.InvalidLink)]
    [InlineData("spandraft://beispiel/einfeldtraeger/", ExampleRouteStatus.InvalidLink)]
    [InlineData("spandraft://beispiel/einfeldtraeger?x=1", ExampleRouteStatus.InvalidLink)]
    [InlineData("spandraft://beispiel/einfeldtraeger#top", ExampleRouteStatus.InvalidLink)]
    [InlineData("spandraft://beispiel/C:/temp/x.spandraft", ExampleRouteStatus.InvalidLink)]
    internal void EverySourceHandsTheUriOnVerbatim(string uri, ExampleRouteStatus expected)
    {
        var request = LaunchRequest.OpenUri(uri);
        Assert.Equal(request, LaunchRequest.FromArguments([uri]));
        Assert.Equal(request, BrokerProtocol.DecodeRequest(BrokerProtocol.EncodeRequest("scope1", request), "scope1"));
        Assert.Equal([request], MacActivationSource.ToRequests(new ProtocolActivatedEventArgs(new Uri(uri))));
        Assert.Equal(expected, ExampleCatalog.Parse(request.Value).Status);
    }

    [Fact]
    public void UriArgumentsThatAreNotOneParsableUriOnlyActivate()
    {
        Assert.Equal(LaunchRequest.Activate, LaunchRequest.FromArguments(["spandraft://beispiel/kragarm", "spandraft://beispiel/kragarm"]));
        Assert.Equal(LaunchRequest.Activate, LaunchRequest.FromArguments(["spandraft://beispiel/kragarm", "--x"]));
        Assert.Equal(LaunchRequest.Activate, LaunchRequest.FromArguments(["spandraft://beispiel:x/a"]));
    }
}
