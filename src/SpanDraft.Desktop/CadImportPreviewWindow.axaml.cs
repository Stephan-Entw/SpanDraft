using System.Windows.Input;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Platform.Storage;
using SpanDraft.Desktop.Controls;
using SpanDraft.Desktop.Platforms.MacOS;
using SpanDraft.Desktop.Platforms.Windows;
using SpanDraft.Desktop.Resources;
using SpanDraft.Desktop.ViewModels;
using SpanDraft.Import;

namespace SpanDraft.Desktop;

/// <summary>Modeless host of the experimental CAD import workspace. All work stays local to this window.</summary>
public sealed partial class CadImportPreviewWindow : Window
{
    private readonly KeyModifiers primary = OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Control;
    private readonly Func<IReadOnlyList<(string Title, bool IsCurrent, Action Activate)>> workspaces;
    private bool asking;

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
        Model = new CadImportWorkspaceViewModel { FilePicker = PickFileAsync, ConfirmReplace = ConfirmReplaceAsync };
        DataContext = Model;
        Model.CloseRequested += Close;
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

    private async Task<bool> ConfirmReplaceAsync(string fileName)
    {
        asking = true;
        NativeMenuMirror?.Refresh();
        try { return await new ProjectDialogs(this).ConfirmReplaceDrawingAsync(fileName); }
        finally
        {
            asking = false;
            NativeMenuMirror?.Refresh();
        }
    }

    private async Task<IStorageFile?> PickFileAsync()
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = Strings.CadImportOpenTip, AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType(Strings.CadImportFileType) { Patterns = ["*.dxf", "*.dwg"] }],
        });
        return files.Count == 0 ? null : files[0];
    }
}
