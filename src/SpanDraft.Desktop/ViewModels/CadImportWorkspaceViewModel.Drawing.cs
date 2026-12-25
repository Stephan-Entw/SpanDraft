using System.Collections.Immutable;
using Avalonia;
using Avalonia.Threading;
using SpanDraft.Desktop.Resources;
using SpanDraft.Import;

namespace SpanDraft.Desktop.ViewModels;

/// <summary>
/// Lines and arcs the user adds to complete a contour. They join a copy of the drawing that was read as ordinary entities,
/// so the preparation examines them like all others. The file itself never changes.
/// </summary>
public sealed partial class CadImportWorkspaceViewModel
{
    // In the order they were drawn. An identity is never used twice, so nothing kept for a removed element applies to another one.
    private ImmutableArray<RawEntity> additions = [];
    // The additions before each change, so that a removed element can be brought back, too.
    private readonly Stack<ImmutableArray<RawEntity>> additionHistory = [];
    private ImmutableArray<RawEntity> placedAdditions = [];
    private int additionCount;
    private long drawingVersion;
    private Task rebuilding = Task.CompletedTask;
    // Elements that were added while the drawing is placed again. They are selected as soon as they are part of it.
    private readonly HashSet<ImportEntityId> joining = [];
    private CadImportTool modeBeforeDrawing = CadImportTool.Contour;
    private (CadSourceTopologyResult Topology, CadSnapTargets Targets)? snapping;
    private readonly List<PlacedPoint> picked = [];
    private CadSketch? _sketch;

    public ActionCommand LineModeCommand { get; private set; } = null!;
    public ActionCommand ArcModeCommand { get; private set; } = null!;
    /// <summary>Adds the straight line between the two ends of the current place.</summary>
    public ActionCommand BridgeCommand { get; private set; } = null!;
    /// <summary>Takes back the last change of the added elements.</summary>
    public ActionCommand UndoAdditionCommand { get; private set; } = null!;

    private void CreateDrawingCommands()
    {
        LineModeCommand = new ActionCommand(() => SetMode(CadImportTool.Line), () => HasDrawing);
        ArcModeCommand = new ActionCommand(() => SetMode(CadImportTool.Arc), () => HasDrawing);
        BridgeCommand = new ActionCommand(Bridge, () => CanBridge);
        UndoAdditionCommand = new ActionCommand(UndoAddition, () => additionHistory.Count > 0);
    }

    public bool IsLineMode => _mode == CadImportTool.Line;
    public bool IsArcMode => _mode == CadImportTool.Arc;
    /// <summary>Whether a click in the drawing sets a point instead of selecting.</summary>
    public bool IsDrawing => IsLineMode || IsArcMode;

    /// <summary>Changes when another drawing is shown. An addition changes the geometry, but not the drawing.</summary>
    internal int DrawingRevision { get; private set; }
    internal IReadOnlySet<ImportEntityId> AddedEntities => additions.Select(entity => new ImportEntityId(entity.Id)).ToHashSet();
    public bool HasAdditions => !additions.IsEmpty;
    /// <summary>Whether there is something to name or to take back.</summary>
    public bool ShowsAdditions => HasAdditions || additionHistory.Count > 0;
    /// <summary>The placement of the drawing with the latest additions.</summary>
    internal Task Rebuilding => rebuilding;
    public string AdditionsText => additions.IsEmpty ? Strings.CadImportAdditionsNone : Format(Strings.CadImportAdditions, AddedParts);
    private string AddedParts => string.Join(" · ", new[]
    {
        (Number: additions.Count(entity => entity.Geometry is RawLine), One: Strings.CadImportAddedLineOne, Many: Strings.CadImportAddedLineMany),
        (Number: additions.Count(entity => entity.Geometry is RawPolyline), One: Strings.CadImportAddedArcOne, Many: Strings.CadImportAddedArcMany),
    }.Where(kind => kind.Number > 0).Select(kind => Count(kind.Number, kind.One, kind.Many)));

    /// <summary>The element being drawn with the current position of the pointer.</summary>
    internal CadSketch? Sketch { get => _sketch; private set => Set(ref _sketch, value); }
    /// <summary>Explains the marks of the drawing.</summary>
    public string CanvasCaption => Strings.CadImportCanvasLegend + (_decisionNodes.Length > 0 ? " · " + Strings.CadImportLegendDecision : "") + (HasAdditions ? " · " + Strings.CadImportLegendAdded : "");
    /// <summary>The point the next click sets, for the label at the pointer.</summary>
    public string? SketchStep => !IsDrawing ? null : (picked.Count switch
    {
        0 => Strings.CadImportSketchStart,
        1 => Strings.CadImportSketchEnd,
        _ => Strings.CadImportSketchCurvature,
    }) + (SketchMeasure is null ? "" : " ·");
    /// <summary>The length or the radius a click would give the element, measured at the point taken over.</summary>
    public string? SketchMeasure { get; private set; }

