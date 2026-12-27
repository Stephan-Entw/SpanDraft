using System.Text;
using SpanDraft.Desktop.Libraries;
using SpanDraft.Desktop.Persistence;
using SpanDraft.Desktop.Presentation;
using SpanDraft.Desktop.Resources;
using SpanDraft.Desktop.Services;
using SpanDraft.Desktop.ViewModels;
using Xunit;
using static SpanDraft.Tests.LibraryTestSupport;
using static SpanDraft.Tests.ProjectTestSupport;

namespace SpanDraft.Tests;

/// <summary>
/// The one folder of both libraries: earlier libraries are copied once and never changed, a change of the folder overwrites
/// nothing and takes effect in one moment, and a folder that is not there is never an empty library.
/// </summary>
public sealed class LibraryFolderTests
{
    private static readonly string Shared = TestPath("shared"), Installer = TestPath("installer"), Store = TestPath("store"), Chosen = TestPath("chosen");
    private static CancellationToken Token => TestContext.Current.CancellationToken;
    private const string Sections = LibraryFolder.SectionsName, Materials = LibraryFolder.MaterialsName;

    private static byte[] SectionBytes(params string[] names) => SectionLibraryCodec.Serialize(new(names.Select(n => new SectionLibraryEntry(n, SectionTestShapes.Shape(4)))));
    private static byte[] MaterialBytes(params string[] names) => MaterialLibraryCodec.Serialize(new(names.Select(n => MaterialEntry(n))));

    private sealed class Edition
    {
        public Edition(Files files, string local)
        {
            Folder = new(files, Shared, local, _ => LibraryFolderKind.Local);
            SectionService = new(null, Folder); MaterialService = new(null, null, Folder);
        }
        public LibraryFolder Folder { get; }
        public SectionLibraryService SectionService { get; }
        public MaterialLibraryService MaterialService { get; }
        public async Task<Edition> LoadAsync() { await Task.WhenAll(SectionService.LoadAsync(), MaterialService.LoadAsync()); return this; }
        public async Task ReloadAsync() { await SectionService.ReloadAsync(); await MaterialService.ReloadAsync(); }
        public string[] SectionNames => SectionService.State.Snapshot!.All.Select(e => e.Name).ToArray();
        public Task<LibraryMutationResult> AddAsync(string name) => SectionService.AddAsync(name, SectionTestShapes.Shape(4));
        public async Task ChangeAsync(string target) { await Folder.ChangeAsync(await Folder.InspectAsync(target), Token); await ReloadAsync(); }
    }

    /// <summary>The files as SpanDraft 2.0.0 leaves them: a library with two uncompressed versions.</summary>
    private static Files Before(string folder, byte[] sections, byte[]? materials = null)
    {
        var files = new Files(); Add(files, folder, sections, materials);
        return files;
    }

    private static void Add(Files files, string folder, byte[] sections, byte[]? materials = null)
    {
        var names = new LibraryVersionNames(Path.Combine(folder, Sections)); int sequence = 0;
        foreach (byte[] version in new[] { SectionBytes("Earlier " + Path.GetFileName(folder)), sections })
            files.Data[names.PathOf(names.Name(++sequence, new DateTime(2026, 12, sequence, 8, 0, 0, DateTimeKind.Utc), LibraryVersionNames.Checksum(version), LibraryVersionReason.Saved, false, packed: false))] = version;
        files.Data[Path.Combine(folder, Sections)] = sections;
        if (materials is not null) files.Data[Path.Combine(folder, Materials)] = materials;
    }

    private static Dictionary<string, byte[]> Below(Files files, string folder) => files.Data.Where(f => f.Key.StartsWith(folder + Path.DirectorySeparatorChar, StringComparison.Ordinal))
        .ToDictionary(f => Path.GetRelativePath(folder, f.Key), f => f.Value);

    private static void AssertUnchanged(Dictionary<string, byte[]> before, Files files, string folder)
    {
        var after = Below(files, folder);
        Assert.All(before, f => Assert.Equal(f.Value, after[f.Key]));
    }

    // ---- libraries of earlier versions ------------------------------------------------------------------------------

    [Fact]
    public async Task TheFirstStartCopiesTheEarlierLibrariesWithTheirVersionsAndLeavesThemAlone()
    {
        var files = Before(Installer, SectionBytes("A", "B"), MaterialBytes("M"));
        var before = Below(files, Installer);

        var edition = await new Edition(files, Installer).LoadAsync();

        Assert.Equal(["A", "B"], edition.SectionNames); Assert.Equal("M", Assert.Single(edition.MaterialService.State.Snapshot!.All).Name);
        Assert.Equal(Path.Combine(Shared, Sections), edition.SectionService.File!.Path);
        AssertUnchanged(before, files, Installer);
        var copied = Below(files, Shared);
        Assert.Equal(before.OrderBy(f => f.Key), copied.OrderBy(f => f.Key));
        Assert.Null(edition.Folder.LeftBehind);
        // The next change continues in the shared folder only, with the next number.
        Assert.True((await edition.AddAsync("C")).Succeeded);
        AssertUnchanged(before, files, Installer);
        Assert.Contains(Below(files, Shared).Keys, k => Path.GetFileName(k).StartsWith("00000003_", StringComparison.Ordinal));
    }

