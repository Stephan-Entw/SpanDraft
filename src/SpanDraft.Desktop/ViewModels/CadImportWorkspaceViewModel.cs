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
/// and repair decision when an input changes. Nothing is persisted.
/// </summary>
public sealed class CadImportWorkspaceViewModel : ObservableObject
{
    private static readonly ResultPresentationOptions Options = ResultPresentationOptions.Default;
    private readonly HashSet<ImportEntityId> selected = [];
    private readonly List<RawBlock> spaceItems = [];
    private Dictionary<RawBlockId, CadSourceTopologyResult> topologies = [];
    private (CadSourceTopologyResult Topology, double Tolerance, IReadOnlyList<CadSourceComponent> Components)? contours;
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
    private ImmutableArray<CadImportProblem> problems = [];
    private int problemIndex;

    private CadSelectionMode _mode = CadSelectionMode.Contour;
    private bool _sectionView;
    private int _spaceIndex = -1;
    private int _unitIndex;
    private string _scale = "1:1";
    private string _contourTolerance = Number(0.01), _connectionTolerance = Number(0.0001), _planeTolerance = Number(0.0001);
    private string? _fileName, _unitHint, _scaleHint, _extentText, _extentLabel, _outcomeTitle, _outcomeDetail;
    private string _status = Strings.CadImportStatusNoFile, _details = "", _diagnostics = "";
    private string _topology = "", _bound = "—";
    private CadImportTone _tone;
    private bool _busy;
    private SectionPropertiesView? _properties;
    private SectionPreviewGeometry? _preview;
    private PlacedPoint[] _openNodes = [];
    private CadRepairProposalItem? _selectedRepair;
    private int _canvasRevision;

    public CadImportWorkspaceViewModel()
    {
        OpenCommand = new AsyncActionCommand(async () => { await OpenAsync(); return true; }, () => !IsBusy && FilePicker is not null);
        PrepareCommand = new AsyncActionCommand(async () => { await PrepareAsync(); return true; }, () => !IsBusy && HasDrawing);
        ApproveRepairsCommand = new AsyncActionCommand(async () => { await ApproveRepairsAsync(); return true; },
            () => !IsBusy && HasPendingRepairs);
        ShowProblemCommand = new ActionCommand(() => ShowProblem(0), () => HasProblems);
        PreviousProblemCommand = new ActionCommand(() => ShowProblem(-1), () => HasSeveralProblems);
        NextProblemCommand = new ActionCommand(() => ShowProblem(1), () => HasSeveralProblems);
        CancelRunCommand = new ActionCommand(CancelRun, () => IsBusy && active is { IsCancellationRequested: false });
        ApplyCommand = new ActionCommand(Apply, () => CanApply);
        CancelCommand = new ActionCommand(() => CloseRequested?.Invoke());
        ClearSelectionCommand = new ActionCommand(ClearSelection, () => !IsSectionView && (selected.Count > 0 || outer is not null));
        ElementModeCommand = new ActionCommand(() => SetMode(CadSelectionMode.Element), () => !IsSectionView);
        ContourModeCommand = new ActionCommand(() => SetMode(CadSelectionMode.Contour), () => !IsSectionView);
        OuterModeCommand = new ActionCommand(() => SetMode(CadSelectionMode.OuterBoundary), () => !IsSectionView);
        ShowOriginalCommand = new ActionCommand(() => SetView(false));
        ShowSectionCommand = new ActionCommand(() => SetView(true), () => CanShowSection);
        Invalidate();
    }

    public event Action? CloseRequested;

    /// <summary>Asks the user for a CAD file. Supplied by the hosting view.</summary>
    public Func<Task<IStorageFile?>>? FilePicker { get; set; }

