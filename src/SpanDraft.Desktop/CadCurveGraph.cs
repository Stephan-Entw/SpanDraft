using Avalonia;
using SpanDraft.Import;

namespace SpanDraft.Desktop;

/// <summary>
/// The curves of a drawing space, cut wherever they meet, with the faces they enclose. It only serves to find what lies under
/// the pointer: positions are exact to <see cref="Tolerance"/>, and nothing of it becomes geometry of a section.
/// </summary>
internal sealed class CadCurveGraph
{
    /// <summary>A part of a curve between two nodes. Curves that lie on each other share it.</summary>
    /// <param name="From">The node at its start.</param>
    /// <param name="To">The node at its end.</param>
    /// <param name="Points">Its course, relative to the origin of the graph.</param>
    /// <param name="Curves">The curves it belongs to. A closed gap belongs to none.</param>
    internal sealed record Piece(int From, int To, Point[] Points, double Length, List<int> Curves)
    {
        internal bool IsGap { get; init; }
        /// <summary>The first curve with the range of the piece on it, which gives exact directions.</summary>
        internal (int Curve, double Start, double End) Range { get; init; }
    }

    private const int Limit = 2_000_000;
    private readonly Curve[] curves;
    private readonly List<Point> nodes = [];
    private readonly Dictionary<(long, long), List<int>> nodesNear = [];
    private readonly List<(double At, int Node)>[] cuts;

    /// <summary>The number of curve pairs is limited, so that no drawing blocks the import. Beyond it there are no areas.</summary>
    internal static CadCurveGraph? Create(IReadOnlyList<CadPreviewCanvas.Stroke> strokes, CancellationToken token)
    {
        if (strokes.Count == 0 || strokes.Any(stroke => stroke.Points.Any(point => !double.IsFinite(point.X) || !double.IsFinite(point.Y)))) return null;
        var graph = new CadCurveGraph(strokes);
        return graph.Cut(token) ? graph : null;
    }

    private CadCurveGraph(IReadOnlyList<CadPreviewCanvas.Stroke> strokes)
    {
        double minX = strokes.Min(s => s.Points.Min(p => p.X)), minY = strokes.Min(s => s.Points.Min(p => p.Y));
        double maxX = strokes.Max(s => s.Points.Max(p => p.X)), maxY = strokes.Max(s => s.Points.Max(p => p.Y));
        Origin = new(minX, minY);
        Extent = Math.Max(maxX - minX, maxY - minY);
        double farthest = new[] { minX, minY, maxX, maxY }.Max(Math.Abs);
        Tolerance = Math.Max(Extent * 1e-6, (Math.BitIncrement(farthest) - farthest) * 16);
        curves = [.. strokes.Select(stroke => new Curve(stroke, Origin))];
        cuts = [.. curves.Select(_ => new List<(double, int)>())];
    }

    internal Point Origin { get; }
    internal double Extent { get; }
    /// <summary>The distance below which two points are the same.</summary>
    internal double Tolerance { get; }
    internal List<Piece> Pieces { get; } = [];
    internal IReadOnlyList<Point> Nodes => nodes;
    /// <summary>The nodes at the two ends of each curve.</summary>
    internal (int Start, int End)[] Ends { get; private set; } = [];