    private void NotifySketch()
    {
        Notify(nameof(SketchStep)); Notify(nameof(SketchMeasure));
    }

    /// <summary>The pointer has moved to a position of the drawing while a drawing tool is active.</summary>
    /// <param name="at">The position in drawing coordinates.</param>
    /// <param name="radius">The distance in drawing units within which a point is taken over.</param>
    /// <param name="straight">Keeps the end point level with or upright above the start point.</param>
    internal void Hover(Point at, double radius, bool straight)
    {
        if (!IsDrawing || !HasDrawing) return;
        if (IsArcMode && picked.Count == 2)
        {
            var arc = ArcTo(at, radius);
            Show(arc is { } found ? CadSketchArc.Points(picked[0], picked[1], found.Bulge) : [ToPoint(picked[0]), ToPoint(picked[1])],
                arc is { Tangent: true } ? new(at.X, at.Y, 0) : null, arc is { Tangent: true } ? CadSnapKind.Tangent : CadSnapKind.None,
                arc is { } shown ? "R " + Measured(CadSketchArc.Radius(picked[0], picked[1], shown.Bulge)) : null);
            return;
        }
        var (kind, point) = Target(at, radius, straight);
        Show(picked.Count == 0 ? [] : [ToPoint(picked[0]), ToPoint(point)], kind == CadSnapKind.None ? null : point, kind,
            picked.Count == 0 ? null : Measured(Point.Distance(ToPoint(picked[0]), ToPoint(point))));

        void Show(Point[] points, PlacedPoint? marker, CadSnapKind snap, string? measure)
        {
            Sketch = new(points, marker, snap);
            if (SketchMeasure == measure) return;
            SketchMeasure = measure;
            NotifySketch();
        }
    }

    /// <summary>The pointer has left the drawing: only what is being drawn stays.</summary>
    internal void EndHover()
    {
        if (picked.Count == 0) Sketch = null;
    }

    /// <summary>A click with a drawing tool: it sets the next point, and the last one completes the element.</summary>
    internal void Pick(Point at, double radius, bool straight)
    {
        if (!IsDrawing || !HasDrawing) return;
        if (IsArcMode && picked.Count == 2)
        {
            // Without a clear curvature the click is no answer yet.
            if (ArcTo(at, radius) is not { } arc) return;
            var (start, end) = (picked[0], picked[1]);
            CancelSketch();
            Add(Arc(start, end, arc.Bulge));
            return;
        }
        var point = Target(at, radius, straight).Point;
        if (picked.Count > 0 && Point.Distance(ToPoint(picked[0]), ToPoint(point)) <= radius * 1e-3) return;
        if (IsLineMode && picked.Count == 1)
        {
            var start = picked[0];
            CancelSketch();
            Add(Line(start, point));
            return;
        }
        picked.Add(point);
        Hover(at, radius, straight);
        NotifySketch();
    }

    /// <summary>Drops the points set so far. Returns whether there were any.</summary>
    internal bool CancelSketch()
    {
        bool started = picked.Count > 0;
        picked.Clear();
        SketchMeasure = null;
        Sketch = null;
        NotifySketch();
        return started;
    }

    /// <summary>Takes back the point set last, or else the last change of the added elements. Returns whether there was one.</summary>
    internal bool Undo()
    {
        if (picked.Count > 0)
        {
            picked.RemoveAt(picked.Count - 1);
            SketchMeasure = null;
            Sketch = picked.Count == 0 ? null : new([ToPoint(picked[0])], null, CadSnapKind.None);
            NotifySketch();
            return true;
        }
        if (additionHistory.Count == 0) return false;
        UndoAddition();
        return true;
    }

    /// <summary>One step back from drawing: first the points set so far, then the tool.</summary>
    internal bool LeaveDrawing()
    {
        if (CancelSketch()) return true;
        if (!IsDrawing) return false;
        SetMode(IsReviewOpen ? CadImportTool.Element : modeBeforeDrawing);
        return true;
    }

    private static Point ToPoint(PlacedPoint point) => new(point.X, point.Y);

