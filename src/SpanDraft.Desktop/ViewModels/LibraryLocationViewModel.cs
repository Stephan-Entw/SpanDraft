using SpanDraft.Desktop.Persistence;
using SpanDraft.Desktop.Resources;

namespace SpanDraft.Desktop.ViewModels;

/// <summary>
/// The folder of both libraries in the settings. A chosen folder is examined at once and stays pending like every other
/// setting: only the confirmation of the dialog changes the folder, and discarding it changes nothing.
/// </summary>
public sealed class LibraryLocationViewModel : ObservableObject
{
    private readonly MainWindowViewModel _owner;
    private readonly LibraryFolder _folder;
    private IProjectDialogs? _dialogs;
    private LibraryFolderPreview? _pending;
    private bool _choosing, _examining, _abandoned;

    internal LibraryLocationViewModel(MainWindowViewModel owner, LibraryFolder folder)
    {
        (_owner, _folder) = (owner, folder);
        ChangeCommand = new(() => _ = ChooseAsync());
        OpenCommand = new(() => _ = OpenAsync());
    }

    public ActionCommand ChangeCommand { get; }
    public ActionCommand OpenCommand { get; }

    /// <summary>The folder that applies after a confirmation.</summary>
    public string Folder => _pending?.Folder ?? _folder.Current;
    public bool HasChange => _pending is not null;
    /// <summary>A chosen folder is being examined; the dialog is not confirmed meanwhile.</summary>
    public bool IsExamining => _examining;
    /// <summary>The user is choosing a folder or answers a question about one.</summary>
    public bool IsChoosing => _choosing;
    public bool IsUnreachable => !_examining && _pending is null && _owner.IsLibraryFolderUnreachable;
    public string Hint => _examining ? Strings.LibraryLocationChecking : _pending is { } pending ? LibraryFolderTexts.OnConfirmation(pending)
        : IsUnreachable ? Strings.LibraryLocationUnreachable : Strings.LibraryLocationHint;

    /// <summary>The dialogs of the window that shows this; the first ones stay.</summary>
    internal void Attach(IProjectDialogs dialogs) => _dialogs ??= dialogs;

    internal async Task ChooseAsync()
    {
        if (_dialogs is null || _choosing) return;
        _choosing = true; Refresh();
        try
        {
            var chooser = new LibraryFolderChooser(_dialogs, _folder)
            {
                Examining = examining => { _examining = examining; Refresh(); },
                IsAbandoned = () => _abandoned
            };
            var (chosen, preview) = await chooser.ChooseAsync(Folder);
            // Choosing the folder in use takes a pending change back.
            if (chosen && !_abandoned) _pending = preview;
        }
        finally { _choosing = false; Refresh(); }
    }

    private async Task OpenAsync()
    {
        if (_dialogs is not null && !await _dialogs.OpenFolderAsync(Folder)) await _dialogs.ShowErrorAsync(Strings.LibraryFolderUnavailable);
    }

    /// <summary>
    /// Examines the pending folder again right before anything is applied. If the change would do something else or to other
    /// libraries than the user agreed to, the user is told and it is dropped; the libraries are shown as they are now.
    /// </summary>
    internal async Task<bool> CheckAgainAsync()
    {
        if (_pending is not { } pending) return true;
        var now = await Task.Run(() => _folder.InspectAsync(pending.Folder));
        if (now.HasSameEffect(pending)) return true;
        await _owner.ReloadLibraryFolderAsync();
        // Another instance made the same change meanwhile.
        if (now.Problem == LibraryFolderProblem.InUse && _folder.IsCurrent(pending.Folder)) { _pending = null; Refresh(); return true; }
        await RejectAsync(now.Problem != LibraryFolderProblem.None ? LibraryFolderTexts.Problem(now) : Strings.LibraryFolderContentChanged, false);
        return false;
    }

    /// <summary>Changes the folder; on a failure the previous one stays in use, and the user is told.</summary>
    /// <param name="otherSettingsApplied">The other settings of the dialog were applied just before.</param>
    internal async Task<bool> ApplyAsync(bool otherSettingsApplied)
    {
        if (_pending is not { } pending) return true;
        if (await _owner.SwitchLibraryFolderAsync(pending) is { } failure) { await RejectAsync(failure, otherSettingsApplied); return false; }
        _pending = null; Refresh();
        return true;
    }

    private async Task RejectAsync(string reason, bool otherSettingsApplied)
    {
        string folder = Folder;
        _pending = null; Refresh();
        if (_dialogs is null || _abandoned) return;
        await _dialogs.ShowErrorAsync(string.Join("\n\n", new[] { reason, folder, Strings.LibraryFolderFailed }
            .Concat(otherSettingsApplied ? [Strings.LibraryFolderOtherSettings] : [])));
    }

    /// <summary>The dialog is closed: a pending change is dropped, and a running examination has no effect any more.</summary>
    internal void Discard() { _abandoned = true; _pending = null; Refresh(); }

    private void Refresh()
    {
        foreach (string name in new[] { nameof(Folder), nameof(HasChange), nameof(IsExamining), nameof(IsChoosing), nameof(IsUnreachable), nameof(Hint) }) Notify(name);
    }
}