    private bool Cut(CancellationToken token)
    {
        Ends = [.. curves.Select(curve => (Node(curve.Points[0]), Node(curve.Points[^1])))];
        int count = curves.Sum(curve => curve.Points.Length - 1);
        double cell = Math.Max(Extent, Tolerance) / Math.Clamp(Math.Sqrt(count), 16, 256);
        var cells = new Dictionary<(int, int), List<(int Curve, int Segment)>>();
        for (int c = 0; c < curves.Length; c++)
            for (int i = 0; i + 1 < curves[c].Points.Length; i++)
                foreach (var at in Cells(curves[c].Points[i], curves[c].Points[i + 1], curves[c].Deviation + Tolerance))
                {
                    if (!cells.TryGetValue(at, out var list)) cells[at] = list = [];
                    list.Add((c, i));
                }
        var done = new HashSet<(int, int, int, int)>();
        foreach (var list in cells.Values)
        {
            token.ThrowIfCancellationRequested();
            for (int i = 0; i < list.Count; i++)
                for (int j = i + 1; j < list.Count; j++)
                {
                    var (first, second) = (list[i], list[j]);
                    if (first.Curve == second.Curve || !Close(first, second) || !done.Add((first.Curve, first.Segment, second.Curve, second.Segment))) continue;
                    if (done.Count > Limit) return false;
                    Meet(first.Curve, first.Segment, second.Curve, second.Segment);
                }
        }
        var known = new Dictionary<(int, int), List<Piece>>();
        for (int c = 0; c < curves.Length; c++) Divide(c, known);
        return true;

        bool Close((int Curve, int Segment) first, (int Curve, int Segment) second)
        {
            var (a, b) = (curves[first.Curve], curves[second.Curve]);
            double room = a.Deviation + b.Deviation + a.Slack + b.Slack + Tolerance;
            Point p = a.Points[first.Segment], q = a.Points[first.Segment + 1], r = b.Points[second.Segment], s = b.Points[second.Segment + 1];
            return Math.Max(p.X, q.X) + room >= Math.Min(r.X, s.X) && Math.Max(r.X, s.X) + room >= Math.Min(p.X, q.X)
                && Math.Max(p.Y, q.Y) + room >= Math.Min(r.Y, s.Y) && Math.Max(r.Y, s.Y) + room >= Math.Min(p.Y, q.Y);
        }

        IEnumerable<(int, int)> Cells(Point a, Point b, double room)
        {
            int left = Index(Math.Min(a.X, b.X) - room), right = Index(Math.Max(a.X, b.X) + room);
            int bottom = Index(Math.Min(a.Y, b.Y) - room), top = Index(Math.Max(a.Y, b.Y) + room);
            Vector direction = b - a;
            for (int x = left; x <= right; x++)
                for (int y = bottom; y <= top; y++)
                {
                    // A long slanted line passes only some of the cells around it.
                    if (right > left + 1 && top > bottom + 1 && Math.Abs(Cross(direction, new Point((x + .5) * cell, (y + .5) * cell) - a)) > (cell + room) * direction.Length) continue;
                    yield return (x, y);
                }
        }

        int Index(double value) => (int)Math.Floor(value / cell);
    }

    private int Node(Point point)
    {
        double cell = Tolerance * 4;
        var (x, y) = ((long)Math.Floor(point.X / cell), (long)Math.Floor(point.Y / cell));
        for (long i = x - 1; i <= x + 1; i++)
            for (long j = y - 1; j <= y + 1; j++)
                foreach (int node in nodesNear.GetValueOrDefault((i, j)) ?? [])
                    if (Point.Distance(nodes[node], point) <= Tolerance) return node;
        nodes.Add(point);
        if (!nodesNear.TryGetValue((x, y), out var near)) nodesNear[(x, y)] = near = [];
        near.Add(nodes.Count - 1);
        return nodes.Count - 1;
    }

    private void Meet(int first, int i, int second, int j)
    {
        var (a, b) = (curves[first], curves[second]);
        // An end that lies on the other curve cuts it there.
        foreach (var (at, node) in EndsAt(first, i)) Touch(at, node, second, j);
        foreach (var (at, node) in EndsAt(second, j)) Touch(at, node, first, i);

        Vector d = a.Points[i + 1] - a.Points[i], e = b.Points[j + 1] - b.Points[j], between = b.Points[j] - a.Points[i];
        double cross = Cross(d, e);
        if (Math.Abs(cross) <= 1e-12 * d.Length * e.Length) return;
        double s = Cross(between, e) / cross, u = Cross(between, d) / cross;
        if (s is < 0 or > 1 || u is < 0 or > 1) return;
        if (Refine(a, i + s, b, j + u) is not var (onFirst, onSecond)) return;
        var point = a.At(onFirst);
        int node1 = Node(point);
        // At an end the curve itself needs no cut.
        if (node1 != Ends[first].Start && node1 != Ends[first].End) cuts[first].Add((onFirst, node1));
        if (node1 != Ends[second].Start && node1 != Ends[second].End) cuts[second].Add((onSecond, node1));

        IEnumerable<(Point, int)> EndsAt(int curve, int segment)
        {
            var points = curves[curve].Points;
            if (segment == 0) yield return (points[0], Ends[curve].Start);
            if (segment == points.Length - 2) yield return (points[^1], Ends[curve].End);
        }

        void Touch(Point at, int node, int curve, int segment)
        {
            if (node == Ends[curve].Start || node == Ends[curve].End) return;
            var other = curves[curve];
            double position = other.Nearest(at, segment);
            if (Point.Distance(other.At(position), at) <= Tolerance + other.Slack) cuts[curve].Add((position, node));
        }
    }

