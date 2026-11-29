using SpanDraft.Desktop.Persistence;
using Xunit;
using static SpanDraft.Tests.ProjectTestSupport;

namespace SpanDraft.Tests;

public sealed class ProjectIdentityTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void NameEqualityFollowsTheResolvedDirectoryMode(bool caseSensitive)
    {
        var resolver = new TestIdentityResolver(path => new(path, caseSensitive));
        var lower = resolver.Resolve(TestPath("beam.spandraft"));
        var upper = resolver.Resolve(TestPath("Beam.spandraft"));
        Assert.Equal(!caseSensitive, lower.Equals(upper));
        Assert.Equal(!caseSensitive, new HashSet<ProjectIdentity> { lower }.Contains(upper));
    }
}
