using SpanDraft.Desktop.ViewModels;
using Xunit;
using static SpanDraft.Tests.ProjectTestSupport;

namespace SpanDraft.Tests;

public sealed class WorkspaceCommandTests
{
    [Fact]
    public async Task FileCommandsFollowWorkspaceAndSessionForCommandsAndDirectCalls()
    {
        var files = new Files(); var dialogs = new Dialogs { OpenPath = TestPath("initial.spandraft") };
        files.Data[dialogs.OpenPath] = SpanDraft.Desktop.Persistence.ProjectFileCodec.Serialize(State());
        var main = new MainWindowViewModel(files: files, projectIdentities: Identities, dialogs: dialogs);
        Check(true, true, false, false);
        Assert.True(await main.NewAsync()); Check(false, true, false, false);
        Assert.False(await main.NewAsync()); Assert.False(await main.SaveAsync());
        Assert.True(await main.OpenAsync()); Check(true, true, true, false);
        main.EditProject(); Check(false, false, false, false);
        Assert.False(await main.OpenAsync()); Assert.False(await main.NewAsync()); Assert.False(await main.SaveAsync());
        main.Setup.ShowMaterials(); Assert.Equal(MainWorkspaceKind.MaterialSelection, main.Workspace); Check(false, false, false, false);
        var selection = (MaterialSelectionViewModel)main.Setup.CurrentStep!;
        int workspaceNotifications = 0; main.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(main.Workspace)) workspaceNotifications++; };
        selection.EditSelectedCommand.Execute(null); Assert.Equal(MainWorkspaceKind.MaterialSelection, main.Workspace);
        Assert.True(workspaceNotifications > 0); Check(false, false, false, false);
        Assert.False(await main.OpenAsync()); Assert.False(await main.SaveAsync());
        main.Setup.Escape(); main.Setup.ShowOverview(); main.Setup.ShowSections();
        Assert.Equal(MainWorkspaceKind.SectionDefinition, main.Workspace); Check(false, false, false, false);
        main.Setup.Definition!.SelectForm(SectionEditorType.Circle); Check(false, false, false, true);
        Assert.True(main.Undo()); Assert.True(main.CanRedo);
        main.Setup.Escape(); main.Setup.CancelCommand.Execute(null); Check(true, true, true, false);
        Assert.True(await main.NewAsync()); Check(false, false, false, false);
        Assert.False(await main.OpenAsync()); Assert.False(await main.SaveAsync(saveAs: true));
        void Check(bool create, bool open, bool save, bool undo)
        {
            Assert.Equal(create, main.NewCommand.CanExecute(null)); Assert.Equal(open, main.OpenCommand.CanExecute(null));
            Assert.Equal(save, main.SaveCommand.CanExecute(null)); Assert.Equal(save, main.SaveAsCommand.CanExecute(null));
            Assert.Equal(undo, main.UndoCommand.CanExecute(null));
        }
    }

    [Fact]
    public async Task BusyDisablesFileAndHistoryCommandsAndRestoresThemAfterwards()
    {
        var files = new Files(); var dialogs = new Dialogs();
        var main = new MainWindowViewModel(files: files, projectIdentities: Identities, dialogs: dialogs); main.NewCommand.Execute(null); ProjectTestSupport.CompleteSetup(main); Assert.True(await main.Setup.ConfirmAsync());
        var pending = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        files.BeforeWrite = (_, _, _) => pending.Task;
        var save = main.SaveAsync(); Assert.True(main.IsWorkspaceBusy);
        Assert.False(main.NewCommand.CanExecute(null)); Assert.False(main.OpenCommand.CanExecute(null));
        Assert.False(main.SaveCommand.CanExecute(null)); Assert.False(main.UndoCommand.CanExecute(null));
        pending.SetResult(); Assert.True(await save); Assert.True(main.SaveCommand.CanExecute(null));
    }
}
