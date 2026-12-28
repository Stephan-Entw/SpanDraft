using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using SpanDraft.Desktop.ViewModels;
using SpanDraft.Import;

namespace SpanDraft.Desktop;

/// <summary>
/// Original CAD drawing with zoom, pan, click and area selection. The canvas reports hits by placed entity and
/// curve identity; the workspace decides what a hit selects and supplies the selection to display.
/// </summary>
public sealed class CadPreviewCanvas : Control
{
    /// <param name="Points">The curve as it is drawn, in the coordinates of the drawing.</param>
    /// <param name="IsStraight">Whether the curve is a straight line of the drawing, which can be levelled.</param>
    /// <param name="Conic">The exact curve of an arc, a circle or an ellipse.</param>
    internal sealed record Stroke(ImportEntityId Entity, ImportEntityId Curve, RawBlockId Space, Point[] Points, bool IsStraight = false, PlacedConic? Conic = null);
    private const double ZoomStep = 1.25;
    private IReadOnlyList<Stroke> strokes = [];
    private double zoom = 1;
    private Vector offset;
    private Point? dragStart;
    private Point dragCurrent;
    private bool panning;
    private bool fitPending = true;
    // What the visible area was fitted to. It ends when the user chooses a view of their own or a place is shown.
    private enum Fitted { Nothing, Drawing, Section }
    private Fitted fitted;
    // The finished section was turned or the size has changed since it was fitted.
    private bool sectionMoved;

    public CadPreviewCanvas() { ClipToBounds = true; Focusable = true; }

    internal RawBlockId? Space { get; set; }
    internal IReadOnlySet<ImportEntityId> Selected { get; set; } = new HashSet<ImportEntityId>();
    internal IReadOnlyList<PlacedPoint> OpenNodes { get; set; } = [];
    /// <summary>Those of the open ends that wait for a decision. They are drawn as rings, the others as dots.</summary>
    internal IReadOnlyList<PlacedPoint> DecisionNodes { get; set; } = [];
    /// <summary>The open ends belong to a selection that is not finished. They are drawn quietly.</summary>
    internal bool EndsAreExpected { get; set; }
    /// <summary>The place the user is being shown: its elements are emphasized and its points circled.</summary>
    internal CadImportProblem? Focused { get; set; }
    /// <summary>All places of the running round. Open ones are marked as problems, solved ones quietly.</summary>
    internal IReadOnlyList<CadImportProblem> Places { get; set; } = [];
    /// <summary>Elements that are not part of the file. They are drawn with dashes.</summary>
    internal IReadOnlySet<ImportEntityId> Added { get; set; } = new HashSet<ImportEntityId>();
    private IReadOnlyList<CadCorrection> corrections = [];
    /// <summary>What the preparation has corrected by itself. It is marked with small diamonds, unlike everything that needs attention.</summary>
    internal IReadOnlyList<CadCorrection> Corrections
    {
        get => corrections;
        set
        {
            if (ReferenceEquals(corrections, value)) return;
            (corrections, marks) = (value, null);
            InvalidateVisual();
            SeekCorrection(correctionPointer);
        }
    }
    /// <summary>What a way to close a gap would add. It is drawn with dashes.</summary>
    internal IReadOnlyList<Point> GapPreview { get; set; } = [];
    /// <summary>What is being drawn at the moment.</summary>
    internal CadSketch? Sketch { get; set; }
    private bool drawingTool;
    /// <summary>With a drawing tool a click sets a point instead of hitting an element.</summary>
    internal bool IsDrawing
    {
        get => drawingTool;
        set
        {
            if (drawingTool == value) return;
            drawingTool = value;
            PointerAt = null;
            SeekCorrection(null);
            Cursor = value ? new Cursor(StandardCursorType.Cross) : null;
        }
    }
    private bool aligning;
    /// <summary>With the tool for levelling a click picks a straight line of the drawing.</summary>
    internal bool IsAligning
    {
        get => aligning;
        set
        {
            if (aligning == value) return;
            aligning = value;
            (PointerAt, Edge) = (null, null);
            SeekCorrection(null);
            // The tool that was active before keeps its own pointer.
            Cursor = drawingTool ? new Cursor(StandardCursorType.Cross) : null;
        }
    }
    private bool measuring;
    /// <summary>With a measuring tool a click measures at the elements of the drawing.</summary>
    internal bool IsMeasuring
    {
        get => measuring;
        set
        {
            if (measuring == value) return;
            measuring = value;
            PointerAt = null;
            SeekCorrection(null);
            Cursor = value || drawingTool ? new Cursor(StandardCursorType.Cross) : null;
        }
    }
    /// <summary>What is measured at the moment.</summary>
    internal IReadOnlyList<CadMeasure> Measures { get; set; } = [];
    /// <summary>The pointer has moved to a position, or clicks there, while measuring. Both come in drawing coordinates, with the reach.</summary>
    internal event Action<Point, double>? MeasureSought;
    internal event Action<Point, double>? MeasurePicked;
    /// <summary>The straight line a click would pick.</summary>
    internal Stroke? Edge { get; private set; }
    private CadDrawingPose pose = CadDrawingPose.Original;
    /// <summary>
    /// How the drawing is turned and mirrored. Zoom and the visible area stay the same when it changes, unless they show the
    /// finished section: <see cref="FollowSection"/>.
    /// </summary>
    internal CadDrawingPose Pose
    {
        get => pose;
        set
        {
            if (ReferenceEquals(pose, value)) return;
            pose = value;
            sectionMoved = true;
            if (!fitPending) ShowView();
        }
    }
    /// <summary>The extent of the finished section as it is shown, or null while there is none. Supplied by the hosting view.</summary>
    internal Func<PreviewBounds?>? Section { get; set; }
    /// <summary>The middle of the visible area, in the coordinates in which the drawing is shown.</summary>
    internal Point VisibleCentre => new((Bounds.Width / 2 - offset.X) / zoom, (offset.Y - Bounds.Height / 2) / zoom);
    internal double Zoom => zoom;
    internal Vector Offset => offset;

