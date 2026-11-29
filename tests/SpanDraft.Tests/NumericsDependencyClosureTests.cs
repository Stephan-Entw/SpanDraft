using System.Text.RegularExpressions;
using System.Xml.Linq;
using Xunit;

namespace SpanDraft.Tests;

/// <summary>
/// Keeps the inputs of SpanDraft.Numerics.Tests inside the CI Numerics marker key and couples the
/// explicit marker-hit module list to the solution (docs/TESTING.md, "CI and platform acceptance").
/// Extend the key in ci.yml and these expectations together, never one of them alone.
/// </summary>
public sealed class NumericsDependencyClosureTests
{
    private const string Numerics = "SpanDraft.Numerics.Tests";

    private static readonly string[] MarkerKeyPaths =
    [
        "tests/SpanDraft.Numerics.Tests",
        "tests/Support/SolverTestSupport.cs",
        "tests/Support/SectionAxisTestSupport.cs",
        "src/SpanDraft.Core",
        "src/SpanDraft.Solver",
        "Directory.Build.props",
        "global.json",
        "SpanDraft.sln",
        ".gitattributes",
        ".github/workflows/ci.yml",
    ];

    private static readonly string[] MarkerHitModules =
    [
        "SpanDraft.Tests",
        "SpanDraft.Desktop.Tests",
        "SpanDraft.Platform.Tests",
        "SpanDraft.Rendering.Tests",
        "SpanDraft.Tooling.Tests",
    ];

    private static readonly string[] ImplicitBuildInputs =
    [
        "Directory.Build.props", "Directory.Build.targets", "Directory.Build.rsp", "Directory.Packages.props",
        "Directory.Solution.props", "Directory.Solution.targets", "NuGet.config", "global.json",
    ];

    private static readonly string Root = FindRoot();

    [Fact]
    public void NumericsBuildsOnlyAgainstCoreAndSolver()
    {
        Assert.Equal(new[] { "SpanDraft.Core", "SpanDraft.Solver" }, ProjectReferences(NumericsProject));
        Assert.Equal(new[] { "SpanDraft.Core" }, ProjectReferences(SourceProject("SpanDraft.Solver")));
        Assert.Empty(ProjectReferences(SourceProject("SpanDraft.Core")));
    }

    [Fact]
    public void NumericsPackagesArePinnedAndCoreAndSolverHaveNone()
    {
        Assert.Empty(XDocument.Load(SourceProject("SpanDraft.Core")).Descendants("PackageReference"));
        Assert.Empty(XDocument.Load(SourceProject("SpanDraft.Solver")).Descendants("PackageReference"));
        var packages = XDocument.Load(NumericsProject).Descendants("PackageReference").ToArray();
        Assert.NotEmpty(packages);
        Assert.All(packages, package => Assert.Matches(@"^[0-9]+(\.[0-9]+){1,3}$", (string?)package.Attribute("Version") ?? ""));
    }

    [Fact]
    public void OnlyTheKnownSupportFilesComeFromOutsideTheNumericsClosure()
    {
        Assert.Equal(
            new[] { "tests/Support/SectionAxisTestSupport.cs", "tests/Support/SolverTestSupport.cs" },
            ExternalItems(NumericsProject));
        Assert.Empty(ExternalItems(SourceProject("SpanDraft.Core")));
        Assert.Empty(ExternalItems(SourceProject("SpanDraft.Solver")));
        foreach (string project in new[] { NumericsProject, SourceProject("SpanDraft.Core"), SourceProject("SpanDraft.Solver") })
            Assert.Empty(XDocument.Load(project).Descendants("Import"));
    }

    [Fact]
    public void RootBuildPropertiesOnlySetProperties()
    {
        var root = XDocument.Load(Path.Combine(Root, "Directory.Build.props")).Root!;
        Assert.All(root.Elements(), element => Assert.Equal("PropertyGroup", element.Name.LocalName));
    }

