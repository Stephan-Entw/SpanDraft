using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using SpanDraft.Desktop.Libraries;
using SpanDraft.Desktop.Persistence;
using SpanDraft.Desktop.Resources;
using SpanDraft.Desktop.Services;
using SpanDraft.Desktop.ViewModels;
using Xunit;
using static SpanDraft.Tests.LibraryTestSupport;
using static SpanDraft.Tests.ProjectTestSupport;

namespace SpanDraft.Tests;

/// <summary>
/// The library file workflows of a workspace, the same for both user libraries: the notice names the state and offers
/// only its own way out (a damaged or missing file the restore of its newest intact version), replacing an intact
/// library asks first, every action tells its outcome and keeps open editor drafts.
/// </summary>
public sealed class LibraryFileWorkflowTests
{
    private static readonly DateTime Clock = new(2026, 12, 17, 10, 30, 0, DateTimeKind.Utc);
    private const string Sections = "section-library.json";
    private const string Materials = "material-library.json";

    private sealed record Workspace(MainWindowViewModel Main, Files Files, Dialogs Dialogs)
    {
        public LibraryFileNoticeViewModel Notice(bool sections)
        {
            if (sections) { Main.ProfilesCommand.Execute(null); return Assert.IsType<SectionLibraryViewModel>(Main.CurrentViewModel).FileNotice; }
            Main.MaterialsCommand.Execute(null);
            return Assert.IsType<MaterialSelectionViewModel>(Main.CurrentViewModel).FileNotice!;
        }
    }

    private static Workspace Open(byte[]? sections = null, byte[]? materials = null, Action<Files>? prepare = null)
    {
        var files = new Files();
        if (sections is not null) files.Data[Sections] = sections;
        if (materials is not null) files.Data[Materials] = materials;
        prepare?.Invoke(files);
        var dialogs = new Dialogs();
        var main = new MainWindowViewModel(files: files, dialogs: dialogs, services: TestServices.Create(
            materialStore: new(files, Materials, clock: () => Clock), sectionStore: new(files, Sections, clock: () => Clock)));
        return new(main, files, dialogs);
    }

    private static byte[] Library(bool sections, params string[] names) => sections
        ? SectionLibraryCodec.Serialize(new(names.Select(n => new SectionLibraryEntry(n, SectionTestShapes.Shape(4)))))
        : MaterialLibraryCodec.Serialize(new(names.Select(n => MaterialEntry(n))));

    private static Workspace OpenOne(bool sections, byte[]? content, Action<Files>? prepare = null) =>
        sections ? Open(sections: content, prepare: prepare) : Open(materials: content, prepare: prepare);

    private static string PathOf(bool sections) => sections ? Sections : Materials;
    private static string Noun(bool sections) => sections ? Strings.LibraryNounSections : Strings.LibraryNounMaterials;
    private static string F(string format, params object[] values) => string.Format(CultureInfo.CurrentCulture, format, values);

    private static string VersionsOf(bool sections) =>
        System.IO.Path.Combine("Backups", System.IO.Path.GetFileNameWithoutExtension(PathOf(sections)));

