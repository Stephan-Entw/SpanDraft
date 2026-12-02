using Avalonia;
using Avalonia.Input;
using Avalonia.Media;
using SpanDraft.Core.Sections.Geometry;
using SpanDraft.Desktop.Sections;

namespace SpanDraft.Desktop.Controls;

public sealed partial class SectionPreviewControl
{
    private const double HitRadius = 6, TiedDistance = 1, MaximumEdgeZoom = 64;
    private double _edgeZoom = 1;
    private Vector _edgeOffset;
    private SectionPreviewDrawingLayout? _edgeLayout;
    private SectionPreviewGeometry? _projectedGeometry;
    private Size _projectedSize;
    private ProjectedEdge[]? _projectedEdges;
    private ProjectedEdge? _highlightedEdge;
    private ProjectedEdge[] _nearbyEdges = [];
    private Point? _lastPointer;

    private sealed record ProjectedEdge(int Loop, SectionLine Line, Point Start, Point End)
    {
        public Point Midpoint => Start + (End - Start) * .5;

        public double DistanceSquared(Point point)
        {
            var edge = (Vector)(End - Start);
            double lengthSquared = edge.X * edge.X + edge.Y * edge.Y;
            if (lengthSquared == 0) return ((Vector)(point - Start)).SquaredLength;
            var relative = (Vector)(point - Start);
            double u = Math.Clamp((relative.X * edge.X + relative.Y * edge.Y) / lengthSquared, 0, 1);
            return (relative - edge * u).SquaredLength;
        }
    }

    internal bool IsSelectingEdge { get; private set; }
    internal SectionLine? HighlightedContourEdge => _highlightedEdge?.Line;
    internal event Action<SectionLine>? ContourEdgeSelected;

    internal void BeginEdgeSelection()
    {
        if (IsSelectingEdge) return;
        IsSelectingEdge = true;
        IsHitTestVisible = true;
        Focusable = true;
        InvalidateVisual();
    }

    internal bool EndEdgeSelection()
    {
        if (!IsSelectingEdge) return false;
        IsSelectingEdge = false;
        IsHitTestVisible = false;
        Focusable = false;
        _edgeZoom = 1;
        _edgeOffset = default;
        _edgeLayout = null;
        _projectedGeometry = null;
        _projectedEdges = null;
        _highlightedEdge = null;
        _nearbyEdges = [];
        _lastPointer = null;
        InvalidateVisual();
        return true;
    }

    private Point ProjectEdgeViewport(Point point) =>
        new(point.X * _edgeZoom + _edgeOffset.X, point.Y * _edgeZoom + _edgeOffset.Y);

    private SectionPreviewDrawingLayout? GetEdgeLayout()
    {
        if (Geometry is not { } geometry || Bounds.Width < 180 || Bounds.Height < 180) return null;
        if (ReferenceEquals(_projectedGeometry, geometry) && _projectedSize == Bounds.Size) return _edgeLayout;
        bool geometryChanged = !ReferenceEquals(_projectedGeometry, geometry);
        _edgeLayout = CreateLayout(geometry, Brush("TextPrimary", Brushes.DarkSlateGray));
        _projectedGeometry = geometry;
        _projectedSize = Bounds.Size;
        if (geometryChanged) _highlightedEdge = null;
        ReprojectEdges();
        // Layout can be requested while rendering, when Avalonia forbids invalidation.
        _highlightedEdge ??= _projectedEdges?.FirstOrDefault();
        return _edgeLayout;
    }

    private void ReprojectEdges()
    {
        var line = _highlightedEdge?.Line;
        _projectedEdges = Geometry?.Contours.SelectMany((loop, index) => loop
            .Where(s => s.Line is not null).Select(s => new ProjectedEdge(index, s.Line!,
                ProjectEdgeViewport(_edgeLayout!.Project(s.Start)), ProjectEdgeViewport(_edgeLayout.Project(s.End))))).ToArray();
        _nearbyEdges = [];
        _lastPointer = null;
        _highlightedEdge = _projectedEdges?.FirstOrDefault(edge => ReferenceEquals(edge.Line, line));
    }

    private void Highlight(ProjectedEdge? edge)
    {
        if (_highlightedEdge == edge) return;
        _highlightedEdge = edge;
        InvalidateVisual();
    }

