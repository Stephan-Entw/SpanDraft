using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using SpanDraft.Desktop;
using SpanDraft.Desktop.Persistence;
using SpanDraft.Desktop.Presentation;
using SpanDraft.Desktop.State;
using SpanDraft.Desktop.ViewModels;
using SpanDraft.Desktop.Views;
using Xunit;

// Control rendering must stay on the owning Avalonia dispatcher thread.
#pragma warning disable xUnit1031
namespace SpanDraft.Tests;

[Collection("Avalonia")]
public sealed class CreateReportDialogTests : ProjectReportTestSupport
{
    private static (MainWindow Window, MainWindowViewModel Main) Show(ProjectInfo? info)
    {
        var files = new Files();
        var window = TestHosts.Initialized(new DesktopApplicationHost(new DesktopStartupContext(files,
            new LocalSettingsStore(files, "settings"), UserSettings.Default))).Workspaces.CreateInitial().Window;
        window.Width = 1250; window.Height = 800; window.Show(); Dispatcher.UIThread.RunJobs();
        var main = (MainWindowViewModel)window.DataContext!;
        ActivateLegacyReportFixture(main, ReportTestProjects.Create(true) with { Info = info }, Path.GetFullPath("Test 5.spandraft"));
        Layout(window);
        return (window, main);
    }

    private static void Layout(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.Measure(new(1250, 800)); window.Arrange(new Rect(0, 0, 1250, 800)); Dispatcher.UIThread.RunJobs();
    }

    private static void Close(Window window)
    {
        window.Close();
        SynchronizationContext.SetSynchronizationContext(null);
    }

    private static (Task<bool> Result, CreateReportDialog Dialog) Request(MainWindow window, MainWindowViewModel main)
    {
        // As in the running application, the continuation after the dialog returns to the UI thread.
        SynchronizationContext.SetSynchronizationContext(new AvaloniaSynchronizationContext());
        var result = main.ReportAsync(); Layout(window);
        return (result, Assert.Single(window.GetVisualDescendants().OfType<CreateReportDialog>()));
    }

    private static TextBox Box(CreateReportDialog dialog, string name) => dialog.FindControl<TextBox>(name)!;
    private static Button Action(CreateReportDialog dialog, string name) => dialog.FindControl<Button>(name)!;

    [Fact]
    public void CancellingLeavesTheProjectUntouchedAndOpensNoReport()
    {
        var (window, main) = Show(null);
        try
        {
            var (result, dialog) = Request(window, main);
            Assert.Equal("", Box(dialog, "TitleInput").Text ?? "");
            Box(dialog, "AuthorInput").Text = "verworfen";
            dialog.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Escape });
            Dispatcher.UIThread.RunJobs();
            Assert.False(result.GetAwaiter().GetResult());
            Assert.Null(main.ReportPreview);
            Assert.Null(main.Session!.CurrentRevision.State.Info);
            Assert.False(main.Session.IsDirty);
            Assert.Empty(window.GetVisualDescendants().OfType<CreateReportDialog>());
        }
        finally { Close(window); }
    }

    [Fact]
    public void ConfirmingCommitsOneUndoStepAndOpensThePreview()
    {
        var info = new ProjectInfo("Alt", "Halle 3", null, "Autor");
        var (window, main) = Show(info);
        try
        {
            var (result, dialog) = Request(window, main);
            var title = Box(dialog, "TitleInput");
            Assert.Equal("Alt", title.Text);
            Assert.Equal("Halle 3", Box(dialog, "ProjectInput").Text);
            title.Text = "  "; Dispatcher.UIThread.RunJobs();
            Assert.True(Action(dialog, "CreateButton").IsEnabled);
            title.Text = "Neu"; Box(dialog, "ReferenceInput").Text = "Z-17"; Dispatcher.UIThread.RunJobs();
            Assert.True(Action(dialog, "CreateButton").IsEnabled);
            Assert.False(main.Session!.IsDirty);

            Action(dialog, "CreateButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Dispatcher.UIThread.RunJobs();
            Assert.True(result.GetAwaiter().GetResult());
            Assert.Equal("Neu", main.ReportPreview!.Report.Data.Title);
            Assert.Contains(main.ReportPreview.Report.Data.Metadata, m => m.Value == "Z-17");
            Assert.True(main.Session.IsDirty);
            Assert.True(main.CloseReport()); Dispatcher.UIThread.RunJobs();
            Assert.True(main.Undo());
            Assert.Equal(info, main.Session.CurrentRevision.State.Info);
            Assert.False(main.Session.CanUndo);
        }
        finally { Close(window); }
    }

    [Fact]
    public void ConfirmingUnchangedInformationDoesNotChangeTheProject()
    {
        var (window, main) = Show(new ProjectInfo("Alt", null, null, null));
        try
        {
            var session = main.Session!;
            Assert.True(session.Commit(session.CurrentRevision.State with { Info = new ProjectInfo("Alt", null, null, "Autor") }));
            Assert.True(session.Commit(session.CurrentRevision.State with { Info = new ProjectInfo("Alt", null, null, "Anderer Autor") }));
            Assert.True(main.Undo());
            session.MarkSaved(session.CurrentRevision, session.FilePath!);
            Assert.Single(session.UndoHistory);
            Assert.Single(session.RedoHistory);
            Assert.False(session.IsDirty);

            var revision = session.CurrentRevision;
            var undo = session.UndoHistory.ToArray();
            var redo = session.RedoHistory.ToArray();
            var savedRevision = session.SavedRevisionId;
            var filePath = session.FilePath;

            var (result, dialog) = Request(window, main);
            Action(dialog, "CreateButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Dispatcher.UIThread.RunJobs();
            Assert.True(result.GetAwaiter().GetResult());
            Assert.Equal("Alt", main.ReportPreview!.Report.Data.Title);
            Assert.Same(session, main.Session);
            Assert.Same(revision, session.CurrentRevision);
            Assert.Equal(undo, session.UndoHistory);
            Assert.Equal(redo, session.RedoHistory);
            Assert.Equal(savedRevision, session.SavedRevisionId);
            Assert.Equal(filePath, session.FilePath);
            Assert.False(session.IsDirty);
        }
        finally { Close(window); }
    }

    [Fact]
    public void AProjectWithoutAnyInformationCanCreateTheReportAndStaysUnchanged()
    {
        var (window, main) = Show(null);
        try
        {
            var (result, dialog) = Request(window, main);
            Action(dialog, "CreateButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Dispatcher.UIThread.RunJobs();
            Assert.True(result.GetAwaiter().GetResult());
            Assert.Equal(SpanDraft.Desktop.Resources.Strings.ReportHeading, main.ReportPreview!.Report.Data.Title);
            Assert.Null(main.Session!.CurrentRevision.State.Info);
            Assert.False(main.Session.IsDirty);
        }
        finally { Close(window); }
    }
}