    /// <summary>Puts a version into the folder of versions as an earlier SpanDraft session left it.</summary>
    private static string Keep(Files files, bool sections, long sequence, byte[] content, string reason = "saved", bool pending = false,
        string time = "20261201T080000000Z")
    {
        string sum = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(content))[..16];
        string path = System.IO.Path.Combine(VersionsOf(sections), $"{sequence:D8}_{time}_{sum}_{reason}{(pending ? ".pending" : "")}.json");
        files.Data[path] = content;
        return path;
    }

    private static string When(string utc) => DateTime.ParseExact(utc, "yyyyMMdd'T'HHmmssfff'Z'", CultureInfo.InvariantCulture,
        DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal).ToLocalTime().ToString("g", CultureInfo.CurrentCulture);

    private static string Entries(bool sections, int count) => sections
        ? count == 1 ? Strings.LibraryEntriesSectionsOne : F(Strings.LibraryEntriesSections, count)
        : count == 1 ? Strings.LibraryEntriesMaterialsOne : F(Strings.LibraryEntriesMaterials, count);

    private static string[] Names(bool sections, byte[] content) => sections
        ? SectionLibraryCodec.Deserialize(content).All.Select(e => e.Name).ToArray()
        : MaterialLibraryCodec.Deserialize(content).All.Select(e => e.Name).ToArray();

    // ---- notice ---------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void EachUnreadableStateOffersOnlyItsOwnWayOut(bool sections)
    {
        string format = sections ? SectionLibraryCodec.Format : MaterialLibraryCodec.Format;
        int version = sections ? SectionLibraryCodec.Version : MaterialLibraryCodec.Version;
        var damaged = OpenOne(sections, Encoding.UTF8.GetBytes("{")).Notice(sections);
        Assert.True(damaged.IsError);
        Assert.Equal(F(Strings.LibraryDamaged, Noun(sections)) + " " + F(Strings.LibraryNoVersions, Noun(sections)), damaged.Message);
        Assert.True(damaged.ShowStartEmpty); Assert.False(damaged.ShowRestore); Assert.False(damaged.ShowHistory);
        Assert.False(damaged.ShowReload); Assert.True(damaged.ShowOpenFolder);

        var foreign = OpenOne(sections, Encoding.UTF8.GetBytes("{ \"format\": \"SpanDraft.Project\" }")).Notice(sections);
        Assert.Equal(F(Strings.LibraryForeign, Noun(sections)), foreign.Message);
        Assert.False(foreign.ShowStartEmpty); Assert.False(foreign.ShowRestore);
        Assert.False(foreign.StartEmptyCommand.CanExecute(null)); Assert.False(foreign.RestoreCommand.CanExecute(null));

        var newer = OpenOne(sections, Encoding.UTF8.GetBytes($"{{ \"format\": \"{format}\", \"formatVersion\": {version + 1} }}")).Notice(sections);
        Assert.Equal(F(Strings.LibraryNewer, Noun(sections)), newer.Message);
        Assert.False(newer.ShowStartEmpty); Assert.False(newer.ShowRestore); Assert.True(newer.ShowOpenFolder);

        var access = OpenOne(sections, Library(sections, "A"), f => f.BeforeRead = _ => throw new IOException("Injected.")).Notice(sections);
        Assert.Equal(F(Strings.LibraryAccess, Noun(sections)), access.Message);
        Assert.True(access.ShowReload); Assert.Equal(Strings.Retry, access.ReloadLabel);
        Assert.False(access.ShowStartEmpty); Assert.False(access.ShowRestore);

        var healthy = OpenOne(sections, Library(sections, "A")).Notice(sections);
        Assert.False(healthy.IsVisible); Assert.True(healthy.HasFile);
        // Reload and the version history stay available in the file menu of a healthy library.
        Assert.True(healthy.ReloadCommand.CanExecute(null)); Assert.True(healthy.HistoryCommand.CanExecute(null));
        Assert.False(healthy.RestoreCommand.CanExecute(null));
    }

    [Theory]
    [InlineData(false, "confirmed")]
    [InlineData(true, "confirmed")]
    [InlineData(false, "unconfirmed")]
    [InlineData(true, "unconfirmed")]
    [InlineData(false, "invalid only")]
    [InlineData(true, "invalid only")]
    [InlineData(false, "inaccessible folder")]
    [InlineData(true, "inaccessible folder")]
    [InlineData(false, "inaccessible version")]
    [InlineData(true, "inaccessible version")]
    public void ADamagedFileOffersTheNewestIntactVersionAndTellsMissingInvalidAndInaccessibleVersionsApart(bool sections, string versions)
    {
        var w = OpenOne(sections, Encoding.UTF8.GetBytes("{"), f =>
        {
            switch (versions)
            {
                case "confirmed":
                    Keep(f, sections, 1, Library(sections, "Old"), time: "20261201T080000000Z");
                    Keep(f, sections, 2, Library(sections, "A", "B"), time: "20261202T080000000Z");
                    // A newer unconfirmed save is listed, but the confirmed state is the one offered.
                    Keep(f, sections, 3, Library(sections, "Unconfirmed"), pending: true, time: "20261203T080000000Z");
                    break;
                case "unconfirmed":
                    Keep(f, sections, 1, Encoding.UTF8.GetBytes("{ broken"), time: "20261201T080000000Z");
                    Keep(f, sections, 2, Library(sections, "A", "B"), pending: true, time: "20261202T080000000Z");
                    break;
                case "invalid only":
                    Keep(f, sections, 1, Encoding.UTF8.GetBytes("{ broken"));
                    break;
                case "inaccessible folder":
                    f.FailListDirectories.Add(VersionsOf(sections));
                    break;
                default:
                    string path = Keep(f, sections, 1, Library(sections, "A"));
                    f.BeforeRead = p => p == path ? throw new UnauthorizedAccessException("Injected.") : Task.CompletedTask;
                    break;
            }
        });
        var notice = w.Notice(sections);
        string damaged = F(Strings.LibraryDamaged, Noun(sections)) + " ";

        switch (versions)
        {
            case "confirmed" or "unconfirmed":
                bool confirmed = versions == "confirmed";
                Assert.Equal(damaged + F(confirmed ? Strings.LibraryOfferConfirmed : Strings.LibraryOfferUnconfirmed,
                    When("20261202T080000000Z"), Entries(sections, 2)), notice.Message);
                Assert.Equal(confirmed ? Strings.LibraryRestore : Strings.LibraryRestoreUnconfirmed, notice.RestoreLabel);
                Assert.True(notice.ShowRestore); Assert.Equal(Strings.LibraryMoreVersions, notice.HistoryLabel);
                Assert.False(notice.ShowStartEmpty);
                break;
            case "invalid only":
                Assert.Equal(damaged + F(Strings.LibraryNoIntactVersion, Noun(sections)), notice.Message);
                Assert.True(notice.ShowStartEmpty); Assert.False(notice.ShowRestore);
                Assert.Equal(Strings.LibraryVersionHistory, notice.HistoryLabel);
                break;
            case "inaccessible folder":
                Assert.Equal(damaged + Strings.LibraryVersionsInaccessible, notice.Message);
                Assert.True(notice.ShowReload); Assert.False(notice.ShowStartEmpty); Assert.False(notice.ShowRestore);
                break;
            default:
                Assert.Equal(damaged + Strings.LibraryVersionsIncomplete, notice.Message);
                Assert.True(notice.ShowReload); Assert.False(notice.ShowStartEmpty); Assert.False(notice.ShowRestore);
                break;
        }
    }

    [Fact]
    public void AWorkspaceWithoutPersistenceHasNoFileMenuOrBand()
    {
        var main = new MainWindowViewModel(files: new Files(), dialogs: new Dialogs(), services: TestServices.Create());
        main.ProfilesCommand.Execute(null);
        var notice = Assert.IsType<SectionLibraryViewModel>(main.CurrentViewModel).FileNotice;
        Assert.False(notice.HasFile); Assert.False(notice.IsVisible);
        Assert.False(notice.HistoryCommand.CanExecute(null)); Assert.False(notice.ReloadCommand.CanExecute(null));
    }

    // ---- restoring the offered version ------------------------------------------------------------------------------

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TheOfferedVersionOfADamagedFileIsRestoredWithOneClickAndTheDamagedFileIsKept(bool sections)
    {
        byte[] damaged = Encoding.UTF8.GetBytes("{");
        byte[] intact = Library(sections, "A", "B");
        var w = OpenOne(sections, damaged, f => Keep(f, sections, 1, intact));
        var notice = w.Notice(sections);
        w.Files.Writes.Clear();

        notice.RestoreCommand.Execute(null);
        await WaitUntil(() => w.Dialogs.Information.Count > 0 || w.Dialogs.Errors.Count > 0);

        Assert.Empty(w.Dialogs.FileActionQuestions);
        Assert.Equal(F(Strings.LibraryRestoreDone, Noun(sections)), Assert.Single(w.Dialogs.Information));
        Assert.Equal(intact, w.Files.Content(PathOf(sections)));
        Assert.False(notice.IsVisible);
        var kept = w.Files.FilesIn(VersionsOf(sections));
        Assert.Contains(kept, p => p.EndsWith("_damaged.json.gz", StringComparison.Ordinal) && LibraryVersionTestSupport.Content(w.Files, p).SequenceEqual(damaged));
        Assert.Contains(kept, p => p.EndsWith("_restored.json.gz", StringComparison.Ordinal) && LibraryVersionTestSupport.Content(w.Files, p).SequenceEqual(intact));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AMissingFileWithAnIntactVersionOffersItsRestoreWithoutWritingAnything(bool sections)
    {
        byte[] intact = Library(sections, "A", "B");
        var w = OpenOne(sections, null, f => Keep(f, sections, 1, intact));
        var notice = w.Notice(sections);

        Assert.False(notice.IsError);
        Assert.Equal(F(Strings.LibraryMissing, Noun(sections)) + " " + F(Strings.LibraryOfferConfirmed, When("20261201T080000000Z"), Entries(sections, 2)),
            notice.Message);
        Assert.True(notice.ShowRestore);
        // Loading and showing the offer never write.
        Assert.Empty(w.Files.Writes); Assert.Null(w.Files.Content(PathOf(sections)));

        await w.Main.RestoreOfferedLibraryAsync(sections);

        Assert.Empty(w.Dialogs.FileActionQuestions);
        Assert.Equal(intact, w.Files.Content(PathOf(sections)));
        Assert.False(notice.IsVisible);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AMissingFileWithoutVersionsIsANewLibraryWithoutNotice(bool sections)
    {
        var w = Open();
        Assert.False(w.Notice(sections).IsVisible);
        Assert.Empty(w.Files.Writes); Assert.Empty(w.Files.VersionWrites);
    }

    // ---- empty start ------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AnEmptyStartAsksFirstAndKeepsTheDamagedFile(bool sections)
    {
        byte[] damaged = Encoding.UTF8.GetBytes("{");
        var w = OpenOne(sections, damaged);
        var notice = w.Notice(sections);

        await w.Main.StartEmptyLibraryAsync(sections);
        var question = Assert.Single(w.Dialogs.FileActionQuestions);
        Assert.Equal(F(Strings.LibraryStartEmptyQuestion, Noun(sections)), question.Question);
        Assert.Equal(Strings.LibraryStartEmptyDetail, question.Detail);
        Assert.Equal(damaged, w.Files.Content(PathOf(sections))); Assert.Empty(w.Dialogs.Information);

        w.Dialogs.ConfirmFileAction = true;
        await w.Main.StartEmptyLibraryAsync(sections);

        Assert.Equal(F(Strings.LibraryStartEmptyDone, Noun(sections)), Assert.Single(w.Dialogs.Information));
        Assert.Contains(w.Files.FilesIn(VersionsOf(sections)), p => p.EndsWith("_damaged.json.gz", StringComparison.Ordinal) && LibraryVersionTestSupport.Content(w.Files, p).SequenceEqual(damaged));
        Assert.Empty(Names(sections, w.Files.Content(PathOf(sections))!));
        Assert.False(notice.IsVisible);
        Assert.True(sections ? w.Main.CanSaveSections : w.Main.CanSaveMaterials);
    }

    [Fact]
    public async Task ADamagedFileThatChangedWhileTheQuestionWasOpenIsNotReplaced()
    {
        var w = Open(sections: Encoding.UTF8.GetBytes("{"));
        w.Dialogs.ConfirmFileAction = true;
        w.Dialogs.FileActionHook = () => w.Main.Services.Sections.ReloadAsync();
        await w.Main.StartEmptyLibraryAsync(true);
        Assert.Equal(Strings.LibraryStateChanged, Assert.Single(w.Dialogs.Errors));
        Assert.Equal(Encoding.UTF8.GetBytes("{"), w.Files.Content(Sections));
    }

    // ---- version history --------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TheHistoryListsEveryVersionAndRestoresTheChosenOneAfterAShortQuestion(bool sections)
    {
        using var culture = new UiCultureScope("de");
        byte[] first = Library(sections, "One");
        byte[] current = Library(sections, "One", "Two");
        var w = OpenOne(sections, current, f =>
        {
            Keep(f, sections, 1, first, time: "20261201T080000000Z");
            Keep(f, sections, 2, Encoding.UTF8.GetBytes("{ broken"), "damaged", time: "20261202T080000000Z");
            Keep(f, sections, 3, current, time: "20261203T080000000Z");
        });
        w.Notice(sections);

        await w.Main.ShowLibraryHistoryAsync(sections);
        var history = Assert.Single(w.Dialogs.Histories);
        Assert.Equal(F(Strings.LibraryHistoryTitle, Noun(sections)), history.Title);
        Assert.Equal([When("20261203T080000000Z"), When("20261202T080000000Z"), When("20261201T080000000Z")], history.Items.Select(i => i.When));
        Assert.Equal([Strings.LibraryVersionSaved, Strings.LibraryVersionDamaged, Strings.LibraryVersionSaved], history.Items.Select(i => i.Reason));
        Assert.Equal([Strings.LibraryVersionCurrent, null, null], history.Items.Select(i => i.Status));
        Assert.Equal([false, false, true], history.Items.Select(i => i.CanRestore));
        // The first restorable version is preselected; closing writes nothing.
        Assert.Same(history.Items[2], history.Selected); Assert.True(history.CanRestoreSelected);
        Assert.Equal(current, w.Files.Content(PathOf(sections)));

        w.Dialogs.HistoryAnswer = model => { model.Selected = model.Items[2]; return LibraryHistoryChoice.Restore; };
        await w.Main.ShowLibraryHistoryAsync(sections);
        var question = Assert.Single(w.Dialogs.FileActionQuestions);
        Assert.Equal(F(Strings.LibraryRestoreVersionQuestion, Noun(sections), When("20261201T080000000Z")), question.Question);
        Assert.Equal(Strings.LibraryRestoreContentOne + "\n\n" + Strings.LibraryRestoreKeepsCurrent, question.Detail);
        Assert.Equal(current, w.Files.Content(PathOf(sections)));

        w.Dialogs.ConfirmFileAction = true;
        await w.Main.ShowLibraryHistoryAsync(sections);

        Assert.Equal(first, w.Files.Content(PathOf(sections)));
        Assert.Equal(F(Strings.LibraryRestoreDone, Noun(sections)), Assert.Single(w.Dialogs.Information));
        Assert.Equal(1, sections ? w.Main.UserSections.All.Count : w.Main.UserMaterials.All.Count);
    }

    [Theory]
    [InlineData(false, "newer")]
    [InlineData(true, "newer")]
    [InlineData(false, "foreign")]
    [InlineData(true, "foreign")]
    public async Task TheHistoryOfANewerOrForeignFileCanBeViewedButRestoresNothing(bool sections, string kind)
    {
        string format = sections ? SectionLibraryCodec.Format : MaterialLibraryCodec.Format;
        int version = sections ? SectionLibraryCodec.Version : MaterialLibraryCodec.Version;
        byte[] current = kind == "newer"
            ? Encoding.UTF8.GetBytes($"{{ \"format\": \"{format}\", \"formatVersion\": {version + 1} }}")
            : Encoding.UTF8.GetBytes("{ \"format\": \"SpanDraft.Project\" }");
        var w = OpenOne(sections, current, f => Keep(f, sections, 1, Library(sections, "A")));
        w.Notice(sections);
        w.Dialogs.ConfirmFileAction = true;
        w.Dialogs.HistoryAnswer = model => LibraryHistoryChoice.Restore;
        w.Files.Writes.Clear();

        await w.Main.ShowLibraryHistoryAsync(sections);

        var history = Assert.Single(w.Dialogs.Histories);
        Assert.False(history.CanRestore); Assert.False(history.CanRestoreSelected);
        Assert.Equal(kind == "newer" ? Strings.LibraryHistoryBlockedNewer : F(Strings.LibraryHistoryBlockedForeign, Noun(sections)), history.Notice);
        Assert.Empty(w.Dialogs.FileActionQuestions); Assert.Empty(w.Files.Writes);
        Assert.Equal(current, w.Files.Content(PathOf(sections)));
    }

    // ---- restoring another file -------------------------------------------------------------------------------------

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AnotherFileIsValidatedShownAndRestoredAsANewVersion(bool sections)
    {
        byte[] current = Library(sections, "Current");
        byte[] copy = Library(sections, "One", "Two");
        var w = OpenOne(sections, current, f => f.Data["kept/copy.json"] = copy);
        w.Notice(sections);
        w.Dialogs.HistoryAnswer = _ => LibraryHistoryChoice.OtherFile;

        // Cancelled choice: nothing asked, nothing written.
        await w.Main.ShowLibraryHistoryAsync(sections);
        Assert.Empty(w.Dialogs.FileActionQuestions);
        Assert.Equal(F(Strings.LibraryRestoreFileTitle, Noun(sections)), Assert.Single(w.Dialogs.LibraryCopyPicks).Title);
        Assert.Equal(w.Main.Services.Sections.File!.Directory, w.Dialogs.LibraryCopyPicks[0].Directory);

        // Declined confirmation: the validated content was shown, nothing written.
        w.Dialogs.LibraryCopyPath = "kept/copy.json";
        await w.Main.ShowLibraryHistoryAsync(sections);
        var question = Assert.Single(w.Dialogs.FileActionQuestions);
        Assert.Equal(F(Strings.LibraryRestoreQuestion, "copy.json"), question.Question);
        Assert.StartsWith(F(Strings.LibraryRestoreContent, 2), question.Detail);
        Assert.Contains(Strings.LibraryRestoreKeepsCurrent, question.Detail);
        Assert.Equal(current, w.Files.Content(PathOf(sections)));

        w.Dialogs.ConfirmFileAction = true;
        await w.Main.ShowLibraryHistoryAsync(sections);

        Assert.Equal(copy, w.Files.Content(PathOf(sections)));
        var kept = w.Files.FilesIn(VersionsOf(sections));
        Assert.Contains(kept, p => p.EndsWith("_existing.json.gz", StringComparison.Ordinal) && LibraryVersionTestSupport.Content(w.Files, p).SequenceEqual(current));
        Assert.Contains(kept, p => p.EndsWith("_restored.json.gz", StringComparison.Ordinal) && LibraryVersionTestSupport.Content(w.Files, p).SequenceEqual(copy));
        Assert.Equal(F(Strings.LibraryRestoreDone, Noun(sections)), Assert.Single(w.Dialogs.Information));
        Assert.Equal(2, sections ? w.Main.UserSections.All.Count : w.Main.UserMaterials.All.Count);
    }

    [Theory]
    [InlineData(false, "damaged")]
    [InlineData(true, "damaged")]
    [InlineData(false, "foreign")]
    [InlineData(true, "newer")]
    [InlineData(true, "missing")]
    [InlineData(false, "itself")]
    public async Task AnInvalidFileIsExplainedAndNothingIsAskedOrWritten(bool sections, string kind)
    {
        byte[] current = Library(sections, "Current");
        string format = sections ? SectionLibraryCodec.Format : MaterialLibraryCodec.Format;
        int version = sections ? SectionLibraryCodec.Version : MaterialLibraryCodec.Version;
        var w = OpenOne(sections, current, f =>
        {
            if (kind is "missing" or "itself") return;
            f.Data["copy.json"] = kind switch
            {
                "damaged" => Encoding.UTF8.GetBytes("{"),
                "foreign" => Library(!sections, "Other"),
                _ => Encoding.UTF8.GetBytes($"{{ \"format\": \"{format}\", \"formatVersion\": {version + 1} }}")
            };
        });
        w.Dialogs.LibraryCopyPath = kind == "itself" ? PathOf(sections) : "copy.json";
        w.Dialogs.ConfirmFileAction = true;
        w.Dialogs.HistoryAnswer = _ => LibraryHistoryChoice.OtherFile;

        await w.Main.ShowLibraryHistoryAsync(sections);

        Assert.Equal(kind switch
        {
            "damaged" => Strings.LibraryRestoreDamaged,
            "foreign" => F(Strings.LibraryRestoreForeign, Noun(sections)),
            "newer" => Strings.LibraryRestoreNewer,
            "itself" => Strings.LibraryRestoreItself,
            _ => Strings.LibraryRestoreUnreadable
        }, Assert.Single(w.Dialogs.Errors));
        Assert.Empty(w.Dialogs.FileActionQuestions);
        Assert.Equal(current, w.Files.Content(PathOf(sections)));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ARestoreThatFindsTheLibraryChangedWhileTheQuestionWasOpenWritesNothing(bool sections)
    {
        byte[] current = Library(sections, "Current");
        var w = OpenOne(sections, current, f => f.Data["copy.json"] = Library(sections, "Copy"));
        w.Dialogs.LibraryCopyPath = "copy.json"; w.Dialogs.ConfirmFileAction = true;
        w.Dialogs.HistoryAnswer = _ => LibraryHistoryChoice.OtherFile;
        // Another window changes the library while the question is open.
        w.Dialogs.FileActionHook = async () =>
        {
            if (sections) await w.Main.Services.Sections.AddAsync("Elsewhere", SectionTestShapes.Shape(1));
            else await w.Main.Services.Materials.AddAsync(MaterialEntry("Elsewhere"));
        };

        await w.Main.ShowLibraryHistoryAsync(sections);

        Assert.Equal(Strings.LibraryStateChanged, Assert.Single(w.Dialogs.Errors));
        Assert.Empty(w.Dialogs.Information);
        Assert.Contains("Elsewhere", Names(sections, w.Files.Content(PathOf(sections))!));
    }

    [Fact]
    public async Task TheHistoryOfAnUnreadableFileExplainsWhyNothingCanBeRestored()
    {
        var w = Open(sections: Library(true, "A"), prepare: f => f.BeforeRead = p => p == Sections ? throw new IOException("Injected.") : Task.CompletedTask);
        w.Dialogs.HistoryAnswer = _ => LibraryHistoryChoice.OtherFile;
        await w.Main.ShowLibraryHistoryAsync(true);
        var history = Assert.Single(w.Dialogs.Histories);
        Assert.False(history.CanRestore); Assert.Equal(Strings.LibraryHistoryBlockedAccess, history.Notice);
        Assert.Empty(w.Dialogs.LibraryCopyPicks); Assert.Empty(w.Files.Writes);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ASaveWithoutSpaceForItsVersionTellsSoAndChangesNothing(bool sections)
    {
        byte[] current = Library(sections, "A");
        var w = OpenOne(sections, current);
        w.Notice(sections);
        w.Files.BeforeWrite = (path, _, _) => path.StartsWith(VersionsOf(sections), StringComparison.Ordinal)
            ? throw new IOException("No space left on device", 28) : Task.CompletedTask;

        string? error = sections
            ? await w.Main.SaveSectionAsync(new("B", SectionTestShapes.Shape(2)))
            : await w.Main.SaveMaterialAsync(MaterialEntry("B"));

        Assert.Equal(Strings.LibraryDiskFull, error);
        Assert.Equal(current, w.Files.Content(PathOf(sections)));
        Assert.Empty(w.Files.FilesIn(VersionsOf(sections)));
    }

    // ---- review -----------------------------------------------------------------------------------------------------

    private static byte[] WithMissingGroups() => Encoding.UTF8.GetBytes(new JsonObject
    {
        ["format"] = SectionLibraryCodec.Format, ["formatVersion"] = 2, ["groups"] = new JsonArray(),
        ["entries"] = new JsonArray(
            new JsonObject { ["name"] = "T1", ["group"] = "Träger", ["section"] = new JsonObject { ["type"] = "circle", ["diameter"] = .03 } },
            new JsonObject { ["name"] = "T2", ["group"] = "träger", ["section"] = new JsonObject { ["type"] = "circle", ["diameter"] = .04 } },
            new JsonObject { ["name"] = "R1", ["group"] = "Rechteck", ["section"] = new JsonObject { ["type"] = "circle", ["diameter"] = .05 } })
    }.ToJsonString());

    [Fact]
    public async Task TheReviewShowsAConcretePreviewAndRepairsOnlyAfterConfirmation()
    {
        using var culture = new UiCultureScope("de");
        byte[] original = WithMissingGroups();
        var w = Open(sections: original);
        var notice = w.Notice(true);
        Assert.False(notice.IsError); Assert.True(notice.ShowReview); Assert.Equal(Strings.SectionLibraryNeedsReview, notice.Message);
        Assert.False(w.Main.CanSaveSections);

        await w.Main.ReviewSectionLibraryAsync();
        var review = Assert.Single(w.Dialogs.Reviews);
        Assert.Equal([F(Strings.SectionLibraryReviewGroup, "Träger"), F(Strings.SectionLibraryReviewGroup, "Rechteck")], review.Groups.Select(g => g.Heading));
        Assert.Equal(F(Strings.SectionLibraryReviewMembers, "T1, T2"), review.Groups[0].Members);
        Assert.Equal(F(Strings.SectionLibraryReviewSpellings, "träger"), review.Groups[0].Spellings);
        Assert.False(review.Groups[1].HasSpellings);
        Assert.Equal(original, w.Files.Content(Sections)); Assert.Empty(w.Dialogs.Information);

        var page = Assert.IsType<SectionLibraryViewModel>(w.Main.CurrentViewModel);
        Assert.False(page.CanStartNew);
        var notified = new List<string?>();
        page.PropertyChanged += (_, e) => notified.Add(e.PropertyName);
        w.Dialogs.ConfirmRepair = true;
        await w.Main.ReviewSectionLibraryAsync();
        // The open page announces that it can take changes again (found in the native check: the button stayed disabled).
        Assert.True(page.CanStartNew); Assert.Contains(nameof(SectionLibraryViewModel.CanStartNew), notified);
        Assert.Contains(nameof(SectionLibraryViewModel.CanMutate), notified);

        // The unchanged file is the version the repaired one follows.
        var kept = w.Files.FilesIn(VersionsOf(true));
        Assert.EndsWith("_existing.json.gz", kept[0], StringComparison.Ordinal); Assert.Equal(original, LibraryVersionTestSupport.Content(w.Files, kept[0]));
        Assert.EndsWith("_repaired.json.gz", kept[1], StringComparison.Ordinal); Assert.Equal(w.Files.Content(Sections), LibraryVersionTestSupport.Content(w.Files, kept[1]));
        Assert.Equal(Strings.SectionLibraryRepaired, Assert.Single(w.Dialogs.Information));
        Assert.False(notice.IsVisible); Assert.True(w.Main.CanSaveSections);
        // The restored group with a reserved name is shown as an own group.
        var list = Assert.IsType<SectionLibraryViewModel>(w.Main.CurrentViewModel);
        Assert.Contains(list.Rows, r => r.IsHeader && r.Title == F(Strings.OwnGroupMarked, "Rechteck"));
        Assert.Contains(list.Rows, r => r.IsHeader && r.Title == "Träger");
    }

    [Fact]
    public async Task WhileTheReviewIsOpenTheEditorExplainsWhyItCannotSave()
    {
        var w = Open(sections: WithMissingGroups());
        Assert.Equal(Strings.SectionLibraryNeedsReview,
            await w.Main.SaveLibraryEntryAsync("New", SectionTestShapes.Shape(1), SectionGroupTarget.Shape, false));
        Assert.Equal(Strings.SectionLibraryNeedsReview,
            await w.Main.SaveSectionAsync(new("New", SectionTestShapes.Shape(1))));
    }

    // ---- reload and drafts ------------------------------------------------------------------------------------------

    [Fact]
    public async Task AnOutdatedLibraryIsReloadedAndTheOpenSectionDraftStaysAsItWas()
    {
        var w = Open(sections: Library(true, "A"));
        w.Main.ProfilesCommand.Execute(null);
        var list = Assert.IsType<SectionLibraryViewModel>(w.Main.CurrentViewModel);
        list.Selected = Assert.Single(list.Entries);
        w.Main.EditTemplate(list.Selected!.Entry, copy: true);
        var editor = list.Editor!;
        editor.BeginNameEdit(); editor.PendingName = "Kept draft";

        // Another program changes the file: the first save is refused and marks the library outdated.
        w.Files.Data[Sections] = Library(true, "A", "Outside");
        Assert.Equal(Strings.LibraryFileChanged, await w.Main.SaveSectionAsync(new("Other", SectionTestShapes.Shape(2))));
        Assert.True(list.FileNotice.IsVisible); Assert.True(list.FileNotice.ShowReload);
        Assert.Equal(F(Strings.LibraryOutdated, Strings.LibraryNounSections), list.FileNotice.Message);
        Assert.Equal(F(Strings.LibraryOutdated, Strings.LibraryNounSections), await w.Main.SaveSectionAsync(new("Other", SectionTestShapes.Shape(2))));

        await w.Main.ReloadLibraryAsync(true);

        Assert.False(list.FileNotice.IsVisible);
        Assert.Same(editor, list.Editor);
        Assert.Equal("Kept draft", editor.PendingName);
        Assert.Equal(["A", "Outside"], w.Main.UserSections.All.Select(e => e.Name));
        Assert.True(editor.CommitName());
        Assert.True(await editor.ConfirmAsync());
        Assert.Contains("Kept draft", SectionLibraryCodec.Deserialize(w.Files.Content(Sections)!).All.Select(e => e.Name));
    }

    [Fact]
    public async Task AReloadFromAnotherWindowKeepsAnOpenMaterialDraft()
    {
        var w = Open(materials: Library(false, "A"));
        w.Main.MaterialsCommand.Execute(null);
        var page = Assert.IsType<MaterialSelectionViewModel>(w.Main.CurrentViewModel);
        MaterialEditorViewModel? seen = null;
        w.Dialogs.MaterialEditorHook = async editor =>
        {
            editor.Name = "Kept draft";
            w.Files.Data[Materials] = Library(false, "A", "Outside");
            await w.Main.Services.Materials.ReloadAsync();
            seen = editor;
            Assert.Same(editor, page.Editor);
            Assert.Equal("Kept draft", editor.Name);
            editor.CancelCommand.Execute(null);
        };
        page.NewCommand.Execute(null);
        await WaitUntil(() => seen is not null);
        Assert.Equal(["A", "Outside"], w.Main.UserMaterials.All.Select(m => m.Name));
    }

    // ---- folder -----------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public async Task TheLibraryFolderIsOpenedOrItsFailureExplained(bool sections, bool opens)
    {
        var w = OpenOne(sections, Library(sections, "A"));
        w.Dialogs.FolderOpens = opens;
        await w.Main.OpenLibraryFolderAsync(sections);
        Assert.Equal(System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(PathOf(sections))), Assert.Single(w.Dialogs.OpenedFolders));
        if (opens) Assert.Empty(w.Dialogs.Errors); else Assert.Equal(Strings.LibraryFolderUnavailable, Assert.Single(w.Dialogs.Errors));
    }

    private static async Task WaitUntil(Func<bool> condition)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (!condition()) await Task.Delay(10, timeout.Token);
    }
}
