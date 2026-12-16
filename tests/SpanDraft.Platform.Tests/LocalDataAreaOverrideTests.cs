using System.Diagnostics;
using SpanDraft.Desktop.Activation;
using SpanDraft.Desktop.Persistence;
using Xunit;

namespace SpanDraft.Platform.Tests;

/// <summary>Physical isolation of the development data directory override, on synthetic directories with real links.</summary>
public sealed class LocalDataAreaOverrideTests : IDisposable
{
    private readonly string _root;
    private readonly List<string> _links = [];
    private string Local => Path.Combine(_root, "local");
    private string Regular => Path.Combine(Local, "SpanDraft");
    private string Isolated => Path.Combine(_root, "isolated");

    public LocalDataAreaOverrideTests()
    {
        string created = Path.Combine(Path.GetTempPath(), "spandraft-override-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(created);
        _root = PhysicalPath.Of(created); // The temporary folder itself may be behind a link or a short name.
        Directory.CreateDirectory(Path.Combine(Regular, "Recovery"));
        Directory.CreateDirectory(Isolated);
    }

    public void Dispose()
    {
        foreach (string link in _links) // Links first, so that nothing is deleted through them.
            if (Directory.Exists(link)) Directory.Delete(link); else File.Delete(link);
        Directory.Delete(_root, recursive: true);
    }

    private sealed record Environment(string LocalApplicationData, string Requested) : IDataAreaEnvironment
    {
        public bool IsWindows => OperatingSystem.IsWindows();
        public string? DataDirectoryOverride => Requested;
        public bool DataDirectoryOverrideAllowed => true;
        public (int Result, string? FamilyName) GetCurrentPackageFamilyName() => (NativeDataAreaEnvironment.NoPackage, null);
        public (int Result, string? Path) GetLocalApplicationDataRedirectionTarget() => throw new InvalidOperationException();
    }

    private string Resolve(string requested, string? local = null) => LocalDataArea.Resolve(new Environment(local ?? Local, requested));
    private void Refused(string requested, string? local = null) =>
        Assert.Throws<DataAreaUnavailableException>(() => Resolve(requested, local));

    /// <summary>A directory link: a junction on Windows, which needs no privilege, a symbolic link elsewhere.</summary>
    private string Link(string link, string target)
    {
        if (OperatingSystem.IsWindows())
        {
            using var process = Process.Start(new ProcessStartInfo("cmd.exe", ["/c", "mklink", "/J", link, target])
                { RedirectStandardOutput = true, CreateNoWindow = true })!;
            process.WaitForExit();
            Assert.Equal(0, process.ExitCode);
        }
        else Directory.CreateSymbolicLink(link, target);
        _links.Add(link);
        return link;
    }

    private string At(string name) => Path.Combine(_root, name);

    [Fact]
    public void APreparedDirectoryResolvesToItsPhysicalPathThroughLinkedParents()
    {
        Assert.Equal(Isolated, Resolve(Isolated));
        string alias = Link(At("alias"), _root);
        Assert.Equal(Isolated, Resolve(Path.Combine(alias, "isolated")));
        Assert.Equal(Isolated, Resolve(Link(At("direct"), Isolated)));
    }

    [Fact]
    public void DirectOverlapsAreRefusedInBothDirections()
    {
        Refused(Regular);
        Refused(Path.Combine(Regular, "Recovery"));
        Refused(Local);
        Refused(_root);
        if (OperatingSystem.IsWindows() || OperatingSystem.IsMacOS()) Refused(Path.Combine(Local, "spandraft"));
    }

    [Theory]
    [InlineData("")]           // the regular area
    [InlineData("Recovery")]   // one of its subdirectories
    [InlineData("..")]         // its parent
    [InlineData("../..")]      // a further ancestor
    public void ALinkIntoTheRegularAreaOrAboveItIsRefused(string target)
    {
        string link = Link(At("link"), Path.GetFullPath(Path.Combine(Regular, target)));
        Refused(link);
    }

    [Fact]
    public void ADirectoryBelowALinkedParentOfTheRegularAreaIsRefused()
    {
        string alias = Link(At("alias"), Local);
        Refused(Path.Combine(alias, "SpanDraft"));
        Refused(Path.Combine(alias, "SpanDraft", "Recovery"));
    }

    [Fact]
    public void ARegularAreaNamedThroughALinkIsStillRecognized()
    {
        string local = Link(At("local-alias"), Local);
        Refused(Regular, local);
        Assert.Equal(Isolated, Resolve(Isolated, local));
    }

    [Fact]
    public void ARegularAreaThatLivesElsewhereIsProtectedWhereItPhysicallyIs()
    {
        string local = At("other-local"), elsewhere = At("elsewhere");
        Directory.CreateDirectory(local);
        Directory.CreateDirectory(elsewhere);
        Link(Path.Combine(local, "SpanDraft"), elsewhere);
        Refused(elsewhere, local);
        Refused(local, local);

        string external = At("external-recovery");
        Directory.CreateDirectory(external);
        Link(Path.Combine(Regular, "Linked"), external);
        Refused(external);
    }

    [Fact]
    public void AMissingRegularAreaIsStillProtectedThroughItsExistingAncestors()
    {
        Directory.Delete(Regular, recursive: true);
        string alias = Link(At("alias"), _root);
        Refused(Local);
        Refused(Path.Combine(alias, "local"));
        Assert.Equal(Isolated, Resolve(Isolated, Path.Combine(alias, "local")));
    }

    [Fact]
    public void APreparedDirectoryMustNotContainLinks()
    {
        string nested = Path.Combine(Isolated, "nested");
        Directory.CreateDirectory(nested);
        Link(Path.Combine(nested, "out"), Regular);
        Refused(Isolated);
    }

    [Fact]
    public void ALinkedProductionFileInsideThePreparedDirectoryIsRefused()
    {
        if (OperatingSystem.IsWindows()) return; // File symbolic links need privileges; directory junctions are covered above.
        string settings = Path.Combine(Regular, "settings.json");
        File.WriteAllText(settings, "{}");
        string link = Path.Combine(Isolated, "settings.json");
        File.CreateSymbolicLink(link, settings);
        _links.Add(link);
        Refused(Isolated);
    }

    [Fact]
    public void AnUnresolvableLinkStopsTheStart()
    {
        string gone = At("gone");
        Directory.CreateDirectory(gone);
        string dangling = Link(At("dangling"), gone);
        Directory.Delete(gone);
        Refused(dangling);
        Refused(Isolated, dangling);
    }

    /// <summary>Both spellings of one isolated directory elect one instance; the regular area keeps its own.</summary>
    [Fact]
    public void InstanceManagementUsesThePhysicalDirectory()
    {
        string alias = Link(At("alias"), _root);
        using var primary = PrimaryInstance.TryAcquire(new DataScope(Resolve(Path.Combine(alias, "isolated"))));
        Assert.NotNull(primary);
        Assert.Null(PrimaryInstance.TryAcquire(new DataScope(Resolve(Isolated))));
        using var regular = PrimaryInstance.TryAcquire(new DataScope(Regular));
        Assert.NotNull(regular);
        Assert.NotEqual(regular.Metadata.Endpoint, primary.Metadata.Endpoint);
    }
}
