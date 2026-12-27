using SpanDraft.Desktop.Resources;
using SpanDraft.Desktop.ViewModels;

namespace SpanDraft.Desktop;

/// <summary>
/// The answers of each SpanDraft dialog and what they mean. Only roles are declared here; <see cref="DialogConvention"/>
/// derives order, Enter and Escape from them, so that no dialog decides this on its own.
/// </summary>
internal static class DialogChoices
{
    public static DialogChoice<LeaveDecision>[] Leave() =>
        [new(Strings.Save, LeaveDecision.Save, DialogRole.Primary),
         new(Strings.DontSave, LeaveDecision.Discard, DialogRole.Destructive),
         new(Strings.Cancel, LeaveDecision.Cancel, DialogRole.Cancel)];

    /// <summary>Starting without knowing about unsaved work is not offered: the answers are trying again or leaving.</summary>
    public static DialogChoice<bool>[] RecoveryUnavailable() =>
        [new(Strings.Retry, true, DialogRole.Primary), new(Strings.Quit, false, DialogRole.Cancel)];

    public static DialogChoice<bool>[] Acknowledge() => [new(Strings.OK, true, DialogRole.Primary)];

    /// <summary>The repair restores data and keeps the file as a backup first, so it is the default answer.</summary>
    public static DialogChoice<bool>[] LibraryRepair(string label) =>
        [new(label, true, DialogRole.Primary), new(Strings.Cancel, false, DialogRole.Cancel)];

    /// <summary>A restore or an empty start keeps the replaced state as a version, so nothing is lost: it is the default answer.</summary>
    public static DialogChoice<bool>[] LibraryFileAction(string label) =>
        [new(label, true, DialogRole.Primary), new(Strings.Cancel, false, DialogRole.Cancel)];

    /// <summary>A confirmed import adds to the library and keeps the previous state as a version, so it is the default answer.</summary>
    public static DialogChoice<bool>[] LibraryExchange(string label) =>
        [new(label, true, DialogRole.Primary), new(Strings.Cancel, false, DialogRole.Cancel)];

    /// <summary>The version history: restoring the selected version, another file, or closing without a change.</summary>
    public static DialogChoice<LibraryHistoryChoice>[] LibraryHistory() =>
        [new(Strings.LibraryRestore, LibraryHistoryChoice.Restore, DialogRole.Primary),
         new(Strings.LibraryHistoryOtherFile, LibraryHistoryChoice.OtherFile, DialogRole.Alternative),
         new(Strings.Close, LibraryHistoryChoice.Close, DialogRole.Cancel)];

    /// <summary>Only a list entry of a file that is already missing goes, so this is a plain confirmation.</summary>
    public static DialogChoice<bool>[] RemoveMissingRecent() =>
        [new(Strings.RemoveFromRecent, true, DialogRole.Primary), new(Strings.Cancel, false, DialogRole.Cancel)];

    public static DialogChoice<bool>[] Delete() =>
        [new(Strings.Delete, true, DialogRole.Destructive), new(Strings.Cancel, false, DialogRole.Cancel)];

    /// <summary>Deleting an own section group keeps its sections; the group deletion is never the Enter default.</summary>
    public static DialogChoice<bool>[] DeleteGroup() =>
        [new(Strings.DeleteGroup, true, DialogRole.Destructive), new(Strings.Cancel, false, DialogRole.Cancel)];

    /// <summary>Quitting with confirmed but unopened requests is the user's explicit decision to drop them.</summary>
    public static DialogChoice<bool>[] DiscardPendingRequests() =>
        [new(Strings.Discard, true, DialogRole.Destructive), new(Strings.Cancel, false, DialogRole.Cancel)];

    /// <summary>Keeping the corrections is the recommended answer. So the destructive one stands left of it.</summary>
    public static DialogChoice<bool>[] DiscardCorrections() =>
        [new(Strings.Cancel, false, DialogRole.Primary), new(Strings.Discard, true, DialogRole.Destructive)];

    public static DialogChoice<bool>[] ReplaceMaterial() =>
        [new(Strings.ReplaceMaterial, true, DialogRole.Destructive), new(Strings.Cancel, false, DialogRole.Cancel)];

    /// <summary>Renaming is the safe way on; replacing overwrites the existing material and therefore never answers Enter.</summary>
    public static DialogChoice<MaterialNameConflictDecision>[] MaterialNameConflict() =>
        [new(Strings.RenameMaterial, MaterialNameConflictDecision.Rename, DialogRole.Primary),
         new(Strings.ReplaceMaterial, MaterialNameConflictDecision.Replace, DialogRole.Destructive),
         new(Strings.Cancel, MaterialNameConflictDecision.Cancel, DialogRole.Cancel)];
}
