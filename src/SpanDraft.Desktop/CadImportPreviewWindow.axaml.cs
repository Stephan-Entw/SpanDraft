using System.Windows.Input;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using SpanDraft.Desktop.Controls;
using SpanDraft.Desktop.Platforms.MacOS;
using SpanDraft.Desktop.Platforms.Windows;
using SpanDraft.Desktop.Resources;
using SpanDraft.Desktop.Sections;
using SpanDraft.Desktop.ViewModels;
using SpanDraft.Import;

namespace SpanDraft.Desktop;

/// <summary>
/// Host of the CAD import workspace. All work stays local to this window. As a dialog of a project window it returns the
/// finished <see cref="ImportedSection"/> to whoever asked for one and changes neither project nor library; the window of the
/// help menu is modeless and hands nothing over yet.
/// </summary>
public sealed partial class CadImportPreviewWindow : Window
{
    private readonly KeyModifiers primary = OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Control;
    private readonly Func<IReadOnlyList<(string Title, bool IsCurrent, Action Activate)>> workspaces;
    private bool asking, completed;

    public CadImportPreviewWindow() : this(() => []) { }

    /// <param name="workspaces">The project windows, for the window menu of macOS.</param>
    internal CadImportPreviewWindow(Func<IReadOnlyList<(string Title, bool IsCurrent, Action Activate)>> workspaces)
    {
        this.workspaces = workspaces;
        InitializeComponent();
        // Before the window opens, so that it never shows the system title bar first.
        if (Avalonia.Application.Current is App { WindowsTitleBarEnabled: true }) AttachTitleBar();
        OpenMenuItem.InputGesture = new(Key.O, primary);
        UndoMenuItem.InputGesture = new(Key.Z, primary);
        RedoMenuItem.InputGesture = OperatingSystem.IsWindows() ? new(Key.Y, KeyModifiers.Control) : new(Key.Z, primary | KeyModifiers.Shift);
        DrawingPanelMenuItem.InputGesture = new(Key.D1, primary);
        ZoomInMenuItem.Click += (_, _) => Workspace.Canvas.ZoomBy(true);
        ZoomOutMenuItem.Click += (_, _) => Workspace.Canvas.ZoomBy(false);
        FitMenuItem.Click += (_, _) => Workspace.Canvas.Fit();
        CopyDiagnosisMenuItem.Click += async (_, _) => await CopyDiagnosisAsync();
        CopyText = text => Clipboard?.SetTextAsync(text) ?? Task.CompletedTask;
        Model = new CadImportWorkspaceViewModel { FilePicker = PickFileAsync, ConfirmReplace = name => AskAsync(dialogs => dialogs.ConfirmReplaceDrawingAsync(name)) };
        DataContext = Model;
        Model.CloseRequested += RequestClose;
        Closing += WindowClosing;
        KeyDown += MenuKeyDown;
        // Closing discards the window-local state and ignores the results of work still running.
        Closed += (_, _) => Model.Discard();
        Model.OpenCommand.Refresh();
        if (Avalonia.Application.Current is App { NativeMenuEnabled: true }) AttachNativeMenu();
    }

    internal CadImportWorkspaceViewModel Model { get; }
    internal MacMenu? NativeMenuMirror { get; private set; }
    /// <summary>Puts text on the clipboard; replaceable because a test platform has none.</summary>
    internal Func<string, Task> CopyText { get; set; }

    internal Task LoadDrawingAsync(CadReadResult drawing, string name = "") => Model.LoadDrawingAsync(drawing, name);

    internal Task PrepareAsync() => Model.PrepareAsync();

    /// <summary>Moves the menu to the system menu bar, which shows it while this window is active.</summary>
    internal void AttachNativeMenu()
    {
        NativeMenuMirror = MacMenu.Attach(this, ImportMenu, UndoMenuItem, RedoMenuItem, [],
            new(() => asking, _ => { }, () => EditableText.FocusedIn(this), () => [.. workspaces(), (Title ?? "", true, Activate)]));
        ImportMenu.IsVisible = false;
    }

    /// <summary>Puts the menu into the window's own title bar, as in a project window.</summary>
    internal WindowsTitleBar AttachTitleBar() => WindowsTitleBar.Attach(this, ImportMenu, null);

    // The gestures of the menu. Undo and redo are handled by the workspace, because an input takes back its own entries first.
    private void MenuKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Handled) return;
        if (e.Key == Key.F10 && e.KeyModifiers == KeyModifiers.None && NativeMenuMirror is null)
        {
            ImportMenu.Open();
            e.Handled = true;
            return;
        }
        ICommand? command = e.KeyModifiers != primary ? null : e.Key switch
        {
            Key.O => Model.OpenCommand,
            Key.D1 => Model.ToggleDrawingPanelCommand,
            _ => null
        };
        if (command is null) return;
        e.Handled = true;
        if (command.CanExecute(null)) command.Execute(null);
    }

    private async Task CopyDiagnosisAsync()
    {
        try { await CopyText(Model.DiagnosisText()); }
        catch (Exception) { return; } // A busy or missing clipboard is not worth interrupting the user.
        Model.DiagnosisCopied();
    }

    /// <summary>Lets the user prepare a section of <paramref name="file"/>; null if the import was cancelled.</summary>
    internal Task<ImportedSection?> ShowForAsync(Window owner, IStorageFile file)
    {
        Title = Strings.CadImportTitle;
        Icon = owner.Icon;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Model.Adopt = section =>
        {
            completed = true;
            Close(section);
        };
        Opened += async (_, _) => await Model.OpenFileAsync(file);
        return ShowDialog<ImportedSection?>(owner);
    }

    // Selecting a profile again takes a click, but corrections would be lost for good.
    private async void RequestClose()
    {
        if (asking || completed) return;
        if (Model.CanResetEdits && !await AskAsync(dialogs => dialogs.ConfirmCloseImportAsync(Model.FileName ?? ""))) return;
        if (completed) return;
        completed = true;
        Close();
    }

    private void WindowClosing(object? sender, WindowClosingEventArgs e)
    {
        if (!MustAsk(e.CloseReason, e.IsProgrammatic)) return;
        e.Cancel = true;
        Dispatcher.UIThread.Post(RequestClose);
    }

    /// <summary>
    /// Only the user's own close of this window asks. A quit is decided by the project window, which refuses it while the import is
    /// open, and a system shutdown by nobody.
    /// </summary>
    internal bool MustAsk(WindowCloseReason reason, bool isProgrammatic) =>
        !completed && !isProgrammatic && reason == WindowCloseReason.WindowClosing && Model.CanResetEdits;

    private async Task<bool> AskAsync(Func<ProjectDialogs, Task<bool>> question)
    {
        asking = true;
        NativeMenuMirror?.Refresh();
        try { return await question(new ProjectDialogs(this)); }
        finally
        {
            asking = false;
            NativeMenuMirror?.Refresh();
        }
    }

    private Task<IStorageFile?> PickFileAsync() => PickFileAsync(StorageProvider);

    /// <summary>The one file choice of the import, inside this window and before it opens.</summary>
    internal static async Task<IStorageFile?> PickFileAsync(IStorageProvider storage)
    {
        var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = Strings.CadImportOpenTip, AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType(Strings.CadImportFileType) { Patterns = ["*.dxf", "*.dwg"] }],
        });
        return files.Count == 0 ? null : files[0];
    }
}
