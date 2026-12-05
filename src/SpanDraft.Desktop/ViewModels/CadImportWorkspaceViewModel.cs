using System.Collections.Immutable;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using SpanDraft.Core.Sections;
using SpanDraft.Core.Sections.Geometry;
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
/// selection, runs the qualified automatic import in the background and invalidates every dependent result,
/// approval and axis choice when an input changes. Nothing is persisted.
/// </summary>
public sealed class CadImportWorkspaceViewModel : ObservableObject
{
    private static readonly ResultPresentationOptions Options = ResultPresentationOptions.Default;
    private readonly HashSet<ImportEntityId> selected = [];
    private readonly List<RawBlock> spaceItems = [];
    private Dictionary<RawBlockId, CadSourceTopologyResult> topologies = [];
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

    private CadSelectionMode _mode = CadSelectionMode.Contour;
    private bool _sectionView;
    private int _spaceIndex = -1;
    private int _unitIndex;
    private string _scale = "1:1";
    private string _contourTolerance = Number(0.01), _connectionTolerance = Number(0.0001), _planeTolerance = Number(0.0001);
    private string? _fileName, _unitHint, _scaleHint, _extentText, _extentLabel, _outcomeTitle, _outcomeDetail, _outcomeTechnical;
    private string _status = Strings.CadImportStatusNoFile, _repairSummary = "", _details = "", _diagnostics = "";
    private string _topology = "", _area = "—", _bound = "—";
    private CadImportTone _tone;
    private bool _busy;
    private SectionAxisDesignation? _axis;
    private IReadOnlyList<SectionDefinitionAxisValue> _axisValues = [];
    private SectionPreviewGeometry? _preview;
    private PlacedPoint[] _openNodes = [];
    private int _canvasRevision;

    public CadImportWorkspaceViewModel()
    {
        OpenCommand = new AsyncActionCommand(async () => { await OpenAsync(); return true; }, () => !IsBusy && FilePicker is not null);
        PrepareCommand = new AsyncActionCommand(async () => { await PrepareAsync(); return true; }, () => !IsBusy && HasDrawing);
        ApproveRepairsCommand = new AsyncActionCommand(async () => { await ApproveRepairsAsync(); return true; },
            () => !IsBusy && plan is not null && Repairs.Any(r => r.IsIncluded));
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
    public IReadOnlyList<PlacedPoint> ProposedJoints => plan is null ? [] : Repairs.Where(r => r.IsIncluded)
        .SelectMany(r => new[] { r.Proposal.FirstOriginal, r.Proposal.SecondOriginal }).ToArray();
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
    public string ContourCountText => CompleteContours().ToString(CultureInfo.CurrentCulture);
    public string SelectionCaption => string.Format(CultureInfo.CurrentUICulture, Strings.CadImportSelectionCaption, selected.Count, CompleteContours());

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

    private IReadOnlyList<CadSourceComponent> Components() =>
        ActiveSpace is { } space && topologies.TryGetValue(space, out var topology) ? topology.Components : [];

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
    public string? OutcomeTechnical { get => _outcomeTechnical; private set => Set(ref _outcomeTechnical, value); }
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
    public string RepairSummary { get => _repairSummary; private set => Set(ref _repairSummary, value); }
    public bool HasResult => verified?.Section is not null;
    public string ResultTopology { get => _topology; private set => Set(ref _topology, value); }
    public TechnicalText AreaLabel => Strings.SectionDefinitionArea + " " + TechnicalSymbols.Area;
    public TechnicalText TotalBoundLabel => Strings.CadImportTotalBound;
    public string AreaText { get => _area; private set => Set(ref _area, value); }
    public string TotalBoundText { get => _bound; private set => Set(ref _bound, value); }
    public IReadOnlyList<SectionDefinitionAxisValue> AxisValues { get => _axisValues; private set => Set(ref _axisValues, value); }
    public SectionAxisDesignation? SelectedAxis { get => _axis; private set { if (Set(ref _axis, value)) { ApplyCommand.Refresh(); Notify(nameof(CanApply)); } } }
    public bool RequiresAxisSelection => HasResult && SelectedAxis is null;
    public SectionPreviewGeometry? SectionPreview { get => _preview; private set => Set(ref _preview, value); }
    internal ContourSectionDefinition? Section => verified?.Section;
    public string DetailsText { get => _details; private set => Set(ref _details, value); }
    public string DiagnosticsText { get => _diagnostics; private set => Set(ref _diagnostics, value); }

    public void SelectAxis(SectionAxisDesignation axis)
    {
        if (Section?.Axes.Any(a => a.AxisDesignation == axis) != true) return;
        SelectedAxis = axis;
        RefreshAxes();
        Notify(nameof(RequiresAxisSelection));
    }

    /// <summary>
    /// Apply requires a current, fully verified section without open decisions or blockers, a valid bending axis
    /// and no running calculation. Every input change clears the result and with it this condition.
    /// </summary>
    public bool CanApply => !IsBusy && verified is { Status: CadSectionImportStatus.Verified, Section: { } section }
        && plan is null && SelectedAxis is { } axis && section.Axes.Any(a => a.AxisDesignation == axis);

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
        _openNodes = ActiveSpace is { } space && topologies.TryGetValue(space, out var topology)
            ? CadContourSelection.OpenEnds(topology.Nodes, selected) : [];
        Notify(nameof(AccuracySummary));
        ShowDiagnostics();
        CanvasChanged();
    }

