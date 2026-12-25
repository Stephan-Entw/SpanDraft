using System.Collections.Immutable;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using SpanDraft.Core.Sections;
using SpanDraft.Desktop.Presentation;
using SpanDraft.Desktop.Resources;
using SpanDraft.Desktop.Sections;
using SpanDraft.Engineering;
using SpanDraft.Import;
using SpanDraft.Reporting.Notation;

namespace SpanDraft.Desktop.ViewModels;

public enum CadImportTone { Neutral, Success, Warning, Error }

/// <summary>
/// Window-local state of the experimental CAD import workspace. It holds the one authoritative geometry
/// selection, runs the qualified automatic import in the background and invalidates every dependent result
/// when an input changes. From the first preparation on, every change of the selection is prepared again by itself, and
/// the places that need attention stay in one list until the user starts over. Nothing is persisted.
/// </summary>
public sealed partial class CadImportWorkspaceViewModel : ObservableObject
{
    private static readonly ResultPresentationOptions Options = ResultPresentationOptions.Default;
    private readonly HashSet<ImportEntityId> selected = [];
    private readonly List<RawBlock> spaceItems = [];
    private Dictionary<RawBlockId, CadConnectedSpace> spaces = [];
    // What the preparation will do with the gaps of the whole drawing and of the selection, kept until an input changes.
    private CadJudgedConnections? drawingGaps, selectionGaps;
    private CadReadResult? read;
    private CadImportSession? session;
    private CadPreviewCanvas.Geometry? geometry;
    private ImportEntityId? outer;
    private CadPreparationPlan? plan;
    private CadMeasuredSection? verified;
    private CadContourCandidateResult? candidate;
    private double[] scaleFactors = [];
    private CancellationTokenSource? active;
    private long revision;
    private bool updating;
    private bool closed;
    private bool repairGrouping;
    // One round of corrections: it starts with a preparation the user asked for and follows every later change.
    private bool following;
    private ImmutableArray<CadImportProblem> problems = [];
    private int problemIndex;
    private bool showFirstProblem;
    private CadImportTool? modeBeforeReview;
    // What the user decided about single gaps, by the two ends they join. It holds while units and tolerances stay the same,
    // also when other elements are selected: a refused repair never comes back by itself.
    private readonly Dictionary<(ImportEndpointId, ImportEndpointId), bool> gapDecisions = [];
    // Runs: a change during a run cancels it and queues the next one. A run the user did not ask for stays silent while it is short.
    private static readonly TimeSpan SilentRun = TimeSpan.FromMilliseconds(250);
    private Task running = Task.CompletedTask;
    private bool queued, silent, inputPending;
    private long activeRevision;

    private CadImportTool _mode = CadImportTool.Contour;
    private bool _inputsChanged;
    private int _spaceIndex = -1;
    private int _unitIndex;
    private string _scale = "1:1";
    private string _contourTolerance = Number(0.01), _connectionTolerance = Number(0.0001), _planeTolerance = Number(0.0001);
    private string? _fileName, _unitHint, _scaleHint, _extentText, _extentLabel, _outcomeTitle, _outcomeDetail;
    private string _status = Strings.CadImportStatusNoFile, _details = "", _diagnostics = "";
    private string _topology = "";
    private CadImportTone _tone;
    private bool _busy;
    private SectionPropertiesView? _properties;
    private SectionPreviewGeometry? _preview;
    private PlacedPoint[] _openNodes = [], _decisionNodes = [];
    private CadRepairProposalItem? _selectedRepair;
    private int _canvasRevision;

    public CadImportWorkspaceViewModel()
    {
        OpenCommand = new AsyncActionCommand(async () => { await OpenAsync(); return true; }, () => !IsBusy && FilePicker is not null);
        PrepareCommand = new AsyncActionCommand(async () => { await PrepareAsync(); return true; }, () => !IsBusy && HasDrawing);
        ApproveRepairsCommand = new ActionCommand(() => DecideGaps(Undecided()), () => HasPendingRepairs);
        CloseGapCommand = new ActionCommand(CloseGap, () => CanCloseGap);
        DeselectCommand = new ActionCommand(DeselectLoose, () => CanDeselect);
        ShowProblemCommand = new ActionCommand(() => ShowProblem(0), () => HasPlaces);
        CloseReviewCommand = new ActionCommand(CloseReview);
        PreviousProblemCommand = new ActionCommand(() => ShowProblem(-1), () => HasSeveralProblems);
        NextProblemCommand = new ActionCommand(() => ShowProblem(1), () => HasSeveralProblems);
        CancelRunCommand = new ActionCommand(CancelRun, () => IsBusy && active is { IsCancellationRequested: false });
        ApplyCommand = new ActionCommand(Apply, () => CanApply);
        CancelCommand = new ActionCommand(() => CloseRequested?.Invoke());
        ClearSelectionCommand = new ActionCommand(ClearSelection, () => selected.Count > 0 || outer is not null);
        ElementModeCommand = new ActionCommand(() => SetMode(CadImportTool.Element));
        ContourModeCommand = new ActionCommand(() => SetMode(CadImportTool.Contour));
        OuterModeCommand = new ActionCommand(() => SetMode(CadImportTool.OuterBoundary));
        CreateDrawingCommands();
        Invalidate();
    }

    public event Action? CloseRequested;

    /// <summary>Asks the user for a CAD file. Supplied by the hosting view.</summary>
    public Func<Task<IStorageFile?>>? FilePicker { get; set; }

    public AsyncActionCommand OpenCommand { get; }
    public AsyncActionCommand PrepareCommand { get; }
    /// <summary>Closes all gaps that wait for a decision.</summary>
    public ActionCommand ApproveRepairsCommand { get; }
    /// <summary>Closes the gap at the current place.</summary>
    public ActionCommand CloseGapCommand { get; }
    /// <summary>Takes the loose element at the current place out of the selection.</summary>
    public ActionCommand DeselectCommand { get; }
    public ActionCommand ShowProblemCommand { get; }
    public ActionCommand CloseReviewCommand { get; }
    public ActionCommand PreviousProblemCommand { get; }
    public ActionCommand NextProblemCommand { get; }
    public ActionCommand CancelRunCommand { get; }
    public ActionCommand ApplyCommand { get; }
    public ActionCommand CancelCommand { get; }
    public ActionCommand ClearSelectionCommand { get; }
    public ActionCommand ElementModeCommand { get; }
    public ActionCommand ContourModeCommand { get; }
    public ActionCommand OuterModeCommand { get; }

    // Drawing and selection -------------------------------------------------------------------------------------

    public string? FileName { get => _fileName; private set { if (Set(ref _fileName, value)) { RefreshContext(); Notify(nameof(SectionTitle)); } } }
    public bool HasDrawing => session is not null;
    internal CadPreviewCanvas.Geometry? Geometry => geometry;
    public IReadOnlySet<ImportEntityId> SelectedEntities => selected;
    public ImportEntityId? OuterBoundary => outer;
    public RawBlockId? ActiveSpace => _spaceIndex >= 0 && _spaceIndex < spaceItems.Count ? spaceItems[_spaceIndex].Id : null;
    public IReadOnlyList<string> SpaceNames => spaceItems.Select(SpaceName).ToArray();
    public bool ShowSpaceSelector => spaceItems.Count > 1;
    public IReadOnlyList<PlacedPoint> OpenNodes => _openNodes;
    /// <summary>Those of the open ends that wait for a decision of the user.</summary>
    public IReadOnlyList<PlacedPoint> DecisionNodes => _decisionNodes;
    /// <summary>The problem or repair the user is looking at in the drawing.</summary>
    public CadImportProblem? Focus { get; private set; }
    /// <summary>Asks the drawing canvas to bring the focus into view.</summary>
    internal event Action<CadImportProblem>? LocateRequested;
    /// <summary>Asks the drawing canvas to show the whole drawing.</summary>
    internal event Action? OverviewRequested;
    // An import far from the drawing origin reports positions relative to a local zero point.
    private PlacedPoint InDrawing(PlacedPoint point) => candidate?.LocalOrigin?.ToDrawing(point) ?? point;
    /// <summary>Changes whenever anything the drawing canvas displays has changed.</summary>
    public int CanvasRevision => _canvasRevision;

    public int SelectedSpaceIndex
    {
        get => _spaceIndex;
        set
        {
            if (value == _spaceIndex || value < 0 || value >= spaceItems.Count) return;
            _spaceIndex = value;
            Notify();
            Notify(nameof(ActiveSpace));
            RefreshContext();
            CancelSketch();
            // A selection never spans drawing spaces and never stays selected out of sight.
            selected.Clear();
            outer = null;
            following = false;
            SelectionChanged();
        }
    }

