using System.Text;
using SpanDraft.Desktop.Libraries;
using SpanDraft.Desktop.Persistence;
using SpanDraft.Desktop.Presentation;
using SpanDraft.Desktop.Resources;
using SpanDraft.Desktop.Services;
using SpanDraft.Desktop.ViewModels;
using Xunit;
using static SpanDraft.Tests.ProjectTestSupport;

namespace SpanDraft.Tests;

/// <summary>
/// The folder of the libraries as a setting: a folder is examined when it is chosen, applies with the confirmation of the
/// dialog like every other setting, and changes nothing when the dialog is cancelled.
/// </summary>
public sealed class LibraryLocationSettingsTests
{
    private static readonly string Shared = TestPath("shared"), Chosen = TestPath("chosen"), Other = TestPath("other");
    private const string Sections = LibraryFolder.SectionsName;

    private static byte[] SectionBytes(params string[] names) => SectionLibraryCodec.Serialize(new(names.Select(n => new SectionLibraryEntry(n, SectionTestShapes.Shape(4)))));

    private sealed class Setup
    {
        public required Files Files { get; init; }
        public required Dialogs Dialogs { get; init; }
        public required LibraryFolder Folder { get; init; }
        public required MainWindowViewModel Main { get; init; }
        public required SettingsViewModel Model { get; init; }
        public LibraryLocationViewModel Location => Model.Library!;
        public List<SettingsPatch> Applied { get; } = [];
        public string? Refusal { get; set; }
        /// <summary>Happens while the other settings are applied: after the last examination and before the change of the folder.</summary>
        public Action? WhileApplying { get; set; }
        public string[] Names => Main.UserSections.All.Select(e => e.Name).ToArray();
        public Dictionary<string, byte[]> Snapshot() => Files.Data.ToDictionary(f => f.Key, f => f.Value);
        public void AssertUnchanged(Dictionary<string, byte[]> before)
        {
            var now = Files.Data.OrderBy(f => f.Key, StringComparer.Ordinal).ToArray(); var then = before.OrderBy(f => f.Key, StringComparer.Ordinal).ToArray();
            Assert.Equal(then.Select(f => f.Key), now.Select(f => f.Key)); Assert.Equal(then.Select(f => f.Value), now.Select(f => f.Value));
        }
    }

    private static async Task<Setup> Open(Action<Files>? prepare = null, LibraryFolderKind kind = LibraryFolderKind.Local)
    {
        var files = new Files(); files.Directories.Add(Chosen); files.Directories.Add(Other);
        files.Data[Path.Combine(Shared, Sections)] = SectionBytes("Mine 1", "Mine 2");
        prepare?.Invoke(files);
        var folder = new LibraryFolder(files, Shared, Shared, _ => kind);
        var stores = SpanDraft.Desktop.DesktopStateStores.Isolated(files) with { LibraryFolder = folder };
        var services = SharedServices.Create(null, SettingsLoadResult.Loaded(UserSettings.Default), stores);
        await services.InitializeAsync();
        // The dialogs of the workspace are others than those of the settings window.
        var main = new MainWindowViewModel(files: files, dialogs: new Dialogs(), services: services);
        Setup? setup = null;
        var model = new SettingsViewModel(UserSettings.Default, patch =>
        {
            if (setup!.Refusal is null) setup.Applied.Add(patch);
            setup.WhileApplying?.Invoke();
            return Task.FromResult(setup.Refusal);
        }, null, main.CreateLibraryLocation());
        var dialogs = new Dialogs { ConfirmFileAction = true };
        model.Library!.Attach(dialogs);
        return setup = new() { Files = files, Dialogs = dialogs, Folder = folder, Main = main, Model = model };
    }

