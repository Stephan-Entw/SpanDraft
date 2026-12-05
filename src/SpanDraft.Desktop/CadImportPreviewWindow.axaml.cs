using Avalonia.Controls;
using Avalonia.Platform.Storage;
using SpanDraft.Desktop.Resources;
using SpanDraft.Desktop.ViewModels;
using SpanDraft.Import;

namespace SpanDraft.Desktop;

/// <summary>Modeless host of the experimental CAD import workspace. All work stays local to this window.</summary>
public sealed partial class CadImportPreviewWindow : Window
{
    public CadImportPreviewWindow()
    {
        InitializeComponent();
        Model = new CadImportWorkspaceViewModel { FilePicker = PickFileAsync };
        DataContext = Model;
        Model.CloseRequested += Close;
        // Closing discards the window-local state and ignores the results of work still running.
        Closed += (_, _) => Model.Discard();
        Model.OpenCommand.Refresh();
    }

    internal CadImportWorkspaceViewModel Model { get; }

    internal Task LoadDrawingAsync(CadReadResult drawing, string name = "") => Model.LoadDrawingAsync(drawing, name);

    internal Task PrepareAsync(CadPreparationApproval? approval = null) => Model.PrepareAsync(approval);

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
