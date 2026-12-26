using System.Collections.Immutable;
using Avalonia;
using SpanDraft.Desktop.Resources;
using SpanDraft.Import;

namespace SpanDraft.Desktop.ViewModels;

/// <summary>
/// Lines and arcs the user adds to complete a contour. They join a copy of the drawing that was read as ordinary entities,
/// so the preparation examines them like all others. The file itself never changes.
/// </summary>
public sealed partial class CadImportWorkspaceViewModel
{
    private ImmutableArray<RawEntity> placedAdditions = [];
    // The entities of the file come first and are always there.
    private int firstAddition;
    private int additionCount;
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

    private void CreateDrawingCommands()
    {
        LineModeCommand = new ActionCommand(() => SetMode(CadImportTool.Line), () => HasDrawing);
        ArcModeCommand = new ActionCommand(() => SetMode(CadImportTool.Arc), () => HasDrawing);
        CreateGapCommands();
    }

    public bool IsLineMode => _mode == CadImportTool.Line;
    public bool IsArcMode => _mode == CadImportTool.Arc;
    /// <summary>Whether a click in the drawing sets a point instead of selecting.</summary>
    public bool IsDrawing => IsLineMode || IsArcMode;

    /// <summary>Changes when another drawing is shown. An addition changes the geometry, but not the drawing.</summary>
    internal int DrawingRevision { get; private set; }
    internal IReadOnlySet<ImportEntityId> AddedEntities => additions.Select(entity => new ImportEntityId(entity.Id)).ToHashSet();
    public bool HasAdditions => !additions.IsEmpty;
    public string AdditionsText => additions.IsEmpty ? "" : Format(Strings.CadImportAdditions, AddedParts);
    private string AddedParts => string.Join(" · ", new[]
    {
        (Number: additions.Count(entity => entity.Geometry is RawLine), One: Strings.CadImportAddedLineOne, Many: Strings.CadImportAddedLineMany),
        (Number: additions.Count(entity => entity.Geometry is RawPolyline), One: Strings.CadImportAddedArcOne, Many: Strings.CadImportAddedArcMany),
    }.Where(kind => kind.Number > 0).Select(kind => Count(kind.Number, kind.One, kind.Many)));

    /// <summary>The element being drawn with the current position of the pointer.</summary>
    internal CadSketch? Sketch { get => _sketch; private set => Set(ref _sketch, value); }
    /// <summary>The point the next click sets, for the label at the pointer.</summary>
    public string? SketchStep => IsAligning ? Strings.CadImportPickEdge : IsMeasuring ? MeasureStep : !IsDrawing ? null : (picked.Count switch
    {
        0 => Strings.CadImportSketchStart,
        1 => Strings.CadImportSketchEnd,
        _ => Strings.CadImportSketchCurvature,
    }) + (SketchMeasure is null ? "" : " ·");
    /// <summary>The length or the radius a click would give the element, measured at the point taken over.</summary>
    public string? SketchMeasure { get => IsMeasuring ? MeasuredText : drawnMeasure; private set => drawnMeasure = value; }
    private string? drawnMeasure;