    private (CadSnapKind Kind, PlacedPoint Point) Target(Point at, double radius, bool straight)
    {
        var found = Targets()?.Find(at, radius,
            node => node.Endpoints.Count(end => selected.Contains(CadContourSelection.EntityOf(end.Segment))) == 1);
        var point = found?.Point ?? new(at.X, at.Y, picked.Count > 0 ? picked[0].Z : Targets()?.Height ?? 0);
        if (!straight || picked.Count != 1) return (found?.Kind ?? CadSnapKind.None, point);
        // The position decides the direction, and the point taken over still decides how far it goes.
        var start = picked[0];
        var level = Math.Abs(at.X - start.X) >= Math.Abs(at.Y - start.Y) ? point with { Y = start.Y } : point with { X = start.X };
        return (level == point ? found?.Kind ?? CadSnapKind.None : CadSnapKind.None, level with { Z = start.Z });
    }

    // The arc through a position, or the one without a kink if the position lies close to it.
    private (double Bulge, bool Tangent)? ArcTo(Point at, double radius)
    {
        var (start, end) = (picked[0], picked[1]);
        var tangent = (Targets()?.TangentBulges(start, end) ?? []).Select(bulge => (Bulge: bulge, Distance: Nearest(CadSketchArc.Points(start, end, bulge))))
            .Where(arc => arc.Distance <= radius).OrderBy(arc => arc.Distance).Select(arc => (double?)arc.Bulge).FirstOrDefault();
        return tangent is { } known ? (known, true) : CadSketchArc.Through(start, end, at) is { } bulge ? (bulge, false) : null;

        double Nearest(Point[] line) => Enumerable.Range(1, line.Length - 1).Min(i => CadPreviewCanvas.Distance(at, line[i - 1], line[i]));
    }

    private CadSnapTargets? Targets()
    {
        if (ActiveSpace is not { } space || session is not { } placed || CurrentSpace?.Topology is not { } topology) return null;
        if (snapping is not { } known || !ReferenceEquals(known.Topology, topology))
            snapping = known = (topology, new(topology.Nodes, placed.Placement.Curves.Where(curve => curve.Entity.Space == space)));
        return known.Targets;
    }

    private string? Measured(double length) => TryScale(out var scale) && scale.TryMetersPerDrawingUnit(out double factor) ? Length(length * factor) : null;

    // Additions ---------------------------------------------------------------------------------------------------

    private static readonly RawVector Up = new(0, 0, 1);

    private static RawLine Line(PlacedPoint start, PlacedPoint end) => new(new(start.X, start.Y, start.Z), new(end.X, end.Y, end.Z), Up, 0);

    // A polyline segment keeps both end points exactly. An arc given by centre and angles would only come close to them.
    private static RawPolyline Arc(PlacedPoint start, PlacedPoint end, double bulge)
    {
        return new(RawPolylineKind.Lightweight, RawFrame.Object, 0, RawField<double>.Stored(start.Z), RawField<RawVector>.Stored(Up),
            RawField<double>.Stored(0), default, default, default, default, [Vertex(start, bulge), Vertex(end, 0)], [], null);

        static RawVertex Vertex(PlacedPoint point, double bulge) =>
            new(new(point.X, point.Y, 0), null, 0, default, RawField<double>.Stored(bulge), default, default, default);
    }

    /// <summary>Whether a straight line between the two ends of the current place would close it.</summary>
    public bool CanBridge => IsCurrentOpen && CurrentProblem!.CanBridge;

    private void Bridge()
    {
        if (!CanBridge || CurrentSpace?.Topology is not { } topology) return;
        // The place is marked with rounded coordinates far from the origin. The line needs the points of the drawing.
        var place = CurrentProblem!;
        var ends = place.Ends.Select((end, i) => topology.Nodes.FirstOrDefault(node => node.Endpoints.Contains(end))?.Point ?? place.Points[i]).ToArray();
        CancelSketch();
        Add(Line(ends[0], ends[1]));
    }

    private void Add(RawGeometry geometry)
    {
        if (read?.Document is not { } file || ActiveSpace is not { } space) return;
        var added = new RawEntity(new(FirstAddition(file) + additionCount++), space, null, RawEntityRole.Drawing, new("SPANDRAFT"), RawSupport.Extracted,
            null, null, RawField<bool>.Stored(false), new(RawLineTypeMode.ByLayer, null, null, 1), geometry);
        additionHistory.Push(additions);
        Rebuild(additions.Add(added));
    }

    // The entities of the file come first and are always there.
    private static int FirstAddition(RawCadDocument file) => file.Entities.IsEmpty ? 0 : file.Entities.Max(entity => entity.Id.Value) + 1;