    public AsyncActionCommand OpenCommand { get; }
    public AsyncActionCommand PrepareCommand { get; }
    public AsyncActionCommand ApproveRepairsCommand { get; }
    public ActionCommand ShowProblemCommand { get; }
    public ActionCommand PreviousProblemCommand { get; }
    public ActionCommand NextProblemCommand { get; }
    public ActionCommand CancelRunCommand { get; }
    public ActionCommand ApplyCommand { get; }
    public ActionCommand CancelCommand { get; }
    public ActionCommand ClearSelectionCommand { get; }
    public ActionCommand ElementModeCommand { get; }
    public ActionCommand ContourModeCommand { get; }
    public ActionCommand OuterModeCommand { get; }
    public ActionCommand ShowOriginalCommand { get; }
    public ActionCommand ShowSectionCommand { get; }

    // Drawing and selection -------------------------------------------------------------------------------------

    public string? FileName { get => _fileName; private set { if (Set(ref _fileName, value)) RefreshContext(); } }
    public bool HasDrawing => session is not null;
    internal CadPreviewCanvas.Geometry? Geometry => geometry;
    public IReadOnlySet<ImportEntityId> SelectedEntities => selected;
    public ImportEntityId? OuterBoundary => outer;
    public RawBlockId? ActiveSpace => _spaceIndex >= 0 && _spaceIndex < spaceItems.Count ? spaceItems[_spaceIndex].Id : null;
    public IReadOnlyList<string> SpaceNames => spaceItems.Select(SpaceName).ToArray();
    public bool ShowSpaceSelector => spaceItems.Count > 1;
    public IReadOnlyList<PlacedPoint> OpenNodes => _openNodes;
    /// <summary>The problem or repair the user is looking at in the drawing.</summary>
    public CadImportProblem? Focus { get; private set; }
    /// <summary>Asks the drawing canvas to bring the focus into view.</summary>
    internal event Action<CadImportProblem>? LocateRequested;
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
            // A selection never spans drawing spaces and never stays selected out of sight.
            selected.Clear();
            outer = null;
            SelectionChanged();
        }
    }

    public CadSelectionMode SelectionMode
    {
        get => _mode;
        set
        {
            if (!Set(ref _mode, value)) return;
            Notify(nameof(IsElementMode)); Notify(nameof(IsContourMode)); Notify(nameof(IsOuterMode));
        }
    }

    // A toggle button that is clicked while already checked unchecks itself; restate the authoritative state.
    private void SetMode(CadSelectionMode mode)
    {
        SelectionMode = mode;
        Notify(nameof(IsElementMode)); Notify(nameof(IsContourMode)); Notify(nameof(IsOuterMode));
    }

    private void SetView(bool section)
    {
        IsSectionView = section;
        Notify(nameof(IsSectionView)); Notify(nameof(IsOriginalView));
    }

    public bool IsElementMode => _mode == CadSelectionMode.Element;
    public bool IsContourMode => _mode == CadSelectionMode.Contour;
    public bool IsOuterMode => _mode == CadSelectionMode.OuterBoundary;

    public bool IsSectionView
    {
        get => _sectionView;
        set
        {
            if (value && !CanShowSection) value = false;
            if (!Set(ref _sectionView, value)) return;
            Notify(nameof(IsOriginalView)); Notify(nameof(CanNavigateDrawing));
            foreach (var command in new[] { ClearSelectionCommand, ElementModeCommand, ContourModeCommand, OuterModeCommand })
                command.Refresh();
        }
    }

    public bool IsOriginalView => !_sectionView;
    public bool CanNavigateDrawing => !_sectionView && HasDrawing;
    public bool HasNoDrawing => !HasDrawing;
    public bool CanShowSection => verified?.Section is not null;

    public TechnicalText SelectedElementsLabel => Strings.CadImportSelectedElements;
    public TechnicalText ClosedContoursLabel => Strings.CadImportClosedContours;
    public string SelectionCountText => selected.Count.ToString(CultureInfo.CurrentCulture);
    public string ContourCountText => ContourCount.ToString(CultureInfo.CurrentCulture);
    // Once the section is verified, its contours are closed even where the drawing itself has rounding gaps.
    private int ContourCount => verified is null ? CompleteContours() : candidate?.Chains.Length ?? 0;
    public string SelectionCaption => string.Format(CultureInfo.CurrentUICulture, Strings.CadImportSelectionCaption, selected.Count, ContourCount);

    /// <summary>A click with the active tool on the given placed entity, hit through the given curve.</summary>
    public void Click(ImportEntityId entity, ImportEntityId curve)
    {
        if (IsSectionView) return;
        if (_mode == CadSelectionMode.OuterBoundary)
        {
            // The outer boundary is one of the selected material contours: an unselected contour joins the selection.
            if (!selected.Contains(entity))
                selected.UnionWith(CadContourSelection.Resolve(Components(), curve, entity));
            outer = curve;
            SelectionChanged();
            return;
        }
        var ids = _mode == CadSelectionMode.Contour ? CadContourSelection.Resolve(Components(), curve, entity) : [entity];
        bool remove = ids.All(selected.Contains);
        foreach (var id in ids) { if (remove) selected.Remove(id); else selected.Add(id); }
        if (outer is { } boundary && !selected.Contains(CadContourSelection.EntityOf(boundary))) outer = null;
        SelectionChanged();
    }

    /// <summary>Adds every entity touched by an area drag.</summary>
    public void SelectArea(IEnumerable<ImportEntityId> entities)
    {
        if (IsSectionView) return;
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

    /// <summary>Replaces the selection, as a test or automation entry point.</summary>
    internal void SetSelection(IEnumerable<ImportEntityId> entities)
    {
        selected.Clear();
        selected.UnionWith(entities);
        outer = null;
        SelectionChanged();
    }

    // The contours as the preparation will see them with the current tolerances, kept until one of the inputs changes.
    private IReadOnlyList<CadSourceComponent> Components()
    {
        if (ActiveSpace is not { } space || !topologies.TryGetValue(space, out var topology) || session is not { } placed)
            return [];
        double tolerance = DrawingTolerance(CadPreparationTolerances.UnattendedRepairMeters);
        if (contours is not { } known || !ReferenceEquals(known.Topology, topology) || known.Tolerance != tolerance)
        {
            var repairable = placed.Placement.Curves.Where(curve => curve is PlacedLine or PlacedConic { CircleRadius: not null })
                .Select(curve => curve.Id).ToHashSet();
            contours = known = (topology, tolerance, CadContourSelection.Bridge(topology, tolerance, repairable.Contains));
        }
        return known.Components;
    }

    private int CompleteContours() => CadContourSelection.CompleteContours(Components(), selected);

    private void SelectionChanged()
    {
        scaleFactors = [];
        Notify(nameof(SelectedEntities)); Notify(nameof(OuterBoundary));
        Notify(nameof(SelectionCountText)); Notify(nameof(ContourCountText)); Notify(nameof(SelectionCaption));
        ClearSelectionCommand.Refresh();
        Invalidate();
    }

    // Inputs ----------------------------------------------------------------------------------------------------

    public IReadOnlyList<string> Units { get; } = ["mm", "cm", "m", "in"];
    public int UnitIndex { get => _unitIndex; set { if (Set(ref _unitIndex, value)) Invalidate(); } }
    public string ScaleText { get => _scale; set { if (Set(ref _scale, value ?? "")) Invalidate(); } }
    public string ContourToleranceText { get => _contourTolerance; set { if (Set(ref _contourTolerance, value ?? "")) Invalidate(); } }
    public string ConnectionToleranceText { get => _connectionTolerance; set { if (Set(ref _connectionTolerance, value ?? "")) Invalidate(); } }
    public string PlaneToleranceText { get => _planeTolerance; set { if (Set(ref _planeTolerance, value ?? "")) Invalidate(); } }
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
    public bool HasPendingRepairs => candidate?.DecisionPending == true && verified is null;
    public CadRepairProposalItem? SelectedRepair
    {
        get => _selectedRepair;
        set { if (Set(ref _selectedRepair, value) && value is not null) Locate(value.Proposal); }
    }
    public IReadOnlyList<CadImportProblem> Problems => problems;
    public bool HasProblems => problems.Any(Locatable);
    public bool HasSeveralProblems => HasProblems && problems.Length > 1;
    public string ProblemPosition => Format(Strings.CadImportProblemPosition, problemIndex + 1, problems.Length);
    public bool HasResult => verified?.Section is not null;
    public string ResultTopology { get => _topology; private set => Set(ref _topology, value); }
    public TechnicalText TotalBoundLabel => Strings.CadImportTotalBound;
    public string TotalBoundText { get => _bound; private set => Set(ref _bound, value); }
    /// <summary>Area, inertia tensor, principal axes and section moduli of the verified section.</summary>
    public SectionPropertiesView? SectionProperties { get => _properties; private set => Set(ref _properties, value); }
    public SectionPreviewGeometry? SectionPreview { get => _preview; private set => Set(ref _preview, value); }
    internal ContourSectionDefinition? Section => verified?.Section;
    public string DetailsText { get => _details; private set => Set(ref _details, value); }
    public string DiagnosticsText { get => _diagnostics; private set => Set(ref _diagnostics, value); }

    /// <summary>
    /// Apply requires a current, fully verified section and no running calculation. Open decisions and blockers leave none.
    /// Every input change clears the result and with it this condition.
    /// </summary>
    public bool CanApply => !IsBusy && verified is { Status: CadSectionImportStatus.Verified, Section: not null };

    private void Apply()
    {
        // Experimental stage: the enabling contract is under acceptance, the adoption is not connected yet.
        StatusText = Strings.CadImportApplyNotConnected;
    }

    // Status ----------------------------------------------------------------------------------------------------

    public string StatusText { get => _status; private set => Set(ref _status, value); }
    public string? ContextText => FileName is null ? null : ShowSpaceSelector && ActiveSpace is not null
        ? FileName + " · " + SpaceName(spaceItems[_spaceIndex]) : FileName;
    public bool IsBusy
    {
        get => _busy;
        private set
        {
            if (!Set(ref _busy, value)) return;
            foreach (var command in new[] { OpenCommand, PrepareCommand, ApproveRepairsCommand })
                command.Refresh();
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
        active?.Cancel();
        CancelRunCommand.Refresh();
        StatusText = Strings.CadImportCancelRequested;
    }

    // Invalidation ------------------------------------------------------------------------------------------------

    private void Invalidate()
    {
        if (updating)
            return;
        revision++;
        active?.Cancel();
        ResetResult();
        ShowScaleEvidence();
        SetOutcome(null, null, CadImportTone.Neutral);
        if (!IsBusy)
            StatusText = session is null ? Strings.CadImportStatusNoFile
                : selected.Count == 0 ? Strings.CadImportStatusSelect : Strings.CadImportStatusReady;
        // Gaps the preparation deals with by itself are not marked as open ends of the selection.
        _openNodes = ActiveSpace is { } space && topologies.TryGetValue(space, out var topology)
            ? CadImportProblems.Beyond(CadContourSelection.OpenEnds(topology.Nodes, selected), DrawingTolerance()) : [];
        Notify(nameof(AccuracySummary));
        ShowDiagnostics();
        CanvasChanged();
    }

    private double DrawingTolerance(double limit = double.PositiveInfinity) => TryTolerance(_connectionTolerance, out double connection) && TryTolerance(_contourTolerance, out double contour) &&
        TryScale(out var drawingScale) && drawingScale.TryMetersPerDrawingUnit(out double factor) ? Math.Min(limit, Math.Min(connection, contour)) / factor : 0;

    private void ResetResult(bool keepRepairs = false)
    {
        verified = null;
        if (!keepRepairs)
        {
            plan = null;
            candidate = null;
            Repairs.Clear();
            SelectedRepair = null;
        }
        Focus = null;
        SetProblems([]);
        SectionPreview = null;
        SectionProperties = null;
        ResultTopology = "";
        TotalBoundText = "—";
        DetailsText = "";
        IsSectionView = false;
        ShowIndicativeExtent();
        NotifyResult();
    }

    private void NotifyResult()
    {
        Notify(nameof(HasRepairs)); Notify(nameof(HasPendingRepairs)); Notify(nameof(HasResult)); Notify(nameof(CanShowSection));
        Notify(nameof(CanApply)); Notify(nameof(PrepareText));
        Notify(nameof(ContourCountText)); Notify(nameof(SelectionCaption));
        ApplyCommand.Refresh(); ApproveRepairsCommand.Refresh(); ShowSectionCommand.Refresh();
    }

    private void CanvasChanged()
    {
        _canvasRevision++;
        Notify(nameof(OpenNodes)); Notify(nameof(Focus)); Notify(nameof(CanvasRevision));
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
        topologies = [];
        selected.Clear();
        outer = null;
        scaleFactors = [];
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
                return (drawing, null, null, new Dictionary<RawBlockId, CadSourceTopologyResult>());

            report.Report(Strings.CadImportPhasePlace);
            var placed = CadImportSession.Create(raw, token);
            var curves = CadCurveDerivation.Derive(placed.Placement, .01, token);
            var prepared = CadPreviewCanvas.PrepareGeometry(placed.Placement, curves, token);
            var graphs = new Dictionary<RawBlockId, CadSourceTopologyResult>();
            foreach (var block in DrawingSpaces(raw))
            {
                token.ThrowIfCancellationRequested();
                graphs.Add(block.Id, CadSourceTopology.Analyze(placed, new(block.Id), token));
            }
            return (drawing, (CadImportSession?)placed, (CadPreviewCanvas.Geometry?)prepared, graphs);
        }, result =>
        {
            updating = true;
            (read, session, geometry, topologies) = result;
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

    private void NotifyDrawing()
    {
        Notify(nameof(HasDrawing)); Notify(nameof(HasNoDrawing)); Notify(nameof(CanNavigateDrawing)); Notify(nameof(Geometry)); Notify(nameof(SpaceNames)); Notify(nameof(SelectedSpaceIndex));
        Notify(nameof(ShowSpaceSelector)); Notify(nameof(ActiveSpace));
        RefreshContext();
        PrepareCommand.Refresh();
    }

    private static IEnumerable<RawBlock> DrawingSpaces(RawCadDocument document) =>
        document.Blocks.Where(b => b.Kind is RawBlockKind.ModelSpace or RawBlockKind.PaperSpace);

    // Preparation ------------------------------------------------------------------------------------------------

    private Task ApproveRepairsAsync()
    {
        foreach (var item in Repairs.Where(r => plan!.DecisionRequired.Contains(r.Index)))
            item.SetIncludedSilently(true);
        return PrepareAsync();
    }

    // The preparation applies the small repairs by itself. Only a list the user has changed is passed on as a decision.
    private CadPreparationApproval? Decision() =>
        plan is { } known && Repairs.Any(r => r.IsIncluded == known.DecisionRequired.Contains(r.Index))
            ? new(known, Repairs.Where(r => r.IsIncluded).Select(r => r.Index).ToImmutableHashSet()) : null;

    internal Task PrepareAsync()
    {
        if (active is not null || session is null)
            return Task.CompletedTask;
        if (!TryScale(out var drawingScale))
            return InputRequired(Strings.CadImportInputScale);
        if (!TryTolerance(_contourTolerance, out double contour) ||
            !TryTolerance(_connectionTolerance, out double connection) ||
            !TryTolerance(_planeTolerance, out double plane))
            return InputRequired(Strings.CadImportInputTolerance);
        var selection = selected.ToImmutableHashSet();
        if (selection.Count == 0)
            return InputRequired(Strings.CadImportInputSelection);
        var placed = session = session.WithParameters(new CadImportParameters(contour));
        var decisions = new CadImportDecisions
        {
            SelectedElements = selection, OuterBoundarySource = outer, Revision = placed.Revision,
        };
        var tolerances = new CadPreparationTolerances(connection, plane);
        var approval = Decision();
        ResetResult();
        return RunInBackground(Strings.CadImportPhasePrepare, (token, report) =>
        {
            var watch = Stopwatch.StartNew();
            var measured = CadSectionMeasurement.ImportAutomatic(placed, decisions, drawingScale, tolerances, approval,
                new PhaseReporter(report), token);
            return (measured, watch.Elapsed);
        }, result => ShowResult(result.measured, result.Elapsed, contour, connection, approval));
    }

    private Task InputRequired(string message)
    {
        ResetResult();
        SetOutcome(Strings.CadImportInputTitle, message, CadImportTone.Warning);
        ShowDiagnostics();
        return Task.CompletedTask;
    }

    private async Task RunInBackground<T>(string text, Func<CancellationToken, IProgress<string>, T> work, Action<T> publish)
    {
        using var cancellation = new CancellationTokenSource();
        active = cancellation;
        var inputRevision = revision;
        IsBusy = true;
        StatusText = text;
        var report = new UiProgress(message =>
        {
            if (active == cancellation && revision == inputRevision && !cancellation.IsCancellationRequested)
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
            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                active = null;
                IsBusy = false;
                StatusText = final ?? OutcomeTitle ?? (session is null ? Strings.CadImportStatusNoFile
                    : selected.Count == 0 ? Strings.CadImportStatusSelect : Strings.CadImportStatusReady);
                CancelRunCommand.Refresh();
                Notify(nameof(CanApply));
            });
        }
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
        if (repairGrouping) return;
        // Quarter-arc repairs are proved for the whole ring and are therefore applied together.
        if (item.Proposal.Kind == CadConnectionKind.QuarterArc)
        {
            repairGrouping = true;
            foreach (var other in Repairs.Where(r => r.Proposal.Kind == CadConnectionKind.QuarterArc))
                other.SetIncludedSilently(item.IsIncluded);
            repairGrouping = false;
        }
        // The result belongs to the previous choice. The new one is prepared and verified completely.
        revision++;
        active?.Cancel();
        ResetResult(keepRepairs: true);
        SetOutcome(Strings.CadImportRepairsChanged, Strings.CadImportRepairsChangedDetail, CadImportTone.Neutral);
        if (!IsBusy) StatusText = Strings.CadImportRepairsChanged;
        CanvasChanged();
    }

    // Places in the drawing -------------------------------------------------------------------------------------------

    private bool Locatable(CadImportProblem problem) => problem.Points.Length > 0 || BoundsOf(problem) is not null;

    /// <summary>The drawing extent of the marked elements, in drawing units.</summary>
    internal CadPreviewCanvas.PreviewBounds? BoundsOf(CadImportProblem problem) =>
        geometry?.BoundsOf(problem.Elements.Select(CadContourSelection.EntityOf).Distinct());

    internal CadPreviewCanvas.PreviewBounds? SelectionBounds => geometry?.BoundsOf(selected);

    private void SetProblems(ImmutableArray<CadImportProblem> found)
    {
        problems = found;
        problemIndex = 0;
        NotifyProblems();
    }

    private void NotifyProblems()
    {
        Notify(nameof(Problems)); Notify(nameof(HasProblems)); Notify(nameof(HasSeveralProblems)); Notify(nameof(ProblemPosition));
        ShowProblemCommand.Refresh(); PreviousProblemCommand.Refresh(); NextProblemCommand.Refresh();
    }

    private void ShowProblem(int step)
    {
        if (problems.IsEmpty) return;
        problemIndex = (problemIndex + step + problems.Length) % problems.Length;
        if (!HasPendingRepairs) OutcomeDetail = problems[problemIndex].Description;
        NotifyProblems();
        Locate(problems[problemIndex]);
    }

    private void Locate(CadConnectionProposal proposal) => Locate(new CadImportProblem(CadImportProblemKind.OpenConnection, "",
        [InDrawing(proposal.FirstOriginal), InDrawing(proposal.SecondOriginal)], [proposal.First.Segment, proposal.Second.Segment]));

    private void Locate(CadImportProblem place)
    {
        Focus = place;
        SetView(false);
        CanvasChanged();
        LocateRequested?.Invoke(place);
    }

    // Result --------------------------------------------------------------------------------------------------------

    private void ShowResult(CadMeasuredSection measured, TimeSpan elapsed, double contour, double connection, CadPreparationApproval? approval)
    {
        var result = measured.Geometry;
        candidate = result.Candidate;
        ShowScaleEvidence(candidate);
        _openNodes = candidate?.Nodes.Where(n => n.Endpoints.Length == 1).Select(n => InDrawing(n.Point)).ToArray() ?? [];
        var technical = Format(Strings.CadImportDetailRun, read?.Status, session?.Placement.Status, candidate?.Chains.Length ?? 0,
            _openNodes.Length, elapsed.TotalMilliseconds.ToString("F0", CultureInfo.CurrentCulture));
        if (candidate?.Preparation is { } found)
            ShowRepairs(found, approval);
        var details = RepairDetails();

        if (measured.Section is { } section && result.Snapshot is { } snapshot && measured.Status == CadSectionImportStatus.Verified)
        {
            verified = measured;
            ShowSection(section, snapshot, result, contour, details, technical);
            ShowDiagnostics(Strings.CadImportDiagnosticsClear, candidate);
            IsSectionView = true;
            CanvasChanged();
            return;
        }

        details.Add("");
        details.Add(technical);
        DetailsText = string.Join("\n", details).TrimStart('\n');
        ShowRefusal(measured, Math.Min(connection, contour));
        ShowDiagnostics(string.Join("\n", new[] { measured.CoreRefusal, candidate?.ExperimentalPlaneRefusal }.OfType<string>()
            .Concat(candidate?.Source?.Findings.Select(f => $"{f.Issue}: {f.Subject} {f.RawDiagnostic?.ReaderMessage}") ?? [])
            .Concat(candidate?.Findings.Select(f => $"{f.Issue}: {f.Subject}") ?? [])
            .Concat(result.CurveDiagnostics.Select(f => f.ToString()))
            .Concat(result.Findings.Select(f => f.ToString()))), candidate);
        NotifyResult();
        CanvasChanged();
    }

    private List<string> RepairDetails()
    {
        var details = new List<string>();
        var applied = candidate?.AppliedConnections ?? [];
        if (!applied.IsEmpty)
        {
            details.Add(string.Join(" · ", new[]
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
    /// question. What the preparation cannot turn into a section is a refusal.
    /// </summary>
    private void ShowRefusal(CadMeasuredSection measured, double tolerance)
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
                [.. unusable.Select(id => new CadImportProblem(CadImportProblemKind.Element, Strings.CadImportUnusableDetail, [], [id]))]);
        else if (HasPendingRepairs)
        {
            var gaps = OpenConnections();
            int count = plan!.DecisionRequired.Count;
            string limit = Deviation(CadPreparationTolerances.UnattendedRepairMeters);
            Problems(Count(count, Strings.CadImportLargeGapOne, Strings.CadImportLargeGapMany, limit), CadImportTone.Warning, gaps,
                Format(Strings.CadImportLargeGapDetail, Deviation(plan.DecisionRequired.Max(i => plan.Connections.Items[i].DisplacementBoundMeters)), limit));
        }
        else if (candidate?.Chains.Any(chain => chain.Kind == CadSourceComponentKind.Branched) == true)
        {
            var branches = CadImportProblems.Branches(candidate);
            Problems(Count(branches.Length, Strings.CadImportBranchOne, Strings.CadImportBranchMany), CadImportTone.Warning, branches);
        }
        else if (candidate?.Chains.Any(chain => chain.Kind == CadSourceComponentKind.OpenChain) == true)
        {
            var open = OpenConnections();
            Problems(Count(open.Length, Strings.CadImportOpenOne, Strings.CadImportOpenMany), CadImportTone.Warning, open);
        }
        else if (issues.Contains(CadSectionImportIssue.MaterialSelectionRequired))
        {
            var regions = CadImportProblems.Regions(result);
            Problems(Format(Strings.CadImportRegionsTitle, regions.Length), CadImportTone.Warning, regions, Strings.CadImportBlockOuter);
        }
        else if (candidate?.Findings.FirstOrDefault(f => f.Issue == CadCandidateIssue.PlaneRefused) is { } plane)
            Problems(Strings.CadImportPlaneTitle, CadImportTone.Error, Element(plane.Subject, Strings.CadImportBlockPlane), Strings.CadImportBlockPlane);
        else if (result.Findings.FirstOrDefault(f => f is { Issue: CadSectionImportIssue.InvalidBoundary or CadSectionImportIssue.BoundaryRelationshipUnproved,
            Subject: not null, Other: not null }) is { Subject: { } first, Other: { } second } crossing)
        {
            // Both findings mean that a separation could not be proved, so a contact cannot be told from a crossing here.
            bool one = crossing.Issue == CadSectionImportIssue.InvalidBoundary;
            Problems(one ? Strings.CadImportCrossingOneTitle : Strings.CadImportCrossingTitle, CadImportTone.Error,
                [CadImportProblems.Contours(geometry, first, second, one ? Strings.CadImportCrossingOneDetail : Strings.CadImportCrossingDetail)]);
        }
        else
            Problems(Strings.CadImportNotPossibleTitle, CadImportTone.Error,
                Element(result.Findings.FirstOrDefault(f => f.Subject is not null)?.Subject, Strings.CadImportBlockGeneric), Strings.CadImportBlockGeneric);

        ImmutableArray<CadImportProblem> OpenConnections()
        {
            var nodes = ActiveSpace is { } space && topologies.TryGetValue(space, out var topology) ? topology.Nodes : [];
            var continued = CadImportProblems.ContinuedBySource(candidate!, nodes, selected, DrawingTolerance());
            return CadImportProblems.OpenConnections(candidate!, tolerance, continued, Deviation);
        }

        static ImmutableArray<CadImportProblem> Element(ImportEntityId? id, string description) =>
            id is { } subject ? [new(CadImportProblemKind.Element, description, [], [subject])] : [];

        void Problems(string title, CadImportTone tone, ImmutableArray<CadImportProblem> found, string? detail = null)
        {
            SetProblems(found);
            SetOutcome(title, detail ?? found.FirstOrDefault()?.Description, tone);
        }
    }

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
        TotalBoundText = QuantityFormatter.FormatResult(summary.TotalBoundMeters, QuantityKind.SectionDimension, Options);
        // The candidate's physical extent is a conservative enclosure (whole circles for moved arcs), so the actual
        // dimensions come from the verified section itself.
        SectionPreview = SectionPreviewGeometryResolver.FromSection(section);
        ExtentText = Dimensions(SectionPreview.Width, SectionPreview.Height);
        ExtentLabel = Strings.CadImportExtentProved;
        SectionProperties = SectionPropertyPresenter.Present(SectionPropertyModel.Of(section), Options);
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
