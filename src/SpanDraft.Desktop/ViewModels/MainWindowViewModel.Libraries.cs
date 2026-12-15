using SpanDraft.Core.Beams;
using SpanDraft.Core.Materials;
using SpanDraft.Desktop.Libraries;
using SpanDraft.Desktop.Presentation;
using SpanDraft.Desktop.Resources;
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
    private SectionDefinitionViewModel? _libraryEditor;
    public ActionCommand ProfilesCommand { get; }
    public ActionCommand MaterialsCommand { get; }
    public bool IsLibraryOpen => _libraryPage is not null;
    private bool CanOpenLibrary => !_disposed && !IsWorkspaceBusy && !IsRecoveryFaulted &&
        Workspace is MainWorkspaceKind.Start or MainWorkspaceKind.BeamEditor or MainWorkspaceKind.ProjectSetup;
    private bool LibraryHasOperation => _libraryEditor?.IsWriting == true ||
        _libraryPage is MaterialSelectionViewModel { IsActionBusy: true } or MaterialSelectionViewModel { IsEditing: true };
    private SectionDefinitionViewModel? ActiveDefinition => _libraryEditor ?? Setup.Definition;
    private bool CanChangeLibraryUnits(UnitProfile profile) =>
        _libraryEditor?.CanApplyInputUnits(profile) != false && _libraryPage is not MaterialSelectionViewModel { IsEditing: true };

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
        if (IsWorkspaceBusy || _libraryEditor is not null) return;
        _libraryPage = null;
        ChangeLibraryPage();
    }

    private void ChangeLibraryPage()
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
        _libraryEditor?.RefreshLibraryState();
    }

    internal void EditTemplate(SectionLibraryEntry? original, bool copy = false)
    {
        if (_libraryPage is not SectionLibraryViewModel list || _libraryEditor is not null || IsWorkspaceBusy) return;
        var duplicateGroup = copy && original is not null ? UserSections.GroupOf(original) : null;
        var editor = new SectionDefinitionViewModel(ResultPresentation, showLibraryOption: false,
            initialState: original is null ? null : new(original.Section,
                new SegmentBending.PlanarAxis(original.Section.Axes[0].AxisDesignation), original.Name),
            preserveInputs: () => _mainMenuOpen || _settingsDialogOpen,
            isWorkspaceBusy: () => IsBusy,
            saveTemplate: candidate => SaveSectionAsync(candidate, copy ? null : original, duplicateGroup));
        editor.RequestBack = async () =>
        {
            if (IsWorkspaceBusy || editor != _libraryEditor) return;
            if (!editor.HasPendingChanges || _dialogs is not null &&
                await RunOperationAsync(() => _dialogs.ConfirmDiscardDraftAsync(Strings.MySections)))
                editor.CancelCommand.Execute(null);
        };
        editor.CloseRequested += result =>
        {
            if (editor != _libraryEditor) return;
            _libraryEditor = null;
            list.Refresh(result?.DisplayName);
            ChangeLibraryPage();
        };
        editor.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(editor.CanUndo) or nameof(editor.CanRedo)) RefreshHistoryState();
        };
        _libraryEditor = editor;
        ChangeLibraryPage();
    }

    private static readonly UserMaterialLibrary NoMaterials = new();
    private static readonly UserSectionLibrary NoSections = new();
    private bool _libraryBusy;
    public BuiltInMaterialCatalog? BuiltInMaterials => _services.Materials.BuiltIns;
    public UserMaterialLibrary UserMaterials => _services.Materials.State.Snapshot ?? NoMaterials;
    public UserSectionLibrary UserSections => _services.Sections.State.Snapshot ?? NoSections;
    public string? BuiltInError => _services.Materials.BuiltInFailure is null ? null : Strings.BuiltInUnavailable;
    public string? MaterialLibraryError => _services.Materials.State.Failure is null ? null : Strings.MaterialLibraryUnavailable;
    public string? SectionLibraryError => _services.Sections.State.Failure is null ? null : Strings.SectionLibraryUnavailable;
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
        if (!CanSaveMaterials) return Strings.MaterialLibraryUnavailable;
        if (entry.StrengthType is null) return Strings.MaterialStrengthRequired;
        var result = expectedOriginal is null ? await _services.Materials.AddAsync(entry)
            : await _services.Materials.ReplaceAsync(expectedOriginal, entry);
        return Describe(result, Strings.MaterialLibraryUnavailable);
    });

    /// <summary>
    /// Adds the section (a copy continues in <paramref name="duplicateGroup"/>, the group of its source as the user saw it), or
    /// changes the definition of <paramref name="expectedOriginal"/>. Only name and definition come from <paramref name="entry"/>:
    /// the group and favorite flag of an existing entry are kept by the service, a new entry starts in its shape group.
    /// </summary>
    public Task<string?> SaveSectionAsync(SectionLibraryEntry entry, SectionLibraryEntry? expectedOriginal = null, SectionLibraryGroup? duplicateGroup = null) => LibraryOperationAsync(async () =>
    {
        if (!CanSaveSections) return Strings.SectionLibraryUnavailable;
        var result = expectedOriginal is null
            ? await _services.Sections.AddAsync(entry.Name, entry.Section, duplicateGroup is null ? null : new SectionGroupTarget.Existing(duplicateGroup))
            : await _services.Sections.ReplaceDefinitionAsync(expectedOriginal, entry.Name, entry.Section);
        return Describe(result, Strings.SectionLibraryUnavailable);
    });

    public Task<string?> DeleteMaterialAsync(Material expectedOriginal) => LibraryOperationAsync(async () =>
    {
        if (!CanSaveMaterials) return Strings.MaterialLibraryUnavailable;
        if (UserMaterials.Find(expectedOriginal.Name) is null) return Strings.LibraryEntryMissing;
        if (_dialogs is null || !await _dialogs.ConfirmMaterialDeleteAsync(MaterialDisplay.Format(expectedOriginal))) return null;
        return Describe(await _services.Materials.DeleteAsync(expectedOriginal), Strings.MaterialLibraryUnavailable);
    });

    public Task<string?> DeleteSectionAsync(SectionLibraryEntry expectedOriginal) => LibraryOperationAsync(async () =>
    {
        if (!CanSaveSections) return Strings.SectionLibraryUnavailable;
        if (_dialogs is null || !await _dialogs.ConfirmSectionDeleteAsync(expectedOriginal.Name)) return null;
        return Describe(await _services.Sections.DeleteAsync(expectedOriginal), Strings.SectionLibraryUnavailable);
    });

    // The services report technical outcomes; the existing messages are chosen here.
    private static string? Describe(LibraryMutationResult result, string unavailable) => result.Outcome switch
    {
        LibraryMutationOutcome.Committed => null,
        LibraryMutationOutcome.Unavailable => unavailable,
        LibraryMutationOutcome.Conflict => result.Conflict is LibraryConflictKind.AlreadyExists or LibraryConflictKind.TargetNameTaken or LibraryConflictKind.GroupAlreadyExists
            ? Strings.LibraryNameConflict : Strings.LibraryEntryMissing,
        LibraryMutationOutcome.Invalid => result.Failure is KeyNotFoundException ? Strings.LibraryEntryMissing : Strings.LibraryNameConflict,
        _ => Strings.LibrarySaveFailed
    };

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
