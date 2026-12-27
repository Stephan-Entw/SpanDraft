using System.Globalization;
using SpanDraft.Desktop.Libraries;
using SpanDraft.Desktop.Persistence;
using SpanDraft.Desktop.Resources;
using SpanDraft.Desktop.Services;

namespace SpanDraft.Desktop.ViewModels;

public enum LibraryNoticeTone { Error, Information }

/// <summary>
/// What a library page shows about its file, and the ways out it offers. Each state offers only its own way: a damaged
/// or missing file the restore of its offered version, a damaged file without an intact version an empty start, a
/// foreign or newer file nothing that writes, and an access failure a retry.
/// </summary>
public sealed record LibraryFileNotice(string Message, LibraryNoticeTone Tone)
{
    public bool CanReview { get; init; }
    public bool CanReload { get; init; }
    public string ReloadLabel { get; init; } = Strings.LibraryReload;
    /// <summary>The label of the restore of the offered version; null when the band offers none.</summary>
    public string? RestoreLabel { get; init; }
    /// <summary>The label of the version history in the band; null when the band does not show it.</summary>
    public string? HistoryLabel { get; init; }
    public bool CanStartEmpty { get; init; }
    public bool ShowFolder { get; init; }
    /// <summary>The folder of the libraries cannot be reached: another one can be chosen or the moved one attached again.</summary>
    public bool CanChooseFolder { get; init; }
}

/// <summary>What the user chose in the version history.</summary>
public enum LibraryHistoryChoice { Close, Restore, OtherFile }

/// <summary>
/// The versions of a library as the version history shows them, newest first. The list appears from the names of the versions;
/// their contents are checked one after the other while it is open, the selected version first. A version can be restored only
/// after its complete check.
/// </summary>
public sealed class LibraryVersionHistoryModel : ObservableObject
{
    private Item? _selected;
    private string? _notice;
    private bool _chosen, _closed;

    internal LibraryVersionHistoryModel(string title, string? notice, IReadOnlyList<Item> items, bool canRestore, string? emptyText)
    {
        Title = title; _notice = notice; Items = new(items); CanRestore = canRestore; EmptyText = emptyText;
        _selected = Preferred;
    }

    private Item? Preferred => Items.FirstOrDefault(i => i.CanRestore) ?? Items.FirstOrDefault();

    public string Title { get; }
    public string Intro => Strings.LibraryHistoryIntro;
    /// <summary>Why nothing can be restored now, or why the list is incomplete; null otherwise.</summary>
    public string? Notice { get => _notice; private set { if (Set(ref _notice, value)) Notify(nameof(HasNotice)); } }
    public bool HasNotice => Notice is not null;
    public System.Collections.ObjectModel.ObservableCollection<Item> Items { get; }
    public bool HasItems => Items.Count > 0;
    public string? EmptyText { get; }
    public bool HasEmptyText => EmptyText is not null;
    /// <summary>The current library file allows a restore at all (it is no newer or foreign file and could be read).</summary>
    public bool CanRestore { get; }
    /// <summary>Completes when every version was checked or the history was closed.</summary>
    internal Task Checking { get; private set; } = Task.CompletedTask;

    public Item? Selected
    {
        get => _selected;
        set { if (Set(ref _selected, value)) { _chosen = true; Notify(nameof(CanRestoreSelected)); } }
    }

    public bool CanRestoreSelected => CanRestore && Selected?.CanRestore == true;

    /// <summary>Checks the versions in the background; <paramref name="describe"/> gives a checked version its row.</summary>
    internal void Check(Func<LibraryVersion, Task<LibraryVersion?>> check, Func<LibraryVersion, Item> describe) => Checking = CheckAsync(check, describe);

    /// <summary>Ends the checks; the version being checked is the last one.</summary>
    internal void Close() => _closed = true;

    private async Task CheckAsync(Func<LibraryVersion, Task<LibraryVersion?>> check, Func<LibraryVersion, Item> describe)
    {
        while (!_closed)
        {
            var item = Selected is { IsChecked: false } selected ? selected : Items.FirstOrDefault(i => !i.IsChecked);
            if (item is null) return;
            var version = await check(item.Version);
            if (version is null) Items.Remove(item);
            else item.Update(describe(version));
            if (version?.Status == LibraryVersionStatus.Inaccessible) Notice ??= Strings.LibraryVersionsIncomplete;
            // Until the user chose a version, the newest one that can be restored is selected.
            if (!_chosen || Selected is null) Set(ref _selected, Preferred, nameof(Selected));
            Notify(nameof(CanRestoreSelected));
        }
    }

