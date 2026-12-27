using Avalonia.VisualTree;
using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using SpanDraft.Desktop.Resources;
using SpanDraft.Desktop.ViewModels;

namespace SpanDraft.Desktop;

/// <summary>Only this adapter knows native pickers and owned modal windows.</summary>
/// <param name="shutdownAuthorized">True once a system shutdown closes every window (owned editors must not keep theirs open).</param>
internal sealed class ProjectDialogs(Window owner, Func<bool>? shutdownAuthorized) : IProjectDialogs
{
    public ProjectDialogs(Window owner) : this(owner, null) { }

    private static FilePickerFileType ProjectType => new(Strings.ProjectFileFilter) { Patterns = ["*.spandraft"] };

    public async Task<string?> PickOpenPathAsync()
    {
        var files = await owner.StorageProvider.OpenFilePickerAsync(new()
        { Title = Strings.Open, AllowMultiple = false, FileTypeFilter = [ProjectType] });
        if (files.Count == 0) return null;
        using var file = files[0];
        return file.TryGetLocalPath() ?? throw new IOException(Strings.LocalFilesOnly);
    }

    public async Task<string?> PickSavePathAsync(string? currentFilePath, string? calculationTitle)
    {
        using var folder = currentFilePath is null ? null
            : await owner.StorageProvider.TryGetFolderFromPathAsync(Path.GetDirectoryName(currentFilePath)!);
        if (shutdownAuthorized?.Invoke() == true) return null;
        using var file = await owner.StorageProvider.SaveFilePickerAsync(new()
        {
            Title = Strings.SaveAs, FileTypeChoices = [ProjectType], DefaultExtension = "spandraft",
            SuggestedFileName = ProjectSaveFileName.Suggest(currentFilePath, calculationTitle, Strings.Untitled),
            SuggestedStartLocation = folder, ShowOverwritePrompt = true
        });
        return file is null ? null : file.TryGetLocalPath() ?? throw new IOException(Strings.LocalFilesOnly);
    }

    public Task<LeaveDecision> ConfirmLeaveAsync(string projectFileName) => ShowAsync(
        string.Format(CultureInfo.CurrentUICulture, Strings.LeaveQuestion, projectFileName), DialogChoices.Leave());

    public Task<bool> ConfirmRecoveryRetryAsync(string reason) => ShowAsync(
        Strings.RecoveryUnavailable + "\n\n" + reason, DialogChoices.RecoveryUnavailable());

    public async Task ShowErrorAsync(string message) => await ShowAsync(message, DialogChoices.Acknowledge());

    public Task<bool> ConfirmRemoveMissingRecentAsync(string path) => ShowAsync(
        string.Format(CultureInfo.CurrentUICulture, Strings.MissingRecentQuestion, path), DialogChoices.RemoveMissingRecent());

    public Task<bool> ConfirmDiscardPendingRequestsAsync(string? singleFileName, int count) => ShowAsync(
        singleFileName is not null
            ? string.Format(CultureInfo.CurrentUICulture, Strings.PendingRequestOneQuestion, singleFileName)
            : string.Format(CultureInfo.CurrentUICulture, Strings.PendingRequestManyQuestion, count),
        DialogChoices.DiscardPendingRequests());

    /// <summary>Another file replaces the drawing of the CAD import together with the corrections made in it.</summary>
    public Task<bool> ConfirmReplaceDrawingAsync(string fileName) => ShowAsync(
        string.Format(CultureInfo.CurrentUICulture, Strings.CadImportReplaceQuestion, fileName), DialogChoices.DiscardCorrections());

    /// <summary>The CAD import is closed without a result and the corrections made in it are lost.</summary>
    public Task<bool> ConfirmCloseImportAsync(string fileName) => ShowAsync(
        string.Format(CultureInfo.CurrentUICulture, Strings.CadImportCloseQuestion, fileName), DialogChoices.DiscardCorrections());