    [Fact]
    public async Task AChosenFolderAppliesWithTheConfirmationOnly()
    {
        var setup = await Open(); var before = setup.Snapshot();
        Assert.Equal((Shared, false, true, Strings.LibraryLocationHint), (setup.Location.Folder, setup.Model.HasChanges, setup.Model.CanConfirm, setup.Location.Hint));
        setup.Dialogs.LibraryFolderAnswer = Chosen;

        await setup.Location.ChooseAsync();

        Assert.Equal((Chosen, true, Strings.LibraryLocationCopy), (setup.Location.Folder, setup.Model.HasChanges, setup.Location.Hint));
        setup.AssertUnchanged(before); Assert.Equal(Shared, setup.Folder.Current);

        Assert.True(await setup.Model.ApplyAsync());

        // No further question and no message: the dialog closes as with every other setting.
        Assert.Empty(setup.Dialogs.FileActionQuestions); Assert.Empty(setup.Dialogs.Information); Assert.Empty(setup.Dialogs.Errors);
        Assert.Equal((Chosen, Chosen, false), (setup.Folder.Current, setup.Location.Folder, setup.Model.HasChanges));
        Assert.Equal(["Mine 1", "Mine 2"], setup.Names); Assert.True(setup.Main.CanSaveSections);
        Assert.Equal(before[Path.Combine(Shared, Sections)], setup.Files.Data[Path.Combine(Chosen, Sections)]);
        // The preferences did not change, so they were not written either.
        Assert.Empty(setup.Applied);
    }

    [Fact]
    public async Task CancellingChangesNothing()
    {
        var setup = await Open(); var before = setup.Snapshot(); setup.Dialogs.LibraryFolderAnswer = Chosen;
        await setup.Location.ChooseAsync(); setup.Model.SignificantDigits++;
        setup.Model.DiscardPending();
        setup.AssertUnchanged(before); Assert.Empty(setup.Applied);
        Assert.Equal((Shared, Shared, false), (setup.Folder.Current, setup.Location.Folder, setup.Model.HasChanges));
    }

    public static TheoryData<string> Unusable => new("missing", "read-only", "no locks", "full", "damaged", "foreign", "newer", "backups");

    [Theory, MemberData(nameof(Unusable))]
    public async Task AFolderThatCannotBeUsedIsNamedRightAfterItWasChosenAndNeverAccepted(string why)
    {
        string name = Path.Combine(Chosen, Sections);
        var setup = await Open(files =>
        {
            switch (why)
            {
                case "read-only": files.FailWritePrefix = Chosen; break;
                case "no locks": files.CorruptWritePrefix = Chosen; break;
                case "full": files.AvailableSpace = 100; break;
                case "damaged": files.Data[name] = Encoding.UTF8.GetBytes("{"); break;
                case "foreign": files.Data[name] = Encoding.UTF8.GetBytes("""{"format":"Other","formatVersion":1}"""); break;
                case "newer": files.Data[name] = Encoding.UTF8.GetBytes(System.Text.RegularExpressions.Regex.Replace(Encoding.UTF8.GetString(SectionBytes("X")), "(\"formatVersion\":\\s*)\\d+", "${1}99")); break;
            }
        });
        var before = setup.Snapshot();
        string target = why switch { "missing" => TestPath("nowhere"), "backups" => Path.Combine(Shared, "Backups"), _ => Chosen };
        string Named(string format) => string.Format(format, Strings.LibraryNounSections);
        string expected = why switch
        {
            "missing" => Strings.LibraryFolderNotFound, "read-only" => Strings.LibraryFolderNotWritable, "no locks" => Strings.LibraryFolderUnsuitable,
            "full" => Strings.LibraryFolderNoSpace, "damaged" => Named(Strings.LibraryFolderDamaged), "foreign" => Named(Strings.LibraryFolderForeign),
            "newer" => Named(Strings.LibraryFolderNewer), _ => Strings.LibraryFolderInUse
        };

        setup.Dialogs.ConfirmFileAction = false; setup.Dialogs.LibraryFolderAnswer = target;
        await setup.Location.ChooseAsync();

        var (question, detail, label) = Assert.Single(setup.Dialogs.FileActionQuestions);
        Assert.Equal((expected, Strings.LibraryFolderChooseOther), (question, label));
        Assert.Contains(target, detail, StringComparison.Ordinal); Assert.Contains(Strings.LibraryFolderKept, detail, StringComparison.Ordinal);
        Assert.Equal((Shared, false), (setup.Location.Folder, setup.Model.HasChanges)); setup.AssertUnchanged(before);

        // The offered way on leads to the picker again, and a good folder is accepted.
        setup.Files.FailWritePrefix = setup.Files.CorruptWritePrefix = null; setup.Files.AvailableSpace = null;
        setup.Dialogs.ConfirmFileAction = true; setup.Dialogs.LibraryFolderAnswers.Enqueue(TestPath("nowhere")); setup.Dialogs.LibraryFolderAnswer = Other;
        await setup.Location.ChooseAsync();
        Assert.Equal((Other, true), (setup.Location.Folder, setup.Model.HasChanges)); Assert.Equal(2, setup.Dialogs.FileActionQuestions.Count);
    }

