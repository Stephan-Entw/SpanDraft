using SpanDraft.Desktop.Resources;

namespace SpanDraft.Desktop.ViewModels;

/// <summary>The frame of the import window: its panel, the commands of its menu, and what the status bar says.</summary>
public sealed partial class CadImportWorkspaceViewModel
{
    private bool _isDrawingPanelOpen = true;
    private double _workspaceWidth;

    // Panel -------------------------------------------------------------------------------------------------------

    /// <summary>The user's choice. Only another file opens the panel again, because its unit and dimensions need a look.</summary>
    public bool IsDrawingPanelOpen
    {
        get => _isDrawingPanelOpen;
        set { if (Set(ref _isDrawingPanelOpen, value)) Notify(nameof(DrawingPanelWidth)); }
    }

    /// <summary>The width of the window, reported by the view.</summary>
    public double WorkspaceWidth { get => _workspaceWidth; set { if (Set(ref _workspaceWidth, value)) Notify(nameof(DrawingPanelWidth)); } }

    /// <summary>As wide as the model panel of a project window of this size.</summary>
    public double DrawingPanelWidth => _isDrawingPanelOpen ? EditorViewModel.OpenModelPanelWidth(_workspaceWidth) : EditorViewModel.CollapsedPanelWidth;

    /// <summary>What the size needs a check for. The scale comes first, because it can make the unit wrong as well.</summary>
    public string? SizeHint => ScaleHint ?? UnitHint;
    public bool HasSizeHint => SizeHint is not null;
    /// <summary>The dimensions follow from the lines as they are drawn. Only a finished section proves them.</summary>
    public bool IsExtentProvisional => verified is null;
    public bool HasSelection => selected.Count > 0;
    public int SelectedCount => selected.Count;
    public int HoleCount => Math.Max(0, ContourCount - 1);
    public int OpenEndCount => _openNodes.Length;
    public bool HasOpenEnds => OpenEndCount > 0;

    private void NotifySelection()
    {
        Notify(nameof(HasSelection)); Notify(nameof(SelectedCount)); Notify(nameof(HoleCount)); Notify(nameof(OpenEndCount)); Notify(nameof(HasOpenEnds));
        Notify(nameof(IsExtentProvisional)); Notify(nameof(HasDiagnosis));
    }

    // Commands ----------------------------------------------------------------------------------------------------

    public ActionCommand ToggleDrawingPanelCommand { get; private set; } = null!;
    /// <summary>Takes back the last point of an element being drawn, or else the last step.</summary>
    public ActionCommand UndoCommand { get; private set; } = null!;
    /// <summary>Makes the step taken back last again. While an element is being drawn there is none.</summary>
    public ActionCommand RedoCommand { get; private set; } = null!;

    /// <summary>A step back or forward can have changed what lies below the resting pointer.</summary>
    internal event Action? HistoryMoved;

    private void CreateShellCommands()
    {
        ToggleDrawingPanelCommand = new ActionCommand(() => IsDrawingPanelOpen = !IsDrawingPanelOpen);
        UndoCommand = new ActionCommand(() => { if (Undo()) HistoryMoved?.Invoke(); }, () => picked.Count > 0 || CanUndoEdit);
        RedoCommand = new ActionCommand(() => { if (Redo()) HistoryMoved?.Invoke(); }, () => picked.Count == 0 && CanRedoEdit);
    }

    /// <summary>Asks before another file replaces a drawing with corrections. Supplied by the hosting view.</summary>
    public Func<string, Task<bool>>? ConfirmReplace { get; set; }

    // Status ------------------------------------------------------------------------------------------------------

    /// <summary>The one sentence about the present state: what is finished, what is wrong, or what to do next.</summary>
    public string StatusText { get => _status; private set { if (Set(ref _status, value)) Notify(nameof(IsStatusError)); } }
    public bool IsStatusError => IsError && !IsBusy && StatusText == OutcomeStatus;
    /// <summary>Whether the status bar offers to show the open places. In the drawing their note does that itself.</summary>
    public bool OffersPlaces => HasProblems && !IsReviewOpen;

    public bool HasDiagnosis => FileName is not null || IsError;

    // A finished section only mentions what was corrected in it. A refusal explains itself, so its title is left out.
    private string? OutcomeStatus => OutcomeTitle is null ? null
        : IsSuccess ? string.Join(" · ", new[] { OutcomeTitle, OutcomeDetail?.Split('\n').Skip(1).FirstOrDefault() }.OfType<string>())
        : OutcomeDetail ?? OutcomeTitle;

    private string IdleStatus => session is null ? Strings.CadImportStatusNoFile
        : selected.Count == 0 ? Strings.CadImportStatusSelect : Unfinished ?? Strings.CadImportStatusOpen;

    private void ShowStatus()
    {
        if (!IsBusy) StatusText = OutcomeStatus ?? IdleStatus;
    }

    /// <summary>Everything that helps to find the cause of a problem with a drawing, for the clipboard.</summary>
    internal string DiagnosisText() => string.Join("\n\n", new[]
    {
        $"SpanDraft {typeof(CadImportWorkspaceViewModel).Assembly.GetName().Version?.ToString(3)} · {Strings.CadImportTitle}\n{FileName}",
        string.Join("\n", new[] { OutcomeTitle, OutcomeDetail, HasDrawing ? SelectionCaption : null, HasDrawing ? EditsText : null }.OfType<string>()),
        DetailsText, DiagnosticsText,
    }.Where(part => part.Length > 0));

    internal void DiagnosisCopied() => StatusText = Strings.CadImportDiagnosisCopied;
}