    // A toggle button that is clicked while already checked unchecks itself; restate the authoritative state.
    private void SetMode(CadImportTool mode)
    {
        if (mode is CadImportTool.Line or CadImportTool.Arc && !IsDrawing) modeBeforeDrawing = _mode;
        if (mode != _mode) CancelSketch();
        _mode = mode;
        Notify(nameof(IsElementMode)); Notify(nameof(IsContourMode)); Notify(nameof(IsOuterMode));
        Notify(nameof(IsLineMode)); Notify(nameof(IsArcMode)); Notify(nameof(IsDrawing)); NotifySketch();
    }

    public bool IsElementMode => _mode == CadImportTool.Element;
    public bool IsContourMode => _mode == CadImportTool.Contour;
    public bool IsOuterMode => _mode == CadImportTool.OuterBoundary;

    public bool CanNavigateDrawing => HasDrawing;
    public bool HasNoDrawing => !HasDrawing;

    // Once the section is verified, its contours are closed even where the drawing itself has rounding gaps.
    internal int ContourCount => verified is null ? SelectionGaps.Components.Count(CadContourSelection.IsClosed) : candidate?.Chains.Length ?? 0;
    /// <summary>What is selected in the drawing, for the status bar.</summary>
    public string SelectionCaption => Count(selected.Count, Strings.CadImportSelectedOne, Strings.CadImportSelectedMany)
        + " · " + Count(ContourCount, Strings.CadImportClosedContoursOne, Strings.CadImportClosedContoursMany);

    /// <summary>A click with the active tool on the given placed entity, hit through the given curve.</summary>
    public void Click(ImportEntityId entity, ImportEntityId curve)
    {
        if (IsDrawing || IsElementMode && selected.Contains(entity) && RemoveAdditions([entity])) return;
        if (_mode == CadImportTool.OuterBoundary)
        {
            // The outer boundary is one of the selected material contours: an unselected contour joins the selection.
            if (!selected.Contains(entity))
                selected.UnionWith(CadContourSelection.Resolve(DrawingGaps.Components, curve, entity));
            outer = curve;
            SelectionChanged();
            return;
        }
        var ids = _mode == CadImportTool.Contour ? CadContourSelection.Resolve(DrawingGaps.Components, curve, entity) : [entity];
        if (ids.All(selected.Contains)) selected.ExceptWith(ids);
        else selected.UnionWith(ids);
        KeepOuterSelected();
        SelectionChanged();
    }

    private void KeepOuterSelected()
    {
        if (outer is { } boundary && !selected.Contains(CadContourSelection.EntityOf(boundary))) outer = null;
    }

    private void DeselectLoose()
    {
        if (!CanDeselect) return;
        var loose = CurrentProblem!.Elements.Select(CadContourSelection.EntityOf).ToArray();
        selected.ExceptWith(loose);
        KeepOuterSelected();
        SelectionChanged();
        RemoveAdditions(loose);
    }

    /// <summary>Adds every entity touched by an area drag.</summary>
    public void SelectArea(IEnumerable<ImportEntityId> entities)
    {
        int count = selected.Count;
        selected.UnionWith(entities);
        if (selected.Count != count) SelectionChanged();
    }

    public void ClearSelection()
    {
        if (selected.Count == 0 && outer is null) return;
        selected.Clear();
        outer = null;
        SelectionChanged();
    }

    /// <summary>Replaces the selection and starts over, as a test or automation entry point.</summary>
    internal void SetSelection(IEnumerable<ImportEntityId> entities)
    {
        selected.Clear();
        selected.UnionWith(entities);
        outer = null;
        following = false;
        SelectionChanged();
    }

    // Before a run the selection, the markings and the contour tool follow the rules of the preparation. Decisions the user has
    // already made count like in the next run. Elements outside a selection only matter to the tool that selects.
    private CadJudgedConnections DrawingGaps => drawingGaps ??= Judge(null);
    private CadJudgedConnections SelectionGaps => selectionGaps ??= Judge(selected);

    private CadConnectedSpace? CurrentSpace => ActiveSpace is { } space ? spaces.GetValueOrDefault(space) : null;

    private CadJudgedConnections Judge(IReadOnlySet<ImportEntityId>? elements)
    {
        if (CurrentSpace is not { } space) return CadJudgedConnections.None;
        // Without valid inputs no connection is expected.
        double tolerance = TryTolerance(_connectionTolerance, out double connection) && TryTolerance(_contourTolerance, out double contour) ? Math.Min(connection, contour) : 0;
        double factor = TryScale(out var drawingScale) && drawingScale.TryMetersPerDrawingUnit(out double known) ? known : 0;
        return space.Judge(elements, factor, tolerance, (first, second) => Decided(gapDecisions, first, second));
    }

    private void ForgetGaps() => drawingGaps = selectionGaps = null;

    private void SelectionChanged()
    {
        selectionGaps = null;
        Notify(nameof(SelectedEntities)); Notify(nameof(OuterBoundary));
        RefreshContext();
        ClearSelectionCommand.Refresh();
        // Without a selection there is nothing left to correct.
        if (selected.Count == 0) following = false;
        if (following && !inputPending) Follow();
        else
        {
            scaleFactors = [];
            Invalidate();
        }
    }

    // Inputs ----------------------------------------------------------------------------------------------------

    public IReadOnlyList<string> Units { get; } = ["mm", "cm", "m", "in"];
    public int UnitIndex { get => _unitIndex; set { if (Set(ref _unitIndex, value)) { InputChanged(); CommitInputs(); } } }
    public string ScaleText { get => _scale; set { if (Set(ref _scale, value ?? "")) InputChanged(); } }
    public string ContourToleranceText { get => _contourTolerance; set { if (Set(ref _contourTolerance, value ?? "")) InputChanged(); } }
    public string ConnectionToleranceText { get => _connectionTolerance; set { if (Set(ref _connectionTolerance, value ?? "")) InputChanged(); } }
    public string PlaneToleranceText { get => _planeTolerance; set { if (Set(ref _planeTolerance, value ?? "")) InputChanged(); } }

    // A half-typed number is no input yet: the result is withdrawn at once, the next preparation waits for the commit.
    private void InputChanged()
    {
        if (updating) return;
        gapDecisions.Clear();
        ForgetGaps();
        inputPending = true;
        Invalidate();
    }

    /// <summary>The user has finished an entry: during a round of corrections it is prepared like any other change.</summary>
    public void CommitInputs()
    {
        if (updating || !inputPending || !following) return;
        inputPending = false;
        Follow();
    }

    public string AccuracySummary => TryPositive(_contourTolerance, out double mm) ? Number(mm) + " mm" : "—";
    public string? UnitHint { get => _unitHint; private set => Set(ref _unitHint, value); }
    public string? ScaleHint { get => _scaleHint; private set => Set(ref _scaleHint, value); }
    public string? ExtentText { get => _extentText; private set => Set(ref _extentText, value); }
    public string? ExtentLabel { get => _extentLabel; private set => Set(ref _extentLabel, value); }

    // Preparation, outcome and result ---------------------------------------------------------------------------

    public string PrepareText => _outcomeTitle is null ? Strings.CadImportPrepare : Strings.CadImportPrepareAgain;
    public string? OutcomeTitle { get => _outcomeTitle; private set { if (Set(ref _outcomeTitle, value)) Notify(nameof(PrepareText)); } }
    public string? OutcomeDetail { get => _outcomeDetail; private set => Set(ref _outcomeDetail, value); }
    public CadImportTone OutcomeTone
    {
        get => _tone;
        private set
        {
            if (!Set(ref _tone, value)) return;
            Notify(nameof(IsSuccess)); Notify(nameof(IsWarning)); Notify(nameof(IsError)); Notify(nameof(PrepareText));
        }
    }