    /// <summary>A click hit the given placed entity through the given curve.</summary>
    internal event Action<ImportEntityId, ImportEntityId>? ElementClicked;
    /// <summary>
    /// Offers a click to the areas of the drawing first, with its position and the line within reach. Returns whether it meant an
    /// area. Otherwise it hits the line.
    /// </summary>
    internal Func<Point, ImportEntityId?, bool>? AreaPicked { get; set; }
    /// <summary>The pointer moves over the drawing, or has left it, while a click selects.</summary>
    internal Action<Point?, ImportEntityId?>? AreaHovered { get; set; }
    /// <summary>What is filled as material.</summary>
    internal IReadOnlyList<CadProfileArea> Material { get; set; } = [];
    /// <summary>The area a click would fill. It is drawn fainter than the material.</summary>
    internal CadProfileArea? HoveredArea { get; set; }
    /// <summary>An area drag touched the given visible entities.</summary>
    internal event Action<IReadOnlyList<ImportEntityId>>? AreaSelected;
    internal event Action? ClearRequested;
    /// <summary>A position while drawing, in drawing coordinates, with the distance for taking over points and whether to draw straight.</summary>
    internal delegate void DrawingInput(Point at, double radius, bool straight);
    internal event DrawingInput? Hovered;
    internal event DrawingInput? Picked;
    internal event Action? HoverEnded;
    /// <summary>A straight line was picked for levelling.</summary>
    internal event Action<Stroke>? EdgePicked;
    /// <summary>The pointer has moved while a line is being picked for levelling.</summary>
    internal event Action? EdgeSought;
    /// <summary>Where the pointer is while drawing or picking a line, or null while it is outside or moves the drawing.</summary>
    internal Point? PointerAt { get; private set; }
    private bool straight;
    /// <summary>The distance on the screen within which a point of the drawing is taken over.</summary>
    internal const double SnapDistance = 10;
    /// <summary>The visible part of the drawing has moved, so that whatever is attached to a point of it has to follow.</summary>
    internal event Action? ViewChanged;
    /// <summary>The height below a located place that stays free for the note beside it.</summary>
    internal const double NoteRoom = 176;

    internal readonly record struct PreviewBounds(double MinX, double MinY, double MaxX, double MaxY)
    {
        internal PreviewBounds Union(PreviewBounds other) => new(
            Math.Min(MinX, other.MinX), Math.Min(MinY, other.MinY), Math.Max(MaxX, other.MaxX), Math.Max(MaxY, other.MaxY));
    }

    internal sealed record Geometry(IReadOnlyList<Stroke> Strokes,
        IReadOnlyDictionary<ImportEntityId, (RawBlockId Space, PreviewBounds Bounds)> EntityBounds, string[] Diagnostics)
    {
        /// <summary>The drawing-unit extent of the given entities, or null when it is empty or spans drawing spaces.</summary>
        internal PreviewBounds? BoundsOf(IEnumerable<ImportEntityId> entities)
        {
            PreviewBounds? extent = null;
            RawBlockId? space = null;
            foreach (var id in entities)
            {
                if (!EntityBounds.TryGetValue(id, out var entry) || (space is { } selectedSpace && selectedSpace != entry.Space))
                    return null;
                space = entry.Space;
                extent = extent?.Union(entry.Bounds) ?? entry.Bounds;
            }
            return extent;
        }

        private ILookup<ImportEntityId, Stroke>? strokesOf;

        /// <summary>The extent of the given entities as they are shown, or null when it is empty or spans drawing spaces.</summary>
        internal PreviewBounds? BoundsOf(IEnumerable<ImportEntityId> entities, CadDrawingPose pose)
        {
            var ids = entities as IReadOnlyCollection<ImportEntityId> ?? [.. entities];
            // Without a turn the extents are known already. They also tell whether all entities lie in one space.
            var known = BoundsOf(ids);
            if (known is null || pose.IsOriginal) return known;
            strokesOf ??= Strokes.ToLookup(stroke => stroke.Entity);
            PreviewBounds? extent = null;
            foreach (var stroke in ids.SelectMany(id => strokesOf[id]))
                if (pose.BoundsOf(stroke) is { } bounds) extent = extent?.Union(bounds) ?? bounds;
            return extent ?? known;
        }

        internal IEnumerable<RawBlockId> Spaces => Strokes.Select(stroke => stroke.Space).Distinct();
    }

