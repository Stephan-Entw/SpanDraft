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

    private ContentControl? Overlay => owner.GetVisualDescendants().OfType<ContentControl>()
        .FirstOrDefault(c => c.Name == "EditorOverlay");

    public Task ShowMaterialEditorAsync(MaterialEditorViewModel editor) =>
        Overlay is { } host ? new Views.WorkspaceForm().Open(host, editor.Title,
            new Views.MaterialEditorView { DataContext = editor }, editor, ConfirmDiscardDraftAsync) :
        new MaterialEditorWindow(editor, shutdownAuthorized) { Icon = owner.Icon }.ShowDialog(owner);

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

    private Task<T> ShowAsync<T>(string message, IReadOnlyList<DialogChoice<T>> choices, Control? form = null, string? title = null)
    {
        var (plan, dismissResult) = DialogConvention.Arrange(choices);
        var dialog = new Window
        {
            Title = title ?? (form is null ? Strings.ApplicationTitle : Strings.ProjectInformation), Width = 520, SizeToContent = SizeToContent.Height,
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
            buttons.Children.Add(button);
        }
        var footer = new Border { Child = buttons };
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
        return dialog.ShowDialog<T>(owner);
    }
}