    public async Task<IStorageFile?> PickDrawingAsync()
    {
        var files = await owner.StorageProvider.OpenFilePickerAsync(new()
        {
            Title = Strings.CadImportOpenTip, AllowMultiple = false,
            FileTypeFilter = [new(Strings.CadImportFileType) { Patterns = ["*.dxf", "*.dwg"] }]
        });
        return files.Count == 0 ? null : files[0];
    }

    public Task<bool> ConfirmMaterialDeleteAsync(string displayName) => ShowAsync(
        string.Format(CultureInfo.CurrentUICulture, Strings.DeleteMaterialQuestion, displayName), DialogChoices.Delete());
    public Task<bool> ConfirmSectionDeleteAsync(string name) => ShowAsync(
        string.Format(CultureInfo.CurrentUICulture, Strings.DeleteSectionQuestion, name), DialogChoices.Delete());

    public Task<bool> ConfirmGroupDeleteAsync(string name, int memberCount) => ShowAsync<bool>(
        string.Format(CultureInfo.CurrentUICulture, Strings.DeleteGroupQuestion, name) + "\n\n" +
        string.Format(CultureInfo.CurrentUICulture, Strings.DeleteGroupDetail, memberCount),
        DialogChoices.DeleteGroup());

    public async Task<string?> PromptGroupNameAsync(string title, string initial)
    {
        var box = new TextBox { Text = initial, MaxLength = 80, Margin = new Thickness(24) };
        AutomationProperties.SetName(box, Strings.GroupNameTitle);
        box.AttachedToVisualTree += (_, _) => { box.Focus(); box.SelectAll(); };
        bool accepted = await ShowAsync<bool>(string.Empty, [new(Strings.Cancel, false, DialogRole.Cancel), new(Strings.Apply, true, DialogRole.Primary)], box, title);
        return accepted ? box.Text?.Trim() : null;
    }

    public Task<bool> ConfirmLibraryRepairAsync(SectionLibraryReviewModel review) =>
        ShowAsync(string.Empty, DialogChoices.LibraryRepair(review.ConfirmLabel), new Views.SectionLibraryReviewView { DataContext = review }, review.Title);

    public Task<bool> ConfirmLibraryFileActionAsync(string question, string detail, string confirmLabel) =>
        ShowAsync(question + "\n\n" + detail, DialogChoices.LibraryFileAction(confirmLabel));

    public Task<LibraryHistoryChoice> ShowLibraryHistoryAsync(LibraryVersionHistoryModel history) =>
        ShowAsync(string.Empty, DialogChoices.LibraryHistory(), new Views.LibraryVersionHistoryView { DataContext = history }, history.Title,
            choice => choice switch
            {
                LibraryHistoryChoice.Restore => history.CanRestoreSelected,
                LibraryHistoryChoice.OtherFile => history.CanRestore,
                _ => true
            }, history, width: 680);

    public Task<bool> ConfirmLibraryImportAsync(LibraryImportModel import) =>
        ShowAsync(string.Empty, DialogChoices.LibraryExchange(Strings.LibraryImportConfirm), new Views.LibraryImportView { DataContext = import }, import.Title,
            confirmed => !confirmed || import.CanImport, import, width: 760, note: () => import.Summary);

    public Task<bool> ChooseLibraryExportAsync(LibraryExportModel export) =>
        ShowAsync(string.Empty, DialogChoices.LibraryExchange(Strings.LibraryExportConfirm), new Views.LibraryExportView { DataContext = export }, export.Title,
            confirmed => !confirmed || export.CanExport, export, width: 640, note: () => export.Summary);

    public async Task<string?> PickLibraryExportPathAsync(string title, string suggestedName)
    {
        if (shutdownAuthorized?.Invoke() == true) return null;
        using var file = await owner.StorageProvider.SaveFilePickerAsync(new()
        {
            Title = title, FileTypeChoices = [new(Strings.LibraryFileFilter) { Patterns = ["*.json"] }], DefaultExtension = "json",
            SuggestedFileName = suggestedName, ShowOverwritePrompt = true
        });
        return file is null ? null : file.TryGetLocalPath() ?? throw new IOException(Strings.LocalFilesOnly);
    }