    /// <summary>One version: when it was saved, how it came about, what it holds and what it is.</summary>
    public sealed class Item(LibraryVersion version, string when, string reason, string entries, string? status, bool canRestore) : ObservableObject
    {
        public LibraryVersion Version { get; private set; } = version;
        public string When { get; } = when;
        public string Reason { get; } = reason;
        public string Entries { get; private set; } = entries;
        public string? Status { get; private set; } = status;
        public bool CanRestore { get; private set; } = canRestore;
        public bool HasStatus => Status is not null;
        public bool IsChecked => Version.Status != LibraryVersionStatus.Unchecked;

        internal void Update(Item other)
        {
            (Version, Entries, Status, CanRestore) = (other.Version, other.Entries, other.Status, other.CanRestore);
            Notify(nameof(Entries)); Notify(nameof(Status)); Notify(nameof(HasStatus)); Notify(nameof(CanRestore));
        }
    }
}

/// <summary>The findings of a section library file as the review dialog shows them.</summary>
public sealed class SectionLibraryReviewModel
{
    internal SectionLibraryReviewModel(SectionLibraryReview review)
    {
        Review = review;
        Groups = review.MissingGroups.Select(group => new Group(
            string.Format(CultureInfo.CurrentCulture, Strings.SectionLibraryReviewGroup, group.Name),
            string.Format(CultureInfo.CurrentCulture, Strings.SectionLibraryReviewMembers, string.Join(", ", group.Members)),
            group.Spellings.Count > 1
                ? string.Format(CultureInfo.CurrentCulture, Strings.SectionLibraryReviewSpellings, string.Join(", ", group.Spellings.Skip(1)))
                : null)).ToArray();
    }

    internal SectionLibraryReview Review { get; }
    public string Title => Strings.SectionLibraryReviewTitle;
    public string Intro => Strings.SectionLibraryReviewIntro;
    public IReadOnlyList<Group> Groups { get; }
    public string BackupNote => Strings.SectionLibraryReviewBackup;
    public string ConfirmLabel => Strings.LibraryRepair;

    /// <summary>One restored group: what it is called and which sections join it.</summary>
    public sealed record Group(string Heading, string Members, string? Spellings)
    {
        public bool HasSpellings => Spellings is not null;
    }
}

/// <summary>
/// The library file actions of one workspace: the notice of each library and the ways out of its states. All actions run
/// through the services, which never overwrite what someone else wrote; open editor drafts are not touched, their saves
/// are checked against the state they find.
/// </summary>
public sealed partial class MainWindowViewModel
{
    private static string Noun(bool sections) => LibraryFolderTexts.Noun(sections);
    private LibraryState<UserSectionLibrary> SectionState => _services.Sections.State;
    private LibraryState<UserMaterialLibrary> MaterialState => _services.Materials.State;

    /// <summary>The state of one library file as the page needs it, the same for both libraries.</summary>
    private sealed record FileView(LibraryFailure? Failure, bool HasKnownContent, bool IsOutdated, bool HasReview, bool IsMissing,
        byte[]? Content, LibraryVersionInventory? Versions, LibraryFile? File);

    private static FileView View<T>(LibraryState<T> state, LibraryFile? file) where T : class =>
        new(state.Failure, state.HasKnownContent, state.IsOutdated, state.Review is not null, state.IsMissing, state.Content, state.Versions, file);

    private FileView FileState(bool sections) => sections
        ? View(SectionState, _services.Sections.File)
        : View(MaterialState, _services.Materials.File);

    /// <summary>The message of a library that cannot be read, by its kind; null for a readable library.</summary>
    private static string? FailureText(LibraryFailure? failure, bool sections) => failure?.Kind switch
    {
        null => null,
        LibraryFailureKind.Damaged => Format(Strings.LibraryDamaged, Noun(sections)),
        LibraryFailureKind.ForeignFormat => Format(Strings.LibraryForeign, Noun(sections)),
        LibraryFailureKind.NewerVersion => Format(Strings.LibraryNewer, Noun(sections)),
        LibraryFailureKind.Access => Format(Strings.LibraryAccess, Noun(sections)),
        _ => sections ? Strings.SectionLibraryUnavailable : Strings.MaterialLibraryUnavailable
    };