    private void ResetResult()
    {
        plan = null;
        verified = null;
        candidate = null;
        Repairs.Clear();
        RepairSummary = "";
        SectionPreview = null;
        SelectedAxis = null;
        AxisValues = [];
        ResultTopology = "";
        AreaText = TotalBoundText = "—";
        DetailsText = "";
        IsSectionView = false;
        ShowIndicativeExtent();
        NotifyResult();
    }

    private void NotifyResult()
    {
        Notify(nameof(HasRepairs)); Notify(nameof(HasResult)); Notify(nameof(CanShowSection)); Notify(nameof(RequiresAxisSelection));
        Notify(nameof(CanApply)); Notify(nameof(PrepareText)); Notify(nameof(ProposedJoints));
        ApplyCommand.Refresh(); ApproveRepairsCommand.Refresh(); ShowSectionCommand.Refresh();
    }

    private void CanvasChanged()
    {
        _canvasRevision++;
        Notify(nameof(OpenNodes)); Notify(nameof(ProposedJoints)); Notify(nameof(CanvasRevision));
    }

    private void SetOutcome(string? title, string? detail, CadImportTone tone, string? technical = null)
    {
        OutcomeTitle = title;
        OutcomeDetail = detail;
        OutcomeTechnical = technical;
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

    // Width along y and height along z of a contour in metres. An arc reaches its extremes at its endpoints or at the
    // quadrant points its sweep passes.
    internal static (double Width, double Height) OuterExtent(SectionContour contour)
    {
        double minY = double.PositiveInfinity, maxY = double.NegativeInfinity;
        double minZ = double.PositiveInfinity, maxZ = double.NegativeInfinity;
        foreach (var segment in contour.Segments)
        {
            Add(segment.Start.Y.Meters, segment.Start.Z.Meters);
            Add(segment.End.Y.Meters, segment.End.Z.Meters);
            if (segment is not SectionArc arc)
                continue;
            double cy = arc.Center.Y.Meters, cz = arc.Center.Z.Meters, r = arc.Radius.Meters;
            double start = Math.Atan2(arc.Start.Z.Meters - cz, arc.Start.Y.Meters - cy);
            foreach (var (y, z) in new[] { (1.0, 0.0), (0.0, 1.0), (-1.0, 0.0), (0.0, -1.0) })
            {
                double turn = Math.Sign(arc.SweepRadians) * (Math.Atan2(z, y) - start);
                if (turn - Math.Tau * Math.Floor(turn / Math.Tau) <= Math.Abs(arc.SweepRadians))
                    Add(cy + r * y, cz + r * z);
            }
        }
        return (maxY - minY, maxZ - minZ);

        void Add(double y, double z)
        {
            minY = Math.Min(minY, y); maxY = Math.Max(maxY, y);
            minZ = Math.Min(minZ, z); maxZ = Math.Max(maxZ, z);
        }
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

    private Task ApproveRepairsAsync() => plan is { } proposal
        ? PrepareAsync(new(proposal, Repairs.Where(r => r.IsIncluded).Select(r => r.Index).ToImmutableHashSet()))
        : Task.CompletedTask;

    internal Task PrepareAsync(CadPreparationApproval? approval = null)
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
        ResetResult();
        return RunInBackground(Strings.CadImportPhasePrepare, (token, report) =>
        {
            var watch = Stopwatch.StartNew();
            var measured = CadSectionMeasurement.ImportAutomatic(placed, decisions, drawingScale, tolerances, approval,
                new PhaseReporter(report), token);
            return (measured, watch.Elapsed);
        }, result => ShowResult(result.measured, result.Elapsed, contour));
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

    // Repairs -------------------------------------------------------------------------------------------------------

    private void ShowPlan(CadPreparationPlan proposed)
    {
        plan = proposed;
        var proposals = proposed.Connections;
        for (int i = 0; i < proposals.Items.Length; i++)
        {
            var proposal = proposals.Items[i];
            string kind = proposal.Kind switch
            {
                CadConnectionKind.QuarterArc => Strings.CadImportRepairQuarter,
                CadConnectionKind.Approximation => Strings.CadImportRepairApproximation,
                _ => Strings.CadImportRepairMerge,
            };
            Repairs.Add(new(i, proposal, Format(Strings.CadImportRepairItem, i + 1, kind, Length(proposal.DisplacementBoundMeters)), RepairChanged));
        }
        UpdateRepairs();
        NotifyResult();
    }

    private void RepairChanged(CadRepairProposalItem item)
    {
        if (repairGrouping) return;
        // Quarter-arc repairs are proved for the whole ring and are therefore confirmed together.
        if (item.Proposal.Kind == CadConnectionKind.QuarterArc)
        {
            repairGrouping = true;
            foreach (var other in Repairs.Where(r => r.Proposal.Kind == CadConnectionKind.QuarterArc))
                other.SetIncludedSilently(item.IsIncluded);
            repairGrouping = false;
        }
        UpdateRepairs();
    }

    private void UpdateRepairs()
    {
        if (plan is null)
            return;
        var proposals = plan.Connections;
        var included = Repairs.Where(r => r.IsIncluded).Select(r => r.Proposal).ToArray();
        double maximum = included.Length == 0 ? 0 : included.Max(p => p.DisplacementBoundMeters);
        int covered = included.SelectMany(p => new[] { p.First, p.Second }).Distinct().Count();
        RepairSummary = Format(Strings.CadImportRepairSummary, proposals.Items.Length, included.Length, Length(maximum),
            _openNodes.Length, Math.Max(0, _openNodes.Length - covered), proposals.ConflictCount);
        ApproveRepairsCommand.Refresh();
        CanvasChanged();
    }

    // Result --------------------------------------------------------------------------------------------------------

    private void ShowResult(CadMeasuredSection measured, TimeSpan elapsed, double contour)
    {
        var result = measured.Geometry;
        candidate = result.Candidate;
        ShowScaleEvidence(candidate);
        _openNodes = candidate?.Nodes.Where(n => n.Endpoints.Length == 1).Select(n => n.Point).ToArray() ?? [];
        var details = new List<string>
        {
            Format(Strings.CadImportDetailRun, read?.Status, session?.Placement.Status, candidate?.Chains.Length ?? 0,
                _openNodes.Length, elapsed.TotalMilliseconds.ToString("F0", CultureInfo.CurrentCulture)),
        };
        if (candidate?.Preparation is { } proposed && measured.Status == CadSectionImportStatus.DecisionRequired)
            ShowPlan(proposed);

        if (measured.Section is { } section && result.Snapshot is { } snapshot && measured.Status == CadSectionImportStatus.Verified)
        {
            verified = measured;
            ShowSection(section, snapshot, result, contour, details);
            ShowDiagnostics(Strings.CadImportDiagnosticsClear, candidate);
            IsSectionView = true;
            CanvasChanged();
            return;
        }

        DetailsText = string.Join("\n", details);
        var findings = candidate?.Findings.Select(f => $"{f.Issue}: {f.Subject}") ?? [];
        var sourceIssues = candidate?.Source?.Findings.Select(f => $"{f.Issue}: {f.Subject} {f.RawDiagnostic?.ReaderMessage}") ?? [];
        string? blocker = measured.CoreRefusal ?? sourceIssues.Concat(findings)
            .Concat(result.CurveDiagnostics.Select(f => f.Description))
            .Concat(result.Findings.Select(f => $"{f.Issue}: {f.Subject}")).FirstOrDefault();
        if (measured.Status == CadSectionImportStatus.Cancelled)
            SetOutcome(Strings.CadImportCancelled, null, CadImportTone.Neutral);
        else if (plan is not null)
            SetOutcome(Strings.CadImportRepairTitle, Strings.CadImportRepairDetail, CadImportTone.Warning);
        else if (result.Findings.Any(f => f.Issue == CadSectionImportIssue.DrawingSpaceSelectionRequired))
            SetOutcome(Strings.CadImportDecisionTitle, Strings.CadImportBlockSpace, CadImportTone.Warning);
        else if (result.Findings.Any(f => f.Issue == CadSectionImportIssue.MaterialSelectionRequired))
            SetOutcome(Strings.CadImportDecisionTitle, Strings.CadImportBlockOuter, CadImportTone.Warning);
        else if (measured.Status == CadSectionImportStatus.ResourceFailure)
            SetOutcome(Strings.CadImportBlockedTitle, Strings.CadImportBlockResource, CadImportTone.Error, blocker);
        else if (candidate?.ExperimentalPlaneRefusal is { } planeRefusal)
            SetOutcome(Strings.CadImportBlockedTitle, Strings.CadImportBlockPlane, CadImportTone.Error, planeRefusal);
        else if (HasIssue(CadCandidateIssue.OpenChain, CadSourceIssue.OpenChain))
            SetOutcome(Strings.CadImportBlockedTitle, Strings.CadImportBlockOpen, CadImportTone.Error, blocker);
        else if (HasIssue(CadCandidateIssue.BranchedTopology, CadSourceIssue.BranchedTopology))
            SetOutcome(Strings.CadImportBlockedTitle, Strings.CadImportBlockBranched, CadImportTone.Error, blocker);
        else
            SetOutcome(Strings.CadImportBlockedTitle, Strings.CadImportBlockGeneric, CadImportTone.Error, blocker);
        ShowDiagnostics(string.Join("\n", sourceIssues.Concat(findings)
            .Concat(result.CurveDiagnostics.Select(f => f.ToString()))
            .Concat(result.Findings.Select(f => f.ToString())).Append(measured.CoreRefusal)), candidate);
        NotifyResult();
        CanvasChanged();

        bool HasIssue(CadCandidateIssue issue, CadSourceIssue source) =>
            candidate?.Findings.Any(f => f.Issue == issue) == true || candidate?.Source?.Findings.Any(f => f.Issue == source) == true;
    }

    private void ShowSection(ContourSectionDefinition section, CadSectionSnapshot snapshot, CadSectionImportResult result,
        double contour, List<string> details)
    {
        var summary = snapshot.Summary;
        var segments = snapshot.Outer.Segments.Concat(snapshot.Holes.SelectMany(h => h.Segments)).ToArray();
        int arcs = segments.Count(segment => segment.Arc is not null);
        int lines = segments.Length - arcs - summary.ApproximationSegmentCount;
        var p = section.GeometryProperties;
        details.Add(Format(Strings.CadImportDetailRegions, result.Regions.Length, snapshot.Holes.Length));
        details.Add(Format(Strings.CadImportDetailSegments, lines, arcs, summary.ApproximationSegmentCount));
        details.Add(Format(Strings.CadImportDetailPolygonal, summary.PolygonalContourCount) +
            (candidate?.ExperimentalPlane is { } plane ? Format(Strings.CadImportDetailPlanes, plane.PlaneCount) : ""));
        details.Add(Format(Strings.CadImportDetailRepairs, summary.NormalizationCount, summary.MergeCount, summary.GapCloseCount,
            summary.QuarterArcRepairCount));
        details.Add(Format(Strings.CadImportDetailBounds, Mm(summary.RepairBoundMeters), Mm(candidate?.ExperimentalPlane?.ProjectionBoundMeters ?? 0),
            Mm(summary.ConversionBoundMeters), Mm(summary.Stage5BoundMeters), Mm(summary.TopologyRefinementBoundMeters)));
        details.Add(Format(Strings.CadImportDetailTotal, Mm(summary.TotalBoundMeters), Mm(contour)));
        details.Add(Format(Strings.CadImportDetailCentroid, p.Area.SquareMillimeters.ToString("G8", CultureInfo.CurrentCulture),
            Mm(p.Centroid.Y.Meters), Mm(p.Centroid.Z.Meters)));
        details.Add(Format(Strings.CadImportDetailInertia, p.Iy.MillimetersToTheFourth.ToString("G8", CultureInfo.CurrentCulture),
            p.Iz.MillimetersToTheFourth.ToString("G8", CultureInfo.CurrentCulture), p.Iyz.MillimetersToTheFourth.ToString("G8", CultureInfo.CurrentCulture)));
        DetailsText = string.Join("\n", details);
        ResultTopology = Format(Strings.CadImportResultTopology, snapshot.Holes.Length);
        AreaText = SectionDisplay.Property(false, section.Area.SquareMeters, QuantityKind.Area, Options);
        TotalBoundText = QuantityFormatter.FormatResult(summary.TotalBoundMeters, QuantityKind.SectionDimension, Options);
        // The candidate's physical extent is a conservative enclosure (whole circles for moved arcs), so the actual
        // dimensions come from the verified section itself.
        var (width, height) = OuterExtent(section.Geometry.OuterContour);
        ExtentText = Dimensions(width, height);
        ExtentLabel = Strings.CadImportExtentProved;
        SectionPreview = SectionPreviewGeometryResolver.FromSection(section);
        SetOutcome(Strings.CadImportVerifiedTitle, ResultTopology, CadImportTone.Success);
        RefreshAxes();
        NotifyResult();
    }

    private readonly Dictionary<SectionAxisDesignation, SectionDefinitionAxisValue> axisBlocks = [];

    private void RefreshAxes()
    {
        if (Section is not { } section)
        {
            AxisValues = [];
            return;
        }
        bool equivalent = section.Axes.Count == 2 && SectionDefinitionViewModel.HaveEquivalentProperties(section.Axes[0], section.Axes[1]);
        var blocks = new List<SectionDefinitionAxisValue>();
        foreach (var properties in section.Axes)
        {
            var axis = properties.AxisDesignation;
            if (!axisBlocks.TryGetValue(axis, out var block))
                axisBlocks[axis] = block = new(axis, []);
            SectionAxisPresentation.Update(block, SectionAxisPresentation.Heading(axis, section, equivalent),
                axis.ToString().ToLowerInvariant(), properties,
                (value, kind) => SectionDisplay.Property(false, value, kind, Options), SelectedAxis == axis, true);
            blocks.Add(block);
        }
        if (!AxisValues.SequenceEqual(blocks)) AxisValues = blocks;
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