    public async Task<IReadOnlyList<IStorageFile>> PickDrawingsAsync() => await owner.StorageProvider.OpenFilePickerAsync(new()
    {
        Title = Strings.LibraryImportDrawingsTitle, AllowMultiple = true,
        FileTypeFilter = [new(Strings.CadImportFileType) { Patterns = ["*.dxf", "*.dwg"] }]
    });

    public async Task<string?> PickLibraryFolderAsync(string title, string current)
    {
        using var start = await owner.StorageProvider.TryGetFolderFromPathAsync(current);
        if (shutdownAuthorized?.Invoke() == true) return null;
        var folders = await owner.StorageProvider.OpenFolderPickerAsync(new() { Title = title, AllowMultiple = false, SuggestedStartLocation = start });
        if (folders.Count == 0) return null;
        using var folder = folders[0];
        return folder.TryGetLocalPath() ?? throw new IOException(Strings.LocalFilesOnly);
    }

    public Task ShowInformationAsync(string message) => ShowAsync(message, DialogChoices.Acknowledge());

    private static FilePickerFileType LibraryType => new(Strings.LibraryFileFilter) { Patterns = ["*.json", "*.json.gz"] };

    public async Task<string?> PickLibraryCopyAsync(string title, string directory)
    {
        using var folder = await owner.StorageProvider.TryGetFolderFromPathAsync(directory);
        if (shutdownAuthorized?.Invoke() == true) return null;
        var files = await owner.StorageProvider.OpenFilePickerAsync(new()
        { Title = title, AllowMultiple = false, FileTypeFilter = [LibraryType], SuggestedStartLocation = folder });
        if (files.Count == 0) return null;
        using var file = files[0];
        return file.TryGetLocalPath() ?? throw new IOException(Strings.LocalFilesOnly);
    }

    public async Task<bool> OpenFolderAsync(string directory)
    {
        if (!Directory.Exists(directory)) return false;
        return await owner.Launcher.LaunchDirectoryInfoAsync(new DirectoryInfo(directory));
    }

    private ContentControl? Overlay => owner.GetVisualDescendants().OfType<ContentControl>()
        .FirstOrDefault(c => c.Name == "EditorOverlay");

    public Task ShowMaterialEditorAsync(MaterialEditorViewModel editor)
    {
        if (Overlay is { } host)
            return new Views.WorkspaceForm().Open(host, editor.Title,
                new Views.MaterialEditorView { DataContext = editor }, editor, ConfirmDiscardDraftAsync);
        var dialog = new MaterialEditorWindow(editor, shutdownAuthorized) { Icon = owner.Icon };
        Controls.ContextHelp.Attach(dialog);
        return dialog.ShowDialog(owner);
    }

    public Task<IReadOnlyDictionary<Guid, string>?> ResolveEntityNamesAsync(EntityNamesResolutionViewModel resolution) =>
        new EntityNamesResolutionWindow(resolution, shutdownAuthorized) { Icon = owner.Icon }
            .ShowDialog<IReadOnlyDictionary<Guid, string>?>(owner);

    public Task<MaterialNameConflictDecision> ResolveMaterialNameConflictAsync(string displayName) => ShowAsync(
        string.Format(CultureInfo.CurrentUICulture, Strings.MaterialNameConflictQuestion, displayName), DialogChoices.MaterialNameConflict());

    public Task<bool> ConfirmMaterialReplaceAsync(string displayName) => ShowAsync(
        string.Format(CultureInfo.CurrentUICulture, Strings.ReplaceMaterialQuestion, displayName), DialogChoices.ReplaceMaterial());