    [Fact]
    public void NoFurtherImplicitBuildInputsApplyToNumerics()
    {
        string[] directories =
        [
            Root, Path.Combine(Root, "src"), Path.Combine(Root, "tests"),
            Path.GetDirectoryName(NumericsProject)!,
            Path.GetDirectoryName(SourceProject("SpanDraft.Core"))!,
            Path.GetDirectoryName(SourceProject("SpanDraft.Solver"))!,
        ];
        var found = directories.SelectMany(Directory.EnumerateFiles)
            .Where(file => ImplicitBuildInputs.Contains(Path.GetFileName(file), StringComparer.OrdinalIgnoreCase))
            .Select(RepositoryPath)
            .Order(StringComparer.Ordinal);
        Assert.Equal(new[] { "Directory.Build.props", "global.json" }, found);
    }

    [Fact]
    public void CiMarkerKeyCoversEveryNumericsInput()
    {
        string workflow = Workflow();
        Assert.All(MarkerKeyPaths, path => Assert.Contains($"'{path}'", workflow, StringComparison.Ordinal));
    }

    [Fact]
    public void SolutionContainsExactlyTheKnownTestModules()
    {
        var testProjects = Regex.Matches(File.ReadAllText(Path.Combine(Root, "SpanDraft.sln")), "^Project\\(\"[^\"]+\"\\) = \"[^\"]+\", \"([^\"]+\\.csproj)\"", RegexOptions.Multiline)
            .Select(match => Path.Combine(Root, match.Groups[1].Value.Replace('\\', Path.DirectorySeparatorChar)))
            .Where(project => XDocument.Load(project).Descendants("IsTestProject").Any(property => property.Value.Trim() == "true"))
            .Select(project => Path.GetFileNameWithoutExtension(project))
            .Order(StringComparer.Ordinal);
        Assert.Equal(MarkerHitModules.Append(Numerics).Order(StringComparer.Ordinal), testProjects);
    }

    [Fact]
    public void CiMarkerHitRunsExactlyEveryModuleExceptNumerics()
    {
        var lists = Regex.Matches(Workflow(), @"^\s*MARKER_HIT_TEST_MODULES:\s*(\S+)\s*$", RegexOptions.Multiline);
        Assert.Single(lists);
        Assert.Equal(
            MarkerHitModules.Select(module => $"tests/{module}/bin/Release/net10.0/{module}.dll"),
            lists[0].Groups[1].Value.Split(';'));
    }

    private static string NumericsProject => Path.Combine(Root, "tests", Numerics, Numerics + ".csproj");

    private static string SourceProject(string name) => Path.Combine(Root, "src", name, name + ".csproj");

    private static string Workflow() => File.ReadAllText(Path.Combine(Root, ".github", "workflows", "ci.yml"));

    private static string[] ProjectReferences(string project) => XDocument.Load(project).Descendants("ProjectReference")
        .Select(reference => Path.GetFileNameWithoutExtension((string)reference.Attribute("Include")!))
        .Order(StringComparer.Ordinal).ToArray();

    private static string[] ExternalItems(string project)
    {
        string directory = Path.GetDirectoryName(project)! + Path.DirectorySeparatorChar;
        return XDocument.Load(project).Descendants()
            .Where(item => item.Name.LocalName != "ProjectReference" && item.Attribute("Include") is not null)
            .Select(item => Path.GetFullPath(Path.Combine(directory, ((string)item.Attribute("Include")!).Replace('\\', '/'))))
            .Where(path => !path.StartsWith(directory, StringComparison.Ordinal))
            .Select(RepositoryPath)
            .Order(StringComparer.Ordinal).ToArray();
    }

    private static string RepositoryPath(string path) => Path.GetRelativePath(Root, path).Replace('\\', '/');

    private static string FindRoot()
    {
        DirectoryInfo? directory = new(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "SpanDraft.sln")))
            directory = directory.Parent;
        Assert.NotNull(directory);
        return directory.FullName;
    }
}
