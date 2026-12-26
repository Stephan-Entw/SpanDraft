using SpanDraft.Core.Sections;
using SpanDraft.Core.Beams;
using SpanDraft.Core.Materials;
using SpanDraft.Desktop.Libraries;
using SpanDraft.Desktop.Presentation;
using SpanDraft.Desktop.Resources;
using SpanDraft.Desktop.Sections;
using SpanDraft.Desktop.Persistence;
using SpanDraft.Desktop.Services;

namespace SpanDraft.Desktop.ViewModels;

/// <summary>
/// Library access of one workspace: it shows the shared libraries, translates their technical states into the existing UI
/// texts and forwards edits to the services. It owns neither snapshots nor persistence.
/// </summary>
public sealed partial class MainWindowViewModel
{
    // The calling mode stays live, including its project recovery slot.
    private ObservableObject? _libraryPage;
    /// <summary>The editing session of the open section library, if any; it lives in the library page.</summary>
    private SectionDefinitionViewModel? LibraryEditor => (_libraryPage as SectionLibraryViewModel)?.Editor;
    public ActionCommand ProfilesCommand { get; }
    public ActionCommand MaterialsCommand { get; }
    public bool IsLibraryOpen => _libraryPage is not null;
    private bool CanOpenLibrary => !_disposed && !IsWorkspaceBusy && !IsRecoveryFaulted &&
        Workspace is MainWorkspaceKind.Start or MainWorkspaceKind.BeamEditor or MainWorkspaceKind.ProjectSetup;
    private bool LibraryHasOperation => LibraryEditor?.IsWriting == true ||
        _libraryPage is MaterialSelectionViewModel { IsActionBusy: true } or MaterialSelectionViewModel { IsEditing: true };
    private SectionDefinitionViewModel? ActiveDefinition => LibraryEditor ?? Setup.Definition;
    private bool CanChangeLibraryUnits(UnitProfile profile) =>
        LibraryEditor?.CanApplyInputUnits(profile) != false && _libraryPage is not MaterialSelectionViewModel { IsEditing: true };

    internal void OpenLibrary(bool sections, bool forSelection = false)
    {
        if (!CanOpenLibrary) return;
        _libraryPage = sections ? new SectionLibraryViewModel(this, forSelection && Mode == MainViewMode.ProjectSetup ? Setup : null) : new MaterialSelectionViewModel(this);
        ChangeLibraryPage();
    }

    internal void ResumeLibrary(SectionLibraryViewModel library)
    {
        if (!CanOpenLibrary || !Setup.IsOverview) return;
        _libraryPage = library;
        library.Refresh();
        ChangeLibraryPage();
    }

    internal void CloseLibrary()
    {
        if (IsWorkspaceBusy) return;
        if (LibraryEditor is not null) { _ = CloseLibraryAsync(); return; }
        _libraryPage = null;
        ChangeLibraryPage();
    }

    /// <summary>Closes the library; an open editing session is left through the one shared confirmation.</summary>
    internal async Task<bool> CloseLibraryAsync()
    {
        if (IsWorkspaceBusy) return false;
        if (_libraryPage is SectionLibraryViewModel { Editor: not null } list && !await list.TryLeaveEditAsync()) return false;
        if (IsWorkspaceBusy) return false;
        _libraryPage = null;
        ChangeLibraryPage();
        return true;
    }

    /// <summary>The single confirmation before an unsaved library draft is given up.</summary>
    internal Task<bool> ConfirmDiscardLibraryDraftAsync() =>
        _dialogs is null ? Task.FromResult(true) : RunOperationAsync(() => _dialogs.ConfirmDiscardDraftAsync(Strings.MySections));

    internal void ChangeLibraryPage()
    {
        if (Editor is { } editor) editor.IsProjectSetupOpen = Mode == MainViewMode.ProjectSetup || IsLibraryOpen;
        Notify(nameof(IsLibraryOpen));
        NotifyWorkspaceContent();
        NotifySession();
    }

    private void RefreshLibraryPage()
    {
        if (_libraryPage is MaterialSelectionViewModel materials) materials.Refresh();
        if (_libraryPage is SectionLibraryViewModel sections) sections.Refresh();
        LibraryEditor?.RefreshLibraryState();
    }

    /// <summary>The CAD import for an editor of this window, which stays locked meanwhile. Null if it was cancelled.</summary>
    internal async Task<ImportedSection?> ImportSectionAsync()
    {
        ImportedSection? imported = null;
        if (_dialogs is { } dialogs)
            await RunOperationAsync(async () => (imported = await dialogs.ImportSectionAsync()) is not null);
        return _disposed ? null : imported;
    }