    public Task<bool> EditInformationAsync(ProjectInfoEditor editor) =>
        Overlay is { } host ? new Views.WorkspaceForm().Open(host, Strings.ProjectInformation,
            new Views.ProjectInfoSetupCard { DataContext = editor, Margin = new Thickness(24) }) : ShowAsync<bool>("",
        [new(Strings.Cancel, false, DialogRole.Cancel), new(Strings.Apply, true, DialogRole.Primary)],
        new Views.ProjectInfoSetupCard { DataContext = editor, Margin = new Thickness(24) });

    public Task<bool> CreateReportAsync(ProjectInfoEditor editor) =>
        Overlay is { } host ? new Views.CreateReportDialog().Open(host, editor)
            : throw new InvalidOperationException("The report needs a workspace window.");

    public Task<bool> ConfirmDiscardDraftAsync(string names) => ShowAsync<bool>(
        string.Format(CultureInfo.CurrentUICulture, Strings.DraftDiscard, names),
        [new(Strings.Discard, true, DialogRole.Destructive), new(Strings.Back, false, DialogRole.Cancel)]);

    /// <param name="note">A short text beside the buttons, such as what is selected; read again whenever <paramref name="state"/> changes.</param>
    /// <param name="isEnabled">Whether the button of an answer is enabled; evaluated again whenever <paramref name="state"/> changes.</param>
    private Task<T> ShowAsync<T>(string message, IReadOnlyList<DialogChoice<T>> choices, Control? form = null, string? title = null,
        Func<T, bool>? isEnabled = null, System.ComponentModel.INotifyPropertyChanged? state = null, double width = 520,
        Func<string>? note = null)
    {
        var (plan, dismissResult) = DialogConvention.Arrange(choices);
        var dialog = new Window
        {
            Title = title ?? (form is null ? Strings.ApplicationTitle : Strings.ProjectInformation), Width = width, SizeToContent = SizeToContent.Height,
            CanResize = false, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Icon = owner.Icon
        };
        dialog.Classes.Add("dialog");
        bool answered = false;
        var buttons = new StackPanel();
        buttons.Classes.Add("dialogButtons");
        foreach (var entry in plan)
        {
            var button = new Button { Content = entry.Label, IsDefault = entry.IsDefault, IsCancel = entry.IsCancel };
            button.Classes.Add(entry.StyleClass);
            AutomationProperties.SetName(button, entry.Label);
            button.Click += (_, _) => { answered = true; dialog.Close(entry.Result); };
            if (isEnabled is not null)
            {
                button.IsEnabled = isEnabled(entry.Result);
                if (state is not null) state.PropertyChanged += (_, _) => button.IsEnabled = isEnabled(entry.Result);
            }
            buttons.Children.Add(button);
        }
        var footer = new Border();
        if (note is null) footer.Child = buttons;
        else
        {
            var text = new TextBlock { Text = note(), VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
            text.Classes.Add("secondary");
            if (state is not null) state.PropertyChanged += (_, _) => text.Text = note();
            Grid.SetColumn(buttons, 1);
            footer.Child = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 16, Children = { text, buttons } };
        }
        footer.Classes.Add("dialogFooter");
        Grid.SetRow(footer, 1);
        dialog.Content = new Grid
        {
            RowDefinitions = new RowDefinitions("Auto,Auto"),
            Children =
            {
                form ?? new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap, MaxHeight = 400, Margin = new Thickness(24) },
                footer
            }
        };
        // Escape presses the Cancel button (IsCancel). The title bar button answers like Cancel as well, not with whatever
        // default(T) happens to be.
        dialog.Closing += (_, e) =>
        {
            if (answered || e.CloseReason != WindowCloseReason.WindowClosing) return;
            e.Cancel = true; answered = true;
            dialog.Close(dismissResult);
        };
        Controls.ContextHelp.Attach(dialog);
        return dialog.ShowDialog<T>(owner);
    }
}