    private void DrawEdgeHighlight(DrawingContext context, IBrush brush)
    {
        if (_highlightedEdge is not { } edge) return;
        if (((Vector)(edge.End - edge.Start)).SquaredLength < 9)
            context.DrawEllipse(brush, null, edge.Midpoint, 3, 3);
        else
            context.DrawLine(new Pen(brush, 3, lineCap: PenLineCap.Round), edge.Start, edge.End);
    }

    private void FindEdges(Point point)
    {
        _lastPointer = point;
        var hits = (_projectedEdges ?? []).Select(edge => (Edge: edge, Distance: edge.DistanceSquared(point)))
            .Where(hit => hit.Distance <= HitRadius * HitRadius).OrderBy(hit => hit.Distance).ToArray();
        double limit = hits.Length == 0 ? 0 : Math.Sqrt(hits[0].Distance) + TiedDistance;
        _nearbyEdges = hits
            .TakeWhile(hit => hit.Distance <= limit * limit)
            .Select(hit => hit.Edge).ToArray();
        Highlight(_nearbyEdges.FirstOrDefault());
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (IsSelectingEdge && GetEdgeLayout() is not null) FindEdges(e.GetPosition(this));
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        if (!IsSelectingEdge) return;
        _lastPointer = null;
        _nearbyEdges = [];
        Highlight(null);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!IsSelectingEdge || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed || GetEdgeLayout() is null) return;
        e.Handled = true;
        Focus();
        var point = e.GetPosition(this);
        if (_lastPointer is not { } previous || ((Vector)(point - previous)).SquaredLength > 1) FindEdges(point);
        ApplyEdge();
    }

    private void ApplyEdge()
    {
        if (_highlightedEdge is { } edge) ContourEdgeSelected?.Invoke(edge.Line);
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        if (!IsSelectingEdge || !e.KeyModifiers.HasFlag(KeyModifiers.Control) || GetEdgeLayout() is null) return;
        e.Handled = true;
        var anchor = e.GetPosition(this);
        ZoomEdges(Math.Pow(1.5, e.Delta.Y), anchor);
        FindEdges(anchor);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (!IsSelectingEdge || e.Handled || GetEdgeLayout() is null) return;
        var anchor = _highlightedEdge?.Midpoint ?? new Rect(Bounds.Size).Center;
        switch (e.Key)
        {
            case Key.Left: MoveEdge(-1, false); break;
            case Key.Right: MoveEdge(1, false); break;
            case Key.Up: MoveEdge(-1, true); break;
            case Key.Down: MoveEdge(1, true); break;
            case Key.Enter:
            case Key.Space: ApplyEdge(); break;
            case Key.Add:
            case Key.OemPlus: ZoomEdges(1.5, anchor); break;
            case Key.Subtract:
            case Key.OemMinus: ZoomEdges(1 / 1.5, anchor); break;
            case Key.D0:
            case Key.NumPad0: ZoomEdges(1 / _edgeZoom, anchor); break;
            default: return;
        }
        e.Handled = true;
    }

    private void MoveEdge(int step, bool byLoop)
    {
        if (_projectedEdges is not { Length: > 0 } edges) return;
        var choices = byLoop ? edges.DistinctBy(edge => edge.Loop).ToArray() : _nearbyEdges.Length > 1 ? _nearbyEdges : edges;
        int index = Array.FindIndex(choices, edge => byLoop ? edge.Loop == _highlightedEdge?.Loop : edge == _highlightedEdge);
        if (index < 0) index = step < 0 ? 0 : -1;
        var next = choices[(index + step + choices.Length) % choices.Length];
        Highlight(next);
        if (_edgeZoom > 1 && !new Rect(Bounds.Size).Deflate(12).Contains(next.Midpoint))
        {
            _edgeOffset += new Rect(Bounds.Size).Center - next.Midpoint;
            ReprojectEdges();
        }
    }

    private void ZoomEdges(double factor, Point anchor)
    {
        double next = Math.Clamp(_edgeZoom * factor, 1, MaximumEdgeZoom);
        if (next == _edgeZoom) return;
        var screenAnchor = (Vector)anchor;
        _edgeOffset = next == 1 ? default : screenAnchor - (screenAnchor - _edgeOffset) * (next / _edgeZoom);
        _edgeZoom = next;
        ReprojectEdges();
        InvalidateVisual();
    }
}