    public bool IsSuccess => _tone == CadImportTone.Success;
    public bool IsWarning => _tone == CadImportTone.Warning;
    public bool IsError => _tone == CadImportTone.Error;
    public ObservableCollection<CadRepairProposalItem> Repairs { get; } = [];
    public bool HasRepairs => plan is not null;
    /// <summary>Whether larger gaps have to be closed by a decision of the user before the section can be verified.</summary>
    public bool HasPendingRepairs => verified is null && Undecided().Any();
    public bool HasSeveralPendingRepairs => verified is null && Undecided().Skip(1).Any();
    public CadRepairProposalItem? SelectedRepair
    {
        get => _selectedRepair;
        set { if (Set(ref _selectedRepair, value) && value is not null) { CloseReview(); Locate(value.Proposal); } }
    }
    /// <summary>All places of this round that needed attention, including the solved ones. Their order never changes.</summary>
    public IReadOnlyList<CadImportProblem> Problems => problems;
    public bool HasProblems => problems.Any(place => !place.IsSolved);
    public bool HasPlaces => !problems.IsEmpty;
    public bool HasSeveralProblems => problems.Length > 1;
    public string ShowProblemText => HasProblems || !HasPlaces ? Strings.CadImportShowProblem : Strings.CadImportShowSolved;
    /// <summary>Whether the note beside the current place is shown in the drawing.</summary>
    public bool IsReviewOpen { get; private set; }
    /// <summary>The place the note belongs to.</summary>
    public CadImportProblem? CurrentProblem => IsReviewOpen && problemIndex < problems.Length ? problems[problemIndex] : null;
    public bool IsCurrentSolved => CurrentProblem is { IsSolved: true };
    public bool IsCurrentOpen => CurrentProblem is { IsSolved: false };
    public bool IsCurrentDecision => CurrentProblem is { IsSolved: false, NeedsDecision: true };
    public bool IsCurrentError => CurrentProblem is { IsSolved: false, NeedsDecision: false };
    public string? ProblemTitle => IsCurrentSolved ? Strings.CadImportPlaceSolved : CurrentProblem?.Title;
    public string? ProblemDetail => CurrentProblem switch
    {
        null => null,
        { IsSolved: false } place => place.Description,
        _ => problems.Count(place => !place.IsSolved) is var open && open == 0 ? Strings.CadImportPlaceRestNone
            : Count(open, Strings.CadImportPlaceRestOne, Strings.CadImportPlaceRestMany),
    };
    public bool CanDeselect => CurrentProblem is { IsSolved: false, Kind: CadImportProblemKind.Loose };
    /// <summary>Whether the current place is a gap whose repair is known and only needs the decision of the user.</summary>
    public bool CanCloseGap => IsCurrentOpen && GapsHere().Any();
    public bool HasGapActions => CanCloseGap || CanBridge;
    public string ProblemPosition => Format(Strings.CadImportProblemPosition, problemIndex + 1, problems.Length);
    /// <summary>Whether a section of this drawing has been recognized. It stays on display until another file is opened.</summary>
    public bool HasSection => SectionPreview is not null;
    /// <summary>The section on display belongs to earlier inputs: it is history and never the subject of an action.</summary>
    public bool IsSectionOutdated => HasSection && _inputsChanged;
    /// <summary>The outdated state as shown: a silent run usually replaces the section before a notice could be read.</summary>
    public bool ShowsOutdated => IsSectionOutdated && !silent;
    /// <summary>A drawing carries no section name, so its file name stands in for one.</summary>
    public string SectionTitle => Path.GetFileNameWithoutExtension(FileName) is { Length: > 0 } name ? name : Strings.CadImportViewSection;
    public string ResultTopology { get => _topology; private set => Set(ref _topology, value); }
    /// <summary>Area, inertia tensor, principal axes and section moduli of the section on display.</summary>
    public SectionPropertiesView? SectionProperties { get => _properties; private set => Set(ref _properties, value); }
    public SectionPreviewGeometry? SectionPreview { get => _preview; private set => Set(ref _preview, value); }
    internal ContourSectionDefinition? Section => verified?.Section;
    public string DetailsText { get => _details; private set => Set(ref _details, value); }
    public string DiagnosticsText { get => _diagnostics; private set => Set(ref _diagnostics, value); }

    /// <summary>
    /// Apply requires a current, fully verified section and no running calculation. Open decisions and blockers leave none.
    /// Every input change withdraws the verification and with it this condition; the section stays on display as outdated.
    /// </summary>
    public bool CanApply => !IsBusy && verified is { Status: CadSectionImportStatus.Verified, Section: not null };

    private void Apply()
    {
        // Experimental stage: the enabling contract is under acceptance, the adoption is not connected yet.
        StatusText = Strings.CadImportApplyNotConnected;
    }

    // Status ----------------------------------------------------------------------------------------------------

    public string StatusText { get => _status; private set => Set(ref _status, value); }
    /// <summary>The selection and the drawing it belongs to. The selection comes first: a long file name is what gets trimmed.</summary>
    public string? ContextText => FileName is null ? null
        : string.Join(" · ", new[] { HasDrawing ? SelectionCaption : null, FileName,
            ShowSpaceSelector && ActiveSpace is not null ? SpaceName(spaceItems[_spaceIndex]) : null }.OfType<string>());
    public bool IsBusy
    {
        get => _busy;
        private set
        {
            if (!Set(ref _busy, value)) return;
            OpenCommand.Refresh();
            PrepareCommand.Refresh();
            CancelRunCommand.Refresh();
            ApplyCommand.Refresh();
            Notify(nameof(CanApply)); Notify(nameof(IsIdle));
        }
    }

    public bool IsIdle => !_busy;

    private void RefreshContext() => Notify(nameof(ContextText));

    private static string SpaceName(RawBlock block) => block.Kind == RawBlockKind.ModelSpace ? Strings.CadImportModelSpace
        : string.Format(CultureInfo.CurrentUICulture, Strings.CadImportPaperSpace, block.Name);

    // Lifetime ----------------------------------------------------------------------------------------------------

    /// <summary>Discards all window-local work; outstanding background results are ignored.</summary>
    public void Discard()
    {
        closed = true;
        revision++;
        active?.Cancel();
    }

    private void CancelRun()
    {
        queued = false;
        active?.Cancel();
        CancelRunCommand.Refresh();
        StatusText = Strings.CadImportCancelRequested;
    }

    // Invalidation ------------------------------------------------------------------------------------------------

    /// <summary>Withdraws the result and shows the state before a preparation. Outside a round nothing of the last one remains.</summary>
    private void Invalidate()
    {
        if (updating)
            return;
        revision++;
        queued = false;
        active?.Cancel();
        MarkSectionOutdated();
        if (!following) EndRound();
        ResetResult();
        ShowScaleEvidence();
        SetOutcome(null, null, CadImportTone.Neutral);
        if (!IsBusy)
            StatusText = session is null ? Strings.CadImportStatusNoFile
                : selected.Count == 0 ? Strings.CadImportStatusSelect : Strings.CadImportStatusReady;
        // Gaps the preparation closes by itself are not marked as open ends of the selection. All others already are.
        MarkOpenEnds(CurrentSpace is { } space ? space.Topology.Nodes.SelectMany(node => node.Endpoints.Where(SelectionGaps.Open.ContainsKey)
            .Select(end => (node.Point, SelectionGaps.Open[end]))) : []);
        Notify(nameof(AccuracySummary));
        ShowDiagnostics();
        CanvasChanged();
    }

    /// <summary>
    /// Prepares a change of a running round at once. The result is withdrawn immediately, while the places, their note and the
    /// outcome stay on display until the new ones are known. That takes a moment only and nothing flickers.
    /// </summary>
    private void Follow()
    {
        if (updating)
            return;
        revision++;
        active?.Cancel();
        verified = null;
        MarkSectionOutdated();
        if (Focus is not null && !problems.Contains(Focus)) Focus = null;
        ShowIndicativeExtent();
        Notify(nameof(CanApply)); Notify(nameof(IsSectionOutdated)); Notify(nameof(ShowsOutdated));
        ApplyCommand.Refresh();
        RefreshContext();
        CanvasChanged();
        _ = Run(automatic: true);
    }

    private void EndRound()
    {
        following = inputPending = showFirstProblem = false;
        CloseReview();
        problems = [];
        problemIndex = 0;
        NotifyProblems();
    }

    private void MarkOpenEnds(IEnumerable<(PlacedPoint Point, CadOpenEndReason Reason)> ends)
    {
        var marked = ends.ToArray();
        _openNodes = [.. marked.Select(end => end.Point)];
        _decisionNodes = [.. marked.Where(end => CadImportProblems.NeedsDecision(end.Reason)).Select(end => end.Point)];
    }

    private double DrawingTolerance() => TryTolerance(_connectionTolerance, out double connection) && TryTolerance(_contourTolerance, out double contour) &&
        TryScale(out var drawingScale) && drawingScale.TryMetersPerDrawingUnit(out double factor) ? Math.Min(connection, contour) / factor : 0;

