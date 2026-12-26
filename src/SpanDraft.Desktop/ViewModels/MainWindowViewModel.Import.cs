using Avalonia.Platform.Storage;
using SpanDraft.Desktop.Sections;

namespace SpanDraft.Desktop.ViewModels;

/// <summary>
/// The CAD import as a page of this window. It covers the page that asked for a section, which keeps its state below it, and is the
/// active workspace until it hands a section over or is cancelled: commands, menu and history follow it like every other page.
/// </summary>
public sealed partial class MainWindowViewModel
{
    private CadImportWorkspaceViewModel? _import;
    private TaskCompletionSource<ImportedSection?>? _importResult;

    /// <summary>The open import page; null while there is none.</summary>
    public CadImportWorkspaceViewModel? CadImport => _import;
    public bool IsImportOpen => _import is not null;

    /// <summary>Raised while the asking page still has the keyboard focus; the file choice disables it.</summary>
    internal event Action? ImportStarting;

    /// <summary>Lets the user prepare a section of a CAD drawing for the page that asks. Null if the file choice or the import was cancelled.</summary>
    internal async Task<ImportedSection?> ImportSectionAsync()
    {
        if (_dialogs is null || IsImportOpen || !IsWorkspaceEditable) return null;
        ImportStarting?.Invoke();
        if (await PickDrawingAsync() is not { } file) return null;
        if (_disposed || IsImportOpen) { file.Dispose(); return null; }
        var page = new CadImportWorkspaceViewModel { FilePicker = PickDrawingAsync, ConfirmReplace = ConfirmReplaceDrawingAsync, Adopt = EndImport };
        var result = _importResult = new();
        page.CloseRequested += CancelImport;
        page.UndoCommand.CanExecuteChanged += ImportHistoryChanged;
        page.RedoCommand.CanExecuteChanged += ImportHistoryChanged;
        _import = page;
        NotifyImport();
        _ = ReadAsync();
        return await result.Task;

        async Task ReadAsync() { using (file) await page.OpenFileAsync(file); }
    }

    /// <summary>The native file choice; replaceable because a test platform has none.</summary>
    internal Func<Task<IStorageFile?>>? DrawingPicker { get; set; }

    // As with every native picker or question the workspace is busy meanwhile.
    private async Task<IStorageFile?> PickDrawingAsync()
    {
        IStorageFile? file = null;
        await RunOperationAsync(async () => (file = await (DrawingPicker?.Invoke() ?? _dialogs!.PickDrawingAsync())) is not null);
        return file;
    }

    private Task<bool> ConfirmReplaceDrawingAsync(string fileName) => RunOperationAsync(() => _dialogs!.ConfirmReplaceDrawingAsync(fileName));

    private async void CancelImport() => await CancelImportAsync();

    /// <summary>Leaves the import without a section. Only corrections are worth a question: a profile is selected again with one click.</summary>
    internal async Task CancelImportAsync()
    {
        if (_import is not { } page || IsWorkspaceBusy) return;
        if (page.CanResetEdits && !await RunOperationAsync(() => _dialogs!.ConfirmCloseImportAsync(page.FileName ?? ""))) return;
        if (ReferenceEquals(_import, page)) EndImport(null);
    }

    // The page below is the active one again before it receives the section.
    private void EndImport(ImportedSection? section)
    {
        if (_import is not { } page) return;
        var result = _importResult!;
        (_import, _importResult) = (null, null);
        page.CloseRequested -= CancelImport;
        page.UndoCommand.CanExecuteChanged -= ImportHistoryChanged;
        page.RedoCommand.CanExecuteChanged -= ImportHistoryChanged;
        page.Discard();
        if (!_disposed) NotifyImport();
        result.SetResult(section);
    }

    private void ImportHistoryChanged(object? sender, EventArgs e) => RefreshHistoryState();

    private void NotifyImport()
    {
        Notify(nameof(CadImport)); Notify(nameof(IsImportOpen)); Notify(nameof(IsRecoveryListed));
        NotifySession();
        RefreshHistoryState();
    }
}