    internal static Geometry PrepareGeometry(CadPlacementResult placement, CadCurveDerivationResult curves, CancellationToken token)
    {
        var prepared = new List<Stroke>();
        foreach (var c in placement.Curves)
        {
            token.ThrowIfCancellationRequested();
            Point[] points = c switch
            {
                PlacedLine l => [ToPoint(l.Start), ToPoint(l.End)],
                PlacedConic conic => Enumerable.Range(0, 97).Select(i => ToPoint(conic.PointAt(conic.StartParameter + conic.Sweep * i / 96))).ToArray(),
                _ => []
            };
            if (points.Length > 0)
                prepared.Add(new(c.Entity.Id, c.Id, c.Entity.Space, points, c is PlacedLine { IsDegenerate: false } && points[0] != points[1], c as PlacedConic));
        }
        foreach (var a in curves.Approximations)
        {
            token.ThrowIfCancellationRequested();
            prepared.Add(new(a.Entity.Id, a.Id, a.Entity.Space, a.Nodes.Select(ToPoint).ToArray()));
        }
        var bounds = new Dictionary<ImportEntityId, (RawBlockId Space, PreviewBounds Bounds)>();
        foreach (var stroke in prepared)
        {
            token.ThrowIfCancellationRequested();
            if (CadDrawingPose.Original.BoundsOf(stroke) is { } value)
                bounds[stroke.Entity] = (stroke.Space, bounds.TryGetValue(stroke.Entity, out var existing) ? existing.Bounds.Union(value) : value);
        }
        return new(prepared, bounds, curves.Diagnostics.Select(d => $"Curve {d.Issue}: {d.Description}").ToArray());
    }

    /// <param name="geometry">The elements to display.</param>
    /// <param name="keepView">The same drawing with other additions: the user goes on working at the same place.</param>
    internal void SetGeometry(Geometry? geometry, bool keepView = false)
    {
        strokes = geometry?.Strokes ?? [];
        // The line under the pointer belongs to the earlier drawing.
        Edge = null;
        if (keepView && !fitPending) { ShowView(); return; }
        fitPending = true;
        Fit();
    }

    /// <summary>Where the texts and dimensions of a drawing space are. The drawing does not show them.</summary>
    internal static Point[] Labels(RawCadDocument document, CadPlacementResult placement, RawBlockId space)
    {
        // The attributes of a block reference are placed with it and not on their own.
        var attributes = document.Entities.Where(entity => entity.Parent is not null).ToLookup(entity => entity.Parent!.Value);
        return [.. placement.Entities.Where(entity => entity.Space == space).SelectMany(entity => attributes[entity.Source.Id].Prepend(entity.Source)
            .Select(LabelOf).OfType<RawPoint>().Select(at => ToPoint(entity.Placement.TransformPoint(at))))];
    }

    // The plane of a text is left out: its position only tells a sheet from a profile.
    private static RawPoint? LabelOf(RawEntity entity) => entity switch
    {
        { Role: RawEntityRole.AttributeDefinition } => null,
        { Geometry: RawDimension dimension } => dimension.TextPoint,
        { Geometry: RawAttribute attribute } => attribute.InsertionPoint,
        { Geometry: RawUnsupported { SourceType: "TEXT" or "MTEXT" }, Location: { } location } => location.Point,
        _ => null
    };

    private static Point ToPoint(PlacedPoint p) => new(p.X, p.Y);
    private IEnumerable<Stroke> Visible => strokes.Where(s => Space is null || s.Space == Space);
    /// <summary>The height of the upper part of the drawing, in whose middle a located place is shown.</summary>
    internal double PlaceHeight => Math.Max(Bounds.Height - NoteRoom, Bounds.Height / 2);

    private void ShowView()
    {
        InvalidateVisual();
        HoverAgain();
        SeekCorrection(correctionPointer);
        ViewChanged?.Invoke();
    }

    /// <summary>The pointer rests while the drawing below it or the element being drawn has changed.</summary>
    internal void HoverAgain()
    {
        if (PointerAt is not { } at) return;
        if (IsDrawing) Hovered?.Invoke(Drawing(at), SnapDistance / zoom, straight);
        else if (IsAligning) Seek(at);
        else if (IsMeasuring) SeekMeasure(at);
    }

    /// <summary>What a note must not cover: the whole loose element, or the marked points with their rings.</summary>
    /// <param name="place">The place with its points in the coordinates of the drawing.</param>
    /// <param name="elements">The extent of its elements as they are shown.</param>
    internal Rect? ScreenOf(CadImportProblem place, PreviewBounds? elements)
    {
        const double ring = 14;
        if (elements is { } bounds && (place.Points.Length == 0 || place.Kind == CadImportProblemKind.Loose))
            return new Rect(View(new(bounds.MinX, bounds.MaxY)), View(new(bounds.MaxX, bounds.MinY))).Inflate(place.Points.Length == 0 ? 0 : ring);
        if (place.Points.Length == 0) return null;
        var points = place.Points.Select(p => Screen(ToPoint(p))).ToArray();
        return new Rect(new Point(points.Min(p => p.X), points.Min(p => p.Y)), new Point(points.Max(p => p.X), points.Max(p => p.Y))).Inflate(ring);
    }

    // The drawing as it is shown, and from there the screen.
    private Point View(Point shown) => new(shown.X * zoom + offset.X, -shown.Y * zoom + offset.Y);