    [Fact]
    public async Task BothEditionsUseTheSameLibrariesAndADifferingOneIsKeptAndNamed()
    {
        var files = Before(Installer, SectionBytes("Installer")); Add(files, Store, SectionBytes("Store"));
        var before = Below(files, Store);

        var installer = await new Edition(files, Installer).LoadAsync();
        var store = await new Edition(files, Store).LoadAsync();

        Assert.Equal(["Installer"], store.SectionNames);
        Assert.Equal(Store, store.Folder.TakeLeftBehind()); Assert.Null(store.Folder.TakeLeftBehind());
        AssertUnchanged(before, files, Store);
        // What one saves the other finds, and neither overwrites the other unseen.
        Assert.True((await installer.AddAsync("New")).Succeeded);
        Assert.Equal(LibraryConflictKind.FileChanged, (await store.AddAsync("Lost")).Conflict);
        await store.ReloadAsync();
        Assert.Equal(["Installer", "New"], store.SectionNames);
        // The next start asks nothing again, also after the shared library was emptied by hand.
        var again = await new Edition(files, Store).LoadAsync();
        Assert.Null(again.Folder.LeftBehind); Assert.Equal(["Installer", "New"], again.SectionNames);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task MatchingLibrariesAlsoBringAcrossMissingVersions(bool partialHistory)
    {
        var files = Before(Store, SectionBytes("A"));
        var before = Below(files, Store);
        files.Data[Path.Combine(Shared, Sections)] = SectionBytes("A");
        if (partialHistory)
        {
            var first = before.Single(f => Path.GetFileName(f.Key).StartsWith("00000001_", StringComparison.Ordinal));
            files.Data[Path.Combine(Shared, first.Key)] = first.Value;
        }

        var edition = await new Edition(files, Store).LoadAsync();

        Assert.Equal(Shared, edition.Folder.Current);
        Assert.Equal(before.OrderBy(f => f.Key), Below(files, Shared).OrderBy(f => f.Key));
        AssertUnchanged(before, files, Store);
        Assert.Null(edition.Folder.LeftBehind);
        Assert.Equal(2, (await edition.SectionService.ListVersionsAsync()).Versions.Count);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task MatchingLibrariesWithDifferentHistoriesKeepBothAndNameTheOldFolder(bool sameNames)
    {
        var files = Before(Store, SectionBytes("A"));
        var old = Below(files, Store);
        if (sameNames)
        {
            foreach (var (name, bytes) in old) files.Data[Path.Combine(Shared, name)] = bytes;
            var first = old.Keys.Single(k => Path.GetFileName(k).StartsWith("00000001_", StringComparison.Ordinal));
            files.Data[Path.Combine(Shared, first)] = SectionBytes("Altered");
        }
        else Add(files, Shared, SectionBytes("A"));
        var active = Below(files, Shared);

        var edition = await new Edition(files, Store).LoadAsync();

        Assert.Equal(Store, edition.Folder.TakeLeftBehind());
        Assert.Equal(active.OrderBy(f => f.Key), Below(files, Shared).OrderBy(f => f.Key));
        AssertUnchanged(old, files, Store);
        Assert.Null((await new Edition(files, Store).LoadAsync()).Folder.LeftBehind);
    }

    [Fact]
    public async Task AnotherEditionMigratesIntoTheChosenFolderWithoutReplacingItsMaterials()
    {
        var files = Before(Store, SectionBytes("Store"), MaterialBytes("Earlier"));
        var old = Below(files, Store);
        files.Directories.Add(Chosen);
        files.Data[Path.Combine(Chosen, Materials)] = MaterialBytes("Chosen");
        var installer = await new Edition(files, Installer).LoadAsync();
        await installer.ChangeAsync(Chosen);
        var note = files.Data[Path.Combine(Shared, LibraryFolder.NoteName)];

        var store = await new Edition(files, Store).LoadAsync();

        Assert.Equal(Chosen, store.Folder.Current);
        Assert.Equal(["Store"], store.SectionNames);
        Assert.Equal(2, (await store.SectionService.ListVersionsAsync()).Versions.Count);
        Assert.Equal("Chosen", Assert.Single(store.MaterialService.State.Snapshot!.All).Name);
        Assert.Equal(Store, store.Folder.TakeLeftBehind());
        AssertUnchanged(old, files, Store);
        Assert.Equal(note, files.Data[Path.Combine(Shared, LibraryFolder.NoteName)]);
        Assert.False(files.Data.ContainsKey(Path.Combine(Shared, Sections)));
        Assert.Null((await new Edition(files, Store).LoadAsync()).Folder.LeftBehind);
    }

    [Fact]
    public async Task AChosenFolderWithAMissingMarkerCannotReceiveAnEarlierLibrary()
    {
        var files = Before(Store, SectionBytes("Store"));
        files.Directories.Add(Chosen);
        var installer = await new Edition(files, Installer).LoadAsync();
        await installer.ChangeAsync(Chosen);
        string mark = Path.Combine(Chosen, LibraryFolder.MarkName);
        Assert.True(files.Data.TryRemove(mark, out var saved));

        var store = await new Edition(files, Store).LoadAsync();

        Assert.IsType<LibraryFolderUnavailableException>(store.SectionService.State.Failure!.Cause);
        Assert.Empty(Below(files, Chosen));
        Assert.False(files.Data.ContainsKey(Path.Combine(Store, LibraryFolder.MovedName)));
        files.Data[mark] = saved!;
        await store.ReloadAsync();
        Assert.Equal(["Store"], store.SectionNames);
    }

    [Theory]
    [InlineData("version")]
    [InlineData("library")]
    [InlineData("corrupt")]
    public async Task AFailedCopyGoesOnWithTheEarlierLibrariesAndTheNextStartTriesAgain(string step)
    {
        var files = Before(Installer, SectionBytes("A")); var before = Below(files, Installer);
        if (step == "corrupt") files.CorruptWritePrefix = Path.Combine(Shared, Sections);
        else files.FailWritePrefix = step == "version" ? Path.Combine(Shared, "Backups") : Path.Combine(Shared, Sections);

        var edition = await new Edition(files, Installer).LoadAsync();

        Assert.Equal(["A"], edition.SectionNames); Assert.Equal(Path.Combine(Installer, Sections), edition.SectionService.File!.Path);
        AssertUnchanged(before, files, Installer); Assert.Empty(Below(files, Shared));
        Assert.True((await edition.AddAsync("Meanwhile")).Succeeded);
        files.FailWritePrefix = files.CorruptWritePrefix = null;
        var next = await new Edition(files, Installer).LoadAsync();
        Assert.Equal(["A", "Meanwhile"], next.SectionNames); Assert.Equal(Path.Combine(Shared, Sections), next.SectionService.File!.Path);
    }

    [Fact]
    public async Task ACopyThatWasInterruptedByTheEndOfTheProcessIsCompleted()
    {
        var files = Before(Installer, SectionBytes("A"));
        // The first version was copied, then the process ended.
        var first = Below(files, Installer).Where(f => f.Key.Contains("00000001_", StringComparison.Ordinal)).Single();
        files.Data[Path.Combine(Shared, first.Key)] = first.Value;
        var edition = await new Edition(files, Installer).LoadAsync();
        Assert.Equal(["A"], edition.SectionNames); Assert.Null(edition.Folder.LeftBehind);
        Assert.Equal(2, (await edition.SectionService.ListVersionsAsync()).Versions.Count);
    }

    // ---- change of the folder ---------------------------------------------------------------------------------------

    private static async Task<(Edition Edition, Files Files)> Ready()
    {
        var files = Before(Installer, SectionBytes("A"), MaterialBytes("M"));
        files.Directories.Add(Chosen);
        return (await new Edition(files, Installer).LoadAsync(), files);
    }

    [Fact]
    public async Task AChangeCopiesEverythingAndEveryStartFindsTheNewFolder()
    {
        var (edition, files) = await Ready(); var before = Below(files, Shared);
        var preview = await edition.Folder.InspectAsync(Chosen);
        Assert.Equal((LibraryFolderProblem.None, LibraryFolderStep.Copy, LibraryFolderStep.Copy), (preview.Problem, preview.Materials, preview.Sections));
        // Examining a folder leaves nothing there.
        Assert.Empty(Below(files, Chosen));

        await edition.ChangeAsync(Chosen);

        Assert.Equal(["A"], edition.SectionNames); Assert.Equal(Path.Combine(Chosen, Sections), edition.SectionService.File!.Path);
        AssertUnchanged(before, files, Shared);
        Assert.Equal(before.OrderBy(f => f.Key), Below(files, Chosen).Where(f => f.Key != LibraryFolder.MarkName).OrderBy(f => f.Key));
        Assert.True((await edition.AddAsync("New")).Succeeded);
        AssertUnchanged(before, files, Shared);
        foreach (string area in new[] { Installer, Store }) Assert.Equal(["A", "New"], (await new Edition(files, area).LoadAsync()).SectionNames);
        // And back again: the shared folder still has the older state, which the current one replaces.
        Assert.Equal((LibraryFolderStep.Same, LibraryFolderStep.Update), await StepsAsync(edition, Shared));
    }

    private static async Task<(LibraryFolderStep Materials, LibraryFolderStep Sections)> StepsAsync(Edition edition, string folder)
    {
        var preview = await edition.Folder.InspectAsync(folder);
        Assert.Equal(LibraryFolderProblem.None, preview.Problem);
        return (preview.Materials, preview.Sections);
    }

    // ---- back to a previous folder ----------------------------------------------------------------------------------

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task GoingBackToAPreviousFolderKeepsTheCurrentEntriesAndEveryVersion(bool hadVersions)
    {
        var (edition, files) = await Ready();
        if (!hadVersions) foreach (string version in files.Data.Keys.Where(k => k.Contains("Backups", StringComparison.Ordinal)).ToArray()) files.Data.TryRemove(version, out _);
        await edition.ChangeAsync(Chosen);
        foreach (string name in new[] { "New 1", "New 2" }) Assert.True((await edition.AddAsync(name)).Succeeded);
        Assert.True((await edition.MaterialService.AddAsync(MaterialEntry("New material"))).Succeeded);
        var (current, earlier) = (Below(files, Chosen), Below(files, Shared));

        var preview = await edition.Folder.InspectAsync(Shared);
        Assert.Equal((LibraryFolderProblem.None, LibraryFolderStep.Update, LibraryFolderStep.Update), (preview.Problem, preview.Materials, preview.Sections));
        Assert.Empty(preview.Differences);
        await edition.ChangeAsync(Shared);

        Assert.Equal(["A", "New 1", "New 2"], edition.SectionNames);
        Assert.Equal(["M", "New material"], edition.MaterialService.State.Snapshot!.All.Select(m => m.Name).Order());
        AssertUnchanged(current, files, Chosen);
        // Every version of both folders is there, also the state that was replaced.
        var now = Below(files, Shared);
        Assert.All(current.Concat(earlier).Where(f => f.Key.StartsWith("Backups", StringComparison.Ordinal)), f => Assert.Equal(f.Value, now[f.Key]));
        var versions = await edition.SectionService.File!.ListVersionsAsync(now[Sections]);
        Assert.Contains(versions.Versions, v => v.Entries == 1 && v.CanRestore);
        Assert.True((await edition.AddAsync("After")).Succeeded);
        Assert.Equal(["A", "New 1", "New 2", "After"], (await new Edition(files, Installer).LoadAsync()).SectionNames);
    }

    [Theory]
    [InlineData("library")]
    [InlineData("note")]
    [InlineData("cancel")]
    public async Task AFailedWayBackLeavesTheEarlierStateAsItWas(string obstacle)
    {
        var (edition, files) = await Ready();
        await edition.ChangeAsync(Chosen); await edition.AddAsync("New");
        var preview = await edition.Folder.InspectAsync(Shared); var earlier = Below(files, Shared);
        using var cancel = new CancellationTokenSource(); int writes = 0;
        files.BeforeWrite = (path, _, _) =>
        {
            if (path == Path.Combine(Shared, obstacle == "note" ? LibraryFolder.NoteName : Sections) && writes++ == 0)
            {
                if (obstacle == "cancel") cancel.Cancel(); else throw new IOException("Injected write failure.");
            }
            return Task.CompletedTask;
        };

        await Assert.ThrowsAnyAsync<Exception>(() => edition.Folder.ChangeAsync(preview, cancel.Token));

        files.BeforeWrite = null;
        Assert.Equal(earlier.OrderBy(f => f.Key), Below(files, Shared).Where(f => f.Key != LibraryFolder.MarkName).OrderBy(f => f.Key));
        Assert.Equal(Chosen, edition.Folder.Current);
        Assert.Equal(["A", "New"], (await new Edition(files, Installer).LoadAsync()).SectionNames);
    }

    [Theory]
    [InlineData("changed there too")]
    [InlineData("versions lost here")]
    [InlineData("same version, other bytes")]
    public async Task AStateThatIsNotCertainlyAnEarlierOneIsShownForComparisonAndNeverReplaced(string why)
    {
        var (edition, files) = await Ready();
        await edition.ChangeAsync(Chosen);
        foreach (string name in new[] { "New 1", "New 2" }) await edition.AddAsync(name);
        var names = new LibraryVersionNames(Path.Combine(Shared, Sections));
        string latest = Below(files, Shared).Keys.Where(k => k.StartsWith(Path.Combine("Backups", "section-library"), StringComparison.Ordinal)).Max(StringComparer.Ordinal)!;
        switch (why)
        {
            case "changed there too":
                byte[] other = SectionBytes("A", "Theirs");
                files.Data[Path.Combine(Shared, Sections)] = other;
                files.Data[names.PathOf(names.Name(3, new DateTime(2026, 12, 5, 0, 0, 0, DateTimeKind.Utc), LibraryVersionNames.Checksum(other), LibraryVersionReason.Saved, false, packed: false))] = other;
                break;
            case "versions lost here": files.Data.TryRemove(Path.Combine(Chosen, latest), out _); break;
            default: files.Data[Path.Combine(Chosen, latest)] = SectionBytes("Altered"); break;
        }
        var there = Below(files, Shared);

        var preview = await edition.Folder.InspectAsync(Shared);

        Assert.Equal(LibraryFolderStep.UseTarget, preview.Sections);
        var difference = Assert.Single(preview.Differences);
        Assert.True(difference.IsSections);
        Assert.Equal((why == "changed there too" ? 2 : 1, 3), (difference.There.Entries, difference.Here.Entries));
        Assert.Equal(new DateTime(2026, 12, why == "changed there too" ? 5 : 2, why == "changed there too" ? 0 : 8, 0, 0, DateTimeKind.Utc), difference.There.SavedUtc);
        Assert.NotNull(difference.Here.SavedUtc);
        await edition.ChangeAsync(Shared);
        AssertUnchanged(there.Where(f => f.Key != LibraryFolder.NoteName).ToDictionary(), files, Shared);
    }

    [Fact]
    public async Task ALaterStateInTheTargetIsUsedWithoutAQuestion()
    {
        var (edition, files) = await Ready(); var earlier = Below(files, Shared);
        await edition.ChangeAsync(Chosen); await edition.AddAsync("New");
        // The note is lost, so SpanDraft is back at the earlier state in the shared folder.
        files.Data.TryRemove(Path.Combine(Shared, LibraryFolder.NoteName), out _);
        var again = await new Edition(files, Installer).LoadAsync(); Assert.Equal(["A"], again.SectionNames);
        var preview = await again.Folder.InspectAsync(Chosen);
        Assert.Equal(LibraryFolderStep.UseTarget, preview.Sections); Assert.Empty(preview.Differences);
        await again.ChangeAsync(Chosen);
        Assert.Equal(["A", "New"], again.SectionNames); AssertUnchanged(earlier, files, Shared);
    }

    [Fact]
    public async Task OnlyAChangeByTheUserReplacesAnEarlierState()
    {
        // The data area of an edition went on from the state that the shared folder has.
        var files = Before(Shared, SectionBytes("A"));
        foreach (var (path, content) in Below(files, Shared)) files.Data[Path.Combine(Installer, path)] = content;
        byte[] later = SectionBytes("A", "Later"); var names = new LibraryVersionNames(Path.Combine(Installer, Sections));
        files.Data[Path.Combine(Installer, Sections)] = later;
        files.Data[names.PathOf(names.Name(3, new DateTime(2026, 12, 3, 0, 0, 0, DateTimeKind.Utc), LibraryVersionNames.Checksum(later), LibraryVersionReason.Saved, false))] = LibraryVersionPacking.Pack(later);
        var shared = Below(files, Shared);
        var edition = await new Edition(files, Installer).LoadAsync();
        Assert.Equal(["A"], edition.SectionNames); AssertUnchanged(shared, files, Shared); Assert.Equal(Installer, edition.Folder.LeftBehind);
    }

    // ---- what is found in the chosen folder -------------------------------------------------------------------------

    [Theory]
    [InlineData("damaged", LibraryFolderProblem.Damaged)]
    [InlineData("incomplete", LibraryFolderProblem.Damaged)]
    [InlineData("foreign", LibraryFolderProblem.ForeignFormat)]
    [InlineData("newer", LibraryFolderProblem.NewerVersion)]
    public async Task ALibraryThatCannotBeUsedNeverTakesThePlaceOfOneWithContent(string state, LibraryFolderProblem expected)
    {
        foreach (bool sections in new[] { true, false })
        {
            var (edition, files) = await Ready();
            string name = sections ? Sections : Materials; var names = new LibraryVersionNames(Path.Combine(Chosen, name));
            byte[] intact = sections ? SectionBytes("X") : MaterialBytes("X");
            if (state == "incomplete") files.Data[names.PathOf(names.Name(1, new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc), LibraryVersionNames.Checksum(intact), LibraryVersionReason.Saved, false, packed: false))] = intact;
            else files.Data[Path.Combine(Chosen, name)] = state switch
            {
                "damaged" => Encoding.UTF8.GetBytes("{"),
                "foreign" => Encoding.UTF8.GetBytes("""{"format":"Other","formatVersion":1}"""),
                _ => Encoding.UTF8.GetBytes(System.Text.RegularExpressions.Regex.Replace(Encoding.UTF8.GetString(intact), "(\"formatVersion\":\\s*)\\d+", "${1}99"))
            };
            var before = Below(files, Chosen);

            var preview = await edition.Folder.InspectAsync(Chosen);

            Assert.Equal((expected, sections), (preview.Problem, preview.ProblemIsInSections));
            await Assert.ThrowsAsync<ArgumentException>(() => edition.Folder.ChangeAsync(preview, Token));
            Assert.Equal(before.Keys.Order(), Below(files, Chosen).Keys.Order()); Assert.Equal(Shared, edition.Folder.Current);
        }
    }

    [Fact]
    public async Task WithoutOwnContentADamagedLibraryCanBeAttachedToRestoreIt()
    {
        var files = new Files(); files.Directories.Add(Chosen);
        var edition = await new Edition(files, Installer).LoadAsync();
        Add(files, Chosen, SectionBytes("Kept")); files.Data[Path.Combine(Chosen, Sections)] = Encoding.UTF8.GetBytes("{");
        await edition.ChangeAsync(Chosen);
        Assert.Equal(LibraryFailureKind.Damaged, edition.SectionService.State.Failure!.Kind);
        Assert.NotNull((await edition.SectionService.File!.FindOfferAsync(files.Content(Path.Combine(Chosen, Sections)))).Offered);
    }

    [Fact]
    public async Task ACopyThatDoesNotFitIsRefusedBeforeAnythingIsCopied()
    {
        var (edition, files) = await Ready();
        long size = Below(files, Shared).Where(f => f.Key != LibraryFolder.MovedName).Sum(f => (long)f.Value.Length);
        files.AvailableSpace = size + 1024 * 1024 - 1;
        Assert.Equal(LibraryFolderProblem.NoSpace, (await edition.Folder.InspectAsync(Chosen)).Problem);
        Assert.Empty(Below(files, Chosen));
        files.AvailableSpace++;
        Assert.Equal(LibraryFolderProblem.None, (await edition.Folder.InspectAsync(Chosen)).Problem);
        // Nothing is copied to a folder that has both libraries already.
        await edition.ChangeAsync(Chosen); await edition.ChangeAsync(Shared); files.AvailableSpace = 0;
        Assert.Equal(LibraryFolderProblem.None, (await edition.Folder.InspectAsync(Chosen)).Problem);
        // Not even a probe fits.
        files.FailWritePrefix = Chosen;
        Assert.Equal(LibraryFolderProblem.NoSpace, (await edition.Folder.InspectAsync(Chosen)).Problem);
    }

    [Fact]
    public async Task AFolderThatIsGoneSinceItWasExaminedIsNotCreatedAgain()
    {
        var (edition, files) = await Ready(); var preview = await edition.Folder.InspectAsync(Chosen);
        files.Directories.Remove(Chosen);
        await Assert.ThrowsAsync<LibraryFolderUnavailableException>(() => edition.Folder.ChangeAsync(preview, Token));
        Assert.Empty(Below(files, Chosen)); Assert.Equal(Shared, edition.Folder.Current); Assert.True((await edition.AddAsync("Still here")).Succeeded);
    }

    [Fact]
    public async Task AnotherLibraryInTheTargetIsAttachedAndNeverOverwritten()
    {
        var (edition, files) = await Ready();
        Add(files, Chosen, SectionBytes("Theirs")); var theirs = Below(files, Chosen); var ours = Below(files, Shared);
        var preview = await edition.Folder.InspectAsync(Chosen);
        // The library the target lacks is brought along; the one it has is used.
        Assert.Equal((LibraryFolderStep.Copy, LibraryFolderStep.UseTarget), (preview.Materials, preview.Sections));
        // The user sees what would take the place of what.
        Assert.Equal(new LibraryFolderDifference(true, new(1, new DateTime(2026, 12, 2, 8, 0, 0, DateTimeKind.Utc)), new(1, new DateTime(2026, 12, 2, 8, 0, 0, DateTimeKind.Utc))), Assert.Single(preview.Differences));
        await edition.ChangeAsync(Chosen);
        Assert.Equal(["Theirs"], edition.SectionNames); Assert.Single(edition.MaterialService.State.Snapshot!.All);
        AssertUnchanged(theirs, files, Chosen); AssertUnchanged(ours, files, Shared);
    }

    [Theory]
    [InlineData("copy")]
    [InlineData("mark")]
    [InlineData("note")]
    [InlineData("cancel")]
    [InlineData("changed")]
    public async Task AChangeThatDoesNotSucceedLeavesTheFolderInUse(string obstacle)
    {
        var (edition, files) = await Ready(); var before = Below(files, Shared);
        var preview = await edition.Folder.InspectAsync(Chosen);
        using var cancel = new CancellationTokenSource();
        switch (obstacle)
        {
            case "copy": files.FailWritePath = Path.Combine(Chosen, Sections); break;
            case "mark": files.FailWritePath = Path.Combine(Chosen, LibraryFolder.MarkName); break;
            case "note": files.FailWritePath = Path.Combine(Shared, LibraryFolder.NoteName); break;
            case "cancel": files.BeforeWrite = (path, _, _) => { if (path == Path.Combine(Chosen, Sections)) cancel.Cancel(); return Task.CompletedTask; }; break;
            default: files.Data[Path.Combine(Chosen, Sections)] = SectionBytes("Appeared"); break;
        }

        await Assert.ThrowsAnyAsync<Exception>(() => edition.Folder.ChangeAsync(preview, cancel.Token));

        files.FailWritePath = null; files.BeforeWrite = null;
        AssertUnchanged(before, files, Shared); Assert.False(files.Data.ContainsKey(Path.Combine(Shared, LibraryFolder.NoteName)));
        // What was copied is removed again; what someone else put there stays.
        Assert.Equal(obstacle switch { "changed" => [Sections], "note" => [LibraryFolder.MarkName], _ => Array.Empty<string>() }, Below(files, Chosen).Keys);
        Assert.True((await edition.AddAsync("Still here")).Succeeded);
        Assert.Equal(["A", "Still here"], (await new Edition(files, Installer).LoadAsync()).SectionNames);
    }

    [Fact]
    public async Task AnInstanceThatDoesNotKnowOfTheChangeWritesNothingToThePreviousFolder()
    {
        var (edition, files) = await Ready();
        var other = await new Edition(files, Store).LoadAsync();
        await edition.ChangeAsync(Chosen); var before = Below(files, Shared);

        Assert.Equal(LibraryConflictKind.FileChanged, (await other.AddAsync("Lost")).Conflict);
        Assert.True(other.SectionService.State.IsOutdated);
        AssertUnchanged(before, files, Shared); Assert.Equal(before.Count, Below(files, Shared).Count);
        await other.ReloadAsync();
        Assert.True((await other.AddAsync("Kept")).Succeeded);
        await edition.ReloadAsync(); Assert.Equal(["A", "Kept"], edition.SectionNames);
    }

    // ---- the agreement belongs to what was examined -----------------------------------------------------------------

    /// <summary>One library with one version, always of the same time: only the content tells two of them apart.</summary>
    private static void Put(Files files, string folder, params string[] names)
    {
        var library = new LibraryVersionNames(Path.Combine(folder, Sections)); byte[] content = SectionBytes(names);
        foreach (string version in files.FilesIn(library.Directory)) files.Data.TryRemove(version, out _);
        files.Data[library.PathOf(library.Name(1, new DateTime(2026, 12, 1, 8, 0, 0, DateTimeKind.Utc), LibraryVersionNames.Checksum(content), LibraryVersionReason.Saved, false, packed: false))] = content;
        files.Data[Path.Combine(folder, Sections)] = content;
    }

    /// <summary>The user examined <see cref="Chosen"/>; the sections there take the place of the ones in use, if there are any.</summary>
    private static async Task<(Edition Edition, Edition Other, Files Files, LibraryFolderPreview Preview)> Examined(params string[] mine)
    {
        var files = new Files(); files.Directories.Add(Chosen); files.Directories.Add(TestPath("elsewhere"));
        if (mine.Length > 0) Put(files, Shared, mine);
        Put(files, Chosen, "Theirs");
        var (edition, other) = (await new Edition(files, Shared).LoadAsync(), await new Edition(files, Shared).LoadAsync());
        var preview = await edition.Folder.InspectAsync(Chosen);
        Assert.Equal((LibraryFolderStep.UseTarget, mine.Length > 0 ? 1 : 0), (preview.Sections, preview.Differences.Count));
        return (edition, other, files, preview);
    }

    private static async Task Intervene(string what, Edition other, Files files)
    {
        switch (what)
        {
            case "a conflict appears": case "the own library goes on": Assert.True((await other.AddAsync("Meanwhile")).Succeeded); break;
            case "both change": Assert.True((await other.AddAsync("Meanwhile")).Succeeded); Put(files, Chosen, "Theirs", "Theirs 2"); break;
            case "other entries here, as many": Put(files, Shared, "Another"); break;
            case "other entries there, as many": Put(files, Chosen, "Another"); break;
            case "the other library goes on": Put(files, Chosen, "Theirs", "Theirs 2"); break;
            case "the other library is of a newer version":
                files.Data[Path.Combine(Chosen, Sections)] = Encoding.UTF8.GetBytes(System.Text.RegularExpressions.Regex.Replace(Encoding.UTF8.GetString(SectionBytes("X")), "(\"formatVersion\":\\s*)\\d+", "${1}99")); break;
            default: await other.ChangeAsync(TestPath("elsewhere")); break;
        }
    }

    public static TheoryData<string, bool> Interventions => new()
    {
        { "a conflict appears", false }, { "both change", false }, { "the other library is of a newer version", false }, { "another folder was chosen", false },
        { "the own library goes on", true }, { "both change", true }, { "other entries here, as many", true }, { "other entries there, as many", true },
        { "the other library goes on", true }, { "another folder was chosen", true },
    };

    [Theory, MemberData(nameof(Interventions))]
    public async Task AnAgreementDoesNotHoldForAnotherStateOfTheLibraries(string what, bool agreedToDifference)
    {
        var (edition, other, files, preview) = await Examined(agreedToDifference ? ["Mine"] : []);
        await Intervene(what, other, files);
        var before = files.Data.ToDictionary();

        Assert.False((await edition.Folder.InspectAsync(Chosen)).HasSameEffect(preview));
        await Assert.ThrowsAsync<LibraryFolderChangedException>(() => edition.Folder.ChangeAsync(preview, Token));

        // Neither a library, a version nor the note about the folder is another one.
        Assert.Equal(before.OrderBy(f => f.Key), files.Data.OrderBy(f => f.Key));
        await edition.ReloadAsync();
        Assert.Equal(other.Folder.Current, edition.Folder.Current); Assert.True((await edition.AddAsync("Still usable")).Succeeded);
    }

    [Theory, MemberData(nameof(Interventions))]
    public async Task AChangeThatWaitsForTheWritersFindsWhatTheyLeft(string what, bool agreedToDifference)
    {
        var (edition, other, files, preview) = await Examined(agreedToDifference ? ["Mine"] : []);
        // The change passed everything before the locks and waits for the last of them.
        var waiting = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously); var go = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        files.BeforeLock = _ => { files.BeforeLock = null; waiting.TrySetResult(); return go.Task; };
        var changing = edition.Folder.ChangeAsync(preview, Token);
        await waiting.Task.WaitAsync(TimeSpan.FromSeconds(30), Token);
        await Intervene(what, other, files);
        var before = files.Data.ToDictionary();
        go.SetResult();

        await Assert.ThrowsAsync<LibraryFolderChangedException>(() => changing);
        Assert.Equal(before.OrderBy(f => f.Key), files.Data.OrderBy(f => f.Key));
    }