    private void ResetResult()
    {
        verified = null;
        plan = null;
        candidate = null;
        Repairs.Clear();
        SelectedRepair = null;
        if (CurrentProblem is null) Focus = null;
        ResultTopology = "";
        DetailsText = "";
        ShowIndicativeExtent();
        NotifyResult();
    }

    /// <summary>The section on display no longer follows from the inputs. Only a new verified section makes it current again.</summary>
    private void MarkSectionOutdated()
    {
        _inputsChanged = true;
        Notify(nameof(IsSectionOutdated)); Notify(nameof(ShowsOutdated));
    }

    private void NotifyResult()
    {
        Notify(nameof(HasRepairs)); Notify(nameof(HasPendingRepairs)); Notify(nameof(HasSection)); Notify(nameof(IsSectionOutdated)); Notify(nameof(ShowsOutdated));
        Notify(nameof(CanApply)); Notify(nameof(PrepareText));
        RefreshContext();
        ApplyCommand.Refresh();
        NotifyProblems();
    }

    private void CanvasChanged()
    {
        _canvasRevision++;
        Notify(nameof(OpenNodes)); Notify(nameof(DecisionNodes)); Notify(nameof(CanvasCaption)); Notify(nameof(Focus)); Notify(nameof(CanvasRevision));
    }

    private void SetOutcome(string? title, string? detail, CadImportTone tone)
    {
        OutcomeTitle = title;
        OutcomeDetail = detail;
        OutcomeTone = tone;
    }

    private void ShowIndicativeExtent()
    {
        ExtentText = null;
        ExtentLabel = Strings.CadImportExtentIndicative;
        if (geometry?.BoundsOf(selected) is not { } bounds || !TryScale(out var drawingScale) ||
            !drawingScale.TryMetersPerDrawingUnit(out double factor) || selected.Count == 0)
            return;
        double width = (bounds.MaxX - bounds.MinX) * factor;
        double height = (bounds.MaxY - bounds.MinY) * factor;
        if (double.IsFinite(width * 1000) && double.IsFinite(height * 1000))
            ExtentText = Dimensions(width, height);
    }

    // Extents are measured from the geometry, so they are formatted as results without a rounding mark.
    private static string Dimensions(double width, double height) =>
        QuantityFormatter.FormatResultNumber(width, QuantityKind.SectionDimension, Options) + " × " +
        QuantityFormatter.FormatResultNumber(height, QuantityKind.SectionDimension, Options) + " " +
        Options.Profile[QuantityKind.SectionDimension].Symbol;

    private void ShowScaleEvidence(CadContourCandidateResult? result = null)
    {
        if (session is null)
        {
            UnitHint = ScaleHint = null;
            return;
        }
        bool known = session.Document.Header.InsertionUnits is { Presence: RawPresence.Stored, Value: 4 or 5 or 6 or 1 };
        UnitHint = known ? Strings.CadImportUnitFromFile : Strings.CadImportUnitUnknown;
        if (result is not null)
            scaleFactors = result.ScaleCandidates
                .Where(c => c.Evidence.Any(e => e.Kind != CadScaleEvidenceKind.MillimeterFallback))
                .Select(c => c.MetersPerDrawingUnit).ToArray();
        ScaleHint = scaleFactors.Length == 0 ? null : string.Format(CultureInfo.CurrentUICulture,
            scaleFactors.Length > 1 ? Strings.CadImportScaleConflict : Strings.CadImportScaleEvidence,
            string.Join(" / ", scaleFactors.Select(Mm)));
    }

    // Reading -----------------------------------------------------------------------------------------------------

    private async Task OpenAsync()
    {
        if (active is not null || FilePicker is null)
            return;
        try
        {
            var file = await FilePicker();
            if (closed || file is null)
                return;
            var format = file.Name.EndsWith(".dwg", StringComparison.OrdinalIgnoreCase) ? CadFormat.Dwg : CadFormat.Dxf;
            await using var stream = await file.OpenReadAsync();
            if (closed) return;
            await LoadAsync(file.Name, token => CadReaders.CreateDefault().Read(stream, format, token));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException)
        {
            SetOutcome(Strings.CadImportBlockedTitle, string.Format(CultureInfo.CurrentUICulture, Strings.CadImportOpenFailed, ex.Message),
                CadImportTone.Error);
        }
    }

    internal Task LoadDrawingAsync(CadReadResult drawing, string name = "") => LoadAsync(name, _ => drawing);

    private Task LoadAsync(string name, Func<CancellationToken, CadReadResult> load)
    {
        if (active is not null)
            return Task.CompletedTask;
        updating = true;
        session = null;
        read = null;
        geometry = null;
        spaces = [];
        gapDecisions.Clear();
        ForgetGaps();
        DropAdditions();
        selected.Clear();
        outer = null;
        following = false;
        scaleFactors = [];
        // A section of another drawing is no earlier state of this one.
        SectionPreview = null;
        SectionProperties = null;
        spaceItems.Clear();
        _spaceIndex = -1;
        updating = false;
        FileName = string.IsNullOrEmpty(name) ? null : name;
        NotifyDrawing();
        SelectionChanged();
        return RunInBackground(Strings.CadImportPhaseRead, (token, report) =>
        {
            var drawing = load(token);
            token.ThrowIfCancellationRequested();
            if (drawing.Document is not { } raw)
                return (drawing, null, null, new Dictionary<RawBlockId, CadConnectedSpace>());

            report.Report(Strings.CadImportPhasePlace);
            var (placed, prepared, graphs) = Place(raw, token);
            return (drawing, (CadImportSession?)placed, (CadPreviewCanvas.Geometry?)prepared, graphs);
        }, result =>
        {
            updating = true;
            (read, session, geometry, spaces) = result;
            ForgetGaps();
            if (session?.Document is { } raw && geometry is { } drawn)
            {
                var used = drawn.Spaces.ToHashSet();
                spaceItems.AddRange(DrawingSpaces(raw).Where(block => used.Contains(block.Id)));
                int model = spaceItems.FindIndex(block => block.Kind == RawBlockKind.ModelSpace);
                _spaceIndex = spaceItems.Count == 0 ? -1 : Math.Max(0, model);
            }
            int? code = session?.Document.Header.InsertionUnits is { Presence: RawPresence.Stored, Value: var stored } ? stored : null;
            _unitIndex = code switch { 4 => 0, 5 => 1, 6 => 2, 1 => 3, _ => 0 };
            _scale = "1:1";
            updating = false;
            Notify(nameof(UnitIndex)); Notify(nameof(ScaleText));
            NotifyDrawing();
            SelectionChanged();
            if (session is null)
                SetOutcome(Strings.CadImportBlockedTitle, string.Format(CultureInfo.CurrentUICulture, Strings.CadImportReadFailed, read?.Status),
                    CadImportTone.Error);
        });
    }

    /// <summary>Everything that follows from the drawing alone: its placed elements, their display and their connections.</summary>
    private static (CadImportSession Session, CadPreviewCanvas.Geometry Geometry, Dictionary<RawBlockId, CadConnectedSpace> Spaces) Place(
        RawCadDocument document, CancellationToken token)
    {
        var placed = CadImportSession.Create(document, token);
        var curves = CadCurveDerivation.Derive(placed.Placement, .01, token);
        var prepared = CadPreviewCanvas.PrepareGeometry(placed.Placement, curves, token);
        var graphs = new Dictionary<RawBlockId, CadConnectedSpace>();
        foreach (var block in DrawingSpaces(document))
        {
            token.ThrowIfCancellationRequested();
            graphs.Add(block.Id, new(placed, CadSourceTopology.Analyze(placed, new(block.Id), token)));
        }
        return (placed, prepared, graphs);
    }

    private void NotifyDrawing()
    {
        Notify(nameof(HasDrawing)); Notify(nameof(HasNoDrawing)); Notify(nameof(CanNavigateDrawing)); Notify(nameof(Geometry)); Notify(nameof(SpaceNames)); Notify(nameof(SelectedSpaceIndex));
        Notify(nameof(ShowSpaceSelector)); Notify(nameof(ActiveSpace));
        RefreshContext();
        PrepareCommand.Refresh(); LineModeCommand.Refresh(); ArcModeCommand.Refresh();
    }

    private static IEnumerable<RawBlock> DrawingSpaces(RawCadDocument document) =>
        document.Blocks.Where(b => b.Kind is RawBlockKind.ModelSpace or RawBlockKind.PaperSpace);

    // Preparation ------------------------------------------------------------------------------------------------