    /// <summary>The position on the canvas of a point of the drawing.</summary>
    internal Point Screen(Point drawing) => View(pose.ToShown(drawing));

    private Point Drawing(Point p) => pose.ToDrawing(new((p.X - offset.X) / zoom, (offset.Y - p.Y) / zoom));

    private Point[] ShownPoints() => [.. Visible.SelectMany(s => s.Points).Where(p => double.IsFinite(p.X) && double.IsFinite(p.Y)).Select(pose.ToShown)];

    /// <summary>Shows the whole drawing.</summary>
    public void Fit()
    {
        var pts = ShownPoints();
        if (pts.Length == 0 || Bounds.Width <= 0 || Bounds.Height <= 0) { InvalidateVisual(); return; }
        fitPending = false;
        fitted = Fitted.Drawing;
        FitTo(new(pts.Min(p => p.X), pts.Min(p => p.Y), pts.Max(p => p.X), pts.Max(p => p.Y)), FitSide, FitEdge);
    }

    /// <summary>Shows the finished section with a margin around it. The rest of the drawing may lie outside.</summary>
    internal void FitSection()
    {
        fitted = Fitted.Section;
        sectionMoved = true;
        FollowSection();
    }

    /// <summary>
    /// Keeps the finished section completely visible after it was turned, as long as the user has not chosen another view. Other
    /// changes leave the view alone, and without a finished section it waits for the next one.
    /// </summary>
    internal void FollowSection()
    {
        if (fitted != Fitted.Section || !sectionMoved || Bounds.Width <= 0 || Bounds.Height <= 0 || Section?.Invoke() is not { } section) return;
        fitPending = sectionMoved = false;
        FitTo(section, Math.Max(FitSide, Bounds.Width * SectionMargin), Math.Max(FitEdge, Bounds.Height * SectionMargin));
    }

    private const double FitSide = 32, FitEdge = 32;
    /// <summary>The part of the visible area that stays free on each side of the finished section.</summary>
    internal const double SectionMargin = .12;

    private void FitTo(PreviewBounds extent, double side, double edge)
    {
        zoom = Math.Min(Math.Max(1, Bounds.Width - 2 * side) / Math.Max(extent.MaxX - extent.MinX, 1e-9), Math.Max(1, Bounds.Height - 2 * edge) / Math.Max(extent.MaxY - extent.MinY, 1e-9));
        offset = new(Bounds.Width / 2 - (extent.MinX + extent.MaxX) / 2 * zoom, Bounds.Height / 2 + (extent.MinY + extent.MaxY) / 2 * zoom);
        ShowView();
    }

    /// <summary>
    /// Shows the given place in the middle of the upper part of the drawing, with room for its note below. A place is shown
    /// completely and as large as that allows, but with at least a quarter of the selection around it, so that it can be
    /// recognised in the section, or closer until a small gap becomes visible. A place without points shows its elements.
    /// </summary>
    /// <param name="place">The place with its points in the coordinates of the drawing.</param>
    /// <param name="elements">The extent of its elements as they are shown.</param>
    /// <param name="selection">The extent of the selection as it is shown.</param>
    internal void Show(CadImportProblem place, PreviewBounds? elements, PreviewBounds? selection)
    {
        if (Bounds.Width <= 0 || Bounds.Height <= 0) return;
        var pts = ShownPoints();
        if (pts.Length == 0) return;
        double drawing = Math.Max(pts.Max(p => p.X) - pts.Min(p => p.X), pts.Max(p => p.Y) - pts.Min(p => p.Y));
        double least = (selection is { } s ? Math.Max(s.MaxX - s.MinX, s.MaxY - s.MinY) : drawing) / 4;
        PreviewBounds extent;
        if (place.Points.Length > 0 && place.Kind != CadImportProblemKind.Loose)
        {
            var points = place.Points.Select(p => pose.ToShown(ToPoint(p))).ToArray();
            extent = new(points.Min(p => p.X), points.Min(p => p.Y), points.Max(p => p.X), points.Max(p => p.Y));
            // A gap too small to see at a useful zoom keeps the overview: the ring marks it.
            if (place.Gap is { } gap && gap * 40 > least / 50) least = Math.Min(gap * 40, least);
        }
        else if (elements is { } bounds)
        {
            extent = bounds;
            if (place.Kind != CadImportProblemKind.Loose) least = 0;
        }
        else return;
        // Each direction counts for itself: a long level line needs the width of the drawing, not its height.
        var centre = new Point((extent.MinX + extent.MaxX) / 2, (extent.MinY + extent.MaxY) / 2);
        double width = Math.Max((extent.MaxX - extent.MinX) * 1.3, least), height = Math.Max((extent.MaxY - extent.MinY) * 1.3, least);
        double smallest = Math.Max(drawing, 1e-9) * 1e-6;
        zoom = Math.Min(Bounds.Width / Math.Max(width, smallest), PlaceHeight / Math.Max(height, smallest));
        offset = new(Bounds.Width / 2 - centre.X * zoom, PlaceHeight / 2 + centre.Y * zoom);
        fitPending = false;
        fitted = Fitted.Nothing;
        ShowView();
    }

