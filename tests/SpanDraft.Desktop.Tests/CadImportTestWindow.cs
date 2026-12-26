using System.Windows.Input;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using SpanDraft.Desktop.Sections;
using SpanDraft.Desktop.ViewModels;
using SpanDraft.Desktop.Views;
using SpanDraft.Import;

namespace SpanDraft.Tests;

/// <summary>
/// The import page alone in a window, for the tests of the page itself. Its hidden menu holds the commands under the names of the
/// entries in the main window; <see cref="CadImportPageTests"/> proves that the entries there call the same commands.
/// </summary>
internal sealed class CadImportTestWindow : Window
{
    // The menu of the main window takes this height from the page.
    private const double MenuHeight = 38;

    internal CadImportTestWindow()
    {
        (Width, Height) = (1300, 800);
        Model = new() { CopyText = text => CopyText(text), Adopt = Adopted.Add, FilePicker = () => Task.FromResult<IStorageFile?>(null) };
        var menu = new Menu { Name = "TestMenu", IsVisible = false };
        foreach (var (name, command) in new (string, ICommand)[]
        {
            ("UndoMenuItem", Model.UndoCommand), ("RedoMenuItem", Model.RedoCommand), ("ResetEditsMenuItem", Model.ResetEditsCommand),
            ("DrawingPanelMenuItem", Model.ToggleDrawingPanelCommand), ("ShowProblemMenuItem", Model.ShowProblemCommand),
            ("CopyDiagnosisMenuItem", Model.CopyDiagnosisCommand),
            // The page decides one place after the other. This decides on all of them at once.
            ("ApproveRepairsMenuItem", Model.ApproveRepairsCommand),
        })
            menu.Items.Add(new MenuItem { Name = name, Command = command });
        var page = new CadImportWorkspaceView { Name = "Workspace" };
        Grid.SetRow(page, 1);
        Content = new Grid { RowDefinitions = new("Auto,*"), Children = { new Border { Height = MenuHeight, Child = menu }, page } };
        DataContext = Model;
        Model.CloseRequested += Close;
        Closed += (_, _) => Model.Discard();
    }

    internal CadImportWorkspaceViewModel Model { get; }
    /// <summary>The sections the page has handed over.</summary>
    internal List<ImportedSection> Adopted { get; } = [];
    internal Func<string, Task> CopyText { get; set; } = _ => Task.CompletedTask;

    internal Task LoadDrawingAsync(CadReadResult drawing, string name = "") => Model.LoadDrawingAsync(drawing, name);
    internal Task PrepareAsync() => Model.PrepareAsync();
}
