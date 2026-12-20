using Avalonia.VisualTree;
using System.Globalization;
using System.Security;
using System.Runtime.InteropServices;
using System.Text.Json.Nodes;
using Avalonia.Threading;
using SpanDraft.Analysis;
using SpanDraft.Core.Sections.Parametric;
using SpanDraft.Desktop;
using SpanDraft.Desktop.Persistence;
using SpanDraft.Desktop.Presentation;
using SpanDraft.Desktop.State;
using SpanDraft.Desktop.ViewModels;
using SpanDraft.Screenshots;
using Xunit;
using static SpanDraft.Tests.ProjectTestSupport;

namespace SpanDraft.Tests;

public sealed class ScreenshotTests
{
    private static string Fixture => Path.Combine(AppContext.BaseDirectory, "Fixtures", "Screenshots", "Crane Beam.spandraft");
    public static bool IsWindows => OperatingSystem.IsWindows();

    [Fact]
    public void CompleteSelectionHasFourIndependentBatchesAndTenUniqueImages()
    {
        var batches = CaptureBatch.Select("All", "All", "All", 250, 200);
        Assert.Equal(4, batches.Length);
        Assert.Equal(new[] { "Store", "Store", "PenpotHero", "PenpotHero" }, batches.Select(b => b.Profile.Name));
        Assert.Equal(new[] { "de-DE", "en-US", "de-DE", "en-US" }, batches.Select(b => b.Language));
        Assert.Equal(new[] { "Start", "Project", "Section", "Materials" }, batches[0].Scenes);
        Assert.Equal(batches[0].Scenes, batches[1].Scenes);
        Assert.Equal(new[] { "Project" }, batches[2].Scenes);
        Assert.Equal(batches[2].Scenes, batches[3].Scenes);
        Assert.All(batches[..2], b => Assert.Equal((3312, 1863), b.Profile.Size.Pixels));
        Assert.Equal(16 * batches[0].Profile.Size.Height, 9 * batches[0].Profile.Size.Width);
        Assert.Equal((1324.8, 745.2), (batches[0].Profile.Size.Width / 2.5, batches[0].Profile.Size.Height / 2.5));
        Assert.Equal((2400, 1868), batches[2].Profile.Size.Pixels);
        Assert.Equal(8, batches[..2].SelectMany(b => b.RelativeFiles).Count());
        Assert.Equal(2, batches[2..].SelectMany(b => b.RelativeFiles).Count());
        Assert.Equal(10, batches.SelectMany(b => b.RelativeFiles).Distinct().Count());
        Assert.Equal(new[] { 250, 200 }, batches.GroupBy(b => b.ScalePercent).Select(g => g.Key));
        Assert.Single(CaptureBatch.Select("All", "All", "All", 200, 200).GroupBy(b => b.ScalePercent));
    }

    [Theory]
    [InlineData("de-DE", "hero-project-de-DE.png")]
    [InlineData("en-US", "hero-project-en-US.png")]
    public void PenpotNamesAndProfileSurviveWorkerRequestSerialization(string culture, string expected)
    {
        var batch = Assert.Single(CaptureBatch.Select("Penpot", culture, "All", 250, 200));
        var display = new DisplayDevice("primary", "display", "PCI", 5, 2940, 1846, 0, 0, 192);
        var request = new WorkerRequest("repo", "run", "fixture", "winapp", culture, batch.Scenes,
            batch.Profile, batch.ScalePercent, DateTimeOffset.UtcNow, new([display], display.Name));
        var copy = System.Text.Json.JsonSerializer.Deserialize<WorkerRequest>(
            System.Text.Json.JsonSerializer.Serialize(request, CaptureFiles.Json), CaptureFiles.Json)!;
        Assert.Equal(expected, CaptureFiles.FileName(copy.Profile, "Project", culture));
        Assert.Equal((2400, 1868), copy.Profile.Size.Pixels);
        Assert.Equal(200, copy.ScalePercent);
        Assert.Equal(request.Fixture, copy.Fixture);
        Assert.Throws<ArgumentException>(() => CaptureFiles.FileName(copy.Profile, "Section", culture));
    }

    [Theory]
    [InlineData("Penpot", "Section")]
    [InlineData("All", "Section")]
    [InlineData("All", "Materials")]
    [InlineData("Unknown", "All")]
    [InlineData("Store", "Unknown")]
    public void InvalidFilterCombinationsAreRejected(string target, string scene) =>
        Assert.Throws<ArgumentException>(() => CaptureBatch.Select(target, "All", scene, 250, 200));