    /// <summary>Zooms about the centre of the visible area.</summary>
    public void ZoomBy(bool enlarge) => ZoomAt(new Point(Bounds.Width / 2, Bounds.Height / 2), enlarge ? ZoomStep : 1 / ZoomStep);

    private void ZoomAt(Point p, double factor)
    {
        fitted = Fitted.Nothing;
        zoom *= factor;
        offset = new(p.X - (p.X - offset.X) * factor, p.Y - (p.Y - offset.Y) * factor);
        ShowView();
    }

    // A drawing or a finished section shown as a whole stays whole when the size changes, such as when the result column appears.
    // A view the user has chosen keeps its zoom and the drawing point at the centre of the visible area.
    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        if (fitted == Fitted.Section)
        {
            sectionMoved = true;
            FollowSection();
            if (!sectionMoved) return;
        }
        if (fitPending || fitted == Fitted.Drawing) { Fit(); return; }
        if (e.PreviousSize.Width > 0 && e.PreviousSize.Height > 0)
        {
            offset += new Vector(e.NewSize.Width - e.PreviousSize.Width, e.NewSize.Height - e.PreviousSize.Height) / 2;
            ShowView();
        }
    }

    private IBrush Brush(string key, IBrush fallback) =>
        this.TryFindResource(key, ActualThemeVariant, out var value) && value is IBrush brush ? brush : fallback;

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        context.DrawRectangle(Brush("CanvasBackground", Brushes.White), null, new Rect(Bounds.Size));
        var accent = Brush("Accent", Brushes.RoyalBlue);
        var material = Brush("AccentSubtle", Brushes.LightSteelBlue);
        foreach (var area in Material) DrawArea(context, material, area);
        if (HoveredArea is { } hovered)
            using (context.PushOpacity(.5)) DrawArea(context, material, hovered);
        var normal = new Pen(Brush("TextPrimary", Brushes.Black), 1);
        // Once material is selected, everything else is drawn as secondary context.
        var context1 = Selected.Count == 0 ? normal : new Pen(Brush("TextMuted", Brushes.Gray), 1);
        var selected = new Pen(accent, 2);
        var visible = Visible.ToArray();
        foreach (var pass in new[] { false, true })
            foreach (var s in visible.Where(s => Selected.Contains(s.Entity) == pass))
            {
                var pen = pass ? selected : context1;
                if (Added.Contains(s.Entity)) DrawPath(context, new Pen(pen.Brush, pen.Thickness, new DashStyle([5, 2], 0)), s.Points);
                else for (int i = 1; i < s.Points.Length; i++) context.DrawLine(pen, Screen(s.Points[i - 1]), Screen(s.Points[i]));
            }
        var error = Brush("Error", Brushes.OrangeRed);
        var quiet = Brush("TextSecondary", Brushes.Gray);
        // A deselected element shows by itself that it is solved. The other solved places keep a quiet ring, so that they can be found again. Every open one stays marked, also when another is shown.
        foreach (var solved in Places.Where(p => p is { IsSolved: true, Kind: not CadImportProblemKind.Loose } && !ReferenceEquals(p, Focused)))
            foreach (var node in solved.Points) context.DrawEllipse(null, new Pen(quiet, 1), Screen(ToPoint(node)), 6, 6);
        var canvas = Brush("CanvasBackground", Brushes.White);
        var undecided = DecisionNodes.ToHashSet();
        var corrected = new Pen(Brush("AccentPressed", Brushes.Navy), 1.25);
        foreach (var mark in Marks)
        {
            var at = Screen(ToPoint(mark[0].At));
            double half = ReferenceEquals(mark, HoveredCorrection) ? MarkSize + 1.5 : MarkSize;
            context.DrawGeometry(canvas, corrected, new PolylineGeometry([at + new Vector(0, -half), at + new Vector(half, 0), at + new Vector(0, half), at + new Vector(-half, 0)], true));
        }
        foreach (var node in OpenNodes) DrawOpen(node, undecided.Contains(node), EndsAreExpected ? quiet : error);
        foreach (var open in Places.Where(p => !p.IsSolved))
        {
            foreach (var node in open.Points) DrawOpen(node, open.NeedsDecision, error);
            if (open.Kind is CadImportProblemKind.Element or CadImportProblemKind.Loose) DrawElements(context, open, new Pen(error, 2));
        }
        if (Focused is { } place)
        {
            var mark = place.IsSolved ? quiet : Places.Any(p => ReferenceEquals(p, place)) ? error : Brush("AccentPressed", Brushes.Navy);
            // A loose element is the problem as a whole, so its ends need no rings.
            bool loose = place.Kind == CadImportProblemKind.Loose;
            if (!place.IsSolved || loose) DrawElements(context, place, new Pen(mark, place.IsSolved ? 2 : 3.5));
            foreach (var node in loose ? [] : place.Points) context.DrawEllipse(null, new Pen(mark, 2), Screen(ToPoint(node)), 12, 12);
        }
        DrawPath(context, new Pen(accent, 2.5, new DashStyle([4, 2.5], 0)), GapPreview);
        if (IsDrawing && Sketch is { } sketch) DrawSketch(context, sketch, accent);
        foreach (var measure in IsMeasuring ? Measures : []) DrawMeasure(context, measure, accent);
        if (Edge is { } edge) context.DrawLine(new Pen(accent, 4, lineCap: PenLineCap.Round), Screen(edge.Points[0]), Screen(edge.Points[1]));
        if (dragStart is { } start && !panning && !IsDrawing && !IsAligning && !IsMeasuring)
            context.DrawRectangle(null, new Pen(accent, 1, new DashStyle([4, 3], 0)), new Rect(start, dragCurrent));

        void DrawOpen(PlacedPoint node, bool decision, IBrush color) =>
            context.DrawEllipse(decision ? canvas : color, decision ? new Pen(color, 2) : null, Screen(ToPoint(node)), decision ? 5 : 4, decision ? 5 : 4);
    }

    private void DrawArea(DrawingContext context, IBrush brush, CadProfileArea area)
    {
        var shape = new StreamGeometry();
        using (var path = shape.Open())
        {
            path.SetFillRule(FillRule.EvenOdd);
            foreach (var line in area.Voids.Prepend(area.Outline))
            {
                path.BeginFigure(Screen(line[0]), true);
                for (int i = 1; i < line.Length; i++) path.LineTo(Screen(line[i]));
                path.EndFigure(true);
            }
        }
        context.DrawGeometry(brush, null, shape);
    }

    // One path for the whole curve: the dashes run through instead of starting again at every point.
    private void DrawPath(DrawingContext context, IPen pen, IReadOnlyList<Point> points)
    {
        if (points.Count < 2) return;
        var path = new StreamGeometry();
        using (var line = path.Open())
        {
            line.BeginFigure(Screen(points[0]), false);
            for (int i = 1; i < points.Count; i++) line.LineTo(Screen(points[i]));
            line.EndFigure(false);
        }
        context.DrawGeometry(null, pen, path);
    }

    private void DrawSketch(DrawingContext context, CadSketch sketch, IBrush accent)
    {
        DrawPath(context, new Pen(accent, 2), sketch.Points);
        if (sketch.Points.Length > 0) context.DrawEllipse(accent, null, Screen(sketch.Points[0]), 3.5, 3.5);
        if (sketch.Marker is not { } marker) return;
        var extension = new Pen(Brush("TextSecondary", Brushes.Gray), 1, new DashStyle([4, 4], 0));
        foreach (var end in sketch.Guides) context.DrawLine(extension, Screen(end), Screen(ToPoint(marker)));
        DrawSnap(context, Screen(ToPoint(marker)), sketch.Snap);
    }

    // The usual marks of CAD programs: a square for an end point, a cross for an intersection or a corner, a circle for a tangent.
    private void DrawSnap(DrawingContext context, Point at, CadSnapKind snap)
    {
        var pen = new Pen(Brush("AccentPressed", Brushes.Navy), 2);
        const double half = 6;
        if (snap == CadSnapKind.Endpoint) context.DrawRectangle(null, pen, new Rect(at.X - half, at.Y - half, 2 * half, 2 * half));
        else if (snap == CadSnapKind.Tangent) context.DrawEllipse(null, pen, at, half, half);
        else
        {
            context.DrawLine(pen, at + new Vector(-half, -half), at + new Vector(half, half));
            context.DrawLine(pen, at + new Vector(-half, half), at + new Vector(half, -half));
        }
    }

    /// <summary>The dimension line of a measurement where it is shown, or null while only a point is known.</summary>
    internal CadDimensionLine? DimensionLine(CadMeasure measure) =>
        measure.Points is [var first, var second] ? CadDimensionLine.Of(Screen(first), Screen(second), measure.IsRadius) : null;

    /// <summary>Where the label of a dimension line covers least of the drawing. It always stays in sight.</summary>
    internal Point LabelPlace(CadDimensionLine line, Size size)
    {
        const double margin = 4;
        var room = new Rect(Bounds.Size).Deflate(margin);
        var places = line.Labels(size).ToArray();
        var free = places.Where(room.Contains).ToArray();
        if (free.Length > 0) return free.MinBy(Covered).Position;
        return new(Math.Clamp(places[0].X, room.X, Math.Max(room.X, room.Right - size.Width)), Math.Clamp(places[0].Y, room.Y, Math.Max(room.Y, room.Bottom - size.Height)));

        int Covered(Rect place) => Visible.Count(s => Enumerable.Range(1, s.Points.Length - 1).Any(i => Intersects(place, Screen(s.Points[i - 1]), Screen(s.Points[i]))));
    }

    private void DrawMeasure(DrawingContext context, CadMeasure measure, IBrush accent)
    {
        if (measure.Element is { } element)
            for (int i = 1; i < element.Points.Length; i++)
                context.DrawLine(new Pen(accent, measure.IsRadius ? 3 : 4, lineCap: PenLineCap.Round), Screen(element.Points[i - 1]), Screen(element.Points[i]));
        if (measure.Extension is { } extension)
            context.DrawLine(new Pen(Brush("TextSecondary", Brushes.Gray), 1, new DashStyle([4, 4], 0)), Screen(extension.From), Screen(extension.To));
        if (DimensionLine(measure) is { } line)
        {
            var pen = new Pen(accent, 1.5);
            // Between two points the line is one piece. It ends inside of the arrows, whose tips alone touch the contour.
            if (!line.IsRadius)
            {
                Vector between = line.Tips[1] - line.Tips[0];
                var inset = line.IsOutside ? default : between / between.Length * CadDimensionLine.ArrowLength;
                context.DrawLine(pen, line.Tips[0] + inset, line.Tips[1] - inset);
            }
            foreach (var (tip, tail) in line.Tips.Zip(line.Tails))
            {
                Vector back = tail - tip;
                back /= back.Length;
                Point end = tip + back * CadDimensionLine.ArrowLength;
                var across = new Vector(-back.Y, back.X) * CadDimensionLine.ArrowHalfWidth;
                if (line.IsOutside || line.IsRadius) context.DrawLine(pen, end, tail);
                context.DrawGeometry(accent, null, new PolylineGeometry([tip, end + across, end - across], true));
            }
        }
        else if (measure.Points is [var alone]) context.DrawEllipse(accent, null, Screen(alone), 3.5, 3.5);
        if (measure.Snap != CadSnapKind.None) DrawSnap(context, Screen(measure.Points[^1]), measure.Snap);
    }

    private void DrawElements(DrawingContext context, CadImportProblem place, Pen pen)
    {
        foreach (var s in Visible.Where(s => place.Elements.Contains(s.Curve) || place.Elements.Contains(s.Entity)))
            for (int i = 1; i < s.Points.Length; i++) context.DrawLine(pen, Screen(s.Points[i - 1]), Screen(s.Points[i]));
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        ZoomAt(e.GetPosition(this), Math.Pow(1.15, e.Delta.Y)); e.Handled = true;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || e.KeyModifiers is not (KeyModifiers.None or KeyModifiers.Shift)) return;
        switch (e.Key)
        {
            case Key.OemPlus or Key.Add: ZoomBy(true); break;
            case Key.OemMinus or Key.Subtract: ZoomBy(false); break;
            case Key.D0 or Key.NumPad0: Fit(); break;
            case Key.Escape: ClearRequested?.Invoke(); break;
            default: return;
        }
        e.Handled = true;
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        var properties = e.GetCurrentPoint(this).Properties;
        if (!properties.IsLeftButtonPressed && !properties.IsMiddleButtonPressed && !properties.IsRightButtonPressed) return;
        Focus();
        panning = !properties.IsLeftButtonPressed; dragStart = dragCurrent = e.GetPosition(this); e.Pointer.Capture(this); e.Handled = true;
        if (!IsDrawing && !IsAligning && !IsMeasuring) return;
        if (panning) { LeavePointer(); return; }
        if (!IsDrawing) return;
        // The first point is set at once, so that the element can also be drawn by dragging to its second point.
        bool begins = Sketch is not { Points.Length: > 0 };
        Input(Picked, e);
        draggingEnd = begins && Sketch is { Points.Length: > 0 };
    }

    private bool draggingEnd;

    private void Input(DrawingInput? target, PointerEventArgs e)
    {
        var at = e.GetPosition(this);
        // While a button is held the pointer can also be outside.
        PointerAt = new Rect(Bounds.Size).Contains(at) ? at : null;
        straight = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        target?.Invoke(Drawing(at), SnapDistance / zoom, straight);
    }

    private const double HitDistance = 7;

    private void HoverArea(Point? at) => AreaHovered?.Invoke(at is { } point ? Drawing(point) : null, at is { } near ? Nearest(near, Visible)?.Curve : null);

    private void Seek(Point at)
    {
        PointerAt = at;
        var edge = Nearest(at, Visible.Where(s => s.IsStraight));
        if (!ReferenceEquals(edge, Edge))
        {
            Edge = edge;
            Cursor = edge is null ? null : new Cursor(StandardCursorType.Hand);
            InvalidateVisual();
        }
        EdgeSought?.Invoke();
    }

    private void SeekMeasure(Point at)
    {
        PointerAt = new Rect(Bounds.Size).Contains(at) ? at : null;
        MeasureSought?.Invoke(Drawing(at), SnapDistance / zoom);
    }

    private Stroke? Nearest(Point at, IEnumerable<Stroke> among)
    {
        var hit = among.SelectMany(s => Enumerable.Range(1, s.Points.Length - 1).Select(i => (Stroke: s, Distance: Distance(at, Screen(s.Points[i - 1]), Screen(s.Points[i]))))).OrderBy(x => x.Distance).FirstOrDefault();
        return hit.Stroke is not null && hit.Distance <= HitDistance ? hit.Stroke : null;
    }

    private const double MarkSize = 4;
    // The marks at the present zoom, and the zoom they belong to. Turning and moving the drawing does not change them.
    private (double Zoom, CadCorrection[][] Marks)? marks;
    private Point? correctionPointer;

    /// <summary>The corrected places as they are marked. Those that would cover each other on the screen share the mark of the first one.</summary>
    internal IReadOnlyList<CadCorrection[]> Marks
    {
        get
        {
            if (corrections.Count == 0) return [];
            if (marks is { } known && known.Zoom == zoom) return known.Marks;
            double apart = 2 * MarkSize + 2;
            var found = new List<(Point At, List<CadCorrection> All)>();
            var near = new Dictionary<(long, long), List<int>>();
            foreach (var correction in corrections)
            {
                var at = ToPoint(correction.At);
                var (x, y) = ((long)Math.Floor(at.X * zoom / apart), (long)Math.Floor(at.Y * zoom / apart));
                var beside = Enumerable.Range(-1, 3).SelectMany(i => Enumerable.Range(-1, 3).SelectMany(j => near.GetValueOrDefault((x + i, y + j)) ?? []))
                    .Where(i => Point.Distance(found[i].At, at) * zoom < apart).ToArray();
                if (beside.Length > 0) { found[beside.MinBy(i => Point.Distance(found[i].At, at))].All.Add(correction); continue; }
                if (!near.TryGetValue((x, y), out var cell)) near[(x, y)] = cell = [];
                cell.Add(found.Count);
                found.Add((at, [correction]));
            }
            marks = (zoom, [.. found.Select(mark => mark.All.ToArray())]);
            return marks.Value.Marks;
        }
    }

    /// <summary>The mark below the pointer. It only informs: a click there means the same as without it.</summary>
    internal CadCorrection[]? HoveredCorrection { get; private set; }
    internal event Action? CorrectionHovered;

    private void SeekCorrection(Point? at)
    {
        correctionPointer = at;
        var found = at is { } point && !IsDrawing && !IsAligning && !IsMeasuring ? Marks.Select(mark => (Mark: mark, Distance: Point.Distance(point, Screen(ToPoint(mark[0].At)))))
            .Where(mark => mark.Distance <= HitDistance).OrderBy(mark => mark.Distance).FirstOrDefault().Mark : null;
        if (found is null && HoveredCorrection is null) return;
        if (!ReferenceEquals(found, HoveredCorrection)) InvalidateVisual();
        HoveredCorrection = found;
        CorrectionHovered?.Invoke();
    }

    private void LeavePointer()
    {
        PointerAt = null;
        if (Edge is not null) { (Edge, Cursor) = (null, null); InvalidateVisual(); }
        HoverEnded?.Invoke();
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        SeekCorrection(null);
        if (IsDrawing || IsAligning || IsMeasuring) LeavePointer();
        else HoverArea(null);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        if (IsDrawing && (dragStart is null || !panning)) { Input(Hovered, e); return; }
        if (IsAligning && (dragStart is null || !panning)) { Seek(e.GetPosition(this)); return; }
        if (IsMeasuring && (dragStart is null || !panning)) { SeekMeasure(e.GetPosition(this)); return; }
        var p = e.GetPosition(this);
        if (dragStart is null) { HoverArea(p); SeekCorrection(p); return; }
        SeekCorrection(null);
        if (panning) { offset += p - dragCurrent; fitted = Fitted.Nothing; }
        dragCurrent = p;
        if (panning) ShowView(); else InvalidateVisual();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        if (dragStart is not { } start) return;
        var end = e.GetPosition(this); dragStart = null; e.Pointer.Capture(null);
        if (!panning && IsDrawing)
        {
            if (draggingEnd && Point.Distance(start, end) >= 5) Input(Picked, e);
            draggingEnd = false;
        }
        else if (IsDrawing) Input(Hovered, e);
        else if (IsAligning)
        {
            Seek(end);
            if (!panning && Point.Distance(start, end) < 5 && Edge is { } edge) EdgePicked?.Invoke(edge);
        }
        else if (IsMeasuring)
        {
            // A click that is pulled away means nothing, as elsewhere.
            if (!panning && Point.Distance(start, end) < 5) MeasurePicked?.Invoke(Drawing(start), SnapDistance / zoom);
            SeekMeasure(end);
        }
        else if (!panning)
        {
            if (Math.Sqrt(Math.Pow(end.X - start.X, 2) + Math.Pow(end.Y - start.Y, 2)) < 5)
            {
                var hit = Nearest(end, Visible);
                if (AreaPicked?.Invoke(Drawing(end), hit?.Curve) != true && hit is not null) ElementClicked?.Invoke(hit.Entity, hit.Curve);
                HoverArea(end);
            }
            else
            {
                var rect = new Rect(start, end);
                AreaSelected?.Invoke(Visible.Where(s => Enumerable.Range(1, s.Points.Length - 1)
                    .Any(i => Intersects(rect, Screen(s.Points[i - 1]), Screen(s.Points[i])))).Select(s => s.Entity).Distinct().ToArray());
            }
        }
        InvalidateVisual();
    }

    private static bool Intersects(Rect r, Point a, Point b)
    {
        if (r.Contains(a) || r.Contains(b)) return true;
        double dx = b.X - a.X, dy = b.Y - a.Y, lo = 0, hi = 1;
        return Clip(-dx, a.X - r.Left) && Clip(dx, r.Right - a.X) &&
            Clip(-dy, a.Y - r.Top) && Clip(dy, r.Bottom - a.Y);
        bool Clip(double p, double q)
        {
            if (p == 0) return q >= 0;
            double t = q / p;
            if (p < 0) lo = Math.Max(lo, t); else hi = Math.Min(hi, t);
            return lo <= hi;
        }
    }

    internal static double Distance(Point p, Point a, Point b)
    {
        var d = b - a; var length = d.X * d.X + d.Y * d.Y;
        var t = length == 0 ? 0 : Math.Clamp(((p.X - a.X) * d.X + (p.Y - a.Y) * d.Y) / length, 0, 1);
        var x = p.X - (a.X + d.X * t); var y = p.Y - (a.Y + d.Y * t);
        return Math.Sqrt(x * x + y * y);
    }
}
