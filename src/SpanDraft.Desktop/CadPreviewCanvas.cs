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
    internal sealed record Stroke(ImportEntityId Entity, ImportEntityId Curve, RawBlockId Space, Point[] Points);
    private const double ZoomStep = 1.25;
    private IReadOnlyList<Stroke> strokes = [];
    private double zoom = 1;
    private Vector offset;
    private Point? dragStart;
    private Point dragCurrent;
    private bool panning;
    private bool fitPending = true;

    public CadPreviewCanvas() { ClipToBounds = true; Focusable = true; }

    internal RawBlockId? Space { get; set; }
    internal IReadOnlySet<ImportEntityId> Selected { get; set; } = new HashSet<ImportEntityId>();
    internal ImportEntityId? OuterBoundary { get; set; }
    internal IReadOnlyList<PlacedPoint> OpenNodes { get; set; } = [];
    /// <summary>The place the user is being shown: its elements are emphasized and its points circled.</summary>
    internal CadImportProblem? Focused { get; set; }
    internal bool FocusIsProblem { get; set; }
    internal double Zoom => zoom;
    internal Vector Offset => offset;

    /// <summary>A click hit the given placed entity through the given curve.</summary>
    internal event Action<ImportEntityId, ImportEntityId>? ElementClicked;
    /// <summary>An area drag touched the given visible entities.</summary>
    internal event Action<IReadOnlyList<ImportEntityId>>? AreaSelected;
    internal event Action? ClearRequested;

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
            if (points.Length > 0) prepared.Add(new(c.Entity.Id, c.Id, c.Entity.Space, points));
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
            PreviewBounds? extent = null;
            foreach (var point in stroke.Points)
            {
                if (!double.IsFinite(point.X) || !double.IsFinite(point.Y))
                    continue;
                var bound = new PreviewBounds(point.X, point.Y, point.X, point.Y);
                extent = extent?.Union(bound) ?? bound;
            }
            if (extent is { } value)
                bounds[stroke.Entity] = (stroke.Space, bounds.TryGetValue(stroke.Entity, out var existing) ? existing.Bounds.Union(value) : value);
        }
        return new(prepared, bounds, curves.Diagnostics.Select(d => $"Curve {d.Issue}: {d.Description}").ToArray());
    }

    internal void SetGeometry(Geometry? geometry)
    {
        strokes = geometry?.Strokes ?? [];
        fitPending = true;
        Fit();
    }

    private static Point ToPoint(PlacedPoint p) => new(p.X, p.Y);
    private IEnumerable<Stroke> Visible => strokes.Where(s => Space is null || s.Space == Space);
    private Point Screen(Point p) => new(p.X * zoom + offset.X, -p.Y * zoom + offset.Y);

    public void Fit()
    {
        var pts = Visible.SelectMany(s => s.Points).Where(p => double.IsFinite(p.X) && double.IsFinite(p.Y)).ToArray();
        if (pts.Length == 0 || Bounds.Width <= 0 || Bounds.Height <= 0) { InvalidateVisual(); return; }
        fitPending = false;
        var minX = pts.Min(p => p.X); var maxX = pts.Max(p => p.X); var minY = pts.Min(p => p.Y); var maxY = pts.Max(p => p.Y);
        // Keep the drawing clear of the selection badge at the top and the legend at the bottom.
        const double side = 32, top = 64, bottom = 56;
        zoom = Math.Min(Math.Max(1, Bounds.Width - 2 * side) / Math.Max(maxX - minX, 1e-9), Math.Max(1, Bounds.Height - top - bottom) / Math.Max(maxY - minY, 1e-9));
        offset = new(Bounds.Width / 2 - (minX + maxX) / 2 * zoom, top + (Bounds.Height - top - bottom) / 2 + (minY + maxY) / 2 * zoom); InvalidateVisual();
    }

    /// <summary>
    /// Centres the given place. Marked points are shown with a quarter of the selection around them, so that the place can be
    /// recognised in the section, or closer until the gap between them becomes visible. A place without points shows its
    /// elements completely.
    /// </summary>
    internal void Show(CadImportProblem place, PreviewBounds? elements, PreviewBounds? selection)
    {
        if (Bounds.Width <= 0 || Bounds.Height <= 0) return;
        var pts = Visible.SelectMany(s => s.Points).Where(p => double.IsFinite(p.X) && double.IsFinite(p.Y)).ToArray();
        if (pts.Length == 0) return;
        double drawing = Math.Max(pts.Max(p => p.X) - pts.Min(p => p.X), pts.Max(p => p.Y) - pts.Min(p => p.Y));
        double width, height;
        Point centre;
        if (place.Points.Length > 0)
        {
            var (minX, maxX) = (place.Points.Min(p => p.X), place.Points.Max(p => p.X));
            var (minY, maxY) = (place.Points.Min(p => p.Y), place.Points.Max(p => p.Y));
            centre = new((minX + maxX) / 2, (minY + maxY) / 2);
            double context = (selection is { } s ? Math.Max(s.MaxX - s.MinX, s.MaxY - s.MinY) : drawing) / 4;
            // A gap too small to see at a useful zoom keeps the overview: the ring marks it.
            width = height = place.Gap is { } gap && gap * 40 > context / 50 ? Math.Max(Math.Min(gap * 40, context), gap * 3) : context;
        }
        else if (elements is { } bounds)
        {
            centre = new((bounds.MinX + bounds.MaxX) / 2, (bounds.MinY + bounds.MaxY) / 2);
            (width, height) = ((bounds.MaxX - bounds.MinX) * 1.3, (bounds.MaxY - bounds.MinY) * 1.3);
        }
        else return;
        double smallest = Math.Max(drawing, 1e-9) * 1e-6;
        zoom = Math.Min(Bounds.Width / Math.Max(width, smallest), Bounds.Height / Math.Max(height, smallest));
        offset = new(Bounds.Width / 2 - centre.X * zoom, Bounds.Height / 2 + centre.Y * zoom);
        fitPending = false;
        InvalidateVisual();
    }

    /// <summary>Zooms about the centre of the visible area.</summary>
    public void ZoomBy(bool enlarge) => ZoomAt(new Point(Bounds.Width / 2, Bounds.Height / 2), enlarge ? ZoomStep : 1 / ZoomStep);

    private void ZoomAt(Point p, double factor)
    {
        zoom *= factor;
        offset = new(p.X - (p.X - offset.X) * factor, p.Y - (p.Y - offset.Y) * factor);
        InvalidateVisual();
    }

    // Only the first arrangement with a size fits the drawing. Later size changes, such as the result column
    // appearing, keep the zoom and the drawing point at the centre of the visible area.
    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        if (fitPending) { Fit(); return; }
        if (e.PreviousSize.Width > 0 && e.PreviousSize.Height > 0)
        {
            offset += new Vector(e.NewSize.Width - e.PreviousSize.Width, e.NewSize.Height - e.PreviousSize.Height) / 2;
            InvalidateVisual();
        }
    }

    private IBrush Brush(string key, IBrush fallback) =>
        this.TryFindResource(key, ActualThemeVariant, out var value) && value is IBrush brush ? brush : fallback;

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        context.DrawRectangle(Brush("CanvasBackground", Brushes.White), null, new Rect(Bounds.Size));
        var accent = Brush("Accent", Brushes.RoyalBlue);
        var normal = new Pen(Brush("TextPrimary", Brushes.Black), 1);
        // Once material is selected, everything else is drawn as secondary context.
        var context1 = Selected.Count == 0 ? normal : new Pen(Brush("TextMuted", Brushes.Gray), 1);
        var selected = new Pen(accent, 2);
        var outer = new Pen(Brush("AccentPressed", Brushes.Navy), 3.5);
        var visible = Visible.ToArray();
        foreach (var pass in new[] { false, true })
            foreach (var s in visible.Where(s => Selected.Contains(s.Entity) == pass))
            {
                var pen = OuterBoundary == s.Curve ? outer : pass ? selected : context1;
                for (int i = 1; i < s.Points.Length; i++) context.DrawLine(pen, Screen(s.Points[i - 1]), Screen(s.Points[i]));
            }
        var error = Brush("Error", Brushes.OrangeRed);
        foreach (var node in OpenNodes) context.DrawEllipse(error, null, Screen(ToPoint(node)), 4, 4);
        if (Focused is { } place)
        {
            var mark = FocusIsProblem ? error : Brush("AccentPressed", Brushes.Navy);
            var element = new Pen(mark, 3.5);
            foreach (var s in visible.Where(s => place.Elements.Contains(s.Curve) || place.Elements.Contains(s.Entity)))
                for (int i = 1; i < s.Points.Length; i++) context.DrawLine(element, Screen(s.Points[i - 1]), Screen(s.Points[i]));
            foreach (var node in place.Points) context.DrawEllipse(null, new Pen(mark, 2), Screen(ToPoint(node)), 12, 12);
        }
        if (dragStart is { } start && !panning)
            context.DrawRectangle(null, new Pen(accent, 1, new DashStyle([4, 3], 0)), new Rect(start, dragCurrent));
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
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        if (dragStart is null) return;
        var p = e.GetPosition(this);
        if (panning) { offset += p - dragCurrent; }
        dragCurrent = p; InvalidateVisual();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        if (dragStart is not { } start) return;
        var end = e.GetPosition(this); dragStart = null; e.Pointer.Capture(null);
        if (!panning)
        {
            if (Math.Sqrt(Math.Pow(end.X - start.X, 2) + Math.Pow(end.Y - start.Y, 2)) < 5)
            {
                var hit = Visible.SelectMany(s => Enumerable.Range(1, s.Points.Length - 1).Select(i => (Stroke: s, Distance: Distance(end, Screen(s.Points[i - 1]), Screen(s.Points[i]))))).OrderBy(x => x.Distance).FirstOrDefault();
                if (hit.Stroke is not null && hit.Distance <= 7)
                    ElementClicked?.Invoke(hit.Stroke.Entity, hit.Stroke.Curve);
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

    private static double Distance(Point p, Point a, Point b)
    {
        var d = b - a; var length = d.X * d.X + d.Y * d.Y;
        var t = length == 0 ? 0 : Math.Clamp(((p.X - a.X) * d.X + (p.Y - a.Y) * d.Y) / length, 0, 1);
        var x = p.X - (a.X + d.X * t); var y = p.Y - (a.Y + d.Y * t);
        return Math.Sqrt(x * x + y * y);
    }
}