    [Theory]
    [InlineData("nothing")]
    [InlineData("the library there goes on")]
    [InlineData("the library to copy goes on")]
    [InlineData("an old version is cleaned up")]
    public async Task AnAgreementHoldsAsLongAsNothingElseIsToBeDecided(string what)
    {
        bool empty = what == "the library there goes on", copies = what == "the library to copy goes on";
        var (edition, other, files, preview) = await Examined(empty ? [] : ["Mine"]);
        if (copies)
        {
            foreach (string path in Below(files, Chosen).Keys) files.Data.TryRemove(Path.Combine(Chosen, path), out _);
            preview = await edition.Folder.InspectAsync(Chosen); Assert.Equal(LibraryFolderStep.Copy, preview.Sections);
        }
        if (empty) Put(files, Chosen, "Theirs", "Theirs 2");
        if (copies) Assert.True((await other.AddAsync("Meanwhile")).Succeeded);
        if (what == "an old version is cleaned up")
        {
            Assert.True((await other.AddAsync("Meanwhile")).Succeeded); preview = await edition.Folder.InspectAsync(Chosen);
            files.Data.TryRemove(files.FilesIn(other.SectionService.File!.VersionsDirectory)[0], out _);
        }

        Assert.True((await edition.Folder.InspectAsync(Chosen)).HasSameEffect(preview));
        await edition.Folder.ChangeAsync(preview, Token); await edition.ReloadAsync();

        Assert.Equal(Chosen, edition.Folder.Current);
        Assert.Equal(empty ? ["Theirs", "Theirs 2"] : copies ? ["Mine", "Meanwhile"] : ["Theirs"], edition.SectionNames);
    }