    [Fact]
    public async Task ARefusedFolderKeepsAnEarlierChoice()
    {
        var setup = await Open(); setup.Dialogs.LibraryFolderAnswer = Chosen; await setup.Location.ChooseAsync();
        setup.Dialogs.ConfirmFileAction = false; setup.Dialogs.LibraryFolderAnswer = TestPath("nowhere"); await setup.Location.ChooseAsync();
        Assert.Equal(Chosen, setup.Location.Folder); Assert.Equal(Chosen, setup.Dialogs.LibraryFolderStarts[^1]);
        setup.Dialogs.LibraryFolderAnswer = null; await setup.Location.ChooseAsync();
        Assert.Equal((Chosen, true), (setup.Location.Folder, setup.Model.HasChanges));
        // The folder in use takes the choice back, without a message.
        int questions = setup.Dialogs.FileActionQuestions.Count;
        setup.Dialogs.LibraryFolderAnswer = Shared; await setup.Location.ChooseAsync();
        Assert.Equal((Shared, false), (setup.Location.Folder, setup.Model.HasChanges)); Assert.Equal(questions, setup.Dialogs.FileActionQuestions.Count);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task OtherLibrariesAreComparedAndUsedOnlyWhenTheUserAgrees(bool agrees)
    {
        var setup = await Open(files => files.Data[Path.Combine(Chosen, Sections)] = SectionBytes("Theirs"));
        setup.Dialogs.ConfirmFileAction = agrees; setup.Dialogs.LibraryFolderAnswer = Chosen;
        await setup.Location.ChooseAsync();
        var (question, detail, label) = Assert.Single(setup.Dialogs.FileActionQuestions);
        Assert.Equal((string.Format(Strings.LibraryFolderOther, Strings.LibraryNounSections), Strings.LibraryFolderUseThere), (question, label));
        Assert.Contains(string.Format(Strings.LibraryFolderThere, Strings.LibraryEntriesSectionsOne), detail, StringComparison.Ordinal);
        Assert.Contains(string.Format(Strings.LibraryFolderHere, string.Format(Strings.LibraryEntriesSections, 2)), detail, StringComparison.Ordinal);
        Assert.Contains(Shared, detail, StringComparison.Ordinal);
        Assert.Equal((agrees ? Chosen : Shared, agrees), (setup.Location.Folder, setup.Model.HasChanges));
        if (!agrees) return;
        Assert.Equal(Strings.LibraryLocationUse, setup.Location.Hint);
        Assert.True(await setup.Model.ApplyAsync());
        Assert.Equal(["Theirs"], setup.Names); Assert.Single(setup.Dialogs.FileActionQuestions);
    }

    [Theory]
    [InlineData(LibraryFolderKind.CloudSynced)]
    [InlineData(LibraryFolderKind.Network)]
    public async Task ASynchronizedOrNetworkFolderIsAcceptedWithAdvice(LibraryFolderKind kind)
    {
        var setup = await Open(kind: kind); setup.Dialogs.LibraryFolderAnswer = Chosen; await setup.Location.ChooseAsync();
        Assert.Equal(Strings.LibraryLocationCopy + "\n" + (kind == LibraryFolderKind.Network ? Strings.LibraryFolderNetwork : Strings.LibraryFolderCloud), setup.Location.Hint);
        Assert.Empty(setup.Dialogs.FileActionQuestions); Assert.True(await setup.Model.ApplyAsync());
    }

    // ---- what happens between the choice and the confirmation -------------------------------------------------------

    [Theory]
    [InlineData("gone")]
    [InlineData("changed")]
    public async Task AFolderThatChangedSinceItWasChosenAppliesNothing(string what)
    {
        var setup = await Open(); setup.Dialogs.LibraryFolderAnswer = Chosen; await setup.Location.ChooseAsync(); setup.Model.SignificantDigits++;
        if (what == "gone") setup.Files.Directories.Remove(Chosen); else setup.Files.Data[Path.Combine(Chosen, Sections)] = SectionBytes("Appeared");
        var before = setup.Snapshot();

        Assert.False(await setup.Model.ApplyAsync());

        string error = Assert.Single(setup.Dialogs.Errors);
        Assert.Contains(what == "gone" ? Strings.LibraryFolderNotFound : Strings.LibraryFolderContentChanged, error, StringComparison.Ordinal);
        Assert.Contains(Strings.LibraryFolderFailed, error, StringComparison.Ordinal); Assert.DoesNotContain(Strings.LibraryFolderOtherSettings, error, StringComparison.Ordinal);
        setup.AssertUnchanged(before); Assert.Empty(setup.Applied);
        // The dialog shows the folder that is in use, and the other changes can still be confirmed.
        Assert.Equal((Shared, true, true), (setup.Location.Folder, setup.Model.HasChanges, setup.Model.CanConfirm));
        Assert.True(await setup.Model.ApplyAsync()); Assert.Single(setup.Applied);
    }

    [Theory]
    [InlineData("conflict appears", false)]
    [InlineData("conflict appears", true)]
    [InlineData("mine changed", false)]
    [InlineData("mine changed", true)]
    [InlineData("theirs changed", false)]
    [InlineData("theirs changed", true)]
    public async Task OtherLibrariesThanTheAgreedOnesAreNotUsedWithoutAskingAgain(string what, bool afterTheLastExamination)
    {
        bool agreed = what != "conflict appears"; string mine = Path.Combine(Shared, Sections), theirs = Path.Combine(Chosen, Sections);
        var setup = await Open(files => { files.Data[theirs] = SectionBytes("Theirs"); if (!agreed) files.Data.TryRemove(mine, out _); });
        setup.Dialogs.LibraryFolderAnswer = Chosen; await setup.Location.ChooseAsync(); setup.Model.SignificantDigits++;
        Assert.Equal((agreed ? 1 : 0, true), (setup.Dialogs.FileActionQuestions.Count, setup.Location.HasChange));
        Dictionary<string, byte[]>? before = null;
        // The same number of entries as before, so only their content tells the difference.
        void Intervene()
        {
            setup.WhileApplying = null;
            if (what == "theirs changed") setup.Files.Data[theirs] = SectionBytes("Changed");
            else setup.Files.Data[mine] = SectionBytes("Changed 1", "Changed 2");
            before = setup.Snapshot();
        }
        if (afterTheLastExamination) setup.WhileApplying = Intervene; else Intervene();

        Assert.False(await setup.Model.ApplyAsync());

        string error = Assert.Single(setup.Dialogs.Errors);
        Assert.Contains(Strings.LibraryFolderContentChanged, error, StringComparison.Ordinal); Assert.Contains(Strings.LibraryFolderFailed, error, StringComparison.Ordinal);
        Assert.Equal(afterTheLastExamination, error.Contains(Strings.LibraryFolderOtherSettings, StringComparison.Ordinal));
        setup.AssertUnchanged(before!); Assert.Equal((Shared, Shared, false), (setup.Folder.Current, setup.Location.Folder, setup.Location.HasChange));
        // The library in use is shown as it is now, and the change is possible after agreeing to what is there now.
        Assert.Equal(what == "theirs changed" ? ["Mine 1", "Mine 2"] : ["Changed 1", "Changed 2"], setup.Names);
        int asked = setup.Dialogs.FileActionQuestions.Count;
        await setup.Location.ChooseAsync(); Assert.Equal(asked + 1, setup.Dialogs.FileActionQuestions.Count);
        Assert.True(await setup.Model.ApplyAsync());
        Assert.Equal(what == "theirs changed" ? ["Changed"] : ["Theirs"], setup.Names); Assert.Equal(Chosen, setup.Folder.Current);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AFolderThatAnotherInstanceChoseMeanwhileIsKept(bool theSame)
    {
        var setup = await Open(); setup.Dialogs.LibraryFolderAnswer = Chosen; await setup.Location.ChooseAsync();
        var another = new LibraryFolder(setup.Files, Shared, Shared, _ => LibraryFolderKind.Local); string now = theSame ? Chosen : Other;
        await another.ChangeAsync(await another.InspectAsync(now), TestContext.Current.CancellationToken);
        var before = setup.Snapshot();

        // The same choice is fulfilled already; another one is not overruled.
        Assert.Equal(theSame, await setup.Model.ApplyAsync());

        Assert.Equal(theSame ? 0 : 1, setup.Dialogs.Errors.Count); setup.AssertUnchanged(before);
        Assert.Equal((now, now, false), (setup.Folder.Current, setup.Location.Folder, setup.Model.HasChanges));
        Assert.Equal(["Mine 1", "Mine 2"], setup.Names); Assert.True(setup.Main.CanSaveSections);
    }

    [Fact]
    public async Task TheSameChoiceMadeElsewhereAfterTheLastExaminationIsFulfilled()
    {
        var setup = await Open(); setup.Dialogs.LibraryFolderAnswer = Chosen; await setup.Location.ChooseAsync(); setup.Model.SignificantDigits++;
        var another = new LibraryFolder(setup.Files, Shared, Shared, _ => LibraryFolderKind.Local);
        var theirs = await another.InspectAsync(Chosen);
        Dictionary<string, byte[]>? before = null;
        setup.WhileApplying = () => { another.ChangeAsync(theirs, TestContext.Current.CancellationToken).GetAwaiter().GetResult(); before = setup.Snapshot(); };

        // The limit guards against a change that waits for itself; a passing one never gets near it.
        Assert.True(await setup.Model.ApplyAsync().WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));

        Assert.Empty(setup.Dialogs.Errors); setup.AssertUnchanged(before!);
        Assert.Equal((Chosen, Chosen, false), (setup.Folder.Current, setup.Location.Folder, setup.Model.HasChanges));
        Assert.Equal(["Mine 1", "Mine 2"], setup.Names); Assert.True(setup.Main.CanSaveSections);
    }

    [Fact]
    public async Task RefusedPreferencesLeaveTheFolderAndTheChoice()
    {
        var setup = await Open(); setup.Dialogs.LibraryFolderAnswer = Chosen; await setup.Location.ChooseAsync(); setup.Model.SignificantDigits++;
        setup.Refusal = "Refused."; var before = setup.Snapshot();
        Assert.False(await setup.Model.ApplyAsync());
        Assert.Equal("Refused.", setup.Model.ErrorText); setup.AssertUnchanged(before); Assert.Equal((Chosen, Shared), (setup.Location.Folder, setup.Folder.Current));
        setup.Refusal = null;
        Assert.True(await setup.Model.ApplyAsync()); Assert.Equal(Chosen, setup.Folder.Current);
    }

    [Fact]
    public async Task AFailedCopyKeepsThePreviousFolderAndTellsThatTheOtherSettingsApply()
    {
        var setup = await Open(); setup.Dialogs.LibraryFolderAnswer = Chosen; await setup.Location.ChooseAsync(); setup.Model.SignificantDigits++;
        setup.Files.FailWritePath = Path.Combine(Chosen, Sections);
        Assert.False(await setup.Model.ApplyAsync());
        string error = Assert.Single(setup.Dialogs.Errors);
        foreach (string part in new[] { Strings.LibraryFolderSwitchFailed, Chosen, Strings.LibraryFolderFailed, Strings.LibraryFolderOtherSettings }) Assert.Contains(part, error, StringComparison.Ordinal);
        Assert.Single(setup.Applied); Assert.Equal((Shared, Shared, false), (setup.Folder.Current, setup.Location.Folder, setup.Model.HasChanges));
        Assert.Equal(["Mine 1", "Mine 2"], setup.Names); Assert.True(setup.Main.CanSaveSections);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ARunningExaminationHoldsTheConfirmationAndHasNoEffectAfterTheDialogClosed(bool closes)
    {
        var setup = await Open(); setup.Dialogs.LibraryFolderAnswer = closes ? TestPath("nowhere") : Chosen; setup.Dialogs.ConfirmFileAction = false;
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously); var go = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        setup.Files.BeforeRead = _ => { started.TrySetResult(); return go.Task; };
        var choosing = setup.Location.ChooseAsync(); await started.Task;
        Assert.Equal((false, true, Strings.LibraryLocationChecking), (setup.Model.CanConfirm, setup.Model.HoldsQuit, setup.Location.Hint));
        Assert.Equal(Shared, setup.Location.Folder);
        await setup.Location.ChooseAsync(); Assert.Single(setup.Dialogs.LibraryFolderStarts);      // not a second time
        if (closes) setup.Model.DiscardPending();
        go.SetResult(); await choosing;
        Assert.Equal((true, !closes), (setup.Model.CanConfirm, setup.Model.HasChanges)); Assert.Empty(setup.Dialogs.FileActionQuestions);
        Assert.Equal(!closes, setup.Model.HoldsQuit);
    }

    // ---- a folder that cannot be reached ----------------------------------------------------------------------------

    [Fact]
    public async Task AnUnreachableFolderIsNamedAndTheMovedOneCanBeAttached()
    {
        var setup = await Open(); setup.Dialogs.LibraryFolderAnswer = Chosen; await setup.Location.ChooseAsync(); await setup.Model.ApplyAsync();
        foreach (var (path, content) in setup.Snapshot().Where(f => f.Key.StartsWith(Chosen + Path.DirectorySeparatorChar, StringComparison.Ordinal)))
        { setup.Files.Data.TryRemove(path, out _); setup.Files.Data[Path.Combine(Other, Path.GetRelativePath(Chosen, path))] = content; }
        setup.Files.Directories.Remove(Chosen); await setup.Main.ReloadLibraryAsync(true);
        Assert.Equal((Chosen, true, Strings.LibraryLocationUnreachable), (setup.Location.Folder, setup.Location.IsUnreachable, setup.Location.Hint));
        setup.Dialogs.LibraryFolderAnswer = Other; await setup.Location.ChooseAsync();
        Assert.False(setup.Location.IsUnreachable); Assert.True(await setup.Model.ApplyAsync());
        Assert.Equal((Other, false), (setup.Folder.Current, setup.Location.IsUnreachable)); Assert.Equal(["Mine 1", "Mine 2"], setup.Names);
    }

    [Fact]
    public async Task TheShownFolderCanBeOpenedAndAFixedPlaceHasNoSection()
    {
        var setup = await Open(); setup.Location.OpenCommand.Execute(null); Assert.Equal([Shared], setup.Dialogs.OpenedFolders);
        setup.Dialogs.FolderOpens = false; setup.Location.OpenCommand.Execute(null); Assert.Equal([Strings.LibraryFolderUnavailable], setup.Dialogs.Errors);
        Assert.Null(new MainWindowViewModel(files: new Files(), services: TestServices.Create()).CreateLibraryLocation());
        Assert.False(new SettingsViewModel(UserSettings.Default, _ => Task.FromResult<string?>(null)).HasLibrary);
    }
}