    /// <summary>
    /// Prepares the selection because the user asked for it. This starts a new round: the solved places of the last one are
    /// dropped, and the first place that needs attention is shown.
    /// </summary>
    internal Task PrepareAsync()
    {
        if (session is null || closed)
            return Task.CompletedTask;
        inputPending = false;
        CloseReview();
        problems = [];
        NotifyProblems();
        showFirstProblem = true;
        // The same inputs are being prepared already.
        if (active is { IsCancellationRequested: false } && activeRevision == revision)
        {
            if (!silent) return Task.CompletedTask;
            Settle();
            return running;
        }
        return Run(automatic: false);
    }

    /// <summary>The preparation in progress, including the queued one.</summary>
    internal Task Running => running;

    private Task Run(bool automatic)
    {
        if (active is not null)
        {
            queued = true;
            if (!automatic) Settle();
            return running;
        }
        silent = automatic;
        if (silent) Notify(nameof(ShowsOutdated));
        return running = StartAsync();
    }

    private Task StartAsync()
    {
        if (!TryScale(out var drawingScale))
            return InputRequired(Strings.CadImportInputScale);
        if (!TryTolerance(_contourTolerance, out double contour) ||
            !TryTolerance(_connectionTolerance, out double connection) ||
            !TryTolerance(_planeTolerance, out double plane))
            return InputRequired(Strings.CadImportInputTolerance);
        var selection = selected.ToImmutableHashSet();
        if (selection.Count == 0)
            return InputRequired(Strings.CadImportInputSelection);
        following = true;
        var placed = session = session!.WithParameters(new CadImportParameters(contour));
        var decisions = new CadImportDecisions
        {
            SelectedElements = selection, OuterBoundarySource = outer, Revision = placed.Revision,
        };
        var tolerances = new CadPreparationTolerances(connection, plane);
        var decided = gapDecisions.ToDictionary();
        if (!silent) ResetResult();
        return RunInBackground(Strings.CadImportPhasePrepare, (token, report) =>
        {
            var watch = Stopwatch.StartNew();
            var phases = new PhaseReporter(report);
            CadPreparationApproval? approval = null;
            var measured = CadSectionMeasurement.ImportAutomatic(placed, decisions, drawingScale, tolerances, null, phases, token);
            // Decisions belong to the two ends they were made for. The plan names them again for the current selection.
            if (measured.Geometry.Candidate?.Preparation is { } found && Approval(found, decided) is { } decision)
            {
                approval = decision;
                measured = CadSectionMeasurement.ImportAutomatic(placed, decisions, drawingScale, tolerances, approval, phases, token);
            }
            return (measured, approval, watch.Elapsed);
        }, result => ShowResult(result.measured, result.Elapsed, contour, connection, result.approval));
    }

    private Task InputRequired(string message)
    {
        silent = showFirstProblem = false;
        ResetResult();
        SetOutcome(Strings.CadImportInputTitle, message, CadImportTone.Warning);
        ShowDiagnostics();
        return Task.CompletedTask;
    }

