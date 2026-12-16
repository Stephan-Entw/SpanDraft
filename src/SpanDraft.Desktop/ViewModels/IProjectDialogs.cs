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
    /// <summary>Confirms deleting an own section group; its <paramref name="memberCount"/> sections are kept.</summary>
    Task<bool> ConfirmGroupDeleteAsync(string name, int memberCount) => Task.FromResult(false);
    /// <summary>Asks for a group name; null cancels. The name is checked by the caller against the library rules.</summary>
    Task<string?> PromptGroupNameAsync(string title, string initial) => Task.FromResult<string?>(null);
    /// <summary>
    /// Asks for new names of entities whose names are reserved for self-weight. Returns the confirmed mapping from
    /// entity ID to name, or null when the user cancels; the context of the model selects the confirmation label.
    /// </summary>
    Task<IReadOnlyDictionary<Guid, string>?> ResolveEntityNamesAsync(EntityNamesResolutionViewModel resolution);
}