    /// <summary>Why a readable library cannot be changed now; null when it can.</summary>
    private string? BlockedText(bool sections)
    {
        var view = FileState(sections);
        return view.Failure is not null ? FailureText(view.Failure, sections)
            : view.HasReview ? Strings.SectionLibraryNeedsReview
            : view.IsOutdated ? Format(Strings.LibraryOutdated, Noun(sections))
            : null;
    }

    /// <summary>Why the section library cannot be changed now (failure, review or outdated); null when it can.</summary>
    internal string? SectionLibraryBlocked => BlockedText(true);

    /// <summary>Why a change of the library was refused as unavailable, in the words of its state.</summary>
    private string UnavailableText(bool sections) => BlockedText(sections)
        ?? (sections ? Strings.SectionLibraryUnavailable : Strings.MaterialLibraryUnavailable);

    /// <summary>When a version was saved, in local time and the culture of the user.</summary>
    private static string When(LibraryVersion version) => version.SavedUtc.ToLocalTime().ToString("g", CultureInfo.CurrentCulture);

    private static string Entries(int count, bool sections) => LibraryFolderTexts.Entries(count, sections);

    private static string Offer(LibraryVersion version, bool sections) => Format(
        version.IsConfirmed ? Strings.LibraryOfferConfirmed : Strings.LibraryOfferUnconfirmed, When(version), Entries(version.Entries, sections));

    /// <summary>The notice of the library page; null when the file is readable, reviewed, current and present.</summary>
    internal LibraryFileNotice? FileNotice(bool sections)
    {
        var view = FileState(sections);
        if (view.File is null || view.Failure?.Kind == LibraryFailureKind.NotLoaded) return null;
        if (view.Failure is { Kind: LibraryFailureKind.Damaged }) return DamagedNotice(view, sections);
        if (view.Failure?.Cause is LibraryFolderUnavailableException missing)
            return new(Format(Strings.LibraryFolderMissing, missing.Folder), LibraryNoticeTone.Error)
                { CanReload = true, ReloadLabel = Strings.Retry, CanChooseFolder = CanChangeLibraryFolder };
        if (view.Failure is not null)
        {
            bool access = view.Failure.Kind == LibraryFailureKind.Access;
            return new(FailureText(view.Failure, sections)!, LibraryNoticeTone.Error)
                { CanReload = access, ReloadLabel = access ? Strings.Retry : Strings.LibraryReload, ShowFolder = true };
        }
        if (view.HasReview) return new(Strings.SectionLibraryNeedsReview, LibraryNoticeTone.Information) { CanReview = true };
        if (view.IsOutdated) return new(Format(Strings.LibraryOutdated, Noun(sections)), LibraryNoticeTone.Information) { CanReload = true };
        // A missing file is a new, empty library; it is pointed out only when a kept version can bring it back.
        if (view.IsMissing && view.Versions?.Offered is { } offered)
            return new(Format(Strings.LibraryMissing, Noun(sections)) + " " + Offer(offered, sections), LibraryNoticeTone.Information)
            {
                RestoreLabel = offered.IsConfirmed ? Strings.LibraryRestore : Strings.LibraryRestoreUnconfirmed,
                HistoryLabel = Strings.LibraryMoreVersions
            };
        return null;
    }

    /// <summary>
    /// A damaged file offers exactly one obvious way: the newest confirmed intact version, else an unconfirmed intact save,
    /// else (only when every version could be checked and none is intact) an empty start. Versions that cannot be listed or
    /// read are reported as such, and nothing that replaces the file is offered until they can.
    /// </summary>
    private static LibraryFileNotice DamagedNotice(FileView view, bool sections)
    {
        string damaged = Format(Strings.LibraryDamaged, Noun(sections)) + " ";
        var versions = view.Versions;
        if (versions is null || !versions.IsAccessible)
            return new(damaged + Strings.LibraryVersionsInaccessible, LibraryNoticeTone.Error)
                { CanReload = true, ReloadLabel = Strings.Retry, ShowFolder = true };
        if (versions.Offered is { } offered)
            return new(damaged + Offer(offered, sections), LibraryNoticeTone.Error)
            {
                RestoreLabel = offered.IsConfirmed ? Strings.LibraryRestore : Strings.LibraryRestoreUnconfirmed,
                HistoryLabel = Strings.LibraryMoreVersions, ShowFolder = true
            };
        if (versions.HasInaccessibleVersions)
            return new(damaged + Strings.LibraryVersionsIncomplete, LibraryNoticeTone.Error)
                { CanReload = true, ReloadLabel = Strings.Retry, HistoryLabel = Strings.LibraryVersionHistory, ShowFolder = true };
        bool any = versions.StateCount > 0;
        return new(damaged + Format(any ? Strings.LibraryNoIntactVersion : Strings.LibraryNoVersions, Noun(sections)), LibraryNoticeTone.Error)
        {
            CanStartEmpty = view.Content is not null,
            HistoryLabel = versions.Versions.Count > 0 ? Strings.LibraryVersionHistory : null,
            ShowFolder = true
        };
    }

