using SpanDraft.Desktop.Persistence;
using Xunit;

namespace SpanDraft.Tests;

public sealed class LocalDataAreaTests
{
    private const string Family = "S.Antipin.SpanDraft_cq63bdb8pt9zw";
    private static readonly string Local = Path.Combine(Path.GetTempPath(), "spandraft-local-app-data");

    private static readonly string PackagePrivate = Path.Combine(Local, "Packages", Family, "LocalCache", "Local");

    /// <summary>By default Windows reports the redirection target the native probe showed for a packaged process.</summary>
    private sealed record Environment(bool IsWindows, int Result, string? FamilyName = null, int Redirection = 0, string? Target = "")
        : IDataAreaEnvironment
    {
        public string LocalApplicationData => Local;
        public (int Result, string? FamilyName) GetCurrentPackageFamilyName() =>
            IsWindows ? (Result, FamilyName) : throw new InvalidOperationException("Only Windows asks for a package identity.");
        public (int Result, string? Path) GetLocalApplicationDataRedirectionTarget() =>
            IsWindows && Result == 0 ? (Redirection, Target == "" ? PackagePrivate : Target)
                : throw new InvalidOperationException("Only a packaged Windows process asks for the redirection target.");
    }

    [Fact]
    public void UnpackagedAndMacOSProcessesKeepTheExistingSpanDraftDirectory()
    {
        string existing = Path.Combine(Local, "SpanDraft");
        Assert.Equal(existing, LocalDataArea.Resolve(new Environment(IsWindows: false, Result: 0)));
        Assert.Equal(existing, LocalDataArea.Resolve(new Environment(IsWindows: true, Result: NativeDataAreaEnvironment.NoPackage)));
    }

    [Fact]
    public void APackagedProcessUsesItsPackagePrivateAreaAndNeverTheRealDirectory()
    {
        string area = LocalDataArea.Resolve(new Environment(IsWindows: true, Result: 0, Family));
        Assert.Equal(Path.Combine(PackagePrivate, "SpanDraft"), area);
        Assert.Equal(Path.GetFullPath(area), area);
        Assert.NotEqual(Path.Combine(Local, "SpanDraft"), area);
    }

    [Theory]
    [InlineData(87, Family)]          // an undocumented failure of the identity query
    [InlineData(0, null)]             // success without a name
    [InlineData(0, "")]
    [InlineData(0, "..")]             // a name that would leave the package folder
    [InlineData(0, "a\\..\\..\\SpanDraft")]
    [InlineData(0, "a/b")]
    internal void AnUnsafePackageIdentityStopsTheStartInsteadOfFallingBack(int result, string? family)
    {
        var error = Assert.Throws<DataAreaUnavailableException>(() => LocalDataArea.Resolve(new Environment(IsWindows: true, result, family)));
        Assert.False(string.IsNullOrWhiteSpace(error.Message));
    }

    public static TheoryData<int, string?> UnexpectedRedirections => new()
    {
        { unchecked((int)0x80070002), null },                                     // the query fails
        { 0, null },                                                              // success without a path
        { 0, Local },                                                             // no redirection: the shared real folder
        { 0, Path.Combine(Local, "Packages", "Other.Package_0000000000000", "LocalCache", "Local") },
        { 0, Path.Combine(PackagePrivate, "..", "Local") },                       // not normalized
        { 0, Path.Combine("Packages", Family, "LocalCache", "Local") },           // relative
        { 0, Path.Combine(Local, "Packages", Family, "LocalState") },             // another folder of the own package
    };

    [Theory]
    [MemberData(nameof(UnexpectedRedirections))]
    public void AnUnexpectedRedirectionTargetStopsTheStartInsteadOfFallingBack(int redirection, string? target)
    {
        var error = Assert.Throws<DataAreaUnavailableException>(() =>
            LocalDataArea.Resolve(new Environment(IsWindows: true, Result: 0, Family, redirection, target)));
        Assert.False(string.IsNullOrWhiteSpace(error.Message));
    }