    private async Task RunInBackground<T>(string text, Func<CancellationToken, IProgress<string>, T> work, Action<T> publish)
    {
        using var cancellation = new CancellationTokenSource();
        active = cancellation;
        var inputRevision = activeRevision = revision;
        if (silent)
            DispatcherTimer.RunOnce(() => { if (active == cancellation) Settle(); }, SilentRun);
        else
        {
            IsBusy = true;
            StatusText = text;
        }
        var report = new UiProgress(message =>
        {
            if (active == cancellation && revision == inputRevision && !cancellation.IsCancellationRequested && !silent)
                StatusText = message;
        });
        string? final = null;
        try
        {
            var result = await Task.Run(() => work(cancellation.Token, report), cancellation.Token);
            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                if (inputRevision != revision)
                    return;
                if (cancellation.IsCancellationRequested)
                    final = Cancelled();
                else
                    publish(result);
            });
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                if (inputRevision == revision)
                    final = Cancelled();
            });
        }
        catch (Exception ex)
        {
            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                if (inputRevision != revision)
                    return;
                ResetResult();
                SetOutcome(Strings.CadImportBlockedTitle, Strings.CadImportBlockError, CadImportTone.Error);
                ShowDiagnostics(ex.Message);
            });
        }
        finally
        {
            Task next = Task.CompletedTask;
            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                active = null;
                if (queued && !closed)
                {
                    queued = false;
                    next = StartAsync();
                    if (active is not null) return;
                }
                silent = false;
                IsBusy = false;
                StatusText = final ?? OutcomeTitle ?? (session is null ? Strings.CadImportStatusNoFile
                    : selected.Count == 0 ? Strings.CadImportStatusSelect : Strings.CadImportStatusReady);
                CancelRunCommand.Refresh();
                Notify(nameof(CanApply)); Notify(nameof(ShowsOutdated));
            });
            await next;
        }
    }

    /// <summary>A silent run takes longer than a moment, or the user asked for it meanwhile: say what is going on.</summary>
    private void Settle()
    {
        if (!silent) return;
        silent = false;
        ResetResult();
        SetOutcome(Strings.CadImportChecking, null, CadImportTone.Neutral);
        IsBusy = true;
        StatusText = Strings.CadImportPhasePrepare;
        Notify(nameof(ShowsOutdated));
        CanvasChanged();
    }

    private string Cancelled()
    {
        SetOutcome(Strings.CadImportCancelled, null, CadImportTone.Neutral);
        return Strings.CadImportCancelled;
    }

    private sealed class UiProgress(Action<string> update) : IProgress<string>
    {
        public void Report(string value) => Dispatcher.UIThread.Post(() => update(value));
    }

    private sealed class PhaseReporter(IProgress<string> progress) : IProgress<CadImportPhase>
    {
        public void Report(CadImportPhase value) => progress.Report(value switch
        {
            CadImportPhase.Analyze => Strings.CadImportPhaseAnalyze,
            CadImportPhase.Plane => Strings.CadImportPhasePlane,
            CadImportPhase.Connections => Strings.CadImportPhaseConnections,
            CadImportPhase.Conversion => Strings.CadImportPhaseConversion,
            CadImportPhase.Topology => Strings.CadImportPhaseTopology,
            CadImportPhase.Core => Strings.CadImportPhaseCore,
            _ => Strings.CadImportPhasePrepare,
        });
    }

    private bool TryScale(out CadDrawingScale drawingScale)
    {
        drawingScale = default;
        if (_unitIndex is < 0 or > 3 || _scale.Split(':') is not [var drawing, var actual] ||
            !TryPositive(drawing, out double from) || !TryPositive(actual, out double to))
            return false;
        drawingScale = new((CadDrawingUnit)_unitIndex, from, to);
        return drawingScale.TryMetersPerDrawingUnit(out _);
    }

    private static bool TryPositive(string? text, out double value) =>
        double.TryParse(text?.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out value) &&
        double.IsFinite(value) && value > 0;

    private static bool TryTolerance(string? text, out double meters)
    {
        meters = TryPositive(text, out double mm) ? mm / 1000 : 0;
        return meters > 0;
    }

    private static string Number(double value) => value.ToString("G6", CultureInfo.CurrentCulture);
    private static string Mm(double meters) => Number(meters * 1000);
    private static string Length(double meters) => QuantityFormatter.FormatResult(meters, QuantityKind.SectionDimension, Options);
    private static string Format(string format, params object?[] values) => string.Format(CultureInfo.CurrentUICulture, format, values);

    // Below a millionth of a millimetre a deviation is rounding, and its digits say nothing.
    private static string Deviation(double meters) => meters is > 0 and < 1e-9 ? "< " + (0.000001m).ToString(CultureInfo.CurrentCulture) + " mm"
        : (meters * 1000).ToString("G3", CultureInfo.CurrentCulture) + " mm";

    // Repairs -------------------------------------------------------------------------------------------------------

    private void ShowRepairs(CadPreparationPlan found, CadPreparationApproval? approval)
    {
        plan = found;
        for (int i = 0; i < found.Connections.Items.Length; i++)
        {
            var proposal = found.Connections.Items[i];
            string kind = proposal.Kind switch
            {
                CadConnectionKind.QuarterArc => Strings.CadImportRepairQuarter,
                CadConnectionKind.Approximation => Strings.CadImportRepairApproximation,
                _ => Strings.CadImportRepairMerge,
            };
            Repairs.Add(new(i, proposal, approval?.Connections.Contains(i) ?? !found.DecisionRequired.Contains(i),
                Format(Strings.CadImportRepairItem, i + 1, kind, Deviation(proposal.DisplacementBoundMeters)), RepairChanged));
        }
    }

    private void RepairChanged(CadRepairProposalItem item)
    {
        if (repairGrouping || plan is null) return;
        Decide([item.Index], item.IsIncluded);
        // The result belongs to the previous choice. The new one is prepared and verified completely.
        Follow();
    }

    // Which end is the first one can depend on the rest of the selection.
    private static bool? Decided(Dictionary<(ImportEndpointId, ImportEndpointId), bool> decisions, ImportEndpointId first, ImportEndpointId second) =>
        decisions.TryGetValue((first, second), out bool close) || decisions.TryGetValue((second, first), out close) ? close : null;

    // The preparation applies the small repairs by itself. Only decisions that differ from that are passed on.
    private static CadPreparationApproval? Approval(CadPreparationPlan found, Dictionary<(ImportEndpointId, ImportEndpointId), bool> decided)
    {
        var items = found.Connections.Items;
        if (items.All(item => Decided(decided, item.First, item.Second) is null)) return null;
        var standard = Enumerable.Range(0, items.Length).Where(i => !found.DecisionRequired.Contains(i)).ToImmutableHashSet();
        var chosen = Enumerable.Range(0, items.Length)
            .Where(i => Decided(decided, items[i].First, items[i].Second) ?? standard.Contains(i)).ToHashSet();
        // Quarter-arc repairs are proved for the whole ring and are therefore applied together.
        var quarters = Enumerable.Range(0, items.Length).Where(i => items[i].Kind == CadConnectionKind.QuarterArc).ToArray();
        if (!quarters.All(chosen.Contains)) chosen.ExceptWith(quarters);
        return standard.SetEquals(chosen) ? null : new(found, [.. chosen]);
    }

    private IEnumerable<int> Undecided() => plan is not { } known ? []
        : known.DecisionRequired.Where(i => Decided(gapDecisions, known.Connections.Items[i].First, known.Connections.Items[i].Second) is null);

    // The repairs the current place still lacks.
    private IEnumerable<int> GapsHere() => CurrentProblem is { } place
        ? Repairs.Where(r => !r.IsIncluded && (place.Ends.Contains(r.Proposal.First) || place.Ends.Contains(r.Proposal.Second))).Select(r => r.Index) : [];

    private void CloseGap() => DecideGaps(GapsHere());

    private void DecideGaps(IEnumerable<int> gaps)
    {
        var indices = gaps.ToArray();
        if (indices.Length == 0) return;
        Decide(indices, true);
        Follow();
    }

    private void Decide(int[] indices, bool include)
    {
        bool quarter = indices.Any(i => plan!.Connections.Items[i].Kind == CadConnectionKind.QuarterArc);
        repairGrouping = true;
        foreach (var item in Repairs.Where(r => indices.Contains(r.Index) || quarter && r.Proposal.Kind == CadConnectionKind.QuarterArc))
        {
            gapDecisions.Remove((item.Proposal.Second, item.Proposal.First));
            gapDecisions[(item.Proposal.First, item.Proposal.Second)] = include;
            item.SetIncludedSilently(include);
        }
        repairGrouping = false;
        ForgetGaps();
        NotifyProblems();
    }

    // Places in the drawing -------------------------------------------------------------------------------------------

    private bool Locatable(CadImportProblem problem) => problem.Points.Length > 0 || BoundsOf(problem) is not null;

    /// <summary>The drawing extent of the marked elements, in drawing units.</summary>
    internal CadPreviewCanvas.PreviewBounds? BoundsOf(CadImportProblem problem) =>
        geometry?.BoundsOf(problem.Elements.Select(CadContourSelection.EntityOf).Distinct());

    internal CadPreviewCanvas.PreviewBounds? SelectionBounds => geometry?.BoundsOf(selected);

    /// <summary>Takes over the places a preparation found. The note stays at its place, also when that place is solved now.</summary>
    private void SetProblems(ImmutableArray<CadImportProblem> found, Func<CadImportProblem, bool> solved)
    {
        bool atProblem = Focus is not null && ReferenceEquals(Focus, CurrentProblem);
        problems = CadImportProblems.Continue(problems, [.. found.Where(Locatable)], DrawingTolerance(), solved);
        if (atProblem) Focus = CurrentProblem;
        NotifyProblems();
    }

    private void NotifyProblems()
    {
        Notify(nameof(Problems)); Notify(nameof(HasProblems)); Notify(nameof(HasSeveralProblems)); Notify(nameof(ProblemPosition));
        Notify(nameof(IsReviewOpen)); Notify(nameof(CurrentProblem)); Notify(nameof(IsCurrentSolved)); Notify(nameof(IsCurrentOpen)); Notify(nameof(IsCurrentDecision)); Notify(nameof(IsCurrentError)); Notify(nameof(HasGapActions));
        Notify(nameof(ProblemTitle)); Notify(nameof(ProblemDetail)); Notify(nameof(CanCloseGap)); Notify(nameof(CanBridge));
        Notify(nameof(CanDeselect)); Notify(nameof(HasPlaces)); Notify(nameof(ShowProblemText));
        Notify(nameof(HasPendingRepairs)); Notify(nameof(HasSeveralPendingRepairs));
        ShowProblemCommand.Refresh(); PreviousProblemCommand.Refresh(); NextProblemCommand.Refresh();
        CloseGapCommand.Refresh(); DeselectCommand.Refresh(); BridgeCommand.Refresh(); ApproveRepairsCommand.Refresh();
    }

    // Without a step the note opens at the place it was last at, or at the next one that is still open.
    private void ShowProblem(int step, bool keepTool = false)
    {
        if (problems.IsEmpty) return;
        problemIndex = (problemIndex + step + problems.Length) % problems.Length;
        for (int i = 0; step == 0 && problems[problemIndex].IsSolved && i < problems.Length; i++)
            problemIndex = (problemIndex + 1) % problems.Length;
        if (!IsReviewOpen)
        {
            modeBeforeReview = IsDrawing ? modeBeforeDrawing : _mode;
            IsReviewOpen = true;
        }
        // Corrections concern single elements. Only the choice between separate sections is made with the outer contour.
        // A contour tool chosen during the corrections stays when the next place appears by itself, and a drawing tool in any case.
        if (problems[problemIndex].Kind == CadImportProblemKind.Regions) SetMode(CadImportTool.OuterBoundary);
        else if (!keepTool && !IsDrawing || IsOuterMode) SetMode(CadImportTool.Element);
        NotifyProblems();
        Locate(problems[problemIndex]);
    }

    /// <summary>Hides the note. The markings stay in the drawing, and the tool the user had chosen before is active again.</summary>
    internal void CloseReview()
    {
        if (!IsReviewOpen) return;
        if (ReferenceEquals(Focus, CurrentProblem)) Focus = null;
        IsReviewOpen = false;
        if (modeBeforeReview is { } mode) SetMode(mode);
        modeBeforeReview = null;
        NotifyProblems();
        CanvasChanged();
    }

    private void Locate(CadConnectionProposal proposal) => Locate(new CadImportProblem(CadImportProblemKind.OpenConnection, "",
        [InDrawing(proposal.FirstOriginal), InDrawing(proposal.SecondOriginal)], [proposal.First.Segment, proposal.Second.Segment]));

    private void Locate(CadImportProblem place)
    {
        Focus = place;
        CanvasChanged();
        LocateRequested?.Invoke(place);
    }

    // Result --------------------------------------------------------------------------------------------------------

    private void ShowResult(CadMeasuredSection measured, TimeSpan elapsed, double contour, double connection, CadPreparationApproval? approval)
    {
        bool atOpenPlace = IsCurrentOpen;
        ResetResult();
        var result = measured.Geometry;
        candidate = result.Candidate;
        ShowScaleEvidence(candidate);
        if (candidate?.Preparation is { } found)
            ShowRepairs(found, approval);
        var openEnds = OpenEnds();
        MarkOpenEnds(openEnds.Select(end => (InDrawing(end.Point), end.Reason)));
        var technical = Format(Strings.CadImportDetailRun, read?.Status, session?.Placement.Status, candidate?.Chains.Length ?? 0,
            _openNodes.Length, elapsed.TotalMilliseconds.ToString("F0", CultureInfo.CurrentCulture));
        var details = RepairDetails();

        if (measured.Section is { } section && result.Snapshot is { } snapshot && measured.Status == CadSectionImportStatus.Verified)
        {
            verified = measured;
            showFirstProblem = false;
            bool repaired = HasProblems;
            SetProblems([], _ => true);
            ShowSection(section, snapshot, result, contour, details, technical);
            ShowDiagnostics(Strings.CadImportDiagnosticsClear, candidate);
            CanvasChanged();
            // The last correction completes the section: the whole drawing is of interest now, no longer a single place.
            if (repaired)
            {
                CloseReview();
                OverviewRequested?.Invoke();
            }
            return;
        }

        details.Add("");
        details.Add(technical);
        DetailsText = string.Join("\n", details).TrimStart('\n');
        ShowRefusal(measured, openEnds, Math.Min(connection, contour));
        ShowDiagnostics(string.Join("\n", new[] { measured.CoreRefusal, candidate?.ExperimentalPlaneRefusal }.OfType<string>()
            .Concat(candidate?.Source?.Findings.Select(f => $"{f.Issue}: {f.Subject} {f.RawDiagnostic?.ReaderMessage}") ?? [])
            .Concat(candidate?.Findings.Select(f => $"{f.Issue}: {f.Subject}") ?? [])
            .Concat(result.CurveDiagnostics.Select(f => f.ToString()))
            .Concat(result.Findings.Select(f => f.ToString()))), candidate);
        NotifyResult();
        CanvasChanged();
        if (showFirstProblem && HasProblems) ShowProblem(0);
        // The place just worked on is solved: go on to the next open one. A solved place the user went back to stays, and so
        // does the view while the next element is being drawn already.
        else if (atOpenPlace && IsCurrentSolved && HasProblems && picked.Count == 0) ShowProblem(0, keepTool: true);
        showFirstProblem = false;
    }

    /// <summary>
    /// The ends a run left open, with the reason the user has to know. Beside a branch or without a common plane the preparation
    /// does not get to the connections. The gaps it will close there without a question are left out, as before a run.
    /// </summary>
    private ImmutableArray<CadOpenEnd> OpenEnds()
    {
        if (candidate is null) return [];
        if (candidate.ConnectionProposals is null)
            return [.. candidate.OpenEnds.Where(end => !SelectionGaps.Joined.ContainsKey(end.Endpoint))
                .Select(end => end with { Reason = SelectionGaps.Open.GetValueOrDefault(end.Endpoint, end.Reason) })];
        // An approval of some gaps leaves the others out. Those still wait for a decision: the user has not refused them.
        var refused = Repairs.Where(r => Decided(gapDecisions, r.Proposal.First, r.Proposal.Second) == false)
            .SelectMany(r => new[] { r.Proposal.First, r.Proposal.Second }).ToHashSet();
        return [.. candidate.OpenEnds.Select(end => end.Reason == CadOpenEndReason.Excluded && !refused.Contains(end.Endpoint)
            ? end with { Reason = CadOpenEndReason.DecisionRequired } : end)];
    }

    private List<string> RepairDetails()
    {
        var details = new List<string>();
        // What was drawn and what was changed are two different things for whoever checks the section.
        if (HasAdditions) details.Add(Format(Strings.CadImportDetailAdded, AddedParts));
        var applied = candidate?.AppliedConnections ?? [];
        if (!applied.IsEmpty)
        {
            details.Add(Strings.CadImportDetailAdjusted + " · " + string.Join(" · ", new[]
            {
                (Strings.CadImportDetailMerges, CadConnectionKind.EndpointMerge), (Strings.CadImportDetailArcEnds, CadConnectionKind.Approximation),
                (Strings.CadImportDetailQuarters, CadConnectionKind.QuarterArc),
            }.Select(kind => (Text: kind.Item1, Count: applied.Count(c => c.Kind == kind.Item2))).Where(kind => kind.Count > 0)
                .Select(kind => Format(kind.Text, kind.Count))));
            details.Add(Format(Strings.CadImportDetailDeviation, Deviation(applied.Max(c => c.DisplacementBoundMeters))));
        }
        if (candidate?.OpenEnds is { IsEmpty: false } open)
            details.Add(Format(Strings.CadImportDetailOpen, open.Length, open.Count(end => end.Reason == CadOpenEndReason.SeveralPartners)));
        return details;
    }

    /// <summary>
    /// States why there is no section. What the user can resolve in the drawing, the selection or by a decision is a
    /// question. What the preparation cannot turn into a section is a refusal. The preparation examines the elements, then
    /// the connections, the separation of the contours and at last the regions: places of a later step stay as they are.
    /// </summary>
    private void ShowRefusal(CadMeasuredSection measured, ImmutableArray<CadOpenEnd> openEnds, double tolerance)
    {
        var result = measured.Geometry;
        var source = candidate?.Source?.Findings ?? [];
        var issues = result.Findings.Select(f => f.Issue).ToHashSet();
        var unusable = source.Where(f => f.Subject is not null && f.Issue is CadSourceIssue.SourceUnavailable or CadSourceIssue.UnsupportedRelevance
            or CadSourceIssue.UnresolvedClip or CadSourceIssue.UnsupportedSourceEffect or CadSourceIssue.SplineRefused or CadSourceIssue.FitOnlyUnqualified)
            .Select(f => f.Subject!.Value).Distinct().ToArray();
        if (measured.Status == CadSectionImportStatus.Cancelled)
            SetOutcome(Strings.CadImportCancelled, null, CadImportTone.Neutral);
        else if (measured.Status == CadSectionImportStatus.ResourceFailure)
            SetOutcome(Strings.CadImportNotPossibleTitle, Strings.CadImportBlockResource, CadImportTone.Error);
        else if (issues.Contains(CadSectionImportIssue.DrawingSpaceSelectionRequired))
            SetOutcome(Strings.CadImportDecisionTitle, Strings.CadImportBlockSpace, CadImportTone.Warning);
        else if (unusable.Length > 0)
            Problems(Count(unusable.Length, Strings.CadImportUnusableOne, Strings.CadImportUnusableMany), CadImportTone.Error,
                [.. unusable.Select(id => new CadImportProblem(CadImportProblemKind.Element, Strings.CadImportUnusableDetail, [], [id]) { Title = Strings.CadImportPlaceUnusable })],
                Step.Elements);
        else if (Connections() is { IsEmpty: false } connections)
        {
            // All kinds of places are found together, so that nothing new appears only because something else was solved.
            var undecided = UndecidedEnds();
            var kinds = connections.Select(place => place.Kind).Distinct().ToArray();
            string title = kinds switch
            {
                [CadImportProblemKind.Branch] => Count(connections.Length, Strings.CadImportBranchOne, Strings.CadImportBranchMany),
                [CadImportProblemKind.Loose] => Count(connections.Length, Strings.CadImportLooseOne, Strings.CadImportLooseMany),
                [_, _, ..] => Format(Strings.CadImportPlacesOpen, connections.Length),
                _ => undecided.Count > 0 && connections.All(place => place.Ends.All(undecided.Contains))
                    ? Undecided().All(i => plan!.Connections.Items[i].DisplacementBoundMeters > CadPreparationTolerances.UnattendedRepairMeters)
                        ? Count(Undecided().Count(), Strings.CadImportLargeGapOne, Strings.CadImportLargeGapMany, Deviation(CadPreparationTolerances.UnattendedRepairMeters))
                        : Count(Undecided().Count(), Strings.CadImportUnclearGapOne, Strings.CadImportUnclearGapMany)
                    : Count(connections.Length, Strings.CadImportOpenOne, Strings.CadImportOpenMany),
            };
            Problems(title, CadImportTone.Warning, connections, Step.Connections);
        }
        else if (issues.Contains(CadSectionImportIssue.MaterialSelectionRequired))
        {
            var regions = CadImportProblems.Regions(result);
            Problems(Format(Strings.CadImportRegionsTitle, regions.Length), CadImportTone.Warning, regions, Step.Regions, Strings.CadImportBlockOuter);
        }
        else if (candidate?.Findings.FirstOrDefault(f => f.Issue == CadCandidateIssue.PlaneRefused) is { } plane)
            Problems(Strings.CadImportPlaneTitle, CadImportTone.Error, Element(CadImportProblemKind.Plane, plane.Subject, Strings.CadImportPlaneTitle, Strings.CadImportBlockPlane),
                Step.Connections, Strings.CadImportBlockPlane);
        else if (result.Findings.FirstOrDefault(f => f is { Issue: CadSectionImportIssue.InvalidBoundary or CadSectionImportIssue.BoundaryRelationshipUnproved,
            Subject: not null, Other: not null }) is { Subject: { } first, Other: { } second } crossing)
        {
            // Both findings mean that a separation could not be proved, so a contact cannot be told from a crossing here.
            bool one = crossing.Issue == CadSectionImportIssue.InvalidBoundary;
            string title = one ? Strings.CadImportCrossingOneTitle : Strings.CadImportCrossingTitle;
            Problems(title, CadImportTone.Error,
                [CadImportProblems.Contours(geometry, first, second, title, one ? Strings.CadImportCrossingOneDetail : Strings.CadImportCrossingDetail)], Step.Contours);
        }
        else
            Problems(Strings.CadImportNotPossibleTitle, CadImportTone.Error,
                Element(CadImportProblemKind.Unproved, result.Findings.FirstOrDefault(f => f.Subject is not null)?.Subject, Strings.CadImportNotPossibleTitle, Strings.CadImportBlockGeneric),
                Step.Contours, Strings.CadImportBlockGeneric);

        ImmutableArray<CadImportProblem> Connections()
        {
            if (candidate?.Chains.Any(chain => chain.Kind is CadSourceComponentKind.Branched or CadSourceComponentKind.OpenChain) != true) return [];
            var continued = CadImportProblems.ContinuedBySource(candidate, CurrentSpace?.Topology.Nodes ?? [], selected, DrawingTolerance());
            var joined = candidate.ConnectionProposals is null ? SelectionGaps.Joined : CadJudgedConnections.None.Joined;
            var loose = CadLooseElements.Find(candidate, openEnds, joined, continued, geometry, DrawingTolerance(), out var branches, out var remaining);
            return [.. CadImportProblems.Branches(candidate, branches), .. loose,
                .. CadImportProblems.OpenConnections(candidate, remaining, tolerance, continued, SelectionGaps.Beside, Deviation)];
        }

        HashSet<ImportEndpointId> UndecidedEnds() =>
            [.. Undecided().Select(i => plan!.Connections.Items[i]).SelectMany(gap => new[] { gap.First, gap.Second })];

        static ImmutableArray<CadImportProblem> Element(CadImportProblemKind kind, ImportEntityId? id, string title, string description) =>
            id is { } subject ? [new(kind, description, [], [subject]) { Title = title }] : [];

        // The note in the drawing explains each place. Only a problem without a place is explained beside its title.
        void Problems(string title, CadImportTone tone, ImmutableArray<CadImportProblem> found, Step reached, string? detail = null)
        {
            SetProblems(found, place => Deselected(place) || Examined(place, reached));
            SetOutcome(title, found.Any(Locatable) ? null : detail, tone);
        }

        bool Deselected(CadImportProblem place)
        {
            var elements = place.Elements.Select(CadContourSelection.EntityOf);
            return place.IsConnection || place.Kind == CadImportProblemKind.Regions ? !elements.Any(selected.Contains) : !elements.All(selected.Contains);
        }

        bool Examined(CadImportProblem place, Step reached) => place.Kind switch
        {
            CadImportProblemKind.Element => true,
            CadImportProblemKind.OpenConnection or CadImportProblemKind.Branch or CadImportProblemKind.Loose => reached >= Step.Connections,
            CadImportProblemKind.Plane => reached >= Step.Connections && candidate?.Findings.Any(f => f.Issue == CadCandidateIssue.PlaneRefused) != true,
            // The search ends at the first contact it finds, so another one can still be there.
            CadImportProblemKind.Contours or CadImportProblemKind.Unproved => reached >= Step.Regions,
            _ => reached >= Step.Regions,
        };
    }

    private enum Step { Elements, Connections, Contours, Regions }

    private static string Count(int count, string one, string many, string? extra = null) => Format(count == 1 ? one : many, count, extra);

    private void ShowSection(ContourSectionDefinition section, CadSectionSnapshot snapshot, CadSectionImportResult result,
        double contour, List<string> details, string technical)
    {
        var summary = snapshot.Summary;
        var segments = snapshot.Outer.Segments.Concat(snapshot.Holes.SelectMany(h => h.Segments)).ToArray();
        int arcs = segments.Count(segment => segment.Arc is not null);
        int lines = segments.Length - arcs - summary.ApproximationSegmentCount;
        var p = section.GeometryProperties;
        // A contour whose arcs cannot be kept is imported with chords: count the arcs of the drawing, not the chords.
        var chords = segments.Where(segment => segment.Arc is null).Select(segment => segment.Source).OfType<ImportEntityId>().ToHashSet();
        int approximated = session!.Placement.Curves.Count(curve => curve is PlacedConic { CircleRadius: not null } && chords.Contains(curve.Id));
        details.Add(Format(Strings.CadImportDetailArcs, arcs, approximated));
        details.Add(Format(Strings.CadImportDetailTotal, Deviation(summary.TotalBoundMeters), Deviation(contour)));
        details.Add("");
        details.Add(technical);
        details.Add(Format(Strings.CadImportDetailRegions, result.Regions.Length, snapshot.Holes.Length));
        details.Add(Format(Strings.CadImportDetailSegments, lines, arcs, summary.ApproximationSegmentCount));
        details.Add(Format(Strings.CadImportDetailPolygonal, summary.PolygonalContourCount) +
            (candidate?.ExperimentalPlane is { } plane ? Format(Strings.CadImportDetailPlanes, plane.PlaneCount) : ""));
        details.Add(Format(Strings.CadImportDetailNormalized, summary.NormalizationCount));
        details.Add(Format(Strings.CadImportDetailBounds, Mm(summary.RepairBoundMeters), Mm(candidate?.ExperimentalPlane?.ProjectionBoundMeters ?? 0),
            Mm(summary.ConversionBoundMeters), Mm(summary.Stage5BoundMeters), Mm(summary.TopologyRefinementBoundMeters)));
        details.Add(Format(Strings.CadImportDetailCentroid, p.Area.SquareMillimeters.ToString("G8", CultureInfo.CurrentCulture),
            Mm(p.Centroid.Y.Meters), Mm(p.Centroid.Z.Meters)));
        // The same values as in the table: those bending uses, without a neglected coupling.
        var reference = SectionPropertyModel.Of(section).Reference!;
        string Mm4(double? value) => ((value ?? 0) * 1e12).ToString("G8", CultureInfo.CurrentCulture);
        details.Add(Format(Strings.CadImportDetailInertia, Mm4(reference.Find(SectionAxisDesignation.Y)!.Inertia),
            Mm4(reference.Find(SectionAxisDesignation.Z)!.Inertia), Mm4(reference.ProductInertia)));
        DetailsText = string.Join("\n", details);
        ResultTopology = snapshot.Holes.Length == 0 ? Strings.CadImportResultSolid
            : Count(snapshot.Holes.Length, Strings.CadImportResultHole, Strings.CadImportResultHoles);
        // The candidate's physical extent is a conservative enclosure (whole circles for moved arcs), so the actual
        // dimensions come from the verified section itself.
        SectionPreview = SectionPreviewGeometryResolver.FromSection(section);
        ExtentText = Dimensions(SectionPreview.Width, SectionPreview.Height);
        ExtentLabel = Strings.CadImportExtentProved;
        SectionProperties = SectionPropertyPresenter.Present(SectionPropertyModel.Of(section), Options);
        _inputsChanged = false;
        var applied = candidate!.AppliedConnections;
        string? repaired = applied.IsEmpty ? null : applied.All(c => c.Unattended)
            ? Count(applied.Length, Strings.CadImportCorrectedOne, Strings.CadImportCorrectedMany)
            : Count(applied.Length, Strings.CadImportCorrectedByDecisionOne, Strings.CadImportCorrectedByDecisionMany);
        SetOutcome(Strings.CadImportVerifiedTitle, repaired is null ? ResultTopology : ResultTopology + "\n" + repaired, CadImportTone.Success);
        NotifyResult();
    }

    private void ShowDiagnostics(string? additional = null, CadContourCandidateResult? result = null)
    {
        var original = read?.Diagnostics.Select(d => $"{d.Severity} {d.Code}: {d.Description} {d.ReaderMessage}") ?? [];
        var placement = session?.Placement.Diagnostics.Select(d => $"{d.Issue} {d.Subject}: {d.Description}") ?? [];
        DiagnosticsText = $"{Strings.CadImportDiagnosticsCurrent}\n{additional ?? Strings.CadImportDiagnosticsNone}\n\n" +
            $"{Strings.CadImportDiagnosticsOriginal}\n" +
            Format(Strings.CadImportDiagnosticsStatus, read?.Status, session?.Placement.Status, result?.Plane?.Status) + "\n" +
            string.Join("\n", original.Concat(placement).Concat(geometry?.Diagnostics ?? []));
    }
}