    internal bool HasLibraryFile(bool sections) => FileState(sections).File is not null;

    internal bool CanReloadLibrary(bool sections) => FileState(sections).File is not null && !IsBusy;

    /// <summary>The version history can be shown once the library was loaded.</summary>
    internal bool CanShowLibraryHistory(bool sections)
    {
        var view = FileState(sections);
        return view.File is not null && view.Failure?.Kind != LibraryFailureKind.NotLoaded && !IsBusy;
    }

    /// <summary>Reads the library file again; open drafts stay as they are.</summary>
    internal Task ReloadLibraryAsync(bool sections) => LibraryFileActionAsync(async () =>
    {
        if (sections) await _services.Sections.ReloadAsync(); else await _services.Materials.ReloadAsync();
        return null;
    });

    /// <summary>Shows the findings of the section library with the repair, and applies the repair the user confirmed.</summary>
    internal Task ReviewSectionLibraryAsync() => LibraryFileActionAsync(async () =>
    {
        if (_services.Sections.Review is not { } review || _dialogs is null) return null;
        if (!await _dialogs.ConfirmLibraryRepairAsync(new SectionLibraryReviewModel(review))) return null;
        var result = await _services.Sections.RepairAsync(review);
        return result.Succeeded ? Done(Strings.SectionLibraryRepaired) : Failed(Describe(result, UnavailableText(true)));
    });

    /// <summary>The file actions of one library, bound to its service.</summary>
    private IFileActions Actions(bool sections) => sections
        ? new FileActions<UserSectionLibrary>(this, true, () => SectionState, _services.Sections.ListVersionNamesAsync,
            _services.Sections.CheckVersionAsync, _services.Sections.HoldVersionsAsync, _services.Sections.RestoreCandidateAsync, _services.Sections.InspectRestoreAsync, _services.Sections.RestoreAsync,
            _services.Sections.StartEmptyAsync, library => library.All.Count)
        : new FileActions<UserMaterialLibrary>(this, false, () => MaterialState, _services.Materials.ListVersionNamesAsync,
            _services.Materials.CheckVersionAsync, _services.Materials.HoldVersionsAsync, _services.Materials.RestoreCandidateAsync, _services.Materials.InspectRestoreAsync, _services.Materials.RestoreAsync,
            _services.Materials.StartEmptyAsync, library => library.All.Count);

    /// <summary>Restores the version the band offers for a damaged or missing file; nothing intact is replaced, so it needs no question.</summary>
    internal Task RestoreOfferedLibraryAsync(bool sections) => LibraryFileActionAsync(() => Actions(sections).RestoreOfferedAsync());

    /// <summary>Shows the versions; restores the one the user chose (after a short question when an intact library is replaced).</summary>
    internal Task ShowLibraryHistoryAsync(bool sections) => LibraryFileActionAsync(() => Actions(sections).HistoryAsync());

    /// <summary>Replaces a damaged file without intact version by an empty library, after a short question.</summary>
    internal Task StartEmptyLibraryAsync(bool sections) => LibraryFileActionAsync(() => Actions(sections).StartEmptyAsync());

    private interface IFileActions
    {
        Task<FileActionOutcome?> RestoreOfferedAsync();
        Task<FileActionOutcome?> HistoryAsync();
        Task<FileActionOutcome?> StartEmptyAsync();
    }