    [Fact]
    public async Task TheFolderInUseIsAgreedToEvenIfItCouldNotBeReachedBefore()
    {
        var (edition, _, files, _) = await Examined("Mine");
        await edition.ChangeAsync(TestPath("elsewhere")); Assert.True((await edition.AddAsync("New")).Succeeded);
        string mark = Path.Combine(TestPath("elsewhere"), LibraryFolder.MarkName); Assert.True(files.Data.TryRemove(mark, out var marked));
        var preview = await edition.Folder.InspectAsync(Chosen);
        Assert.Equal((LibraryFolderStep.UseTarget, 0), (preview.Sections, preview.Differences.Count));
        // The drive is connected again: its entries would no longer be shown.
        files.Data[mark] = marked!;
        await Assert.ThrowsAsync<LibraryFolderChangedException>(() => edition.Folder.ChangeAsync(preview, Token));
        await edition.ReloadAsync(); Assert.Equal(["Mine", "New"], edition.SectionNames);
    }

    [Fact]
    public async Task OfTwoChangesAwayFromAnUnreachableFolderTheSecondFindsTheFirst()
    {
        // The folder in use cannot be locked, so only the lock of the note keeps the two apart.
        var (edition, other, files, _) = await Examined("Mine"); string elsewhere = TestPath("elsewhere"), third = TestPath("third"); files.Directories.Add(third);
        await edition.ChangeAsync(third); files.Data.TryRemove(Path.Combine(third, LibraryFolder.MarkName), out _);
        var (first, second) = (await edition.Folder.InspectAsync(Chosen), await other.Folder.InspectAsync(elsewhere));
        Task? overlapping = null;
        // The first one decided everything already and is about to note its folder.
        files.BeforeWrite = async (path, _, _) =>
        {
            if (path != Path.Combine(Chosen, LibraryFolder.MarkName)) return;
            files.BeforeWrite = null;
            overlapping = Task.Run(() => other.Folder.ChangeAsync(second, Token));
            await Task.WhenAny(overlapping, Task.Delay(100));
        };

        await edition.Folder.ChangeAsync(first, Token);

        await Assert.ThrowsAsync<LibraryFolderChangedException>(() => overlapping!);
        await other.ReloadAsync(); Assert.Equal(Chosen, other.Folder.Current); Assert.Equal(["Theirs"], other.SectionNames);
    }

    [Fact]
    public async Task AChangeThatWaitsFindsThatTheDataAreaWasMigratedMeanwhile()
    {
        var (edition, files) = await FellBack(); var preview = await edition.Folder.InspectAsync(Chosen); Edition? migrated = null;
        files.BeforeLock = async path =>
        {
            if (!path.StartsWith(Installer, StringComparison.Ordinal)) return;
            files.BeforeLock = null;
            migrated = await new Edition(files, Installer).LoadAsync(); Assert.True((await migrated.AddAsync("New")).Succeeded);
        };

        await Assert.ThrowsAsync<LibraryFolderChangedException>(() => edition.Folder.ChangeAsync(preview, Token));

        Assert.Equal(Shared, migrated!.Folder.Current); Assert.Empty(Below(files, Chosen));
        await edition.ReloadAsync(); Assert.Equal(["A", "New"], edition.SectionNames);
    }

    // ---- the wanted folder is in use already ------------------------------------------------------------------------