    private void NotifySketch()
    {
        Notify(nameof(SketchStep)); Notify(nameof(SketchMeasure));
        UndoCommand.Refresh(); RedoCommand.Refresh();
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
        var (kind, point, guides) = Target(at, radius, straight);
        Show(picked.Count == 0 ? [] : [ToPoint(picked[0]), ToPoint(point)], kind == CadSnapKind.None ? null : point, kind,
            picked.Count == 0 ? null : Measured(Point.Distance(ToPoint(picked[0]), ToPoint(point))), guides);

        void Show(Point[] points, PlacedPoint? marker, CadSnapKind snap, string? measure, PlacedPoint[]? guides = null)
        {
            Sketch = new(points, marker, snap) { Guides = [.. (guides ?? []).Select(ToPoint)] };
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
            if (!EndCurvature()) CancelSketch();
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
        toolBeforeCurvature = null;
        picked.Clear();
        SketchMeasure = null;
        Sketch = null;
        NotifySketch();
        return started;
    }

    /// <summary>Takes back the point set last, or else the last completed correction. Returns whether there was one.</summary>
    internal bool Undo()
    {
        if (EndCurvature()) return true;
        if (picked.Count > 0)
        {
            picked.RemoveAt(picked.Count - 1);
            SketchMeasure = null;
            Sketch = picked.Count == 0 ? null : new([ToPoint(picked[0])], null, CadSnapKind.None);
            NotifySketch();
            return true;
        }
        return UndoEdit();
    }

    /// <summary>Makes the correction taken back last again. The points of an element being drawn stay as they are.</summary>
    internal bool Redo() => picked.Count == 0 && RedoEdit();

    /// <summary>One step back from drawing: first the points set so far, then the tool. Measuring ends in the same steps, and levelling an edge with the tool.</summary>
    internal bool LeaveDrawing()
    {
        if (IsMeasuring && DropMeasure()) return true;
        if (Interrupts(_mode)) { SetMode(interrupted); return true; }
        if (EndCurvature()) return true;
        if (CancelSketch()) return true;
        if (!IsDrawing) return false;
        SetMode(IsReviewOpen ? CadImportTool.Element : modeBeforeDrawing);
        return true;
    }

    private static Point ToPoint(PlacedPoint point) => new(point.X, point.Y);

    // Points of the drawing come first. Only where there is none, the corner counts in which open lines would meet.
    private (CadSnapKind Kind, PlacedPoint Point, PlacedPoint[] Guides) Target(Point at, double radius, bool straight)
    {
        var found = Targets()?.Find(at, radius, node => node.Endpoints.Count(IsChosen) == 1);
        PlacedPoint[] guides = [];
        if (found is null && Targets()?.Corner(at, radius, end => selected.Count == 0 || IsChosen(end)) is { } corner)
            (found, guides) = ((CadSnapKind.Corner, corner.Point), [corner.First, corner.Second]);
        var point = found?.Point ?? new(at.X, at.Y, picked.Count > 0 ? picked[0].Z : Targets()?.Height ?? 0);
        if (!straight || picked.Count != 1) return (found?.Kind ?? CadSnapKind.None, point, guides);
        // The position decides the direction, and the point taken over still decides how far it goes.
        var start = picked[0];
        // Level and upright are the directions of the screen, however the drawing is turned.
        Point origin = Pose.ToShown(ToPoint(start)), pointer = Pose.ToShown(at), target = Pose.ToShown(ToPoint(point));
        var shown = Math.Abs(pointer.X - origin.X) >= Math.Abs(pointer.Y - origin.Y) ? target.WithY(origin.Y) : target.WithX(origin.X);
        // A point taken over that lies in this direction already keeps its exact coordinates.
        if (Point.Distance(shown, target) <= radius * 1e-9) return (found?.Kind ?? CadSnapKind.None, point with { Z = start.Z }, guides);
        var level = Pose.ToDrawing(shown);
        return (CadSnapKind.None, new(level.X, level.Y, start.Z), []);

        bool IsChosen(ImportEndpointId end) => selected.Contains(CadContourSelection.EntityOf(end.Segment));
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

    // Elements that close one gap together are one step.
    private void Add(params RawGeometry[] elements)
    {
        if (read?.Document is null || ActiveSpace is not { } space) return;
        var added = elements.Select(geometry => new RawEntity(new(firstAddition + additionCount++), space, null, RawEntityRole.Drawing, new("SPANDRAFT"), RawSupport.Extracted,
            null, null, RawField<bool>.Stored(false), new(RawLineTypeMode.ByLayer, null, null, 1), geometry)).ToArray();
        Correct(additions.AddRange(added), select: CompletesChoice ? [.. added.Select(entity => new ImportEntityId(entity.Id))] : []);
    }

    private ImmutableArray<RawEntity> WithoutAdditions(IEnumerable<ImportEntityId> entities)
    {
        var removed = entities.ToHashSet();
        return additions.RemoveAll(entity => removed.Contains(new(entity.Id)));
    }

    private void DropEdits()
    {
        DrawingRevision++;
        additions = placedAdditions = [];
        gapDecisions = NoDecisions;
        history = undone = [];
        poses = NoPoses;
        unplaced = null;
        additionCount = 0;
        joining.Clear();
        picks = [];
        ForgetAreas();
        CancelSketch();
        if (Interrupts(_mode)) SetMode(interrupted);
        if (IsDrawing) SetMode(modeBeforeDrawing);
        NotifyEdits();
        Notify(nameof(Pose));
    }

    // Until the drawing is placed again, the old one stays complete on display.
    private Task PlaceAsync()
    {
        var (file, added, drawing) = (read!.Document!, additions, DrawingRevision);
        placing = added;
        var document = added.IsEmpty ? file : file with
        {
            Entities = file.Entities.AddRange(added),
            Blocks = [.. file.Blocks.Select(block => added.Any(entity => entity.Block == block.Id)
                ? block with { Entities = block.Entities.AddRange(added.Where(entity => entity.Block == block.Id).Select(entity => entity.Id)) } : block)],
        };
        return RunInBackground(CadImportWork.Place, Strings.CadImportPhasePlace, () => drawing == DrawingRevision && Same(added, additions),
            (token, _) => Place(document, token), placed =>
            {
                (session, geometry, spaces) = placed;
                placedAdditions = added;
                unplaced = null;
                ForgetGaps();
                Publish(added);
            });
    }

    // What the user selected, decided and visited stays. Only what belongs to a removed element goes.
    private void Publish(ImmutableArray<RawEntity> added)
    {
        var present = added.Select(entity => new ImportEntityId(entity.Id)).ToHashSet();
        selected.RemoveWhere(IsGone);
        selected.UnionWith(joining);
        joining.Clear();
        // An earlier state in the history keeps them, because the element can come back.
        gapDecisions = gapDecisions.RemoveRange(gapDecisions.Keys.Where(pair => IsGone(pair.Item1.Segment) || IsGone(pair.Item2.Segment)));
        ForgetGaps();
        ForgetPlaces(IsGone);
        // What was measured may be gone.
        DropMeasure();
        Notify(nameof(Geometry));
        // The user may have asked for a preparation meanwhile, also before the first round.
        bool requested = queued;
        SelectionChanged();
        queued |= requested;

        bool IsGone(ImportEntityId id) => IsAddition(id) && !present.Contains(CadContourSelection.EntityOf(id));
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
            var tool = Tool;
            if (kept.IsEmpty) CloseReview();
            if (Draws(tool) && !Draws(Tool)) ChangeTool(tool);
            showFirstProblem = following;
        }
        NotifyProblems();
    }
}