    private sealed class FileActions<T>(MainWindowViewModel owner, bool sections, Func<LibraryState<T>> state,
        Func<Task<LibraryVersionInventory>> list, Func<LibraryVersion, Task<LibraryVersion?>> check, Func<Task<IAsyncDisposable?>> hold,
        Func<LibraryVersion, Task<LibraryRestoreCandidate<T>>> candidate,
        Func<string, Task<LibraryRestoreCandidate<T>>> inspect,
        Func<LibraryRestoreCandidate<T>, LibraryState<T>, Task<LibraryMutationResult>> restore,
        Func<LibraryState<T>, Task<LibraryMutationResult>> startEmpty, Func<T, int> count) : IFileActions where T : class
    {
        private IProjectDialogs? Dialogs => owner._dialogs;

        public async Task<FileActionOutcome?> RestoreOfferedAsync()
        {
            var seen = state();
            if (seen.Versions?.Offered is not { } offered || owner.FileNotice(sections)?.RestoreLabel is null) return null;
            await using var held = await hold();
            var chosen = await candidate(offered);
            return chosen.CanRestore ? Outcome(await restore(chosen, seen)) : Failed(Strings.LibrarySourceChanged);
        }

        public async Task<FileActionOutcome?> StartEmptyAsync()
        {
            var seen = state();
            if (Dialogs is null || owner.FileNotice(sections) is not { CanStartEmpty: true }) return null;
            if (!await Dialogs.ConfirmLibraryFileActionAsync(Format(Strings.LibraryStartEmptyQuestion, Noun(sections)),
                    Strings.LibraryStartEmptyDetail, Strings.LibraryStartEmpty)) return null;
            var result = await startEmpty(seen);
            return result.Succeeded ? Done(Format(Strings.LibraryStartEmptyDone, Noun(sections))) : Failed(Describe(result, owner.UnavailableText(sections)));
        }

        public async Task<FileActionOutcome?> HistoryAsync()
        {
            if (Dialogs is null) return null;
            var seen = state();
            // No version disappears from the list, or before its restore, through a cleanup of any SpanDraft process.
            await using var held = await hold();
            var model = History(seen, await list());
            model.Check(check, Row);
            LibraryHistoryChoice choice;
            try { choice = await Dialogs.ShowLibraryHistoryAsync(model); }
            finally { model.Close(); }
            switch (choice)
            {
                case LibraryHistoryChoice.Restore when model is { CanRestoreSelected: true, Selected: { } item }:
                    var chosen = await candidate(item.Version);
                    if (!chosen.CanRestore) return Failed(Strings.LibrarySourceChanged);
                    if (Intact(seen) && !await ConfirmAsync(Format(Strings.LibraryRestoreVersionQuestion, Noun(sections), item.When), chosen))
                        return null;
                    return Outcome(await restore(chosen, seen));
                case LibraryHistoryChoice.OtherFile when model.CanRestore:
                    return await RestoreFileAsync(seen);
                default:
                    return null;
            }
        }

        /// <summary>A file from outside: completely validated, shown and confirmed before anything is written.</summary>
        private async Task<FileActionOutcome?> RestoreFileAsync(LibraryState<T> seen)
        {
            var file = owner.FileState(sections).File!;
            string? path = await Dialogs!.PickLibraryCopyAsync(Format(Strings.LibraryRestoreFileTitle, Noun(sections)), file.Directory);
            if (path is null) return null;
            var chosen = await inspect(path);
            if (RestoreRefusal(chosen.Failure, path, file, sections) is { } refusal) return Failed(refusal);
            if (!await ConfirmAsync(Format(Strings.LibraryRestoreQuestion, Path.GetFileName(path)), chosen)) return null;
            return Outcome(await restore(chosen, seen));
        }

        /// <summary>A readable library is replaced only after a short question; a damaged or missing one is not.</summary>
        private static bool Intact(LibraryState<T> seen) => seen.IsAvailable && !seen.IsMissing;

        private Task<bool> ConfirmAsync(string question, LibraryRestoreCandidate<T> chosen)
        {
            int entries = count(chosen.Library!);
            string detail = (entries == 1 ? Strings.LibraryRestoreContentOne : Format(Strings.LibraryRestoreContent, entries))
                + (chosen.Review is not null ? " " + Strings.LibraryRestoreReview : "") + "\n\n" + Strings.LibraryRestoreKeepsCurrent;
            return Dialogs!.ConfirmLibraryFileActionAsync(question, detail, Strings.LibraryRestore);
        }

        private FileActionOutcome? Outcome(LibraryMutationResult result) => result.Succeeded
            ? Done(Format(Strings.LibraryRestoreDone, Noun(sections)))
            : Failed(result.Conflict == LibraryConflictKind.SourceChanged ? Strings.LibrarySourceChanged : Describe(result, Strings.LibraryRestoreBlocked));

        private LibraryVersionHistoryModel.Item Row(LibraryVersion version) => new(version, When(version), ReasonText(version.Reason),
            version.Status is LibraryVersionStatus.Intact or LibraryVersionStatus.NeedsReview ? Entries(version.Entries, sections) : "",
            StatusText(version), version.CanRestore && !version.IsCurrent);

        private LibraryVersionHistoryModel History(LibraryState<T> seen, LibraryVersionInventory inventory)
        {
            string? blocked = seen.Failure?.Kind switch
            {
                LibraryFailureKind.NewerVersion => Strings.LibraryHistoryBlockedNewer,
                LibraryFailureKind.ForeignFormat => Format(Strings.LibraryHistoryBlockedForeign, Noun(sections)),
                LibraryFailureKind.Access => Strings.LibraryHistoryBlockedAccess,
                _ => null
            };
            string? notice = blocked
                ?? (!inventory.IsAccessible ? Strings.LibraryVersionsInaccessible
                : inventory.HasInaccessibleVersions ? Strings.LibraryVersionsIncomplete : null);
            bool canRestore = blocked is null && seen.HasKnownContent;
            var items = inventory.Versions.Select(Row).ToArray();
            return new(Format(Strings.LibraryHistoryTitle, Noun(sections)), notice, items, canRestore,
                inventory.IsAccessible && items.Length == 0 ? Strings.LibraryHistoryEmpty : null);
        }
    }