    /// <summary>Guards against a change that waits for itself; a passing one never gets near it.</summary>
    private static async Task ChangeInTime(LibraryFolder folder, LibraryFolderPreview preview)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(Token);
        limit.CancelAfter(TimeSpan.FromSeconds(10));
        await folder.ChangeAsync(preview, limit.Token);
    }

    /// <summary>
    /// Two instances with the libraries in one folder and the folder both are about to choose. The data area is the shared
    /// folder or a separate one; the folder left is the shared or a chosen one, the folder wanted a chosen or the shared one.
    /// </summary>
    private static async Task<(Edition First, Edition Second, Files Files, string Target)> SameWish(string area)
    {
        string local = area == "one area" ? Shared : Installer, target = area == "back to shared" ? Shared : Chosen;
        var files = Before(local, SectionBytes("A"), MaterialBytes("M")); files.Directories.Add(Chosen);
        string elsewhere = TestPath("elsewhere"); files.Directories.Add(elsewhere);
        var first = await new Edition(files, local).LoadAsync();
        if (area is "chosen before" or "back to shared") await first.ChangeAsync(elsewhere);
        if (area == "back to shared") Assert.True((await first.AddAsync("Later")).Succeeded);
        return (first, await new Edition(files, local).LoadAsync(), files, target);
    }

    [Theory]
    [InlineData("one area")]
    [InlineData("separate areas")]
    [InlineData("chosen before")]
    [InlineData("back to shared")]
    public async Task AChangeThatAnotherInstanceMadeAlreadyIsFulfilledWithoutTouchingAnything(string area)
    {
        var (first, second, files, target) = await SameWish(area);
        var (mine, theirs) = (await first.Folder.InspectAsync(target), await second.Folder.InspectAsync(target));
        await ChangeInTime(first.Folder, mine);
        var before = files.Data.ToDictionary(); int writes = files.Writes.Count, versions = files.VersionWrites.Count;

        await ChangeInTime(second.Folder, theirs);

        Assert.Equal(target, second.Folder.Current);
        Assert.Equal(before.OrderBy(f => f.Key), files.Data.OrderBy(f => f.Key));
        Assert.Equal((writes, versions), (files.Writes.Count, files.VersionWrites.Count));
        // Every lock is free again, and both go on in the folder.
        await second.ReloadAsync(); await first.ReloadAsync();
        Assert.True((await second.AddAsync("Second")).Succeeded); Assert.True((await second.MaterialService.AddAsync(MaterialEntry("Second"))).Succeeded);
        await ChangeInTime(second.Folder, await second.Folder.InspectAsync(TestPath("elsewhere")));
    }

    [Theory]
    [InlineData("one area")]
    [InlineData("separate areas")]
    [InlineData("chosen before")]
    [InlineData("back to shared")]
    public async Task TwoOverlappingChangesToOneFolderBothSucceedAndCopyOnce(string area)
    {
        var (first, second, files, target) = await SameWish(area);
        var (mine, theirs) = (await first.Folder.InspectAsync(target), await second.Folder.InspectAsync(target));
        Task? overlapping = null;
        // The first one decided everything already and is about to note the folder.
        files.BeforeWrite = async (path, _, _) =>
        {
            if (path != Path.Combine(Shared, LibraryFolder.NoteName)) return;
            files.BeforeWrite = null;
            overlapping = Task.Run(() => ChangeInTime(second.Folder, theirs));
            await Task.WhenAny(overlapping, Task.Delay(100));
        };

        await ChangeInTime(first.Folder, mine);
        await overlapping!;

        Assert.Equal((target, target), (first.Folder.Current, second.Folder.Current));
        await second.ReloadAsync();
        Assert.Equal(area == "back to shared" ? ["A", "Later"] : ["A"], second.SectionNames);
        Assert.Equal(area == "back to shared" ? 3 : 2, (await second.SectionService.ListVersionsAsync()).Versions.Count);
    }

    [Theory]
    [InlineData("gone")]
    [InlineData("another")]
    public async Task AFolderThatIsInUseButNotTheSameAnyMoreIsNoFulfilledChange(string mark)
    {
        var (first, second, files, target) = await SameWish("separate areas");
        var (mine, theirs) = (await first.Folder.InspectAsync(target), await second.Folder.InspectAsync(target));
        await ChangeInTime(first.Folder, mine);
        string path = Path.Combine(target, LibraryFolder.MarkName);
        if (mark == "gone") files.Data.TryRemove(path, out _);
        else files.Data[path] = Encoding.UTF8.GetBytes("""{"format":"SpanDraft.LibraryFolder","formatVersion":1,"id":"other"}""");
        var before = files.Data.ToDictionary();

        await Assert.ThrowsAsync<LibraryFolderChangedException>(() => ChangeInTime(second.Folder, theirs));

        Assert.Equal(before.OrderBy(f => f.Key), files.Data.OrderBy(f => f.Key));
    }

    // ---- an instance that does not know of a change yet --------------------------------------------------------------

    /// <summary>
    /// Two running instances of one edition with the libraries in the same folder; the second one then changes the folder.
    /// The data area is the shared folder itself, a separate one, or a separate one that the user chose as the folder.
    /// </summary>
    private static async Task<(Edition Stale, Edition Changing, Files Files, string Previous)> TwoInstances(string area)
    {
        string local = area == "same" ? Shared : Installer, previous = area == "chosen" ? Installer : Shared;
        var files = Before(area == "chosen" ? Shared : local, SectionBytes("A"), MaterialBytes("M"));
        files.Directories.Add(Chosen); files.Directories.Add(Installer);
        if (area == "chosen") await (await new Edition(files, local).LoadAsync()).ChangeAsync(Installer);
        var stale = await new Edition(files, local).LoadAsync();
        // Enough saves for a cleanup that would remove something.
        for (int i = 1; i <= 13; i++) Assert.True((await stale.AddAsync($"Early {i}")).Succeeded);
        var changing = await new Edition(files, local).LoadAsync();
        foreach (var edition in new[] { stale, changing })
        { Assert.Equal(previous, edition.Folder.Current); Assert.Equal(Path.Combine(previous, Sections), edition.SectionService.File!.Path); }
        return (stale, changing, files, previous);
    }

    [Theory]
    [InlineData("same")]
    [InlineData("separate")]
    [InlineData("chosen")]
    public async Task AStaleInstanceWritesNothingToThePreviousFolderAndGoesOnInTheActiveOneAfterAReload(string area)
    {
        var (stale, changing, files, previous) = await TwoInstances(area);
        await changing.ChangeAsync(Chosen);
        var before = Below(files, previous); var active = Below(files, Chosen);

        Assert.Equal(LibraryConflictKind.FileChanged, (await stale.AddAsync("Lost")).Conflict);
        Assert.Equal(LibraryConflictKind.FileChanged, (await stale.MaterialService.AddAsync(MaterialEntry("Lost"))).Conflict);

        Assert.True(stale.SectionService.State.IsOutdated); Assert.True(stale.MaterialService.State.IsOutdated);
        // The other ways to replace the file are refused alike, and no hold is created there.
        foreach (var file in new[] { stale.SectionService.File!, stale.MaterialService.File! })
        {
            byte[] current = files.Content(file.Path)!;
            foreach (var kind in new[] { LibraryWriteKind.Restore, LibraryWriteKind.Repair, LibraryWriteKind.StartEmpty })
                await Assert.ThrowsAsync<LibraryFileChangedException>(() => file.WriteAsync(new(kind, current, current), Token));
            Assert.Null(await file.HoldVersionsAsync());
        }
        Assert.Equal(before.OrderBy(f => f.Key), Below(files, previous).OrderBy(f => f.Key));
        Assert.Equal(active.OrderBy(f => f.Key), Below(files, Chosen).OrderBy(f => f.Key));

        await stale.ReloadAsync();
        Assert.Equal(Path.Combine(Chosen, Sections), stale.SectionService.File!.Path); Assert.Equal(Path.Combine(Chosen, Materials), stale.MaterialService.File!.Path);
        Assert.True((await stale.AddAsync("Kept")).Succeeded); Assert.True((await stale.MaterialService.AddAsync(MaterialEntry("Kept"))).Succeeded);
        await changing.ReloadAsync();
        Assert.Contains("Kept", changing.SectionNames); Assert.Contains(changing.MaterialService.State.Snapshot!.All, m => m.Name == "Kept");
        Assert.Equal(before.OrderBy(f => f.Key), Below(files, previous).OrderBy(f => f.Key));
    }

    [Theory]
    [InlineData("same")]
    [InlineData("separate")]
    [InlineData("chosen")]
    public async Task AStaleInstanceCleansUpNothingInThePreviousFolder(string area)
    {
        var (stale, changing, files, previous) = await TwoInstances(area);
        await changing.ChangeAsync(Chosen);
        var before = Below(files, previous);

        Assert.Equal(LibraryMaintenanceOutcome.Blocked, await stale.SectionService.File!.MaintainAsync(Token));
        Assert.Equal(LibraryMaintenanceOutcome.Blocked, await stale.MaterialService.File!.MaintainAsync(Token));

        Assert.Equal(before.OrderBy(f => f.Key), Below(files, previous).OrderBy(f => f.Key));
        // There was something to remove: in the folder in use the same cleanup removes it.
        await stale.ReloadAsync();
        Assert.Equal(LibraryMaintenanceOutcome.Done, await stale.SectionService.File!.MaintainAsync(Token));
    }

    /// <summary>An instance whose migration failed, so that it goes on with the libraries of its data area.</summary>
    private static async Task<(Edition Edition, Files Files)> FellBack()
    {
        var files = Before(Installer, SectionBytes("A"), MaterialBytes("M"));
        files.Directories.Add(Chosen); files.FailWritePrefix = Path.Combine(Shared, Sections);
        var edition = await new Edition(files, Installer).LoadAsync();
        Assert.Equal(Path.Combine(Installer, Sections), edition.SectionService.File!.Path);
        files.FailWritePrefix = null;
        return (edition, files);
    }

    [Fact]
    public async Task AfterAFailedMigrationTheDataAreaStaysFullyUsable()
    {
        var (edition, files) = await FellBack();
        for (int i = 1; i <= 13; i++) Assert.True((await edition.AddAsync($"Meanwhile {i}")).Succeeded);
        Assert.True((await edition.MaterialService.AddAsync(MaterialEntry("Meanwhile"))).Succeeded);
        await using (var hold = await edition.SectionService.File!.HoldVersionsAsync()) Assert.NotNull(hold);
        Assert.Equal(LibraryMaintenanceOutcome.Done, await edition.SectionService.File!.MaintainAsync(Token));
        Assert.Empty(Below(files, Shared));
    }

    [Fact]
    public async Task TheDataAreaIsNoLongerWrittenOnceAnotherInstanceMigratedIt()
    {
        var (stale, files) = await FellBack();
        var migrating = await new Edition(files, Installer).LoadAsync();
        Assert.Equal(Path.Combine(Shared, Sections), migrating.SectionService.File!.Path);
        Assert.True((await migrating.AddAsync("New")).Succeeded);
        var before = Below(files, Installer);

        Assert.Equal(LibraryConflictKind.FileChanged, (await stale.AddAsync("Lost")).Conflict);
        Assert.Equal(LibraryMaintenanceOutcome.Blocked, await stale.SectionService.File!.MaintainAsync(Token));
        Assert.Equal(before.OrderBy(f => f.Key), Below(files, Installer).OrderBy(f => f.Key));

        await stale.ReloadAsync();
        Assert.Equal(["A", "New"], stale.SectionNames); Assert.True((await stale.AddAsync("Kept")).Succeeded);
        Assert.Null(stale.Folder.LeftBehind);
    }

    [Fact]
    public async Task ASaveDuringTheMigrationByAnotherInstanceIsNeverConfirmedAndLeftBehind()
    {
        var (stale, files) = await FellBack();
        Task<LibraryMutationResult>? saving = null;
        // The libraries are copied, and the migration is about to be noted.
        files.BeforeWrite = async (path, _, _) =>
        {
            if (path != Path.Combine(Installer, LibraryFolder.MovedName)) return;
            files.BeforeWrite = null;
            saving = Task.Run(() => stale.AddAsync("Lost"));
            await Task.WhenAny(saving, Task.Delay(100));
        };

        await new Edition(files, Installer).LoadAsync();

        Assert.Equal(LibraryConflictKind.FileChanged, (await saving!).Conflict);
        await stale.ReloadAsync(); Assert.Equal(["A"], stale.SectionNames);
    }

    [Fact]
    public async Task AFailedNoteAboutTheMigrationLeavesTheDataAreaInUse()
    {
        var files = Before(Installer, SectionBytes("A")); var before = Below(files, Installer);
        files.FailWritePath = Path.Combine(Installer, LibraryFolder.MovedName);
        var edition = await new Edition(files, Installer).LoadAsync();
        Assert.Equal(Path.Combine(Installer, Sections), edition.SectionService.File!.Path);
        AssertUnchanged(before, files, Installer); Assert.Empty(Below(files, Shared));
        Assert.True((await edition.AddAsync("Meanwhile")).Succeeded);
        files.FailWritePath = null; await edition.ReloadAsync();
        Assert.Equal((Shared, null), (edition.Folder.Current, edition.Folder.LeftBehind)); Assert.Equal(["A", "Meanwhile"], edition.SectionNames);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AFallbackEndsWithAChangeOfTheFolder(bool byAnother)
    {
        // Both instances fell back, and one of them moves the libraries of the data area to another folder.
        var (stale, files) = await FellBack();
        files.FailWritePrefix = Path.Combine(Shared, Sections);
        var changing = byAnother ? await new Edition(files, Installer).LoadAsync() : stale;
        await changing.Folder.ChangeAsync(await changing.Folder.InspectAsync(Chosen), Token);
        var before = Below(files, Installer);

        Assert.Equal(LibraryConflictKind.FileChanged, (await stale.AddAsync("Lost")).Conflict);
        Assert.Equal(before.OrderBy(f => f.Key), Below(files, Installer).OrderBy(f => f.Key));
        await stale.ReloadAsync();
        Assert.Equal(Path.Combine(Chosen, Sections), stale.SectionService.File!.Path); Assert.True((await stale.AddAsync("Kept")).Succeeded);
    }

    [Fact]
    public async Task AFallbackThatCannotBeConfirmedChangesNothing()
    {
        // Whether the libraries of the data area were copied meanwhile cannot be read.
        var (edition, files) = await FellBack(); var before = files.Data.ToDictionary();
        files.BeforeRead = path => path == Path.Combine(Installer, LibraryFolder.MovedName) ? throw new UnauthorizedAccessException() : Task.CompletedTask;

        Assert.False((await edition.AddAsync("Unknown")).Succeeded);
        Assert.Equal(LibraryMaintenanceOutcome.Blocked, await edition.SectionService.File!.MaintainAsync(Token));
        Assert.Null(await edition.SectionService.File!.HoldVersionsAsync());
        Assert.Equal(LibraryFolderProblem.Unsuitable, (await edition.Folder.InspectAsync(Chosen)).Problem);

        files.BeforeRead = null;
        Assert.Equal(before.OrderBy(f => f.Key), files.Data.OrderBy(f => f.Key));
        Assert.True((await edition.AddAsync("Known again")).Succeeded);
    }

    [Fact]
    public async Task AChangeAfterAnEndedFallbackBringsAlongTheLibrariesInUse()
    {
        var (stale, files) = await FellBack();
        var migrating = await new Edition(files, Installer).LoadAsync();
        Assert.True((await migrating.AddAsync("New")).Succeeded);
        await stale.ChangeAsync(Chosen);
        Assert.Equal(["A", "New"], stale.SectionNames);
    }

    [Theory]
    [InlineData("shared")]
    [InlineData("backups")]
    [InlineData("missing")]
    [InlineData("read-only")]
    [InlineData("no atomic replacement")]
    public async Task AFolderThatCannotKeepLibrariesSafelyIsRefused(string kind)
    {
        var (edition, files) = await Ready();
        string target = kind switch { "shared" => Shared, "backups" => Path.Combine(Shared, "Backups", "section-library"), "missing" => TestPath("nowhere"), _ => Chosen };
        if (kind == "read-only") files.FailWritePrefix = Chosen;
        if (kind == "no atomic replacement") files.CorruptWritePrefix = Chosen;
        var preview = await edition.Folder.InspectAsync(target);
        Assert.Equal(kind switch { "shared" or "backups" => LibraryFolderProblem.InUse, "missing" => LibraryFolderProblem.Missing,
            "read-only" => LibraryFolderProblem.NotWritable, _ => LibraryFolderProblem.Unsuitable }, preview.Problem);
        await Assert.ThrowsAsync<ArgumentException>(() => edition.Folder.ChangeAsync(preview, Token));
    }

    // ---- a folder that is not there ---------------------------------------------------------------------------------

    [Theory]
    [InlineData("gone")]
    [InlineData("another folder")]
    [InlineData("note unreadable")]
    [InlineData("note broken")]
    [InlineData("note newer")]
    public async Task AFolderThatCannotBeReachedIsNoEmptyLibraryAndNothingIsCreated(string state)
    {
        var (edition, files) = await Ready();
        await edition.ChangeAsync(Chosen);
        var kept = Below(files, Chosen); string note = Path.Combine(Shared, LibraryFolder.NoteName); byte[] noted = files.Data[note];
        switch (state)
        {
            case "gone": foreach (string path in kept.Keys) files.Data.TryRemove(Path.Combine(Chosen, path), out _); break;
            case "another folder": files.Data[Path.Combine(Chosen, LibraryFolder.MarkName)] = Encoding.UTF8.GetBytes("""{ "format": "SpanDraft.LibraryFolder", "formatVersion": 1, "id": "other" }"""); break;
            case "note unreadable": files.BeforeRead = path => path == note ? throw new UnauthorizedAccessException() : Task.CompletedTask; break;
            case "note broken": files.Data[note] = Encoding.UTF8.GetBytes("{"); break;
            default: files.Data[note] = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(noted).Replace("\"formatVersion\": 1", "\"formatVersion\": 2", StringComparison.Ordinal)); break;
        }
        int count = files.Data.Count;

        // The running program refuses to write, and a new start shows the reason.
        Assert.False((await edition.AddAsync("Lost")).Succeeded);
        var next = await new Edition(files, Installer).LoadAsync();
        foreach (var failure in new[] { next.SectionService.State.Failure, next.MaterialService.State.Failure })
        { Assert.Equal(LibraryFailureKind.Access, failure!.Kind); Assert.IsType<LibraryFolderUnavailableException>(failure.Cause); }
        Assert.False(next.SectionService.CanMutate); Assert.False((await next.AddAsync("Lost")).Succeeded);
        Assert.Equal(count, files.Data.Count);

        // Once it is back, a reload is enough.
        files.BeforeRead = null; files.Data[note] = noted;
        foreach (var (path, content) in kept) files.Data[Path.Combine(Chosen, path)] = content;
        await next.ReloadAsync();
        Assert.Equal(["A"], next.SectionNames); Assert.True((await next.AddAsync("Again")).Succeeded);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AMovedFolderOrOneWithoutItsNoteCanBeAttachedAgain(bool noteLost)
    {
        var (edition, files) = await Ready();
        await edition.ChangeAsync(Chosen);
        Assert.True((await edition.AddAsync("B")).Succeeded);
        // The user moved the folder in the file manager, or everything but the folder is gone after a new installation.
        string moved = TestPath("moved"); files.Directories.Add(moved);
        foreach (var (path, content) in Below(files, Chosen)) { files.Data[Path.Combine(moved, path)] = content; files.Data.TryRemove(Path.Combine(Chosen, path), out _); }
        if (noteLost) foreach (string path in Below(files, Shared).Keys.Concat([])) files.Data.TryRemove(Path.Combine(Shared, path), out _);
        var before = Below(files, moved);
        var next = await new Edition(files, TestPath("fresh")).LoadAsync();

        var preview = await next.Folder.InspectAsync(moved);
        Assert.Equal((LibraryFolderProblem.None, LibraryFolderStep.UseTarget, LibraryFolderStep.UseTarget), (preview.Problem, preview.Materials, preview.Sections));
        await next.ChangeAsync(moved);

        Assert.Equal(["A", "B"], next.SectionNames); AssertUnchanged(before, files, moved);
    }

    // ---- a folder that became another one ---------------------------------------------------------------------------

    /// <summary>A chosen folder whose section library has more versions than the cleanup keeps.</summary>
    private static async Task<(Edition Edition, Files Files, LibraryFile File)> ReadyForCleanup()
    {
        var (edition, files) = await Ready();
        await edition.ChangeAsync(Chosen);
        var names = new LibraryVersionNames(Path.Combine(Chosen, Sections));
        foreach (string version in files.FilesIn(names.Directory)) files.Data.TryRemove(version, out _);
        for (int i = 1; i <= 13; i++)
        {
            byte[] content = SectionBytes($"V{i}");
            files.Data[names.PathOf(names.Name(i, new DateTime(2026, 12, 20, 12, i, 0, DateTimeKind.Utc), LibraryVersionNames.Checksum(content), LibraryVersionReason.Saved, false, packed: false))] = content;
            files.Data[Path.Combine(Chosen, Sections)] = content;
        }
        return (edition, files, (await edition.Folder.OpenSectionsAsync()).File);
    }

    private static void Invalidate(Files files, string how)
    {
        string mark = Path.Combine(Chosen, LibraryFolder.MarkName);
        if (how == "mark gone") files.Data.TryRemove(mark, out _);
        else if (how == "another mark") files.Data[mark] = Encoding.UTF8.GetBytes("""{ "format": "SpanDraft.LibraryFolder", "formatVersion": 1, "id": "other" }""");
        else files.Data.TryRemove(Path.Combine(Shared, LibraryFolder.NoteName), out _);
    }

    [Theory]
    [InlineData("mark gone")]
    [InlineData("another mark")]
    [InlineData("moved elsewhere")]
    public async Task TheCleanupTouchesNothingInAFolderThatIsNoLongerTheChosenOne(string how)
    {
        var (_, files, file) = await ReadyForCleanup();
        string mark = Path.Combine(Chosen, LibraryFolder.MarkName), note = Path.Combine(Shared, LibraryFolder.NoteName);
        byte[] marked = files.Data[mark], noted = files.Data[note];
        Invalidate(files, how);
        var before = Below(files, Chosen);

        Assert.Equal(LibraryMaintenanceOutcome.Blocked, await file.MaintainAsync(Token));
        Assert.Equal(before.OrderBy(f => f.Key), Below(files, Chosen).OrderBy(f => f.Key));

        // The same folder with its identifier is cleaned up as usual.
        files.Data[mark] = marked; files.Data[note] = noted;
        Assert.Equal(LibraryMaintenanceOutcome.Done, await file.MaintainAsync(Token));
        Assert.Equal(10, files.FilesIn(file.VersionsDirectory).Length);
    }

    [Theory]
    [InlineData("mark gone")]
    [InlineData("another mark")]
    [InlineData("moved elsewhere")]
    public async Task TheCleanupChecksTheFolderAgainRightBeforeEveryRemoval(string how)
    {
        // The folder changes at the last read before the first removal: when the newest-to-oldest comparison ends.
        var (_, files, file) = await ReadyForCleanup();
        string oldest = files.FilesIn(file.VersionsDirectory)[0]; int reads = 0;
        files.BeforeRead = path => { if (path == oldest && ++reads == 2) Invalidate(files, how); return Task.CompletedTask; };
        Assert.Equal(LibraryMaintenanceOutcome.Blocked, await file.MaintainAsync(Token));
        Assert.Equal(2, reads);
        Assert.Equal(13, files.FilesIn(file.VersionsDirectory).Length);

        // It changes during the removals: the ones that are left are not made.
        (_, files, file) = await ReadyForCleanup();
        files.BeforeDelete = _ => { Invalidate(files, how); return Task.CompletedTask; };
        Assert.Equal(LibraryMaintenanceOutcome.Blocked, await file.MaintainAsync(Token));
        Assert.Equal(12, files.FilesIn(file.VersionsDirectory).Length);
    }

    [Fact]
    public async Task ASaveChecksTheFolderAgainUnderItsLock()
    {
        var (edition, files, file) = await ReadyForCleanup();
        await edition.ReloadAsync();
        var held = await files.LockExclusiveAsync(file.Path, Token);
        var checkedOnce = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        string mark = Path.Combine(Chosen, LibraryFolder.MarkName);
        files.BeforeRead = path => { if (path == mark) checkedOnce.TrySetResult(); return Task.CompletedTask; };
        var saving = edition.AddAsync("Late");
        await checkedOnce.Task.WaitAsync(TimeSpan.FromSeconds(30), Token);
        // The save passed its first check and waits for the lock now or soon.
        await Task.Delay(50, Token);
        files.BeforeRead = null;
        Invalidate(files, "another mark");
        var before = Below(files, Chosen);
        await held.DisposeAsync();

        Assert.False((await saving).Succeeded);
        Assert.Equal(before.OrderBy(f => f.Key), Below(files, Chosen).OrderBy(f => f.Key));
    }

    [Fact]
    public async Task NoHoldIsCreatedInAFolderThatIsNotTheChosenOne()
    {
        var (_, files, file) = await ReadyForCleanup();
        await using (var hold = await file.HoldVersionsAsync()) Assert.NotNull(hold);
        Invalidate(files, "another mark");
        Assert.Null(await file.HoldVersionsAsync());
    }

    // ---- the target of an export ------------------------------------------------------------------------------------

    public static TheoryData<string, string> ManagedFiles()
    {
        var data = new TheoryData<string, string>();
        foreach (string folder in new[] { "shared", "chosen", "installer", "former" })
            foreach (string name in new[] { Sections, Materials, "SECTION-LIBRARY.JSON", LibraryFolder.MarkName, LibraryFolder.NoteName, LibraryFolder.MovedName,
                ".section-library.json.lock", ".library-location.json.lock", ".material-library.json.restore", "Backups", "Backups/section-library", "Backups/section-library/x.json", "Backups/material-library/x.json" })
                data.Add(folder, name);
        // The data area holds more than the libraries.
        foreach (string name in new[] { "settings.json", "recent-projects.json", "instance.json", "Recovery/x.json", "new.json" }) data.Add("installer", name);
        return data;
    }

    [Theory]
    [MemberData(nameof(ManagedFiles))]
    public async Task AnExportNeverReplacesAFileSpanDraftManages(string folder, string name)
    {
        var files = new Files(); files.Directories.Add(Chosen); files.Directories.Add(TestPath("former"));
        files.Data[Path.Combine(Shared, Sections)] = SectionBytes("A"); files.Data[Path.Combine(Shared, Materials)] = MaterialBytes("M");
        var edition = await new Edition(files, Installer).LoadAsync();
        await edition.ChangeAsync(TestPath("former")); await edition.ChangeAsync(Chosen);
        string target = Path.Combine(TestPath(folder), name.Replace('/', Path.DirectorySeparatorChar));
        var before = files.Data.ToDictionary();

        Assert.IsType<ArgumentException>(await edition.SectionService.ExportAsync(new HashSet<string> { "A" }, target));
        Assert.IsType<ArgumentException>(await edition.MaterialService.ExportAsync(new HashSet<string> { "M" }, target));

        Assert.Equal(before.OrderBy(f => f.Key), files.Data.OrderBy(f => f.Key));
    }

    // ---- a fallback while another folder is noted -------------------------------------------------------------------

    private const string Entry2 = "Meanwhile";
    private static readonly string Elsewhere = TestPath("elsewhere");
    private static string Marker => Path.Combine(Installer, LibraryFolder.MovedName);

    /// <summary>
    /// The user chose a folder with another edition. This one has libraries of its own that could not be copied there, so it
    /// goes on with them and has saved in both since. What makes the copy fail stays until it is cleared.
    /// </summary>
    private static async Task<(Edition Edition, Files Files)> FellBackWithANote()
    {
        var files = Before(Installer, SectionBytes("A"), MaterialBytes("M")); files.Directories.Add(Chosen); files.Directories.Add(Elsewhere);
        await (await new Edition(files, Shared).LoadAsync()).ChangeAsync(Chosen);
        files.FailWritePrefix = Path.Combine(Chosen, "Backups");
        var edition = await new Edition(files, Installer).LoadAsync();
        Assert.Equal(Installer, edition.Folder.Current);
        Assert.True((await edition.AddAsync(Entry2)).Succeeded); Assert.True((await edition.MaterialService.AddAsync(MaterialEntry(Entry2))).Succeeded);
        return (edition, files);
    }

    [Fact]
    public async Task AFallbackBesideANoteIsTheSourceOfTheNextChangeAndAnEmptyTargetReceivesIt()
    {
        var (edition, files) = await FellBackWithANote(); var before = Below(files, Installer); files.FailWritePrefix = null;

        var preview = await edition.Folder.InspectAsync(Elsewhere);

        Assert.Equal((LibraryFolderProblem.None, LibraryFolderStep.Copy, LibraryFolderStep.Copy, false, 0),
            (preview.Problem, preview.Materials, preview.Sections, preview.IsEmpty, preview.Differences.Count));
        await edition.Folder.ChangeAsync(preview, Token); await edition.ReloadAsync();
        Assert.Equal(before.OrderBy(f => f.Key), Below(files, Elsewhere).Where(f => f.Key != LibraryFolder.MarkName).OrderBy(f => f.Key));
        AssertUnchanged(before, files, Installer); Assert.NotNull(files.Content(Marker));
        Assert.Equal(["A", Entry2], edition.SectionNames);
        // The next start finds the decision and does nothing again.
        Assert.True((await edition.AddAsync("Later")).Succeeded);
        var all = files.Data.ToDictionary(); var next = await new Edition(files, Installer).LoadAsync();
        Assert.Equal((Elsewhere, null), (next.Folder.Current, next.Folder.LeftBehind)); Assert.Equal(["A", Entry2, "Later"], next.SectionNames);
        Assert.Equal(all.OrderBy(f => f.Key), files.Data.OrderBy(f => f.Key));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AFallbackBesideANoteIsComparedWithAForeignLibraryAndGivesWayOnlyWithAnAgreement(bool sections)
    {
        var (edition, files) = await FellBackWithANote(); files.FailWritePrefix = null;
        files.Data[Path.Combine(Elsewhere, sections ? Sections : Materials)] = sections ? SectionBytes("Theirs") : MaterialBytes("Theirs");

        var preview = await edition.Folder.InspectAsync(Elsewhere);

        var difference = Assert.Single(preview.Differences);
        Assert.Equal((sections, 1, 2), (difference.IsSections, difference.There.Entries, difference.Here.Entries));
        // An agreement holds for what was shown; the libraries in use go on meanwhile.
        Assert.True(sections ? (await edition.AddAsync("After")).Succeeded : (await edition.MaterialService.AddAsync(MaterialEntry("After"))).Succeeded);
        var before = files.Data.ToDictionary();
        await Assert.ThrowsAsync<LibraryFolderChangedException>(() => edition.Folder.ChangeAsync(preview, Token));
        Assert.Equal(before.OrderBy(f => f.Key), files.Data.OrderBy(f => f.Key));

        var local = Below(files, Installer);
        await edition.Folder.ChangeAsync(await edition.Folder.InspectAsync(Elsewhere), Token); await edition.ReloadAsync();
        Assert.Equal(["Theirs"], sections ? edition.SectionNames : edition.MaterialService.State.Snapshot!.All.Select(m => m.Name));
        AssertUnchanged(local, files, Installer);
        Assert.Null((await new Edition(files, Installer).LoadAsync()).Folder.LeftBehind);
    }

    [Fact]
    public async Task ThePageAsksBeforeAForeignLibraryTakesThePlaceOfAFallback()
    {
        var (_, files) = await FellBackWithANote();
        var dialogs = new Dialogs();
        var stores = SpanDraft.Desktop.DesktopStateStores.Isolated(files) with { LibraryFolder = new(files, Shared, Installer, _ => LibraryFolderKind.Local) };
        var services = SharedServices.Create(null, SettingsLoadResult.Loaded(UserSettings.Default), stores);
        await services.InitializeAsync();
        var main = new MainWindowViewModel(files: files, dialogs: dialogs, services: services);
        main.OpenLibrary(true); files.FailWritePrefix = null;
        files.Data[Path.Combine(Elsewhere, Sections)] = SectionBytes("Theirs");
        dialogs.LibraryFolderAnswer = Elsewhere; var before = files.Data.ToDictionary();

        await main.ChangeLibraryFolderAsync();      // not agreed

        var (_, detail, _) = Assert.Single(dialogs.FileActionQuestions);
        Assert.Contains(Installer, detail, StringComparison.Ordinal);
        Assert.Contains(string.Format(Strings.LibraryEntriesSections, 2), detail, StringComparison.Ordinal);
        Assert.Equal(before.OrderBy(f => f.Key), files.Data.OrderBy(f => f.Key));
        Assert.Equal(["A", Entry2], main.UserSections.All.Select(e => e.Name));

        dialogs.ConfirmFileAction = true;
        await main.ChangeLibraryFolderAsync();
        Assert.Empty(dialogs.Errors); Assert.Equal(["Theirs"], main.UserSections.All.Select(e => e.Name));
    }

    [Theory]
    [InlineData("migrated")]
    [InlineData("moved")]
    public async Task AFallbackThatEndedIsNoSourceAndNoAgreementFromItHolds(string how)
    {
        var (edition, files) = await FellBackWithANote();
        files.Data[Path.Combine(Elsewhere, Sections)] = SectionBytes("Theirs");
        files.FailWritePrefix = null;
        var preview = await edition.Folder.InspectAsync(Elsewhere);
        string third = TestPath("third"); files.Directories.Add(third);
        var other = await new Edition(files, how == "migrated" ? Installer : Shared).LoadAsync();
        if (how == "moved") await other.ChangeAsync(third);
        else Assert.True((await other.AddAsync("Newer")).Succeeded);
        var before = files.Data.ToDictionary();

        await Assert.ThrowsAsync<LibraryFolderChangedException>(() => edition.Folder.ChangeAsync(preview, Token));

        Assert.Equal(before.OrderBy(f => f.Key), files.Data.OrderBy(f => f.Key));
        // Now the noted folder counts, with what is there.
        var now = await edition.Folder.InspectAsync(Elsewhere);
        if (how == "migrated") Assert.Equal(3, Assert.Single(now.Differences).Here.Entries);
        else Assert.Empty(now.Differences);
        await edition.ReloadAsync(); Assert.Equal(how == "moved" ? third : Chosen, edition.Folder.Current);
    }

    [Theory]
    [InlineData("copy")]
    [InlineData("note")]
    [InlineData("marker of the copy")]
    [InlineData("target gone")]
    [InlineData("marker unreadable")]
    [InlineData("cancel")]
    public async Task AChangeFromAFallbackThatDoesNotSucceedKeepsTheFallback(string obstacle)
    {
        var (edition, files) = await FellBackWithANote();
        var preview = await edition.Folder.InspectAsync(Elsewhere);
        var before = files.Data.ToDictionary(); using var cancel = new CancellationTokenSource();
        string copyFails = files.FailWritePrefix!;
        files.FailWritePrefix = null;
        if (obstacle == "copy") files.FailWritePrefix = Path.Combine(Elsewhere, Sections);
        if (obstacle == "note") files.FailWritePath = Path.Combine(Shared, LibraryFolder.NoteName);
        if (obstacle == "marker of the copy") files.FailWritePath = Marker;
        if (obstacle == "target gone") files.Directories.Remove(Elsewhere);
        if (obstacle == "marker unreadable") files.BeforeRead = path => path == Marker ? throw new UnauthorizedAccessException() : Task.CompletedTask;
        if (obstacle == "cancel") files.BeforeWrite = (path, _, _) => { if (path.StartsWith(Path.Combine(Elsewhere, "Backups"), StringComparison.Ordinal)) cancel.Cancel(); return Task.CompletedTask; };

        var error = await Record.ExceptionAsync(() => edition.Folder.ChangeAsync(preview, cancel.Token));

        files.BeforeRead = null; files.BeforeWrite = null; files.FailWritePath = null;
        Assert.NotNull(error);
        // Only the identifier of the examined folder may stay there.
        static bool IsData(KeyValuePair<string, byte[]> f) => !f.Key.EndsWith(LibraryFolder.MarkName, StringComparison.Ordinal);
        Assert.Equal(before.Where(IsData).OrderBy(f => f.Key), files.Data.Where(IsData).OrderBy(f => f.Key));
        Assert.Equal(Installer, edition.Folder.Current);
        Assert.True((await edition.AddAsync("Still here")).Succeeded);
        files.FailWritePrefix = copyFails; await edition.ReloadAsync();
        Assert.Equal(["A", Entry2, "Still here"], edition.SectionNames); Assert.Equal(Installer, edition.Folder.Current);
    }

    [Fact]
    public async Task AFallbackStaysTheSourceWhileTheNotedFolderLostItsIdentifier()
    {
        var (edition, files) = await FellBackWithANote(); files.FailWritePrefix = null;
        files.Data.TryRemove(Path.Combine(Chosen, LibraryFolder.MarkName), out _);
        var before = Below(files, Installer);

        var preview = await edition.Folder.InspectAsync(Elsewhere);
        Assert.Equal((LibraryFolderStep.Copy, LibraryFolderStep.Copy), (preview.Materials, preview.Sections));
        await edition.Folder.ChangeAsync(preview, Token);

        Assert.Equal(before[Sections], files.Content(Path.Combine(Elsewhere, Sections)));
    }

    [Fact]
    public async Task AChangeThatCannotNoteTheEndOfAFallbackLeavesNoNoteWhereThereWasNone()
    {
        var (edition, files) = await FellBack(); files.FailWritePath = Marker;

        await Assert.ThrowsAsync<IOException>(async () => await edition.Folder.ChangeAsync(await edition.Folder.InspectAsync(Chosen), Token));

        Assert.False(files.Data.ContainsKey(Path.Combine(Shared, LibraryFolder.NoteName)));
        Assert.Equal(Installer, edition.Folder.Current); Assert.True((await edition.AddAsync("Still here")).Succeeded);
    }

    [Fact]
    public async Task AChangeWhoseNoteCannotBeTakenBackStandsAndTheNextStartNotesTheEndOfTheFallback()
    {
        var (edition, files) = await FellBackWithANote(); files.FailWritePrefix = null; files.FailWritePath = Marker;
        var preview = await edition.Folder.InspectAsync(Elsewhere);
        // The note can be written once; putting the previous one back fails.
        int notes = 0;
        files.BeforeWrite = (path, _, _) => path == Path.Combine(Shared, LibraryFolder.NoteName) && ++notes > 1 ? throw new IOException("Injected.") : Task.CompletedTask;

        await edition.Folder.ChangeAsync(preview, Token);

        Assert.Equal(Elsewhere, edition.Folder.Current); files.BeforeWrite = null; files.FailWritePath = null;
        await edition.ReloadAsync(); Assert.Equal(["A", Entry2], edition.SectionNames);
        var next = await new Edition(files, Installer).LoadAsync();
        Assert.Equal((Elsewhere, null), (next.Folder.Current, next.Folder.LeftBehind)); Assert.NotNull(files.Content(Marker));
    }

    [Fact]
    public async Task ARunningReloadNeverHidesTheFallbackFromAnExamination()
    {
        var (edition, files) = await FellBack(); files.FailWritePrefix = Path.Combine(Shared, Sections);
        LibraryFolderPreview? during = null;
        // The reload tries the copy again, and an examination falls into that moment.
        files.BeforeRead = async path =>
        {
            if (path != Marker) return;
            files.BeforeRead = null;
            during = await edition.Folder.InspectAsync(Chosen);
        };

        await edition.ReloadAsync();

        Assert.Equal((LibraryFolderStep.Copy, LibraryFolderStep.Copy), (during!.Materials, during.Sections));
    }

    [Fact]
    public async Task ACopyThatWaitedForAnotherInstanceFindsItDoneAndReportsNothing()
    {
        var files = Before(Installer, SectionBytes("A")); Edition? first = null;
        // The second one is about to lock; the first one copies and saves before.
        files.BeforeLock = async _ =>
        {
            files.BeforeLock = null;
            first = await new Edition(files, Installer).LoadAsync(); Assert.True((await first.AddAsync("New")).Succeeded);
        };

        var second = await new Edition(files, Installer).LoadAsync();

        Assert.Equal((Shared, null), (second.Folder.Current, second.Folder.LeftBehind));
        Assert.Equal(["A", "New"], second.SectionNames);
    }

    [Theory]
    [InlineData("chosen", "mine.json")]
    [InlineData("chosen", "Backups/mine.json")]
    [InlineData("chosen", "Backups/own/section-library.json")]
    [InlineData("shared", "mine.json")]
    [InlineData("elsewhere", "section-library.json")]
    [InlineData("elsewhere", "Backups/section-library/x.json")]
    public async Task AnExportMayUseEveryOtherFile(string folder, string name)
    {
        var (edition, files) = await Ready();
        await edition.ChangeAsync(Chosen);
        string target = Path.Combine(TestPath(folder), name.Replace('/', Path.DirectorySeparatorChar));

        Assert.Null(await edition.SectionService.ExportAsync(new HashSet<string> { "A" }, target));
        Assert.Equal(["A"], SectionLibraryCodec.Deserialize(files.Content(target)!).All.Select(e => e.Name));
    }

    // ---- the actions of the page ------------------------------------------------------------------------------------

    [Fact]
    public async Task ThePageExplainsAMissingFolderAndLetsTheUserAttachAnother()
    {
        var (edition, files) = await Ready();
        await edition.ChangeAsync(Chosen);
        var kept = Below(files, Chosen);
        foreach (string path in kept.Keys) files.Data.TryRemove(Path.Combine(Chosen, path), out _);
        string moved = TestPath("moved again"); files.Directories.Add(moved);
        foreach (var (path, content) in kept) files.Data[Path.Combine(moved, path)] = content;
        var dialogs = new Dialogs();
        var stores = SpanDraft.Desktop.DesktopStateStores.Isolated(files) with { LibraryFolder = new(files, Shared, Installer, _ => LibraryFolderKind.CloudSynced) };
        var services = SharedServices.Create(null, SettingsLoadResult.Loaded(UserSettings.Default), stores);
        await services.InitializeAsync();
        var main = new MainWindowViewModel(files: files, dialogs: dialogs, services: services);
        main.OpenLibrary(true);
        var notice = Assert.IsType<SectionLibraryViewModel>(main.CurrentViewModel).FileNotice;
        Assert.True(notice.IsError); Assert.True(notice.ShowChooseFolder); Assert.True(notice.ShowReload); Assert.False(notice.ShowStartEmpty);
        Assert.Contains(Chosen, notice.Message, StringComparison.Ordinal);

        dialogs.LibraryFolderAnswer = moved;
        await main.ChangeLibraryFolderAsync();      // not confirmed
        Assert.True(notice.IsVisible);
        var (question, detail, _) = Assert.Single(dialogs.FileActionQuestions);
        Assert.Contains(moved, question, StringComparison.Ordinal);
        Assert.Contains(Strings.LibraryFolderCloud, detail, StringComparison.Ordinal);
        dialogs.ConfirmFileAction = true;
        await main.ChangeLibraryFolderAsync();

        Assert.Empty(dialogs.Errors); Assert.Single(dialogs.Information);
        Assert.False(notice.IsVisible); Assert.Equal(["A"], main.UserSections.All.Select(e => e.Name)); Assert.True(main.CanSaveSections);
    }
}