    // Chords only tell where to look. The exact curves decide where they cross and whether they do.
    private static (double, double)? Refine(Curve a, double s, Curve b, double u)
    {
        if (!a.IsConic && !b.IsConic) return (s, u);
        double first = s, second = u;
        for (int i = 0; i < 12; i++)
        {
            var apart = b.At(second) - a.At(first);
            Vector d = a.Direction(first), e = b.Direction(second);
            double cross = Cross(d, e);
            if (Math.Abs(cross) <= 1e-9 * d.Length * e.Length) return null;
            double ds = Cross(apart, e) / cross, du = Cross(apart, d) / cross;
            (first, second) = (first + ds, second + du);
            if (Math.Abs(first - s) > 2 || Math.Abs(second - u) > 2) return null;
            if (Math.Abs(ds) + Math.Abs(du) < 1e-12) break;
        }
        const double edge = 1e-7;
        return first < -edge || first > a.Points.Length - 1 + edge || second < -edge || second > b.Points.Length - 1 + edge ? null
            : (Math.Clamp(first, 0, a.Points.Length - 1), Math.Clamp(second, 0, b.Points.Length - 1));
    }

    private void Divide(int index, Dictionary<(int, int), List<Piece>> known)
    {
        var curve = curves[index];
        var stops = cuts[index];
        stops.Add((0, Ends[index].Start));
        stops.Add((curve.Points.Length - 1, Ends[index].End));
        stops.Sort((x, y) => x.At.CompareTo(y.At));
        var from = stops[0];
        foreach (var to in stops.Skip(1))
        {
            var points = new List<Point> { nodes[from.Node] };
            for (int i = (int)Math.Floor(from.At) + 1; i < to.At; i++) points.Add(curve.Points[i]);
            points.Add(nodes[to.Node]);
            double length = Enumerable.Range(1, points.Count - 1).Sum(i => Point.Distance(points[i - 1], points[i]));
            // Two cuts at the same node are one. Only a loop that really leads away and back is a piece.
            if (from.Node == to.Node && length <= 8 * Tolerance) continue;
            var key = (Math.Min(from.Node, to.Node), Math.Max(from.Node, to.Node));
            if (!known.TryGetValue(key, out var same)) known[key] = same = [];
            var middle = curve.At((from.At + to.At) / 2);
            double room = 4 * (Tolerance + curve.Slack + curve.Deviation);
            var twin = same.FirstOrDefault(piece => Math.Abs(piece.Length - length) <= room + length * 1e-3
                && Enumerable.Range(1, piece.Points.Length - 1).Min(i => CadPreviewCanvas.Distance(middle, piece.Points[i - 1], piece.Points[i])) <= room);
            if (twin is not null) { if (!twin.Curves.Contains(index)) twin.Curves.Add(index); }
            else
            {
                var piece = new Piece(from.Node, to.Node, [.. points], length, [index]) { Range = (index, from.At, to.At) };
                same.Add(piece);
                Pieces.Add(piece);
            }
            from = to;
        }
    }

    /// <summary>Closes the gap between two nodes with a straight piece that belongs to no curve.</summary>
    internal Piece Close(int from, int to)
    {
        var piece = new Piece(from, to, [nodes[from], nodes[to]], Point.Distance(nodes[from], nodes[to]), []) { IsGap = true };
        Pieces.Add(piece);
        return piece;
    }

    /// <summary>
    /// The closed walks along the given pieces, each with the area it encloses. A step is twice the piece, plus one against its
    /// direction. Walks with a positive area go around a face, the others around everything that is connected.
    /// </summary>
    internal List<(int[] Steps, double Area)> Walks(IReadOnlySet<int> alive)
    {
        var leaving = new Dictionary<int, List<int>>();
        foreach (int piece in alive)
        {
            Leave(Pieces[piece].From, 2 * piece);
            Leave(Pieces[piece].To, 2 * piece + 1);
        }
        var next = new Dictionary<int, int>();
        foreach (var (node, steps) in leaving)
        {
            // Curves can leave in the same direction, for example at a fillet. A little way off they have parted.
            double away = steps.Min(step => Pieces[step >> 1].Length) / 4;
            var sorted = steps.Select(step => (Step: step, Direction: Away(step, away) - nodes[node])).OrderBy(x => Math.Atan2(x.Direction.Y, x.Direction.X)).Select(x => x.Step).ToArray();
            for (int i = 0; i < sorted.Length; i++) next[sorted[i] ^ 1] = sorted[(i + sorted.Length - 1) % sorted.Length];
        }
        var walks = new List<(int[], double)>();
        var seen = new HashSet<int>();
        foreach (int start in next.Keys)
        {
            if (!seen.Add(start)) continue;
            var steps = new List<int> { start };
            for (int step = next[start]; step != start; step = next[step])
            {
                seen.Add(step);
                steps.Add(step);
            }
            var outline = Outline(steps);
            walks.Add(([.. steps], Area(outline)));
        }
        return walks;

        void Leave(int node, int step)
        {
            if (!leaving.TryGetValue(node, out var steps)) leaving[node] = steps = [];
            steps.Add(step);
        }
    }

