using SpanDraft.Desktop.Resources;

namespace SpanDraft.Desktop.ViewModels;

/// <summary>
/// The library file band and menu of a library page, the same for materials and sections: the state of the file in
/// words and the actions that lead out of it. Import, export, reload and the version history are always in the menu; the
/// band shows only what the current state needs. The folder of both libraries is a setting (<see cref="LibraryLocationViewModel"/>).
/// </summary>
public sealed class LibraryFileNoticeViewModel : ObservableObject
{
    private readonly MainWindowViewModel _owner;
    private readonly bool _sections;
    private LibraryFileNotice? _notice;

    internal LibraryFileNoticeViewModel(MainWindowViewModel owner, bool sections)
    {
        _owner = owner;
        _sections = sections;
        ReviewCommand = new(() => _ = owner.ReviewSectionLibraryAsync(), () => _notice?.CanReview == true && !owner.IsBusy);
        ReloadCommand = new(() => _ = owner.ReloadLibraryAsync(sections), () => owner.CanReloadLibrary(sections));
        RestoreCommand = new(() => _ = owner.RestoreOfferedLibraryAsync(sections), () => _notice?.RestoreLabel is not null && !owner.IsBusy);
        HistoryCommand = new(() => _ = owner.ShowLibraryHistoryAsync(sections), () => owner.CanShowLibraryHistory(sections));
        StartEmptyCommand = new(() => _ = owner.StartEmptyLibraryAsync(sections), () => _notice?.CanStartEmpty == true && !owner.IsBusy);
        ImportCommand = new(() => _ = owner.ImportLibraryAsync(sections), () => owner.CanImportLibrary(sections));
        ImportDrawingsCommand = new(() => _ = owner.ImportDrawingsAsync(), () => sections && owner.CanImportLibrary(true));
        ExportCommand = new(() => _ = owner.ExportLibraryAsync(sections), () => owner.CanExportLibrary(sections));
        ChangeFolderCommand = new(() => _ = owner.ChangeLibraryFolderAsync(), () => CanChangeFolder && !owner.IsBusy);
        OpenFolderCommand = new(() => _ = owner.OpenLibraryFolderAsync(sections), () => HasFile);
        Refresh();
    }

    public ActionCommand ReviewCommand { get; }
    public ActionCommand ReloadCommand { get; }
    /// <summary>Restores the version the band offers for a damaged or missing file.</summary>
    public ActionCommand RestoreCommand { get; }
    public ActionCommand HistoryCommand { get; }
    public ActionCommand StartEmptyCommand { get; }
    /// <summary>Adds the entries of another library file after a preview.</summary>
    public ActionCommand ImportCommand { get; }
    /// <summary>Adds the sections of several CAD drawings after one preview; for the section library only.</summary>
    public ActionCommand ImportDrawingsCommand { get; }
    public bool HasDrawings => _sections;
    /// <summary>Writes chosen entries to a library file of their own.</summary>
    public ActionCommand ExportCommand { get; }
    public ActionCommand OpenFolderCommand { get; }
    /// <summary>Lets the user choose another folder for both libraries while the current one cannot be reached.</summary>
    public ActionCommand ChangeFolderCommand { get; }
    public bool CanChangeFolder => _owner.CanChangeLibraryFolder;
    public bool ShowChooseFolder => _notice?.CanChooseFolder == true;

    /// <summary>False without persistence: then there is no file and no menu.</summary>
    public bool HasFile => _owner.HasLibraryFile(_sections);
    public bool IsVisible => _notice is not null;
    public string? Message => _notice?.Message;
    public bool IsError => _notice?.Tone == LibraryNoticeTone.Error;
    public bool ShowReview => _notice?.CanReview == true;
    public bool ShowReload => _notice?.CanReload == true;
    public string ReloadLabel => _notice?.ReloadLabel ?? Strings.LibraryReload;
    public bool ShowRestore => _notice?.RestoreLabel is not null;
    public string RestoreLabel => _notice?.RestoreLabel ?? Strings.LibraryRestore;
    public bool ShowHistory => _notice?.HistoryLabel is not null;
    public string HistoryLabel => _notice?.HistoryLabel ?? Strings.LibraryVersionHistory;
    public bool ShowStartEmpty => _notice?.CanStartEmpty == true;
    public bool ShowOpenFolder => _notice?.ShowFolder == true;

    public void Refresh()
    {
        _notice = _owner.FileNotice(_sections);
        foreach (var name in new[] { nameof(HasFile), nameof(IsVisible), nameof(Message), nameof(IsError), nameof(ShowReview),
                     nameof(ShowReload), nameof(ReloadLabel), nameof(ShowRestore), nameof(RestoreLabel), nameof(ShowHistory),
                     nameof(HistoryLabel), nameof(ShowStartEmpty), nameof(ShowOpenFolder), nameof(ShowChooseFolder), nameof(CanChangeFolder) })
            Notify(name);
        ReviewCommand.Refresh(); ReloadCommand.Refresh(); RestoreCommand.Refresh(); HistoryCommand.Refresh();
        StartEmptyCommand.Refresh(); ImportCommand.Refresh(); ImportDrawingsCommand.Refresh(); ExportCommand.Refresh(); OpenFolderCommand.Refresh(); ChangeFolderCommand.Refresh();
    }
}