    [Fact]
    public void OnlyTheDataAreaResolverReadsTheLocalApplicationDataFolder()
    {
        string sourceRoot = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(ThisFile())!, "../../src"));
        var users = System.IO.Directory.EnumerateFiles(sourceRoot, "*.cs", SearchOption.AllDirectories)
            .Where(static path => !path.Split(Path.DirectorySeparatorChar).Any(static part => part is "bin" or "obj"))
            .Where(static path => File.ReadAllText(path).Contains("SpecialFolder.LocalApplicationData", StringComparison.Ordinal))
            .Select(path => Path.GetRelativePath(sourceRoot, path).Replace('\\', '/'))
            .ToArray();
        Assert.Equal(["SpanDraft.Desktop/Persistence/LocalDataArea.cs"], users);
    }

    private static string ThisFile([System.Runtime.CompilerServices.CallerFilePath] string source = "") => source;

    private sealed record OverrideEnvironment(string? Directory, bool Allowed, bool IsWindows = false, int Result = NativeDataAreaEnvironment.NoPackage)
        : IDataAreaEnvironment
    {
        public string LocalApplicationData => Local;
        public string? DataDirectoryOverride => Directory;
        public bool DataDirectoryOverrideAllowed => Allowed;
        public (int Result, string? FamilyName) GetCurrentPackageFamilyName() => (Result, null);
        public (int Result, string? Path) GetLocalApplicationDataRedirectionTarget() => throw new InvalidOperationException();
    }

    private static string NewDirectory()
    {
        string path = Path.Combine(Path.GetTempPath(), "spandraft-isolated-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }

    [Fact]
    public void AnAllowedOverrideUsesExactlyTheRequestedExistingDirectory()
    {
        string dir = NewDirectory();
        try
        {
            // The result is the physical spelling (on macOS the temporary folder is itself behind a link).
            string area = LocalDataArea.Resolve(new OverrideEnvironment(dir, Allowed: true));
            Assert.Equal(Path.GetFileName(dir), Path.GetFileName(area));
            if (OperatingSystem.IsMacOS()) Assert.StartsWith("/private/", area);
            File.WriteAllText(Path.Combine(area, "marker"), "");
            Assert.True(File.Exists(Path.Combine(dir, "marker")));
        }
        finally { Directory.Delete(dir, recursive: true); }
    }

    [Fact]
    public void OnlyAnUnsetVariableMeansNoOverride()
    {
        Assert.Null(new NativeDataAreaEnvironment(_ => null).DataDirectoryOverride);
        Assert.Equal("", new NativeDataAreaEnvironment(name => name == LocalDataArea.OverrideVariable ? "" : null).DataDirectoryOverride);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AnEmptyOverrideStopsTheStartInsteadOfUsingTheRegularArea(bool allowed)
    {
        Assert.Throws<DataAreaUnavailableException>(() => LocalDataArea.Resolve(new OverrideEnvironment("", allowed)));
    }

    [Theory]
    [InlineData(0)]   // a package identity
    [InlineData(87)]  // an identity that cannot be determined
    internal void APackagedProcessRefusesTheOverrideEvenInAnOverrideBuild(int result)
    {
        string dir = NewDirectory();
        try
        {
            Assert.Throws<DataAreaUnavailableException>(() =>
                LocalDataArea.Resolve(new OverrideEnvironment(dir, Allowed: true, IsWindows: true, result)));
        }
        finally { Directory.Delete(dir); }
    }

    [Fact]
    public void WithoutAnOverrideTheRegularAreaIsUnchangedEvenInAnOverrideBuild()
    {
        Assert.Equal(Path.Combine(Local, "SpanDraft"), LocalDataArea.Resolve(new OverrideEnvironment(null, Allowed: true)));
    }

    [Fact]
    public void AnOverrideIsRefusedInEveryRegularBuildIncludingPackagedOnesAndNeverIgnored()
    {
        string dir = NewDirectory();
        try
        {
            Assert.Throws<DataAreaUnavailableException>(() => LocalDataArea.Resolve(new OverrideEnvironment(dir, Allowed: false)));
            Assert.Throws<DataAreaUnavailableException>(() =>
                LocalDataArea.Resolve(new OverrideEnvironment(dir, Allowed: false, IsWindows: true, Result: 0)));
        }
        finally { Directory.Delete(dir); }
    }

    [Theory]
    [InlineData("relative/dir")]
    [InlineData("/definitely/not/existing/spandraft-dir")]
    [InlineData("/tmp/../tmp/spandraft-unnormalized")]
    public void AnInvalidOrUnavailableOverrideStopsTheStartWithoutFallback(string requested)
    {
        Assert.Throws<DataAreaUnavailableException>(() => LocalDataArea.Resolve(new OverrideEnvironment(requested, Allowed: true)));
    }

    [Fact]
    public void AnOverrideOverlappingTheRegularAreaIsRefused()
    {
        string regular = Path.Combine(Local, "SpanDraft");
        Directory.CreateDirectory(regular);
        try
        {
            Assert.Throws<DataAreaUnavailableException>(() => LocalDataArea.Resolve(new OverrideEnvironment(regular, Allowed: true)));
            string inside = Path.Combine(regular, "nested");
            Directory.CreateDirectory(inside);
            Assert.Throws<DataAreaUnavailableException>(() => LocalDataArea.Resolve(new OverrideEnvironment(inside, Allowed: true)));
            Assert.Throws<DataAreaUnavailableException>(() => LocalDataArea.Resolve(new OverrideEnvironment(Local, Allowed: true)));
        }
        finally { Directory.Delete(regular, recursive: true); }
    }

    [Fact]
    public void ARegularBuildCarriesNoOverrideMarker()
    {
        Assert.False(NativeDataAreaEnvironment.Instance.DataDirectoryOverrideAllowed);
    }
}