    [Fact]
    public void DevelopmentFiltersSelectOnlyTheRequestedImages()
    {
        var batch = Assert.Single(CaptureBatch.Select("Store", "en-US", "Section", 260, 200));
        Assert.Equal(new[] { Path.Combine("store", "EN", "02-section-en-US.png") }, batch.RelativeFiles);
        Assert.Equal(260, batch.ScalePercent);
        Assert.Equal(4, CaptureBatch.Select("All", "All", "Project", 250, 200).SelectMany(b => b.RelativeFiles).Count());
        Assert.Throws<ArgumentException>(() => CaptureBatch.Select("Store", "../en-US", "All", 250, 200));
    }

    [Theory]
    [InlineData(200, 192u)]
    [InlineData(240, 230u)]
    [InlineData(250, 240u)]
    [InlineData(260, 250u)]
    public void ArbitraryRequestedScalesUseNativeDpiWithoutChangingPixelTargets(int scale, uint dpi)
    {
        Assert.Equal(dpi, CaptureScaling.ExpectedDpi(scale));
        Assert.True(CaptureScaling.Matches(dpi, dpi / 96d, scale));
        Assert.False(CaptureScaling.Matches(dpi + 1, dpi / 96d, scale));
        Assert.False(CaptureScaling.Matches(dpi, dpi / 96d + .01, scale));
        Assert.False(CaptureScaling.Matches(dpi, double.NaN, scale));
        var batch = Assert.Single(CaptureBatch.Select("Store", "de-DE", "Project", scale, scale));
        Assert.Equal((3312, 1863), batch.Profile.Size.Pixels);
        Assert.Equal((2400, 1868), Assert.Single(CaptureBatch.Select("Penpot", "de-DE", "Project", scale, scale)).Profile.Size.Pixels);
        var display = new DisplayDevice("primary", "display", "PCI", 5, 2940, 1846, 0, 0, dpi);
        Assert.Equal(display, DisplaySnapshot.RequireTarget([display], scale).CaptureDisplay);
    }