    private Point Away(int step, double distance)
    {
        var piece = Pieces[step >> 1];
        bool back = (step & 1) == 1;
        if (!piece.IsGap && curves[piece.Range.Curve] is { IsConic: true } conic)
        {
            var (_, start, end) = piece.Range;
            double at = back ? end : start, move = Math.Min(distance / Math.Max(conic.Direction(at).Length, double.Epsilon), (end - start) / 2);
            return conic.At(back ? at - move : at + move);
        }
        var points = back ? piece.Points.Reverse().ToArray() : piece.Points;
        for (int i = 1; i < points.Length; i++)
        {
            double length = Point.Distance(points[i - 1], points[i]);
            if (length >= distance || i == points.Length - 1) return points[i - 1] + (points[i] - points[i - 1]) * Math.Min(1, distance / Math.Max(length, double.Epsilon));
            distance -= length;
        }
        return points[^1];
    }

    /// <summary>The closed line of a walk.</summary>
    internal Point[] Outline(IEnumerable<int> steps) => [.. steps.SelectMany(step =>
        (step & 1) == 0 ? Pieces[step >> 1].Points.SkipLast(1) : Pieces[step >> 1].Points.Reverse().SkipLast(1))];

    internal static double Area(Point[] outline)
    {
        double sum = 0;
        for (int i = 0; i < outline.Length; i++)
        {
            var (a, b) = (outline[i], outline[(i + 1) % outline.Length]);
            sum += a.X * b.Y - b.X * a.Y;
        }
        return sum / 2;
    }

    internal static bool Contains(Point[] outline, Point point)
    {
        bool inside = false;
        for (int i = 0, last = outline.Length - 1; i < outline.Length; last = i++)
        {
            var (a, b) = (outline[i], outline[last]);
            if (a.Y > point.Y != b.Y > point.Y && point.X < (b.X - a.X) * (point.Y - a.Y) / (b.Y - a.Y) + a.X) inside = !inside;
        }
        return inside;
    }

    private static double Cross(Vector a, Vector b) => a.X * b.Y - a.Y * b.X;

    /// <summary>A curve of the drawing. A position on it counts its points, so 2.5 lies halfway between the third and the fourth.</summary>
    private sealed class Curve
    {
        private readonly Point center;
        private readonly Vector u, v;
        private readonly double start, step;

        internal Curve(CadPreviewCanvas.Stroke stroke, Point origin)
        {
            Points = [.. stroke.Points.Select(point => point - origin)];
            // The points of an approximated curve lie on it only within the accuracy of the preview.
            Slack = stroke.Conic is null && !stroke.IsStraight && Points.Length > 2 ? .01 : 0;
            if (stroke.Conic is not { } conic) return;
            IsConic = true;
            center = new Point(conic.Center.X, conic.Center.Y) - origin;
            (u, v) = (new(conic.U.X, conic.U.Y), new(conic.V.X, conic.V.Y));
            (start, step) = (conic.StartParameter, conic.Sweep / (Points.Length - 1));
            Deviation = Math.Max(u.Length, v.Length) * 2 * (1 - Math.Cos(Math.Abs(step) / 2));
        }

        internal Point[] Points { get; }
        internal bool IsConic { get; }
        /// <summary>How far the exact curve can lie beside the line through its points.</summary>
        internal double Deviation { get; }
        internal double Slack { get; }

        internal Point At(double position)
        {
            if (IsConic)
            {
                var (sine, cosine) = Math.SinCos(start + step * position);
                return center + u * cosine + v * sine;
            }
            int i = Math.Clamp((int)position, 0, Points.Length - 2);
            return Points[i] + (Points[i + 1] - Points[i]) * (position - i);
        }

        internal Vector Direction(double position)
        {
            if (IsConic)
            {
                var (sine, cosine) = Math.SinCos(start + step * position);
                return (v * cosine - u * sine) * step;
            }
            int i = Math.Clamp((int)position, 0, Points.Length - 2);
            return Points[i + 1] - Points[i];
        }

        /// <summary>The position closest to a point, near the given segment.</summary>
        internal double Nearest(Point point, int segment)
        {
            var along = Points[segment + 1] - Points[segment];
            double square = along.X * along.X + along.Y * along.Y;
            double position = segment + (square == 0 ? 0 : Math.Clamp(Dot(point - Points[segment], along) / square, 0, 1));
            for (int i = 0; IsConic && i < 8; i++)
            {
                var direction = Direction(position);
                double move = Dot(point - At(position), direction) / Dot(direction, direction);
                position = Math.Clamp(position + move, Math.Max(0, segment - 1), Math.Min(Points.Length - 1, segment + 2));
                if (Math.Abs(move) < 1e-12) break;
            }
            return position;
        }

        private static double Dot(Vector a, Vector b) => a.X * b.X + a.Y * b.Y;
    }
}
