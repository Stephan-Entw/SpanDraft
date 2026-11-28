using System.Diagnostics;
using System.IO.Compression;
using System.Runtime.CompilerServices;
using System.Xml.Linq;
using SkiaSharp;
using SpanDraft.MicrosoftStore;
using Xunit;

namespace SpanDraft.Tests;

public sealed class MicrosoftStorePackagingTests : IDisposable
{
    private readonly string _temporary = Path.Combine(Path.GetTempPath(), "SpanDraft MSIX tests " + Guid.NewGuid().ToString("N"));
    private static string Repository([CallerFilePath] string source = "") => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(source)!, "../.."));
    private string PathInTest(string name) => Path.Combine(_temporary, name);

    public MicrosoftStorePackagingTests() => Directory.CreateDirectory(_temporary);
    public void Dispose()
    {
        // Git objects are read-only; Windows requires clearing that flag before deletion.
        foreach (string file in Directory.EnumerateFiles(_temporary, "*", SearchOption.AllDirectories))
            File.SetAttributes(file, File.GetAttributes(file) & ~FileAttributes.ReadOnly);
        Directory.Delete(_temporary, true);
    }

    [Theory]
    [InlineData("0.2.0", "0.2.0.0")]
    [InlineData("1.0.0", "1.0.0.0")]
    [InlineData("0.1.0", "0.1.0.0")]
    [InlineData("65535.65535.65535", "65535.65535.65535.0")]
    public void MapsOnlyTheProductVersion(string product, string expected) => Assert.Equal(expected, PackageRules.MsixVersion(product));

    [Theory]
    [InlineData("")]
    [InlineData("01.2.3")]
    [InlineData("1.02.3")]
    [InlineData("1.2.03")]
    [InlineData("1.2")]
    [InlineData("1.2.3.0")]
    [InlineData("1.2.3-rc.1")]
    [InlineData("1.2.3+hash")]
    [InlineData("1.2.3\n")]
    [InlineData(" 1.2.3")]
    [InlineData("-1.2.3")]
    [InlineData("65536.0.0")]
    [InlineData("0.65536.0")]
    [InlineData("0.0.65536")]
    [InlineData("999999999999999.0.0")]
    public void RejectsNonCanonicalOrUnrepresentableVersions(string version) =>
        Assert.Throws<InvalidDataException>(() => PackageRules.MsixVersion(version));

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SubmissionAcceptsOnlyExactReleaseCommitIncludingAnnotatedTags(bool annotated)
    {
        string root = CreateGitRepository();
        if (annotated) Git(root, "tag", "-a", "v0.2.0", "-m", "Release");
        else Git(root, "tag", "v0.2.0");
        var source = PackageRules.ValidateSource(root, "0.2.0", "Submission");
        Assert.Equal("0.2.0.0", source.MsixVersion);
        Assert.Equal(Git(root, "rev-parse", "HEAD"), source.Commit);
        Assert.False(source.Dirty);
        Assert.Equal("Submission", source.Mode);
        Assert.Equal(source, PackageRules.ValidateSource(root, "0.2.0", "Submission", source.Commit));
        File.WriteAllText(Path.Combine(root, "next.txt"), "next commit");
        Git(root, "add", "."); Git(root, "commit", "-m", "Next commit");
        Assert.Throws<InvalidDataException>(() => PackageRules.ValidateSource(root, "0.2.0", "Submission"));
        Assert.Throws<InvalidDataException>(() => PackageRules.ValidateSource(root, "0.2.0", "Development", source.Commit));
    }

    [Fact]
    public void MissingTagRequiresExplicitDevelopmentAndEffectiveVersionMustAlwaysMatch()
    {
        string root = CreateGitRepository();
        Assert.Contains("v0.2.0", Assert.Throws<InvalidDataException>(() => PackageRules.ValidateSource(root, "0.2.0", "Submission")).Message);
        Assert.Equal("Development", PackageRules.ValidateSource(root, "0.2.0", "Development").Mode);
        foreach (string mode in new[] { "Submission", "Development" })
            Assert.Throws<InvalidDataException>(() => PackageRules.ValidateSource(root, "0.3.0", mode));
        Assert.Throws<InvalidDataException>(() => PackageRules.ValidateSource(root, "0.2.0", "Typo"));
    }

    [Theory]
    [InlineData("tracked")]
    [InlineData("staged")]
    [InlineData("untracked")]
    public void SubmissionRejectsAllWorkingTreeChangesButIgnoresBuildArtifacts(string change)
    {
        string root = CreateGitRepository();
        Git(root, "tag", "v0.2.0");
        Directory.CreateDirectory(Path.Combine(root, "artifacts"));
        File.WriteAllText(Path.Combine(root, "artifacts", "ignored.txt"), "ignored");
        Assert.False(PackageRules.ValidateSource(root, "0.2.0", "Submission").Dirty);
        File.WriteAllText(Path.Combine(root, change == "untracked" ? "new.txt" : ".gitignore"), "changed");
        if (change == "staged") Git(root, "add", ".gitignore");
        Assert.Throws<InvalidDataException>(() => PackageRules.ValidateSource(root, "0.2.0", "Submission"));
        Assert.True(PackageRules.ValidateSource(root, "0.2.0", "Development").Dirty);
    }

    [Fact]
    public void StageGeneratesManifestAndAssetsAndKeepsAllPublishFiles()
    {
        string staging = Stage();
        Assert.Equal(File.ReadAllBytes(Path.Combine(Repository(), "LICENSE")), File.ReadAllBytes(Path.Combine(staging, "LICENSE")));
        Assert.Equal("extra publish content", File.ReadAllText(Path.Combine(staging, "subfolder", "extra.txt")));
        using var sourceIcon = SKBitmap.Decode(Path.Combine(Repository(), "src/SpanDraft.Desktop/Assets/ProjectFileIcon/spandraft-project.ico"));
        using var packagedIcon = SKBitmap.Decode(Path.Combine(staging, "Assets/ProjectFileLogo.png"));
        Assert.NotNull(sourceIcon);
        Assert.NotNull(packagedIcon);
        Assert.Equal(sourceIcon.Pixels, packagedIcon.Pixels);
        var info = PackageRules.Verify(Pack(staging), "0.2.0", staging);
        Assert.Equal(new PackageInfo("S.Antipin.SpanDraft", "CN=AC57B091-093F-4A75-87A8-A6DB7BD6BBFF", "0.2.0.0", "x64", "SpanDraft"), info);
        Assert.Throws<InvalidDataException>(() => PackageRules.Stage(Repository(), PathInTest("publish"), staging, "0.2.0"));
    }

    [Theory]
    [InlineData("Assets/StoreLogo.scale-125.png", 63)]
    [InlineData("Assets/StoreLogo.scale-400.png", 200)]
    [InlineData("Assets/Square44x44Logo.scale-400.png", 176)]
    [InlineData("Assets/Square150x150Logo.scale-125.png", 188)]
    [InlineData("Assets/Square150x150Logo.scale-400.png", 600)]
    public void StageProvidesHighDpiLogos(string path, int size)
    {
        using var image = SKBitmap.Decode(Path.Combine(Stage(), path));
        Assert.NotNull(image);
        Assert.Equal(size, image.Width);
        Assert.Equal(size, image.Height);
    }

    [Fact]
    public void ShellIconsKeepTheSameTransparentArtworkForBothUnplatedThemes()
    {
        string staging = Stage();
        using var standard = SKBitmap.Decode(Path.Combine(staging, "Assets/Square44x44Logo.targetsize-256.png"));
        using var dark = SKBitmap.Decode(Path.Combine(staging, "Assets/Square44x44Logo.targetsize-256_altform-unplated.png"));
        using var light = SKBitmap.Decode(Path.Combine(staging, "Assets/Square44x44Logo.targetsize-256_altform-lightunplated.png"));
        Assert.NotNull(standard);
        Assert.NotNull(dark);
        Assert.NotNull(light);
        Assert.Equal(256, dark.Width);
        Assert.Equal(256, dark.Height);
        Assert.Contains(dark.Pixels, pixel => pixel.Alpha == 0);
        Assert.Equal(standard.Pixels, dark.Pixels);
        Assert.Equal(standard.Pixels, light.Pixels);
    }

    [Theory]
    [InlineData("Identity", "Name", "Other.Application")]
    [InlineData("Identity", "Publisher", "CN=Other")]
    [InlineData("Identity", "Version", "0.2.0.1")]
    [InlineData("Identity", "Version", "0.3.0.0")]
    [InlineData("Identity", "ProcessorArchitecture", "arm64")]
    [InlineData("TargetDeviceFamily", "Name", "Windows.Universal")]
    [InlineData("TargetDeviceFamily", "MinVersion", "10.0.17763.0")]
    [InlineData("Application", "Executable", "Other.exe")]
    [InlineData("Application", "uap10:RuntimeBehavior", "windowsApp")]
    [InlineData("Application", "uap10:TrustLevel", "appContainer")]
    [InlineData("Capability", "Name", "internetClient")]
    [InlineData("FileTypeAssociation", "Parameters", "%1")]
    [InlineData("FileTypeAssociation", "MultiSelectModel", "Player")]
    [InlineData("VisualElements", "Square44x44Logo", "Missing.png")]
    public void RejectsAlteredManifestContracts(string element, string attribute, string value)
    {
        string staging = Stage();
        string path = Path.Combine(staging, "AppxManifest.xml");
        var manifest = XDocument.Load(path);
        XName name = attribute.StartsWith("uap10:") ? PackageRules.Uap10 + attribute[6..] : attribute;
        manifest.Descendants().Single(e => e.Name.LocalName == element).SetAttributeValue(name, value);
        manifest.Save(path);
        Assert.Throws<InvalidDataException>(() => PackageRules.Verify(Pack(staging), "0.2.0", staging));
    }

    // The application declares exactly the .spandraft file association and the spandraft:// protocol; each structural
    // deviation must be rejected by its own contract check, which the exact message proves.
    [Theory]
    [InlineData("no-extensions", "Expected exactly one application Extensions element.")]
    [InlineData("second-extensions", "Expected exactly one application Extensions element.")]
    [InlineData("no-protocol-extension", "Expected exactly the uap3 file type association and protocol extensions.")]
    [InlineData("duplicate-protocol-extension", "Expected exactly the uap3 file type association and protocol extensions.")]
    [InlineData("no-file-type-extension", "Expected exactly the uap3 file type association and protocol extensions.")]
    [InlineData("third-extension", "Expected exactly the uap3 file type association and protocol extensions.")]
    [InlineData("uap-extension", "Expected exactly the uap3 file type association and protocol extensions.")]
    [InlineData("package-extension", "Expected no extensions outside the application's uap3 extensions.")]
    [InlineData("protocol-category-case", "Expected exactly one windows.protocol extension.")]
    [InlineData("file-type-category-protocol", "Expected exactly one windows.fileTypeAssociation extension.")]
    [InlineData("protocol-executable", "Extensions must declare only their Category.")]
    [InlineData("protocol-entry-point", "Extensions must declare only their Category.")]
    [InlineData("protocol-uap10-parameters", "Extensions must declare only their Category.")]
    [InlineData("file-type-entry-point", "Extensions must declare only their Category.")]
    [InlineData("no-protocol", "Expected exactly one uap3 Protocol in the protocol extension.")]
    [InlineData("duplicate-protocol", "Expected exactly one uap3 Protocol in the protocol extension.")]
    [InlineData("uap-protocol", "Expected exactly one uap3 Protocol in the protocol extension.")]
    [InlineData("protocol-under-file-type", "Expected only the uap3 FileTypeAssociation in the file type association extension.")]
    [InlineData("protocol-name-other", "Expected Protocol/@Name = 'spandraft'.")]
    [InlineData("protocol-name-case", "Expected Protocol/@Name = 'spandraft'.")]
    [InlineData("parameters-unquoted", "Expected Protocol/@Parameters = '\"%1\"'.")]
    [InlineData("parameters-other-argument", "Expected Protocol/@Parameters = '\"%1\"'.")]
    [InlineData("parameters-extra-argument", "Expected Protocol/@Parameters = '\"%1\"'.")]
    [InlineData("parameters-empty", "Expected Protocol/@Parameters = '\"%1\"'.")]
    [InlineData("parameters-missing", "Expected only the Name and Parameters attributes on the protocol.")]
    [InlineData("protocol-return-results", "Expected only the Name and Parameters attributes on the protocol.")]
    [InlineData("protocol-display-name", "The protocol declaration must not have content.")]
    [InlineData("protocol-text", "The protocol declaration must not have content.")]
    public void RejectsAlteredActivationExtensions(string mutation, string expectedMessage)
    {
        string staging = Stage();
        MutateManifest(staging, ExtensionMutation(mutation));
        var error = Assert.Throws<InvalidDataException>(() => PackageRules.Verify(Pack(staging)));
        Assert.Equal(expectedMessage, error.Message);
    }

    [Fact]
    public void AcceptsTheActivationExtensionsInEitherOrder()
    {
        string staging = Stage();
        MutateManifest(staging, manifest =>
        {
            var protocol = Extension(manifest, "windows.protocol");
            protocol.Remove();
            AppExtensions(manifest).AddFirst(protocol);
        });
        Assert.Equal("windows.protocol", (string?)AppExtensions(XDocument.Load(Path.Combine(staging, "AppxManifest.xml"))).Elements().First().Attribute("Category"));
        Assert.Equal("0.2.0.0", PackageRules.Verify(Pack(staging)).Version);
    }

    [Fact]
    public void PackagesExactlyTheBundledHelpExamples()
    {
        string assets = Path.Combine(Repository(), "help", "assets");
        var bundled = Directory.EnumerateFiles(assets, "*.spandraft", SearchOption.AllDirectories)
            .Select(file => "Help/assets/" + Path.GetRelativePath(assets, file).Replace('\\', '/')).Order(StringComparer.Ordinal);
        var required = PackageRules.RequiredFiles.Where(file => file.EndsWith(".spandraft", StringComparison.Ordinal)).Order(StringComparer.Ordinal);
        Assert.Equal(bundled, required);
    }

    private static Action<XDocument> ExtensionMutation(string mutation) => mutation switch
    {
        "no-extensions" => manifest => AppExtensions(manifest).Remove(),
        "second-extensions" => manifest => Application(manifest).Add(new XElement(PackageRules.Foundation + "Extensions")),
        "no-protocol-extension" => manifest => Extension(manifest, "windows.protocol").Remove(),
        "duplicate-protocol-extension" => manifest => AppExtensions(manifest).Add(new XElement(Extension(manifest, "windows.protocol"))),
        "no-file-type-extension" => manifest => Extension(manifest, "windows.fileTypeAssociation").Remove(),
        "third-extension" => manifest => AppExtensions(manifest).Add(
            new XElement(PackageRules.Uap3 + "Extension", new XAttribute("Category", "windows.appExecutionAlias"))),
        "uap-extension" => manifest => Extension(manifest, "windows.protocol").Name = PackageRules.Uap + "Extension",
        "package-extension" => manifest => manifest.Root!.Add(new XElement(PackageRules.Foundation + "Extensions",
            new XElement(PackageRules.Uap3 + "Extension", new XAttribute("Category", "windows.protocol")))),
        "protocol-category-case" => manifest => Extension(manifest, "windows.protocol").SetAttributeValue("Category", "Windows.Protocol"),
        "file-type-category-protocol" => manifest => Extension(manifest, "windows.fileTypeAssociation").SetAttributeValue("Category", "windows.protocol"),
        "protocol-executable" => manifest => Extension(manifest, "windows.protocol").SetAttributeValue("Executable", "Other.exe"),
        "protocol-entry-point" => manifest => Extension(manifest, "windows.protocol").SetAttributeValue("EntryPoint", "Windows.FullTrustApplication"),
        "protocol-uap10-parameters" => manifest => Extension(manifest, "windows.protocol").SetAttributeValue(PackageRules.Uap10 + "Parameters", "--other"),
        "file-type-entry-point" => manifest => Extension(manifest, "windows.fileTypeAssociation").SetAttributeValue("EntryPoint", "Windows.FullTrustApplication"),
        "no-protocol" => manifest => Protocol(manifest).Remove(),
        "duplicate-protocol" => manifest => Extension(manifest, "windows.protocol").Add(new XElement(Protocol(manifest))),
        "uap-protocol" => manifest => Protocol(manifest).Name = PackageRules.Uap + "Protocol",
        "protocol-under-file-type" => manifest => Extension(manifest, "windows.fileTypeAssociation").Add(new XElement(Protocol(manifest))),
        "protocol-name-other" => manifest => Protocol(manifest).SetAttributeValue("Name", "other"),
        "protocol-name-case" => manifest => Protocol(manifest).SetAttributeValue("Name", "SpanDraft"),
        "parameters-unquoted" => manifest => Protocol(manifest).SetAttributeValue("Parameters", "%1"),
        "parameters-other-argument" => manifest => Protocol(manifest).SetAttributeValue("Parameters", "\"%2\""),
        "parameters-extra-argument" => manifest => Protocol(manifest).SetAttributeValue("Parameters", "\"%1\" --other"),
        "parameters-empty" => manifest => Protocol(manifest).SetAttributeValue("Parameters", ""),
        "parameters-missing" => manifest => Protocol(manifest).Attribute("Parameters")!.Remove(),
        "protocol-return-results" => manifest => Protocol(manifest).SetAttributeValue("ReturnResults", "none"),
        "protocol-display-name" => manifest => Protocol(manifest).Add(new XElement(PackageRules.Uap3 + "DisplayName", "SpanDraft")),
        "protocol-text" => manifest => Protocol(manifest).Value = "spandraft",
        _ => throw new ArgumentOutOfRangeException(nameof(mutation), mutation, null)
    };

    // Navigation over the valid staged manifest; a mutation must never fail before the validator runs.
    private static XElement Application(XDocument manifest) => manifest.Descendants(PackageRules.Foundation + "Application").Single();
    private static XElement AppExtensions(XDocument manifest) => Application(manifest).Elements(PackageRules.Foundation + "Extensions").Single();
    private static XElement Extension(XDocument manifest, string category) =>
        AppExtensions(manifest).Elements(PackageRules.Uap3 + "Extension").Single(e => (string?)e.Attribute("Category") == category);
    private static XElement Protocol(XDocument manifest) => Extension(manifest, "windows.protocol").Elements(PackageRules.Uap3 + "Protocol").Single();

    private static void MutateManifest(string staging, Action<XDocument> mutate)
    {
        string path = Path.Combine(staging, "AppxManifest.xml");
        var manifest = XDocument.Load(path);
        mutate(manifest);
        manifest.Save(path);
    }

    [Theory]
    [InlineData("PublisherDisplayName", "Other publisher")]
    [InlineData("FileType", ".other")]
    public void RejectsAlteredManifestText(string element, string value)
    {
        string staging = Stage();
        string path = Path.Combine(staging, "AppxManifest.xml");
        var manifest = XDocument.Load(path);
        manifest.Descendants().Single(e => e.Name.LocalName == element).Value = value;
        manifest.Save(path);
        Assert.Throws<InvalidDataException>(() => PackageRules.Verify(Pack(staging)));
    }

    [Theory]
    [InlineData("SupportedFileTypes")]
    [InlineData("FileType")]
    public void RejectsFileAssociationChildrenInTheUap3Namespace(string element)
    {
        string staging = Stage();
        string path = Path.Combine(staging, "AppxManifest.xml");
        var manifest = XDocument.Load(path);
        manifest.Descendants().Single(e => e.Name.LocalName == element).Name = PackageRules.Uap3 + element;
        manifest.Save(path);
        Assert.Throws<InvalidDataException>(() => PackageRules.Verify(Pack(staging)));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RejectsMissingOrAppLogoForTheProjectFileAssociation(bool useAppLogo)
    {
        string staging = Stage();
        string path = Path.Combine(staging, "AppxManifest.xml");
        var manifest = XDocument.Load(path);
        var logo = manifest.Descendants(PackageRules.Uap3 + "FileTypeAssociation").Single().Element(PackageRules.Uap + "Logo")!;
        if (useAppLogo) logo.Value = @"Assets\Square44x44Logo.png";
        else logo.Remove();
        manifest.Save(path);
        Assert.Throws<InvalidDataException>(() => PackageRules.Verify(Pack(staging)));
    }

    [Theory]
    [InlineData("SpanDraft.Desktop.exe")]
    [InlineData("coreclr.dll")]
    [InlineData("Help/de/index.html")]
    [InlineData("Help/en/index.html")]
    [InlineData("Help/assets/shared/lager-festlager.png")]
    [InlineData("Help/assets/de/diagramm-durchbiegung.png")]
    [InlineData("Help/assets/en/diagramm-durchbiegung.png")]
    [InlineData("Help/assets/de/examples/kragarm.spandraft")]
    [InlineData("LICENSE")]
    [InlineData("THIRD_PARTY_NOTICES.txt")]
    [InlineData("Assets/StoreLogo.png")]
    [InlineData("Assets/ProjectFileLogo.png")]
    [InlineData("Assets/StoreLogo.scale-200.png")]
    [InlineData("Assets/Square44x44Logo.scale-400.png")]
    [InlineData("Assets/Square150x150Logo.scale-400.png")]
    [InlineData("Assets/Square44x44Logo.targetsize-16_altform-unplated.png")]
    [InlineData("Assets/Square44x44Logo.targetsize-256_altform-lightunplated.png")]
    [InlineData("resources.pri")]
    [InlineData("AppxBlockMap.xml")]
    [InlineData("[Content_Types].xml")]
    public void RejectsMissingPackageInputs(string missing)
    {
        string staging = Stage();
        string package = Pack(staging, archive => archive.GetEntry(missing)!.Delete());
        Assert.Throws<InvalidDataException>(() => PackageRules.Verify(package));
    }

    [Fact]
    public void DetectsChangedPublishContentInTheActualArchive()
    {
        string staging = Stage();
        string package = Pack(staging, archive =>
        {
            archive.GetEntry("subfolder/extra.txt")!.Delete();
            using var writer = new StreamWriter(archive.CreateEntry("subfolder/extra.txt").Open());
            writer.Write("tampered");
        });
        Assert.Throws<InvalidDataException>(() => PackageRules.Verify(package, "0.2.0", staging));
    }

    [Theory]
    [InlineData("empty")]
    [InlineData("architecture")]
    [InlineData("asset")]
    [InlineData("duplicate")]
    public void DetectsInvalidPayloads(string mutation)
    {
        string staging = Stage();
        if (mutation == "empty") File.WriteAllBytes(Path.Combine(staging, "LICENSE"), []);
        if (mutation == "architecture") File.WriteAllBytes(Path.Combine(staging, "SpanDraft.Desktop.exe"), Executable(0xaa64));
        if (mutation == "asset") File.Copy(Path.Combine(staging, "Assets/StoreLogo.png"), Path.Combine(staging, "Assets/Square44x44Logo.png"), true);
        string package = Pack(staging, archive =>
        {
            if (mutation == "duplicate")
            {
                using var writer = new StreamWriter(archive.CreateEntry("license").Open());
                writer.Write("duplicate ignoring case");
            }
        });
        Assert.Throws<InvalidDataException>(() => PackageRules.Verify(package));
    }

    private string Stage()
    {
        string publish = PathInTest("publish");
        Directory.CreateDirectory(publish);
        foreach (string path in PackageRules.RequiredFiles.Where(p => p != "LICENSE"))
        {
            string file = Path.Combine(publish, path);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, "fixture content");
        }
        File.WriteAllBytes(Path.Combine(publish, "SpanDraft.Desktop.exe"), Executable(0x8664));
        Directory.CreateDirectory(Path.Combine(publish, "subfolder"));
        File.WriteAllText(Path.Combine(publish, "subfolder", "extra.txt"), "extra publish content");
        string staging = PathInTest("staging");
        PackageRules.Stage(Repository(), publish, staging, "0.2.0");
        return staging;
    }

    private string Pack(string staging, Action<ZipArchive>? mutate = null)
    {
        // Publish the complete fixture once, avoiding exclusive reopens of a fresh MSIX on Windows.
        using var bytes = new MemoryStream();
        ZipFile.CreateFromDirectory(staging, bytes);
        using (var archive = new ZipArchive(bytes, ZipArchiveMode.Update, leaveOpen: true))
        {
            foreach (string name in new[] { "AppxBlockMap.xml", "[Content_Types].xml", "resources.pri" })
            {
                using var writer = new StreamWriter(archive.CreateEntry(name).Open());
                writer.Write("Container/resource index fixture; Windows SDK validation runs only on real packages.");
            }
            mutate?.Invoke(archive);
        }
        string package = PathInTest("test.msix");
        using var output = File.Create(package);
        bytes.WriteTo(output);
        return package;
    }

    // A minimal PE header fixture, not an executable MSIX or an installation test.
    private static byte[] Executable(ushort machine)
    {
        using var stream = new MemoryStream(new byte[128], true);
        using var writer = new BinaryWriter(stream);
        writer.Write((ushort)0x5a4d);
        stream.Position = 0x3c; writer.Write(0x40);
        stream.Position = 0x40; writer.Write(0x4550); writer.Write(machine);
        return stream.ToArray();
    }

    private string CreateGitRepository()
    {
        string root = PathInTest("repo");
        Directory.CreateDirectory(root);
        File.WriteAllText(Path.Combine(root, "Directory.Build.props"), "<Project><PropertyGroup><Version>0.2.0</Version></PropertyGroup></Project>");
        File.WriteAllText(Path.Combine(root, ".gitignore"), "artifacts/\n");
        Git(root, "init"); Git(root, "add", "."); Git(root, "commit", "-m", "Initial");
        return root;
    }

    private static string Git(string root, params string[] arguments)
    {
        var start = new ProcessStartInfo("git") { WorkingDirectory = root, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (string argument in new[] { "-c", "user.name=MSIX Tests", "-c", "user.email=msix-tests@example.invalid", "-c", "commit.gpgsign=false", "-c", "tag.gpgsign=false" }.Concat(arguments))
            start.ArgumentList.Add(argument);
        using var process = Process.Start(start)!;
        string output = process.StandardOutput.ReadToEnd();
        string error = process.StandardError.ReadToEnd();
        process.WaitForExit();
        Assert.True(process.ExitCode == 0, error);
        return output.Trim();
    }
}