    [Theory]
    [InlineData(0)] [InlineData(-1)]
    public void InvalidScalesAreRejectedBeforeStartingWorkers(int scale) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => CaptureBatch.Select("All", "All", "All", scale, 200));

    [Fact]
    public void PhaseBoundaryAllowsOnlyDpiChangesAndActivePhasesRequireFullPreservation()
    {
        var display = new DisplayDevice("primary", "display", "PCI", 5, 2940, 1846, 0, 0, 240);
        var changedScale = display with { Dpi = 192 };
        DisplaySnapshot.AssertScaleOnlyTransition([display], [changedScale]);
        var phase = new CapturePhase(250, DateTimeOffset.UtcNow, new([display], display.Name));
        Assert.False(phase.DisplaysUnchanged);
        phase.DisplaysAfter = [display]; Assert.True(phase.DisplaysUnchanged);
        phase.DisplaysAfter = [changedScale]; Assert.False(phase.DisplaysUnchanged);
        foreach (var changed in new[] { display with { Name = "other" }, display with { Identity = "other" }, display with { State = 4 },
            display with { Width = 1920 }, display with { Height = 1080 }, display with { X = 10 }, display with { Y = 10 } })
            Assert.Throws<InvalidOperationException>(() => DisplaySnapshot.AssertScaleOnlyTransition([display], [changed]));
        Assert.Throws<InvalidOperationException>(() => DisplaySnapshot.AssertScaleOnlyTransition([display], []));
    }

    [Fact]
    public void HeroRespectsRealWindowMinimumsInsteadOfForcingTheNarrowerLayout()
    {
        var visible = new NativeRect(0, 0, 3000, 2000);
        var client = new NativeRect(0, 0, 3000, 1920);
        WindowSizing.AssertMinimum(CaptureProfile.PenpotHero.Size, visible, client, 2, 1100, 650);
        Assert.Throws<InvalidOperationException>(() => WindowSizing.AssertMinimum(CaptureProfile.PenpotHero.Size, visible, client, 2.5, 1100, 650));
        WindowSizing.AssertMinimum(CaptureProfile.Store.Size, visible, client, 2.5, 1100, 650);
    }

    [Theory]
    [InlineData("Start", "de-DE", "05-start-de-DE.png")]
    [InlineData("Project", "de-DE", "01-project-de-DE.png")]
    [InlineData("Section", "de-DE", "02-section-de-DE.png")]
    [InlineData("Materials", "de-DE", "03-materials-de-DE.png")]
    [InlineData("Start", "en-US", "05-start-en-US.png")]
    [InlineData("Project", "en-US", "01-project-en-US.png")]
    [InlineData("Section", "en-US", "02-section-en-US.png")]
    [InlineData("Materials", "en-US", "03-materials-en-US.png")]
    public void StoreCaptureNamesIdentifyMotifAndCulture(string scene, string culture, string expected)
    {
        string name = CaptureFiles.FileName(CaptureProfile.Store, scene, culture);
        Assert.Equal(expected, name);
        Assert.Equal(name, Path.GetFileName(name));
    }

    [Theory]
    [InlineData("Unknown", "de-DE")]
    [InlineData("Report", "de-DE")]
    [InlineData("Start", "../en-US")]
    public void CaptureNamesRejectUnknownMotifsAndCultures(string scene, string culture) =>
        Assert.Throws<ArgumentException>(() => CaptureFiles.FileName(CaptureProfile.Store, scene, culture));

    [Theory]
    [InlineData("de-DE", "Kranträger", "Kragträger", "Einfeldträger", "Träger mit Überhang", "Beidseitig eingespannter Träger")]
    [InlineData("en-US", "Crane Beam", "Cantilever Beam", "Simply Supported Beam", "Overhang Beam", "Fixed-End Beam")]
    public void DemoRecentsContainLocalizedNamesAndPreparedTimestamps(string language, params string[] names)
    {
        var reference = new DateTimeOffset(2026, 10, 26, 18, 0, 0, TimeSpan.FromHours(1));
        var recents = CaptureFiles.DemoRecents(language, reference);
        Assert.Equal(5, recents.Length);
        Assert.Equal(names.Select(name => @"C:\SpanDraft\Examples\" + name + ".spandraft"), recents.Select(e => e.Path));
        if (IsWindows)
            Assert.Equal(names, recents.Select(entry => new RecentProjectItemViewModel(entry,
                _ => throw new InvalidOperationException("Demo recents are display-only."), () => true).Name));
        Assert.All(recents, entry =>
        {
            Assert.StartsWith(@"C:\SpanDraft\Examples\", entry.Path);
            Assert.Equal(TimeSpan.Zero, entry.LastUsedUtc.Offset);
            Assert.True(entry.LastUsedUtc < reference);
        });
        Assert.Equal(new[] { new TimeSpan(0, 1, 20, 0), new(0, 6, 45, 0), new(1, 3, 10, 0), new(4, 8, 35, 0), new(11, 2, 50, 0) },
            recents.Select(e => reference - e.LastUsedUtc).ToArray());
        Assert.True(recents.Select(e => e.LastUsedUtc.UtcDateTime.Date).Distinct().Count() >= 3);
        CaptureFiles.AssertDemoRecents(recents, language, reference);
        var invalid = recents.ToArray(); invalid[0] = invalid[0] with { Path = TestPath("artifacts/internal.spandraft") };
        Assert.Throws<InvalidDataException>(() => CaptureFiles.AssertDemoRecents(invalid, language, reference));
    }

    [Fact(Skip = "The native Windows screenshot fixture uses Windows absolute paths.", SkipUnless = nameof(IsWindows))]
    public async Task DemoRecentsRoundTripWithoutReadingTheExampleFilesOnWindows()
    {
        var reference = new DateTimeOffset(2026, 10, 26, 18, 0, 0, TimeSpan.FromHours(1));
        var recents = CaptureFiles.DemoRecents("en-US", reference);
        Assert.All(recents, entry => Assert.True(Path.IsPathFullyQualified(entry.Path)));
        var files = new Files(); var reads = new List<string>();
        files.Data["isolated-recents.json"] = RecentProjectsCodec.Serialize(recents);
        files.BeforeRead = path => { reads.Add(path); return Task.CompletedTask; };
        var store = new RecentProjectsStore(files, "isolated-recents.json");
        await store.LoadAsync();
        Assert.Equal(recents, store.Entries);
        Assert.Equal("isolated-recents.json", Assert.Single(reads));
        Assert.Empty(files.Writes);
        CaptureFiles.AssertDemoRecents(store.Entries.ToArray(), "en-US", reference);
    }

    [Fact]
    public void OriginalFixtureIsUnchanged()
    {
        CaptureFiles.AssertFixture(Fixture);
        var segments = ProjectFileCodec.Deserialize(File.ReadAllBytes(Fixture)).Document.Segments;
        Assert.Equal(2, segments.Count);
        var section = Assert.IsType<ISectionGeometry>(segments[0].Section);
        Assert.Equal(.1, section.Height.Meters); Assert.Equal(.08, section.Width.Meters);
        Assert.Equal(.012, section.FlangeThickness.Meters); Assert.Equal(.01, section.WebThickness.Meters); Assert.Equal(.006, section.Radius.Meters);
        var tube = Assert.IsType<RectangularHollowSectionGeometry>(segments[1].Section);
        Assert.Equal(.08, tube.Width.Meters); Assert.Equal(.1, tube.Height.Meters);
        Assert.Equal(.008, tube.WallThickness.Meters); Assert.Equal(.01, tube.OuterRadius.Meters);
    }

    [Theory]
    [InlineData("de-DE", "Kranträger.spandraft", "Kranträger Version 1", "Brückenkrananlage",
        "Technische Abteilung", "I/H-Profil 100 × 80 × 10 × 12 mm (r = 6 mm)")]
    [InlineData("en-US", "Crane Beam.spandraft", "Crane Beam Version 1", "Overhead Crane System",
        "Engineering Department", "I/H section 100 × 80 × 10 × 12 mm (r = 6 mm)")]
    public void PreparedProjectLocalizesOnlyVisibleDemoTextAndStillSolves(string language, string fileName,
        string calculationTitle, string projectTitle, string author, string sectionName)
    {
        byte[] original = File.ReadAllBytes(Fixture);
        CaptureFiles.AssertFixture(Fixture);
        var directory = Directory.CreateTempSubdirectory("spandraft-screenshot-");
        var previousUi = CultureInfo.CurrentUICulture;
        var previousCulture = CultureInfo.CurrentCulture;
        try
        {
            string copyPath = CaptureFiles.PrepareDemoProject(Fixture, directory.FullName, language);
            Assert.Equal(Path.Combine(directory.FullName, fileName), copyPath);
            Assert.Equal(original, File.ReadAllBytes(Fixture));
            CaptureFiles.AssertFixture(Fixture);
            byte[] prepared = File.ReadAllBytes(copyPath);

            var expected = JsonNode.Parse(original)!;
            expected["document"]!.AsObject().Remove("sectionDisplayName");
            expected["info"]!["calculationTitle"] = calculationTitle;
            expected["info"]!["projectTitle"] = projectTitle;
            expected["info"]!["author"] = author;
            Assert.True(JsonNode.DeepEquals(expected, JsonNode.Parse(prepared)),
                "Only the designated display text may differ from the original project.");

            var settings = SpanDraft.Screenshots.Program.CaptureSettings(language);
            var host = CultureInfo.GetCultureInfo(language == "de-DE" ? "en-US" : "de-DE");
            var cultures = CultureConfigurator.Resolve(settings, host, host);
            Assert.Equal(language, cultures.UiCulture.Name);
            Assert.Equal(language, cultures.Culture.Name);
            CultureInfo.CurrentUICulture = cultures.UiCulture;
            CultureInfo.CurrentCulture = cultures.Culture;
            Assert.Equal(language == "de-DE" ? "1,17" : "1.17", 1.17.ToString("F2", cultures.Culture));
            var loaded = ProjectFileCodec.Deserialize(prepared);
            var segments = loaded.Document.Segments;
            Assert.Equal(2, segments.Count);
            Assert.All(segments, segment => Assert.Null(segment.SectionDisplayName));
            Assert.Equal(sectionName, SegmentLabels.SectionName(segments[0]));
            string tube = language == "de-DE" ? "Rechteckrohr" : "Rectangular hollow section";
            Assert.Equal($"{tube} 80 × 100 × 8 mm (r = 10 mm)", SegmentLabels.SectionName(segments[1]));
            var library = CaptureApplication.DemoSections(language, loaded.Document);
            var samples = SectionLibraryCodec.Deserialize(SectionLibraryCodec.Serialize(library)).All;
            Assert.Equal(8, samples.Count);
            Assert.Equal(7, samples.Count(e => e.IsAutomaticName));
            Assert.Equal(2, samples.Count(e => e.IsFavorite));
            Assert.Equal(sectionName, Assert.Single(samples, e => e.IsFavorite && e.IsAutomaticName).Name);
            Assert.Equal(language == "de-DE" ? "Ausleger" : "Jib",
                Assert.Single(samples, e => e.IsFavorite && !e.IsAutomaticName).Name);
            Assert.NotNull(BeamAnalysis.Analyze(loaded.Document.ToBeamModel(), allowInstalledGeometry: true).Result);
        }
        finally
        {
            CultureInfo.CurrentUICulture = previousUi;
            CultureInfo.CurrentCulture = previousCulture;
            directory.Delete(recursive: true);
        }
    }

    [Theory]
    [InlineData(0)] [InlineData(-1)] [InlineData(int.MinValue)]
    public void InvalidDimensionsCannotBecomePixelSizes(int invalid)
    {
        Assert.Throws<ArgumentException>(() => new CaptureSize(invalid, 1000).Pixels);
        Assert.Throws<ArgumentException>(() => new CaptureSize(1830, invalid).Pixels);
    }

    [Theory]
    [InlineData(11, 0, 11, 11)] [InlineData(8, 2, 8, 8)] [InlineData(0, 0, 0, 0)]
    public void OuterSizingAccountsForMeasuredInvisibleBorders(int left, int top, int right, int bottom)
    {
        var outer = new NativeRect(200, 70, 1200, 870);
        var visible = new NativeRect(200 + left, 70 + top, 1200 - right, 870 - bottom);
        Assert.Equal((3312 + left + right, 1863 + top + bottom), WindowSizing.OuterSize(new(3312, 1863), outer, visible));
        if (outer != visible) Assert.Throws<ArgumentException>(() => WindowSizing.OuterSize(new(3312, 1863), visible, outer));
    }

    [Theory]
    [InlineData(2940, 1846)] [InlineData(1920, 1080)] [InlineData(4480, 2520)]
    public void CaptureDisplaySelectionDoesNotRequireTheWindowToFitTheDesktop(int width, int height)
    {
        var primary = new DisplayDevice("primary", "display", "PCI", 5, width, height, 0, 0, 240);
        Assert.Equal(primary, DisplaySnapshot.RequireTarget([primary], 250).CaptureDisplay);
        Assert.Equal((3312, 1863), CaptureProfile.Store.Size.Pixels);
    }

    [Theory]
    [InlineData(4u, 240u)] [InlineData(5u, 192u)] [InlineData(5u, 0u)]
    public void CaptureDisplayRejectsInactiveWrongAndUnknownScaling(uint state, uint dpi)
    {
        var primary = new DisplayDevice("primary", "display", "PCI", state, 2940, 1846, 0, 0, dpi);
        var error = Assert.Throws<InvalidOperationException>(() => DisplaySnapshot.RequireTarget([primary], 250));
        Assert.Contains("250% (240 DPI)", error.Message);
        Assert.Contains($"2940 x 1846 px, {dpi} DPI", error.Message);
        Assert.Contains("No display was changed", error.Message);
    }

    [Fact]
    public void CaptureDisplayPrefersPrimaryThenUsesAnAlreadyScaledExternalDisplay()
    {
        var primary = new DisplayDevice("primary", "display", "PCI", 5, 2940, 1846, 0, 0, 240);
        var external = primary with { Name = "external", State = 1, X = -1920, Width = 1920, Height = 1080 };
        Assert.Equal(primary, DisplaySnapshot.RequireTarget([external, primary], 250).CaptureDisplay);
        Assert.Equal(external, DisplaySnapshot.RequireTarget([primary with { Dpi = 168 }, external], 250).CaptureDisplay);
        Assert.Equal(external, DisplaySnapshot.RequireTarget([primary, external], 250, external.Name).CaptureDisplay);
        Assert.Throws<InvalidOperationException>(() => DisplaySnapshot.RequireTarget([primary], 250, "missing"));
        Assert.Throws<InvalidOperationException>(() => DisplaySnapshot.RequireTarget([primary, external with { State = 5 }], 250));
    }

    [Theory]
    [InlineData(2940, 1846, 3334, 1874)]
    [InlineData(4096, 2300, 4096, 2300)]
    [InlineData(1920, 1080, 3334, 1874)]
    public void WindowTrackSizeAllowsCompleteOffscreenWindowAndPreservesOtherNativeLimits(
        int originalWidth, int originalHeight, int expectedWidth, int expectedHeight)
    {
        var memory = Marshal.AllocHGlobal(40); // MINMAXINFO: five native POINT structures.
        try
        {
            var original = Enumerable.Range(0, 40).Select(i => (byte)i).ToArray();
            Marshal.Copy(original, 0, memory, original.Length);
            Marshal.WriteInt32(memory, 32, originalWidth);
            Marshal.WriteInt32(memory, 36, originalHeight);
            var outer = new NativeRect(0, 0, 1022, 811);
            var visible = new NativeRect(11, 0, 1011, 800);
            var size = WindowSizing.OuterSize(CaptureProfile.Store.Size, outer, visible);
            WindowSizeOverride.ApplyTrackSize(memory, size.Width, size.Height);
            var actual = new byte[40]; Marshal.Copy(memory, actual, 0, actual.Length);
            Assert.Equal(original[..32], actual[..32]); // Reserved/maximize/minimum values are untouched.
            Assert.Equal(expectedWidth, Marshal.ReadInt32(memory, 32));
            Assert.Equal(expectedHeight, Marshal.ReadInt32(memory, 36));
        }
        finally { Marshal.FreeHGlobal(memory); }
    }

    [Fact]
    public async Task FileBoundaryAllowsOnlyStateAndExplicitReadOnlyProjects()
    {
        // The guard checks real ancestors even with an in-memory store; macOS /var is a symlink.
        string testRoot = Path.Combine(AppContext.BaseDirectory, "file-boundary-" + Guid.NewGuid().ToString("N"));
        string root = Path.Combine(testRoot, "isolated"), fixture = Path.Combine(testRoot, "Fixture.spandraft");
        var disk = new Files(); var store = new IsolatedFileStore(root, [fixture], disk);
        string settings = Path.Combine(root, "settings.json");
        await store.WriteAtomicAsync(settings, [1], TestContext.Current.CancellationToken);
        Assert.Equal(new byte[] { 1 }, await store.ReadAsync(settings));
        await store.ReadAsync(fixture);
        await store.DeleteAsync(settings);
        await Assert.ThrowsAsync<SecurityException>(() => store.ReadAsync(Path.Combine(testRoot, "isolated-other", "settings.json")));
        await Assert.ThrowsAsync<SecurityException>(() => store.ReadAsync(Path.Combine(root, "..", "private.json")));
        await Assert.ThrowsAsync<SecurityException>(() => store.WriteAtomicAsync(fixture, [], TestContext.Current.CancellationToken));
        await Assert.ThrowsAsync<SecurityException>(() => store.DeleteAsync(fixture));
        await Assert.ThrowsAsync<SecurityException>(() => store.WriteAtomicAsync(Path.Combine(root, "new.spandraft"), [], TestContext.Current.CancellationToken));
        Assert.Equal(4, store.AccessedPaths.Length);
    }

    [Theory(Skip = "Creating Windows symbolic links requires additional OS privileges.", SkipWhen = nameof(IsWindows))]
    [InlineData(false)] [InlineData(true)]
    public async Task FileBoundaryRejectsSymbolicLinksBeforeAccessingTheStore(bool linkDirectory)
    {
        string testRoot = Path.Combine(AppContext.BaseDirectory, "file-boundary-links-" + Guid.NewGuid().ToString("N"));
        string state = Path.Combine(testRoot, "state"), outside = Path.Combine(testRoot, "outside");
        Directory.CreateDirectory(state); Directory.CreateDirectory(outside);
        string target = Path.Combine(outside, "settings.json");
        string link = Path.Combine(state, linkDirectory ? "linked-directory" : "settings.json");
        File.WriteAllText(target, "private state");
        try
        {
            if (linkDirectory) Directory.CreateSymbolicLink(link, outside);
            else File.CreateSymbolicLink(link, target);
            string path = linkDirectory ? Path.Combine(link, "settings.json") : link;
            var disk = new Files(); var store = new IsolatedFileStore(state, [], disk);
            await Assert.ThrowsAsync<SecurityException>(() => store.ReadAsync(path));
            await Assert.ThrowsAsync<SecurityException>(() => store.WriteAtomicAsync(path, [], TestContext.Current.CancellationToken));
            await Assert.ThrowsAsync<SecurityException>(() => store.DeleteAsync(path));
            Assert.Empty(store.AccessedPaths);
            Assert.Equal("private state", File.ReadAllText(target));
        }
        finally
        {
            if (linkDirectory && Directory.Exists(link)) Directory.Delete(link);
            else if (File.Exists(link)) File.Delete(link);
            Directory.Delete(testRoot, recursive: true);
        }
    }

    [Theory]
    [InlineData("C:\\Users\\Somebody\\Desktop\\Private.spandraft")]
    [InlineData("C:\\\\Users\\\\Somebody\\\\Private.spandraft")]
    [InlineData("/home/somebody/private.spandraft")]
    public void PersonalPathsCannotEnterVisibleInputs(string path)
    {
        Assert.Throws<InvalidOperationException>(() => CaptureFiles.AssertNoPersonalPaths(path));
        CaptureFiles.AssertNoPersonalPaths("C:\\dev\\SpanDraft\\Examples\\Crane Beam.spandraft");
    }

    [Fact]
    public void CleanupRefusesParentsSiblingsAndUnnamedDirectories()
    {
        string root = TestPath("runs");
        Assert.Throws<InvalidOperationException>(() => SpanDraft.Screenshots.Program.DeleteRunDirectory(root, root));
        Assert.Throws<InvalidOperationException>(() => SpanDraft.Screenshots.Program.DeleteRunDirectory(root, TestPath("elsewhere")));
        Assert.Throws<InvalidOperationException>(() => SpanDraft.Screenshots.Program.DeleteRunDirectory(root, Path.Combine(root, "not-a-run")));
    }

    [Fact]
    public void CleanupRemovesOnlyTheOwnedRunIncludingPartialFailureOutputs()
    {
        string runs = Path.Combine(AppContext.BaseDirectory, "cleanup-test-" + Guid.NewGuid().ToString("N"));
        string owned = Path.Combine(runs, Guid.NewGuid().ToString("N"));
        string other = Path.Combine(runs, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(owned, "State")); Directory.CreateDirectory(other);
        try
        {
            File.WriteAllText(Path.Combine(owned, "State", "recovery.json"), "partial state");
            File.WriteAllText(Path.Combine(owned, CaptureFiles.FileName(CaptureProfile.Store, "Start", "de-DE")), "partial capture");
            string keep = Path.Combine(other, "keep.txt"); File.WriteAllText(keep, "other run");
            SpanDraft.Screenshots.Program.DeleteRunDirectory(runs, owned);
            Assert.False(Directory.Exists(owned)); Assert.Equal("other run", File.ReadAllText(keep));
            SpanDraft.Screenshots.Program.DeleteRunDirectory(runs, other);
        }
        finally { if (Directory.Exists(runs)) Directory.Delete(runs); }
    }
}

[Collection("Avalonia")]
public sealed class DesktopIsolatedStartupTests
{
    // The window environment owns the test thread's dispatcher, so the test stays synchronous.
    private static void Complete(Task task) => task.GetAwaiter().GetResult();

    [Fact]
    public void ReadinessWaitsForTheSharedServicesBeforeTheWindowOpensTheStartupFile()
    {
        using var environment = new DesktopControlEnvironment();
        var files = new Files();
        string root = Path.Combine(AppContext.BaseDirectory, "startup-gate-" + Guid.NewGuid().ToString("N"));
        string fixture = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Screenshots", "Crane Beam.spandraft");
        var stores = DesktopStateStores.InDirectory(files, root);
        var gate = new TaskCompletionSource();
        files.BeforeRead = path => path == stores.Recents.FilePath ? gate.Task : Task.CompletedTask;
        files.Data[fixture] = File.ReadAllBytes(fixture);
        var host = new DesktopApplicationHost(new(files, new(files, Path.Combine(root, "settings.json")), UserSettings.Default)
            { StateStores = stores, UserNameProvider = static () => null });
        host.SetInitialRequest(SpanDraft.Desktop.Activation.LaunchRequest.FromArguments([fixture]));
        // The bootstrap loads the shared services before any window exists; the pending recents read holds it back.
        var services = host.InitializeServicesAsync();
        MainWindow? window = null;
        try
        {
            Assert.False(services.IsCompleted);
            Assert.Equal(DesktopApplicationState.Starting, host.State);
            Assert.Empty(host.Recents.Entries);
            gate.SetResult();
            Complete(services);
            window = host.Workspaces.CreateInitial().Window;
            DesktopControlEnvironment.ShowInitialized(window);
            Assert.True(window.Initialization.IsCompletedSuccessfully);
            var model = Assert.IsType<MainWindowViewModel>(window.DataContext);
            Assert.Equal(fixture, model.Session!.FilePath);
            Assert.Equal(fixture, Assert.Single(model.StartPage.RecentProjects).FilePath);
        }
        finally
        {
            gate.TrySetResult();
            if (window is not null) { window.Close(); Dispatcher.UIThread.RunJobs(); }
            if (Directory.Exists(root)) Directory.Delete(root);
        }
    }

    [Fact]
    public async Task RealWindowInitializesAndNavigatesUsingOnlyInjectedStoresAndFixture()
    {
        using var environment = new DesktopControlEnvironment();
        var files = new Files();
        string root = Path.Combine(AppContext.BaseDirectory, "isolated-window-" + Guid.NewGuid().ToString("N"));
        string fixture = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Screenshots", "Crane Beam.spandraft");
        var reads = new List<string>(); files.BeforeRead = path => { reads.Add(path); return Task.CompletedTask; };
        files.Data[fixture] = File.ReadAllBytes(fixture);
        var stores = DesktopStateStores.InDirectory(files, root);
        var demo = CaptureApplication.DemoSections("en-US", ProjectFileCodec.Deserialize(files.Data[fixture]).Document);
        files.Data[stores.Sections.FilePath] = SectionLibraryCodec.Serialize(demo);
        var settings = new LocalSettingsStore(files, Path.Combine(root, "settings.json"));
        var startup = new DesktopStartupContext(files, settings, UserSettings.Default)
            { StateStores = stores, UserNameProvider = static () => "Neutral author" };
        var window = (TestHosts.Initialized(new DesktopApplicationHost(startup))).Workspaces.CreateInitial().Window;
        Assert.False(window.Initialization.IsCompleted);
        try
        {
            DesktopControlEnvironment.ShowInitialized(window);
            Assert.True(window.Initialization.IsCompletedSuccessfully);
            // The shared services load during bootstrap; recovery has its own storage and never goes through the file store.
            Assert.Equal(new[] { stores.Materials.FilePath, stores.Sections.FilePath, stores.Recents.FilePath }, reads);
            var main = Assert.IsType<MainWindowViewModel>(window.DataContext);
            Assert.Null(main.Setup.AuthorInput.ConfirmedValue);
            if (main.Mode == MainViewMode.Start) Assert.True(await main.NewAsync());
            Assert.Equal("Neutral author", main.CreateInformationEditor().AuthorInput.Text);
            Assert.Null(main.Setup.AuthorInput.ConfirmedValue);
            Assert.True(await main.OpenAsync(fixture));
            main.EditProject(); main.Setup.ShowSections(); Dispatcher.UIThread.RunJobs();
            Assert.Equal(MainWorkspaceKind.SectionDefinition, main.Workspace);
            Assert.NotNull(main.Setup.Definition);
            var library = Assert.IsType<SectionLibraryViewModel>(main.Setup.Definition.Host);
            CaptureApplication.ExpandSections(library);
            Assert.Equal(2, library.Rows.Count(row => row.Choice?.IsProject == true));
            Assert.Equal(7, library.Rows.Count(row => row.IsHeader && row.GroupKind == SectionGroupKind.Shape));
            Assert.All(library.Rows.Where(row => row.IsHeader && row.Collapsible), row => Assert.True(row.Expanded));
            Assert.Equal(8, library.Rows.Count(row => row.GroupKind == SectionGroupKind.Shape && !row.IsHeader));
            main.Setup.Definition!.CancelCommand.Execute(null);
            Assert.True(await main.CancelSetupAsync());
            // The report first asks for the project information; confirming the unchanged fields opens the preview.
            var previousContext = SynchronizationContext.Current;
            SynchronizationContext.SetSynchronizationContext(new Avalonia.Threading.AvaloniaSynchronizationContext());
            try
            {
                var report = main.ReportAsync(); Dispatcher.UIThread.RunJobs();
                var dialog = Assert.Single(window.GetVisualDescendants().OfType<SpanDraft.Desktop.Views.CreateReportDialog>());
                Avalonia.Controls.ControlExtensions.FindControl<Avalonia.Controls.Button>(dialog, "CreateButton")!
                    .RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Avalonia.Controls.Button.ClickEvent));
                Dispatcher.UIThread.RunJobs();
                Assert.True(report.IsCompleted);
                Assert.True(await report);
            }
            finally { SynchronizationContext.SetSynchronizationContext(previousContext); }
            Assert.Equal(MainWorkspaceKind.ReportPreview, main.Workspace);
            Assert.True(main.CloseReport());
            Assert.Equal(MainWorkspaceKind.BeamEditor, main.Workspace);
            Assert.False(main.Session!.IsDirty);
            main.EditProject(); main.Setup.ShowMaterials();
            var materials = Assert.IsType<MaterialSelectionViewModel>(main.Setup.CurrentStep);
            materials.SelectedFilter = materials.BuiltInFilter;
            materials.SelectedEntry = materials.BuiltInEntries.Single(e => e.Name == "S355JR" && e.MaterialNumber == "1.0045");
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(MainWorkspaceKind.MaterialSelection, main.Workspace);
            Assert.True(materials.IsBuiltInFilter); Assert.True(materials.SelectedEntry.IsBuiltIn);
            Assert.True(materials.FilteredEntries.Count > 1); Assert.Empty(materials.SearchText);
            CaptureApplication.SelectMaterial(materials);
            Assert.Equal(MaterialFilterKind.All, materials.SourceFilter.Kind);
            Assert.Equal(MaterialFilterKind.All, materials.CategoryFilter.Kind);
            Assert.Empty(materials.SearchText);
            Assert.Contains(materials.VisibleEntries, entry => entry.IsProject);
            Assert.True(materials.SelectedEntry!.IsBuiltIn);
            Assert.Equal("S355JR (1.0045)", materials.SelectedEntry.DisplayName);
            materials.BackCommand.Execute(null);
            Assert.True(await main.CancelSetupAsync());
            Assert.False(main.Session.IsDirty);
            Assert.True(ProjectFileCodec.Deserialize(files.Data[fixture]).ContentEquals(main.Session.CurrentRevision.State));
            Assert.All(reads.Where(p => p != fixture), p => Assert.True(IsolatedFileStore.IsWithin(root, p)));
            Assert.Equal(File.ReadAllBytes(fixture), files.Data[fixture]);
        }
        finally
        {
            window.Close(); Dispatcher.UIThread.RunJobs();
            if (Directory.Exists(root)) Directory.Delete(root);
        }
    }
}