    // An added element exists for the selection only: deselected as a single element, it is removed.
    private bool RemoveAdditions(IEnumerable<ImportEntityId> entities)
    {
        var removed = entities.ToHashSet();
        var next = additions.RemoveAll(entity => removed.Contains(new(entity.Id)));
        if (next.Length == additions.Length) return false;
        CancelSketch();
        additionHistory.Push(additions);
        Rebuild(next);
        return true;
    }

    private void UndoAddition()
    {
        if (additionHistory.Count == 0) return;
        CancelSketch();
        Rebuild(additionHistory.Pop());
    }

    private void Rebuild(ImmutableArray<RawEntity> next)
    {
        joining.UnionWith(next.Except(additions).Where(entity => entity.Block == ActiveSpace).Select(entity => new ImportEntityId(entity.Id)));
        joining.IntersectWith(next.Select(entity => new ImportEntityId(entity.Id)));
        additions = next;
        NotifyAdditions();
        rebuilding = RebuildAsync(read!.Document!, next, ++drawingVersion);
    }

    private void NotifyAdditions()
    {
        Notify(nameof(HasAdditions)); Notify(nameof(ShowsAdditions)); Notify(nameof(AdditionsText)); Notify(nameof(CanvasCaption));
        UndoAdditionCommand.Refresh();
    }

    private void DropAdditions()
    {
        drawingVersion++;
        DrawingRevision++;
        additions = placedAdditions = [];
        additionHistory.Clear();
        additionCount = 0;
        joining.Clear();
        CancelSketch();
        if (IsDrawing) SetMode(modeBeforeDrawing);
        NotifyAdditions();
    }

    // The drawing is placed again in the background. Until then, the old one stays complete: display, selection and result.
    private async Task RebuildAsync(RawCadDocument file, ImmutableArray<RawEntity> added, long version)
    {
        var document = added.IsEmpty ? file : file with
        {
            Entities = file.Entities.AddRange(added),
            Blocks = [.. file.Blocks.Select(block => added.Any(entity => entity.Block == block.Id)
                ? block with { Entities = block.Entities.AddRange(added.Where(entity => entity.Block == block.Id).Select(entity => entity.Id)) } : block)],
        };
        try
        {
            var placed = await Task.Run(() => Place(document, CancellationToken.None));
            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                // A later change contains this one, and another file has nothing to do with it.
                if (closed || version != drawingVersion) return;
                (session, geometry, spaces) = placed;
                ForgetGaps();
                placedAdditions = added;
                Publish(file, added);
            });
        }
        catch (Exception)
        {
            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                if (closed || version != drawingVersion) return;
                // The drawing stays as it is on display.
                additions = placedAdditions;
                additionHistory.Clear();
                joining.Clear();
                NotifyAdditions();
                SetOutcome(Strings.CadImportBlockedTitle, Strings.CadImportBlockError, CadImportTone.Error);
            });
        }
    }

    // What the user selected, decided and visited stays. Only what belongs to a removed element goes.
    private void Publish(RawCadDocument file, ImmutableArray<RawEntity> added)
    {
        int first = FirstAddition(file);
        var present = added.Select(entity => new ImportEntityId(entity.Id)).ToHashSet();
        selected.RemoveWhere(IsGone);
        selected.UnionWith(joining);
        joining.Clear();
        KeepOuterSelected();
        foreach (var pair in gapDecisions.Keys.Where(pair => IsGone(pair.Item1.Segment) || IsGone(pair.Item2.Segment)).ToArray())
            gapDecisions.Remove(pair);
        ForgetGaps();
        ForgetPlaces(IsGone);
        Notify(nameof(Geometry));
        SelectionChanged();

        bool IsGone(ImportEntityId id) => id.Entity.Value >= first && !present.Contains(CadContourSelection.EntityOf(id));
    }

    // A place at an element that no longer exists cannot be visited. What is still wrong there is found again.
    private void ForgetPlaces(Func<ImportEntityId, bool> gone)
    {
        var kept = problems.RemoveAll(place => place.Elements.Any(gone));
        if (kept.Length == problems.Length) return;
        bool visited = CurrentProblem is { } current && !kept.Contains(current);
        problemIndex = visited || problems.IsEmpty ? 0 : Math.Max(0, kept.IndexOf(problems[problemIndex]));
        problems = kept;
        if (visited)
        {
            // The note goes on to a place that is still open, and the tool stays the one the user is working with.
            var tool = _mode;
            if (kept.IsEmpty) CloseReview();
            if (tool is CadImportTool.Line or CadImportTool.Arc && !IsDrawing) SetMode(tool);
            showFirstProblem = following;
        }
        NotifyProblems();
    }
}