    private static string ReasonText(LibraryVersionReason reason) => reason switch
    {
        LibraryVersionReason.Existing => Strings.LibraryVersionExisting,
        LibraryVersionReason.Repaired => Strings.LibraryVersionRepaired,
        LibraryVersionReason.Restored => Strings.LibraryVersionRestored,
        LibraryVersionReason.Empty => Strings.LibraryVersionEmpty,
        LibraryVersionReason.Damaged => Strings.LibraryVersionDamaged,
        _ => Strings.LibraryVersionSaved
    };

    private static string? StatusText(LibraryVersion version) => version.Status switch
    {
        LibraryVersionStatus.Unchecked => Strings.LibraryVersionChecking,
        LibraryVersionStatus.Inaccessible => Strings.LibraryVersionInaccessible,
        LibraryVersionStatus.Altered => Strings.LibraryVersionAltered,
        LibraryVersionStatus.NewerVersion => Strings.LibraryVersionNewer,
        LibraryVersionStatus.ForeignFormat => Strings.LibraryVersionForeign,
        LibraryVersionStatus.Damaged => version.IsDamagedOriginal ? null : Strings.LibraryVersionIsDamaged,
        _ when version.IsCurrent => Strings.LibraryVersionCurrent,
        _ when !version.IsConfirmed => Strings.LibraryVersionUnconfirmed,
        LibraryVersionStatus.NeedsReview => Strings.LibraryVersionNeedsReview,
        _ => null
    };