    internal void EditTemplate(SectionLibraryEntry? original, bool copy = false, SectionEditorType? form = null, ImportedSection? imported = null)
    {
        if (_libraryPage is not SectionLibraryViewModel list || list.Editor is not null || IsWorkspaceBusy) return;
        var duplicateGroup = copy && original is not null ? UserSections.GroupOf(original) : null;
        SectionDefinitionViewModel? self = null;
        var editor = new SectionDefinitionViewModel(ResultPresentation, showLibraryOption: false,
            initialState: original is null ? null : new(original.Section,
                new SegmentBending.PlanarAxis(original.Section.Axes[0].AxisDesignation),
                original.IsAutomaticName ? null : original.Name, original.IsAutomaticName ? original.Name : null),
            preserveInputs: () => _mainMenuOpen || _settingsDialogOpen,
            isWorkspaceBusy: () => IsBusy,
            saveTemplate: candidate => SaveLibraryEntryAsync(candidate.Name, candidate.Section, self!.GroupTarget, self.IsFavorite, copy ? null : original, candidate.IsAutomaticName),
            mode: SectionEditorMode.LibraryEntry) { ImportSection = ImportSectionAsync, NameTaken = name => UserSections.Find(name) is { } other && !ReferenceEquals(other, copy ? null : original) };
        self = editor;
        editor.BeginLibraryEntry(original is { } source && !copy ? UserSections.GroupOf(source) is { } own ? new SectionGroupTarget.Existing(own) : SectionGroupTarget.Shape
            : duplicateGroup is { } group ? new SectionGroupTarget.Existing(group) : SectionGroupTarget.Shape,
            original is not null && !copy && original.IsFavorite);
        if (form is { } start && original is null) editor.StartWithForm(start);
        if (imported is not null && original is null) editor.StartWithContour(imported);
        editor.RequestBack = async () => { await list.TryLeaveEditAsync(); };
        editor.CloseRequested += result =>
        {
            if (editor != list.Editor) return;
            list.DetachEditor(result?.DisplayName);
            ChangeLibraryPage();
        };
        editor.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(editor.CanUndo) or nameof(editor.CanRedo)) RefreshHistoryState();
        };
        list.AttachEditor(editor, new SectionEditSession(copy ? null : original, copy, duplicateGroup));
        ChangeLibraryPage();
    }

    private static readonly UserMaterialLibrary NoMaterials = new();
    private static readonly UserSectionLibrary NoSections = new();
    private bool _libraryBusy;
    public BuiltInMaterialCatalog? BuiltInMaterials => _services.Materials.BuiltIns;
    public UserMaterialLibrary UserMaterials => _services.Materials.State.Snapshot ?? NoMaterials;
    public UserSectionLibrary UserSections => _services.Sections.State.Snapshot ?? NoSections;
    public string? BuiltInError => _services.Materials.BuiltInFailure is null ? null : Strings.BuiltInUnavailable;
    /// <summary>Why the material library cannot be read, by the kind of failure; null for a readable library.</summary>
    public string? MaterialLibraryError => FailureText(_services.Materials.State.Failure, sections: false);
    /// <summary>Why the section library cannot be read, by the kind of failure; null for a readable library.</summary>
    public string? SectionLibraryError => FailureText(_services.Sections.State.Failure, sections: true);
    internal bool IsLoadingLibrary(bool sections) =>
        (sections ? _services.Sections.State.Failure : _services.Materials.State.Failure)?.Kind == LibraryFailureKind.NotLoaded;
    public bool CanSaveMaterials => _services.Materials.CanMutate;
    public bool CanSaveSections => _services.Sections.CanMutate;

    /// <summary>Tells the user about a built-in catalog that could not be loaded at startup.</summary>
    public async Task ReportStartupErrorsAsync()
    {
        if (BuiltInError is { } error && _dialogs is not null) await _dialogs.ShowErrorAsync(error);
    }

    internal Task ShowMaterialEditorAsync(MaterialEditorViewModel editor) => _dialogs?.ShowMaterialEditorAsync(editor) ?? Task.CompletedTask;
    internal Task<MaterialNameConflictDecision> ResolveMaterialNameConflictAsync(Material material) =>
        _dialogs?.ResolveMaterialNameConflictAsync(MaterialDisplay.Format(material)) ?? Task.FromResult(MaterialNameConflictDecision.Cancel);
    internal Task<bool> ConfirmMaterialReplaceAsync(Material material) =>
        _dialogs?.ConfirmMaterialReplaceAsync(MaterialDisplay.Format(material)) ?? Task.FromResult(false);

    /// <summary>Adds the entry, or replaces <paramref name="expectedOriginal"/>, the entry the editor started from.</summary>
    public Task<string?> SaveMaterialAsync(Material entry, Material? expectedOriginal = null) => LibraryOperationAsync(async () =>
    {
        if (!CanSaveMaterials) return UnavailableText(false);
        if (entry.StrengthType is null) return Strings.MaterialStrengthRequired;
        var result = expectedOriginal is null ? await _services.Materials.AddAsync(entry)
            : await _services.Materials.ReplaceAsync(expectedOriginal, entry);
        return Describe(result, UnavailableText(false));
    });

    /// <summary>
    /// Adds the section (a copy continues in <paramref name="duplicateGroup"/>, the group of its source as the user saw it), or
    /// changes the definition of <paramref name="expectedOriginal"/>. Only name and definition come from <paramref name="entry"/>:
    /// the group and favorite flag of an existing entry are kept by the service, a new entry starts in its shape group.
    /// </summary>
    public Task<string?> SaveSectionAsync(SectionLibraryEntry entry, SectionLibraryEntry? expectedOriginal = null, SectionLibraryGroup? duplicateGroup = null) => LibraryOperationAsync(async () =>
    {
        if (!CanSaveSections) return UnavailableText(true);
        var result = expectedOriginal is null
            ? await _services.Sections.AddAsync(entry.Name, entry.Section, duplicateGroup is null ? null : new SectionGroupTarget.Existing(duplicateGroup),
                isAutomaticName: entry.IsAutomaticName)
            : await _services.Sections.ReplaceDefinitionAsync(expectedOriginal, entry.Name, entry.Section, entry.IsAutomaticName);
        return Describe(result, UnavailableText(true));
    });

    /// <summary>
    /// The complete library-entry save of the editor: a new entry (<paramref name="expectedOriginal"/> null) is added with the
    /// chosen group and favorite flag, an existing one is replaced as a whole (name, definition, group, favorite) against the
    /// original the session started from. Existing callers of <see cref="SaveSectionAsync"/> keep their definition-only contract.
    /// </summary>
    public Task<string?> SaveLibraryEntryAsync(string name, ISectionDefinition section, SectionGroupTarget group, bool isFavorite,
        SectionLibraryEntry? expectedOriginal = null, bool isAutomaticName = false) => LibraryOperationAsync(async () =>
    {
        if (!CanSaveSections) return UnavailableText(true);
        var result = expectedOriginal is null
            ? await _services.Sections.AddAsync(name, section, group, isFavorite, isAutomaticName)
            : await _services.Sections.ReplaceAsync(expectedOriginal, name, section, group, isFavorite, isAutomaticName);
        return Describe(result, UnavailableText(true));
    });

    public Task<string?> DeleteMaterialAsync(Material expectedOriginal) => LibraryOperationAsync(async () =>
    {
        if (!CanSaveMaterials) return UnavailableText(false);
        if (UserMaterials.Find(expectedOriginal.Name) is null) return Strings.LibraryEntryMissing;
        if (_dialogs is null || !await _dialogs.ConfirmMaterialDeleteAsync(MaterialDisplay.Format(expectedOriginal))) return null;
        return Describe(await _services.Materials.DeleteAsync(expectedOriginal), UnavailableText(false));
    });

    public Task<string?> DeleteSectionAsync(SectionLibraryEntry expectedOriginal) => LibraryOperationAsync(async () =>
    {
        if (!CanSaveSections) return UnavailableText(true);
        if (_dialogs is null || !await _dialogs.ConfirmSectionDeleteAsync(expectedOriginal.Name)) return null;
        return Describe(await _services.Sections.DeleteAsync(expectedOriginal), UnavailableText(true));
    });

    public Task<string?> SetSectionFavoriteAsync(SectionLibraryEntry expectedOriginal, bool isFavorite) => LibraryOperationAsync(async () =>
        CanSaveSections ? Describe(await _services.Sections.SetFavoriteAsync(expectedOriginal, isFavorite), UnavailableText(true)) : UnavailableText(true));

    public Task<string?> AssignSectionGroupAsync(SectionLibraryEntry expectedOriginal, SectionGroupTarget target) => LibraryOperationAsync(async () =>
        CanSaveSections ? Describe(await _services.Sections.AssignGroupAsync(expectedOriginal, target), UnavailableText(true)) : UnavailableText(true));

    public Task<string?> RenameSectionGroupAsync(SectionLibraryGroup expectedGroup, string newName) => LibraryOperationAsync(async () =>
        CanSaveSections ? Describe(await _services.Sections.RenameGroupAsync(expectedGroup, newName), UnavailableText(true)) : UnavailableText(true));

    public Task<string?> MoveSectionGroupAsync(SectionLibraryGroup group, SectionGroupMove move, IReadOnlyList<SectionLibraryGroup> expectedOrder) => LibraryOperationAsync(async () =>
        CanSaveSections ? Describe(await _services.Sections.MoveGroupAsync(group, move, expectedOrder), UnavailableText(true)) : UnavailableText(true));

    /// <summary>Confirms and deletes an own group; the confirmed member names are the expected state of the transaction.</summary>
    public Task<string?> DeleteSectionGroupAsync(SectionLibraryGroup group) => LibraryOperationAsync(async () =>
    {
        if (!CanSaveSections) return UnavailableText(true);
        var current = UserSections;
        if (!current.Groups.Contains(group)) return Strings.GroupChangedConflict;
        var members = current.MembersOf(group).Select(entry => entry.Name).ToArray();
        if (_dialogs is null || !await _dialogs.ConfirmGroupDeleteAsync(SectionGroupLabels.Own(group), members.Length)) return null;
        return Describe(await _services.Sections.DeleteGroupAsync(group, members), UnavailableText(true));
    });

    /// <summary>Asks for a name; null when cancelled.</summary>
    internal Task<string?> PromptGroupNameAsync(string title, string initial) => _dialogs?.PromptGroupNameAsync(title, initial) ?? Task.FromResult<string?>(null);

    // The services report technical outcomes; the existing messages are chosen here.
    private static string? Describe(LibraryMutationResult result, string unavailable) => result.Outcome switch
    {
        LibraryMutationOutcome.Committed => null,
        LibraryMutationOutcome.Unavailable => unavailable,
        LibraryMutationOutcome.Conflict => result.Conflict switch
        {
            LibraryConflictKind.AlreadyExists or LibraryConflictKind.TargetNameTaken => Strings.LibraryNameConflict,
            LibraryConflictKind.GroupAlreadyExists => Strings.GroupNameExists,
            LibraryConflictKind.GroupMissing => Strings.GroupChangedConflict,
            LibraryConflictKind.GroupOrderChanged => Strings.GroupOrderChanged,
            LibraryConflictKind.GroupMembersChanged => Strings.GroupMembersChanged,
            LibraryConflictKind.OriginalChanged => Strings.EntryChangedConflict,
            LibraryConflictKind.FileChanged => Strings.LibraryFileChanged,
            LibraryConflictKind.StateChanged => Strings.LibraryStateChanged,
            LibraryConflictKind.SourceChanged => Strings.LibrarySourceChanged,
            _ => Strings.LibraryEntryMissing
        },
        LibraryMutationOutcome.Invalid => result.Failure is KeyNotFoundException ? Strings.LibraryEntryMissing : Strings.LibraryNameConflict,
        _ when IsDiskFull(result.Failure) => Strings.LibraryDiskFull,
        _ when result.Failure is LibraryVersionException => Strings.LibraryVersionFailed,
        _ => Strings.LibrarySaveFailed
    };

    /// <summary>Not enough space on the volume: ENOSPC on macOS and Linux, ERROR_DISK_FULL or ERROR_HANDLE_DISK_FULL on Windows.</summary>
    internal static bool IsDiskFull(Exception? failure)
    {
        for (var e = failure; e is not null; e = e.InnerException)
            if (e is IOException { HResult: 28 or unchecked((int)0x80070070) or unchecked((int)0x80070027) }) return true;
        return false;
    }

    private async Task<string?> LibraryOperationAsync(Func<Task<string?>> action)
    {
        if (IsBusy || _settingsSaving) return Strings.ProjectBusy;
        _libraryBusy = true;
        Session?.SetBusy(true);
        NotifySession();
        try { return await action(); }
        finally
        {
            _libraryBusy = false;
            Session?.SetBusy(IsBusy);
            NotifySession();
            if (_pendingRecoveryError is { } error)
            { _pendingRecoveryError = null; await ReportRecoveryErrorAsync(error); }
        }
    }
}
