using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using SpanDraft.Import;

namespace SpanDraft.Desktop;

internal sealed class CadPreviewCanvas : Control
{
    internal sealed record Stroke(ImportEntityId Entity, ImportEntityId Curve, RawBlockId Space, Point[] Points);
    private readonly List<Stroke> strokes = [];
    private IReadOnlyDictionary<ImportEntityId, (RawBlockId Space, PreviewBounds Bounds)> entityBounds = new Dictionary<ImportEntityId, (RawBlockId Space, PreviewBounds Bounds)>();
    private double zoom = 1;
    private Vector offset;
    private Point? dragStart;
    private Point dragCurrent;
    private bool panning;
    public RawBlockId? Space { get; set; }
    public IReadOnlyList<PlacedPoint> ProposedJoints { get; set; } = [];
    public HashSet<ImportEntityId> Selected { get; } = [];
    public HashSet<ImportEntityId> DrawableEntities => Visible.Select(s => s.Entity).ToHashSet();
    public bool ChooseOuter { get; set; }
    public bool ChooseComponent { get; set; }
    public IReadOnlyList<CadSourceComponent> Components { get; set; } = [];
    public void ResetSelection() { Selected.Clear(); SelectionChanged?.Invoke(); InvalidateVisual(); }
    public PlacedPoint[] OpenNodes { get; set; } = [];
    public string[] DerivationDiagnostics { get; private set; } = [];
    public event Action? SelectionChanged;
    public event Action<ImportEntityId>? OuterChosen;

    public CadPreviewCanvas() { ClipToBounds = true; Focusable = true; }
    public void Clear()
    {
        strokes.Clear();
        entityBounds = new Dictionary<ImportEntityId, (RawBlockId Space, PreviewBounds Bounds)>();
        Selected.Clear();
        OpenNodes = [];
        DerivationDiagnostics = [];
        InvalidateVisual();
    }

    internal readonly record struct PreviewBounds(double MinX, double MinY, double MaxX, double MaxY)
    {
        internal PreviewBounds Union(PreviewBounds other) => new(
            Math.Min(MinX, other.MinX), Math.Min(MinY, other.MinY), Math.Max(MaxX, other.MaxX), Math.Max(MaxY, other.MaxY));
    }

    internal sealed record Geometry(IReadOnlyList<Stroke> Strokes,
        IReadOnlyDictionary<ImportEntityId, (RawBlockId Space, PreviewBounds Bounds)> EntityBounds, string[] Diagnostics);

    internal PreviewBounds? SelectionBounds
    {
        get
        {
            PreviewBounds? extent = null;
            RawBlockId? space = null;
            foreach (var id in Selected)
            {
                if (!entityBounds.TryGetValue(id, out var entry) || (space is { } selectedSpace && selectedSpace != entry.Space))
                    return null;
                space = entry.Space;
                extent = extent?.Union(entry.Bounds) ?? entry.Bounds;
            }
            return extent;
        }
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
        return new(prepared, bounds, curves.Diagnostics.Select(d => $"Kurve {d.Issue}: {d.Description}").ToArray());
    }

    internal void SetGeometry(Geometry geometry)
    {
        Clear();
        strokes.AddRange(geometry.Strokes);
        entityBounds = geometry.EntityBounds;
        DerivationDiagnostics = geometry.Diagnostics;
    }
    private static Point ToPoint(PlacedPoint p) => new(p.X, p.Y);
    private IEnumerable<Stroke> Visible => strokes.Where(s => Space is null || s.Space == Space);
    private Point Screen(Point p) => new(p.X * zoom + offset.X, -p.Y * zoom + offset.Y);
    public void Fit()
    {
        var pts = Visible.SelectMany(s => s.Points).Where(p => double.IsFinite(p.X) && double.IsFinite(p.Y)).ToArray();
        if (pts.Length == 0 || Bounds.Width <= 0 || Bounds.Height <= 0) { InvalidateVisual(); return; }
        var minX = pts.Min(p => p.X); var maxX = pts.Max(p => p.X); var minY = pts.Min(p => p.Y); var maxY = pts.Max(p => p.Y);
        zoom = Math.Min(Math.Max(1, Bounds.Width - 40) / Math.Max(maxX - minX, 1e-9), Math.Max(1, Bounds.Height - 40) / Math.Max(maxY - minY, 1e-9));
        offset = new(Bounds.Width / 2 - (minX + maxX) / 2 * zoom, Bounds.Height / 2 + (minY + maxY) / 2 * zoom); InvalidateVisual();
    }
    protected override void OnSizeChanged(SizeChangedEventArgs e) { base.OnSizeChanged(e); if (e.PreviousSize.Width == 0) Fit(); }
    public override void Render(DrawingContext context)
    {
        base.Render(context); context.DrawRectangle(Brushes.White, null, new Rect(Bounds.Size));
        foreach (var s in Visible)
        {
            var pen = new Pen(Selected.Contains(s.Entity) ? Brushes.DodgerBlue : Brushes.Black, Selected.Contains(s.Entity) ? 2.5 : 1);
            for (int i = 1; i < s.Points.Length; i++) context.DrawLine(pen, Screen(s.Points[i - 1]), Screen(s.Points[i]));
        }
        foreach (var node in OpenNodes) context.DrawEllipse(Brushes.OrangeRed, null, Screen(ToPoint(node)), 4, 4);
        foreach (var node in ProposedJoints) context.DrawEllipse(null, new Pen(Brushes.MediumVioletRed, 2), Screen(ToPoint(node)), 8, 8);
        if (dragStart is { } start && !panning) context.DrawRectangle(null, new Pen(Brushes.DodgerBlue, 1), new Rect(start, dragCurrent));
    }
    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        var p = e.GetPosition(this); var factor = Math.Pow(1.15, e.Delta.Y); zoom *= factor;
        offset = new(p.X - (p.X - offset.X) * factor, p.Y - (p.Y - offset.Y) * factor); InvalidateVisual(); e.Handled = true;
    }
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        var properties = e.GetCurrentPoint(this).Properties;
        if (!properties.IsLeftButtonPressed && !properties.IsMiddleButtonPressed && !properties.IsRightButtonPressed) return;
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
                {
                    if (ChooseOuter) OuterChosen?.Invoke(hit.Stroke.Curve);
                    else
                    {
                        var component = ChooseComponent ? Components.Where(c => c.Kind is CadSourceComponentKind.ClosedCycle or CadSourceComponentKind.IntrinsicallyClosed)
                            .Where(c => c.Members.Contains(hit.Stroke.Curve)).ToArray() : [];
                        if (ChooseComponent && component.Length != 1) return;
                        var ids = ChooseComponent ? component[0].Members.Select(id => new ImportEntityId(id.Entity, id.Path)).Distinct().ToArray() : [hit.Stroke.Entity];
                        bool remove = ids.All(Selected.Contains);
                        foreach (var id in ids) { if (remove) Selected.Remove(id); else Selected.Add(id); }
                        SelectionChanged?.Invoke();
                    }
                }
            }
            else
            {
                var rect = new Rect(start, end);
                foreach (var s in Visible.Where(s => Enumerable.Range(1, s.Points.Length - 1).Any(i => Intersects(rect, Screen(s.Points[i - 1]), Screen(s.Points[i]))))) Selected.Add(s.Entity);
                SelectionChanged?.Invoke();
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