    private static string? RestoreRefusal(LibraryFailure? failure, string path, LibraryFile file, bool sections)
    {
        if (string.Equals(Path.GetFullPath(path), Path.GetFullPath(file.Path),
                OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
            return Strings.LibraryRestoreItself;
        return failure?.Kind switch
        {
            null => null,
            LibraryFailureKind.Damaged => Strings.LibraryRestoreDamaged,
            LibraryFailureKind.ForeignFormat => Format(Strings.LibraryRestoreForeign, Noun(sections)),
            LibraryFailureKind.NewerVersion => Strings.LibraryRestoreNewer,
            _ => Strings.LibraryRestoreUnreadable
        };
    }

    /// <summary>The libraries have a folder the user can choose; false for a composition with a fixed place.</summary>
    internal bool CanChangeLibraryFolder => _services.LibraryFolder is not null;

    /// <summary>The folder of the libraries for the settings; null for a composition with a fixed place.</summary>
    internal LibraryLocationViewModel? CreateLibraryLocation() => _services.LibraryFolder is { } folder ? new(this, folder) : null;

    internal bool IsLibraryFolderUnreachable => _services.Sections.State.Failure?.Cause is LibraryFolderUnavailableException
        || _services.Materials.State.Failure?.Cause is LibraryFolderUnavailableException;

    /// <summary>
    /// The way out of a folder that cannot be reached, on the library page: lets the user choose another one or attach the
    /// moved one. What happens to each library is shown first, and the change is confirmed there.
    /// </summary>
    internal Task ChangeLibraryFolderAsync() => LibraryFileActionAsync(async () =>
    {
        if (_dialogs is null || _services.LibraryFolder is not { } folder) return null;
        string before = folder.Current;
        var (chosen, preview) = await new LibraryFolderChooser(_dialogs, folder).ChooseAsync(before);
        if (!chosen) return null;
        // The folder in use can be reached again.
        if (preview is null) { await ReloadLibrariesAsync(); return null; }
        // Agreeing to use other libraries was the confirmation already.
        if (preview.Differences.Count == 0)
        {
            var detail = new List<string> { preview.IsEmpty ? Strings.LibraryFolderEmpty : LibraryFolderTexts.Lines(preview) };
            if (LibraryFolderTexts.Advice(preview) is { } advice) detail.Add(advice);
            detail.Add(Format(Strings.LibraryFolderKeepsOld, before));
            if (!await _dialogs.ConfirmLibraryFileActionAsync(Format(Strings.LibraryFolderQuestion, preview.Folder), string.Join("\n\n", detail), Strings.LibraryFolderConfirm)) return null;
        }
        return await SwitchFolderAsync(folder, preview) is { } failure ? Failed(failure + "\n\n" + Strings.LibraryFolderFailed) : Done(Format(Strings.LibraryFolderDone, preview.Folder));
    });

    /// <summary>Changes the folder as previewed; returns why it did not happen, or null.</summary>
    internal async Task<string?> SwitchLibraryFolderAsync(LibraryFolderPreview preview)
    {
        string? failure = null;
        if (_services.LibraryFolder is { } folder
            && await LibraryOperationAsync(async () => { failure = await SwitchFolderAsync(folder, preview); return null; }) is { } busy) failure = busy;
        RefreshLibraryPage();
        return failure;
    }

    /// <summary>Shows the libraries and their folder as they are now, after something changed them or the folder elsewhere.</summary>
    internal async Task ReloadLibraryFolderAsync()
    {
        await LibraryOperationAsync(async () => { await ReloadLibrariesAsync(); return null; });
        RefreshLibraryPage();
    }

    private async Task<string?> SwitchFolderAsync(LibraryFolder folder, LibraryFolderPreview preview)
    {
        try { await Task.Run(() => folder.ChangeAsync(preview)); }
        catch (LibraryFolderChangedException) { await ReloadLibrariesAsync(); return Strings.LibraryFolderContentChanged; }
        catch (LibraryFolderUnavailableException) { return Strings.LibraryLocationUnreachable; }
        catch (Exception e) when (LibraryFailure.IsFailure(e)) { return IsDiskFull(e) ? Strings.LibraryFolderNoSpace : Strings.LibraryFolderSwitchFailed; }
        await ReloadLibrariesAsync();
        return null;
    }

    private async Task ReloadLibrariesAsync()
    {
        await _services.Materials.ReloadAsync();
        await _services.Sections.ReloadAsync();
    }

    /// <summary>Opens the folder of the library file; its versions are in the folder „Backups“ there.</summary>
    internal async Task OpenLibraryFolderAsync(bool sections)
    {
        if (_dialogs is null || FileState(sections).File is not { } file) return;
        if (!await _dialogs.OpenFolderAsync(file.Directory)) await _dialogs.ShowErrorAsync(Strings.LibraryFolderUnavailable);
    }

    /// <summary>What the user is told after a file action: its result, or why it did not happen.</summary>
    private sealed record FileActionOutcome(string Message, bool IsError);
    private static FileActionOutcome Done(string message) => new(message, false);
    private static FileActionOutcome? Failed(string? message) => message is null ? null : new(message, true);

    /// <summary>Runs one file action under the workspace's library operation and tells the user its outcome.</summary>
    private async Task LibraryFileActionAsync(Func<Task<FileActionOutcome?>> action)
    {
        FileActionOutcome? outcome = null;
        if (await LibraryOperationAsync(async () => { outcome = await action(); return null; }) is { } busy) outcome = Failed(busy);
        RefreshLibraryPage();
        if (outcome is null || _dialogs is null) return;
        if (outcome.IsError) await _dialogs.ShowErrorAsync(outcome.Message);
        else await _dialogs.ShowInformationAsync(outcome.Message);
    }

    private static string Format(string format, params object?[] values) => string.Format(CultureInfo.CurrentCulture, format, values);
}
