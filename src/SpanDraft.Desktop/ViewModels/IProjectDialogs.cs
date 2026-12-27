namespace SpanDraft.Desktop.ViewModels;

public enum MaterialNameConflictDecision { Cancel, Replace, Rename }
public enum LeaveDecision { Cancel, Save, Discard }

/// <summary>Native UI boundary; session/file workflows can be tested without a window.</summary>
public interface IProjectDialogs
{
    Task<bool> EditInformationAsync(ProjectInfoEditor editor) => Task.FromResult(false);
    /// <summary>Lets the user check and complete the project information before the report; false cancels the report.</summary>
    Task<bool> CreateReportAsync(ProjectInfoEditor editor) => Task.FromResult(true);
    Task<bool> ConfirmDiscardDraftAsync(string names) => Task.FromResult(false);
    Task<string?> PickOpenPathAsync();
    Task<string?> PickSavePathAsync(string? currentFilePath, string? calculationTitle);
    Task<LeaveDecision> ConfirmLeaveAsync(string projectFileName);
    Task<bool> ConfirmRemoveMissingRecentAsync(string path);
    /// <summary>The recovery area could not be listed at startup: true tries again, false ends the startup.</summary>
    Task<bool> ConfirmRecoveryRetryAsync(string reason);
    Task ShowErrorAsync(string message);
    Task ShowMaterialEditorAsync(MaterialEditorViewModel editor);
    Task<MaterialNameConflictDecision> ResolveMaterialNameConflictAsync(string displayName);
    Task<bool> ConfirmMaterialReplaceAsync(string displayName);
    Task<bool> ConfirmMaterialDeleteAsync(string displayName);
    Task<bool> ConfirmSectionDeleteAsync(string name);
    /// <summary>Lets the user choose a DXF or DWG file; null cancels.</summary>
    Task<Avalonia.Platform.Storage.IStorageFile?> PickDrawingAsync() => Task.FromResult<Avalonia.Platform.Storage.IStorageFile?>(null);
    /// <summary>Another drawing replaces the one of the import together with the corrections made in it.</summary>
    Task<bool> ConfirmReplaceDrawingAsync(string fileName) => Task.FromResult(false);
    /// <summary>The import ends without a section and the corrections made in it are lost.</summary>
    Task<bool> ConfirmCloseImportAsync(string fileName) => Task.FromResult(false);
    /// <summary>Confirms deleting an own section group; its <paramref name="memberCount"/> sections are kept.</summary>
    Task<bool> ConfirmGroupDeleteAsync(string name, int memberCount) => Task.FromResult(false);
    /// <summary>Asks for a group name; null cancels. The name is checked by the caller against the library rules.</summary>
    Task<string?> PromptGroupNameAsync(string title, string initial) => Task.FromResult<string?>(null);
    /// <summary>Shows the findings of a section library file and the repair; true confirms the repair.</summary>
    Task<bool> ConfirmLibraryRepairAsync(SectionLibraryReviewModel review) => Task.FromResult(false);
    /// <summary>Asks shortly before a restore or an empty start replaces the library; the replaced state stays a version. True confirms it.</summary>
    Task<bool> ConfirmLibraryFileActionAsync(string question, string detail, string confirmLabel) => Task.FromResult(false);
    /// <summary>Shows the versions of a library; the answer says whether the selected version or another file is restored.</summary>
    Task<LibraryHistoryChoice> ShowLibraryHistoryAsync(LibraryVersionHistoryModel history) => Task.FromResult(LibraryHistoryChoice.Close);
    /// <summary>Lets the user choose a library file from outside to restore, starting in <paramref name="directory"/>; null cancels.</summary>
    Task<string?> PickLibraryCopyAsync(string title, string directory) => Task.FromResult<string?>(null);
    /// <summary>Shows the preview of an import with its conflicts; true carries out the decisions.</summary>
    Task<bool> ConfirmLibraryImportAsync(LibraryImportModel import) => Task.FromResult(false);
    /// <summary>Lets the user choose what is exported; true goes on to the choice of the file.</summary>
    Task<bool> ChooseLibraryExportAsync(LibraryExportModel export) => Task.FromResult(false);
    /// <summary>Lets the user choose the file of an export; null cancels.</summary>
    Task<string?> PickLibraryExportPathAsync(string title, string suggestedName) => Task.FromResult<string?>(null);
    /// <summary>Lets the user choose several DXF or DWG files; an empty list cancels.</summary>
    Task<IReadOnlyList<Avalonia.Platform.Storage.IStorageFile>> PickDrawingsAsync() => Task.FromResult<IReadOnlyList<Avalonia.Platform.Storage.IStorageFile>>([]);
    /// <summary>Lets the user choose the folder of the libraries, starting in <paramref name="current"/>; null cancels.</summary>
    Task<string?> PickLibraryFolderAsync(string title, string current) => Task.FromResult<string?>(null);
    /// <summary>Opens a folder in the file manager of the system; false when it could not be opened.</summary>
    Task<bool> OpenFolderAsync(string directory) => Task.FromResult(false);
    /// <summary>Tells the user the outcome of a completed action.</summary>
    Task ShowInformationAsync(string message) => ShowErrorAsync(message);
    /// <summary>
    /// Asks for new names of entities whose names are reserved for self-weight. Returns the confirmed mapping from
    /// entity ID to name, or null when the user cancels; the context of the model selects the confirmation label.
    /// </summary>
    Task<IReadOnlyDictionary<Guid, string>?> ResolveEntityNamesAsync(EntityNamesResolutionViewModel resolution);
}
