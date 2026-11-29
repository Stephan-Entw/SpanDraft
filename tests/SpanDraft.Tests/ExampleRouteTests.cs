using SpanDraft.Desktop.Examples;
using Xunit;

namespace SpanDraft.Tests;

public sealed class ExampleRouteTests
{
    [Theory]
    [InlineData("spandraft://beispiel/einfeldtraeger", "einfeldtraeger")]
    [InlineData("spandraft://beispiel/kragarm", "kragarm")]
    [InlineData("spandraft://beispiel/abgesetzte-welle", "abgesetzte-welle")]
    [InlineData("SpanDraft://Beispiel/kragarm", "kragarm")]
    public void KnownExampleIdsAreTheOnlyValidRoutes(string uri, string id)
    {
        var route = ExampleCatalog.Parse(uri);
        Assert.Equal(ExampleRouteStatus.Example, route.Status);
        Assert.Equal(id, route.Example!.Id);
        Assert.False(string.IsNullOrWhiteSpace(route.Example.Name));
    }

    [Theory]
    [InlineData("spandraft://beispiel/unbekannt")]
    [InlineData("spandraft://beispiel/Kragarm")]
    [InlineData("spandraft://beispiel/einfeldtraeger2")]
    public void APlainUnknownIdIsAnUnknownExample(string uri) =>
        Assert.Equal(ExampleRouteStatus.UnknownExample, ExampleCatalog.Parse(uri).Status);

    [Theory]
    [InlineData("spandraft://beispiel/other/../einfeldtraeger")]
    [InlineData("spandraft://beispiel/./einfeldtraeger")]
    [InlineData("spandraft://beispiel/%65infeldtraeger")]
    [InlineData("spandraft://beispiel/einfeldtraeger/")]
    [InlineData("spandraft://beispiel/%2e%2e/einfeldtraeger")]
    [InlineData("spandraft://beispiel/einfeldtraeger?x=1")]
    [InlineData("spandraft://beispiel/einfeldtraeger#top")]
    [InlineData("spandraft://beispiel:80/einfeldtraeger")]
    [InlineData("spandraft://user@beispiel/einfeldtraeger")]
    [InlineData("spandraft://beispiel/kragarm/einfeldtraeger")]
    [InlineData("spandraft://beispiel/")]
    [InlineData("spandraft://beispiel")]
    [InlineData("spandraft://hilfe/einfeldtraeger")]
    [InlineData("spandraft:beispiel/einfeldtraeger")]
    [InlineData("spandraft://beispiel/C:/temp/x.spandraft")]
    [InlineData("https://beispiel/einfeldtraeger")]
    public void EverythingElseIsAnInvalidLinkAlsoWhenUriNormalizationWouldTurnItIntoARoute(string uri)
    {
        Assert.Equal(ExampleRouteStatus.InvalidLink, ExampleCatalog.Parse(uri).Status);
        Assert.Null(ExampleCatalog.Parse(uri).Example);
    }
}
