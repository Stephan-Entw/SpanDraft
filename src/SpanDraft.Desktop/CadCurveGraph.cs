using Avalonia;
using SpanDraft.Import;

namespace SpanDraft.Desktop;

/// <summary>
/// The curves of a drawing space, cut wherever they meet, with the faces they enclose. It only serves to find what lies under
/// the pointer, and nothing of it becomes geometry of a section.
/// <para>
/// Two points are the same only within the accuracy of the calculation. Coordinates that were rounded when the drawing was saved
/// leave ends that meet nothing. Only such a free end is joined with the nearest element, and only within a small part of the
/// contour it belongs to. What is connected already never moves, so no closed contour can collapse, however narrow it is and
/// whatever else the drawing contains.
/// </para>
/// </summary>
internal sealed class CadCurveGraph
{
    /// <summary>A part of a curve between two nodes. Curves that lie on each other share it.</summary>
    /// <param name="From">The node at its start.</param>
    /// <param name="To">The node at its end.</param>
    /// <param name="Points">Its course.</param>
    /// <param name="Curves">The curves it belongs to. A closed gap belongs to none.</param>
    internal sealed record Piece(int From, int To, Point[] Points, double Length, List<int> Curves)
    {
        internal bool IsGap { get; init; }
        /// <summary>The first curve with the range of the piece on it, which gives exact directions.</summary>
        internal (int Curve, double Start, double End) Range { get; init; }
    }

    /// <summary>Compared with the contour or the element they belong to, distances up to this come from rounded coordinates.</summary>
    internal const double Rounding = 1e-6;
    /// <summary>
    /// Ends are joined up to this multiple of what comes from rounding in the smaller contour. Whether a contour is closed is
    /// decided by <see cref="LargestGap"/>.
    /// </summary>
    private const double Share = 100;
    private const int Limit = 2_000_000;
    private readonly Curve[] curves;
    private readonly List<Point> nodes = [];
    // Where a curve is cut, without its own ends. A crossing can still be the same as another place within its room.
    private readonly List<(double At, int Node, double Room)>[] cuts;

    /// <summary>The number of curve pairs is limited, so that no drawing blocks the import. Beyond it there are no areas.</summary>
    internal static CadCurveGraph? Create(IReadOnlyList<CadPreviewCanvas.Stroke> strokes, CancellationToken token)
    {
        if (strokes.Count == 0 || strokes.Any(stroke => stroke.Points.Any(point => !double.IsFinite(point.X) || !double.IsFinite(point.Y)))) return null;
        var graph = new CadCurveGraph(strokes);
        return graph.Cut(token) ? graph : null;
    }

    private CadCurveGraph(IReadOnlyList<CadPreviewCanvas.Stroke> strokes)
    {
        curves = [.. strokes.Select(stroke => new Curve(stroke))];
        cuts = [.. curves.Select(_ => new List<(double, int, double)>())];
    }

    internal List<Piece> Pieces { get; } = [];
    internal IReadOnlyList<Point> Nodes => nodes;
    /// <summary>The nodes at the two ends of each curve.</summary>
    internal (int Start, int End)[] Ends { get; private set; } = [];

    // Cutting -----------------------------------------------------------------------------------------------------

    private bool Cut(CancellationToken token)
    {
        FindEnds();
        var segments = new List<(int Curve, int Segment)>();
        for (int c = 0; c < curves.Length; c++)
            for (int i = 0; i + 1 < curves[c].Points.Length; i++) segments.Add((c, i));
        JoinFreeEnds(segments, token);

        var tree = Tree(segments, curve => curves[curve].Room);
        var near = new List<int>();
        var pairs = new List<(int First, int Second)>();
        for (int i = 0; i < segments.Count; i++)
        {
            token.ThrowIfCancellationRequested();
            var (curve, segment) = segments[i];
            tree.Near(curves[curve].Points[segment], curves[curve].Points[segment + 1], curves[curve].Room, near);
            foreach (int j in near)
                if (j > i && segments[j].Curve != curve && IsClose(segments[i], segments[j])) pairs.Add((i, j));
            if (pairs.Count > Limit) return false;
        }
        var shortest = Enumerable.Repeat(double.PositiveInfinity, nodes.Count).ToArray();
        for (int c = 0; c < curves.Length; c++)
            foreach (int node in new[] { Ends[c].Start, Ends[c].End }) shortest[node] = Math.Min(shortest[node], curves[c].Length);
        // The ends come first: where two curves touch, they do not cross once more just beside.
        foreach (var (i, j) in pairs)
        {
            TouchEnds(segments[i], segments[j], shortest);
            TouchEnds(segments[j], segments[i], shortest);
        }
        foreach (var (i, j) in pairs) Cross(segments[i], segments[j]);
        JoinCrossings();
        var known = new Dictionary<(int, int), List<Piece>>();
        for (int c = 0; c < curves.Length; c++) Divide(c, known);
        return true;
    }

    private CadSegmentTree Tree(List<(int Curve, int Segment)> segments, Func<int, double> room) =>
        new([.. segments.Select(at => (curves[at.Curve].Points[at.Segment], curves[at.Curve].Points[at.Segment + 1], room(at.Curve)))]);

    private bool IsClose((int Curve, int Segment) first, (int Curve, int Segment) second)
    {
        var (a, b) = (curves[first.Curve], curves[second.Curve]);
        Point p = a.Points[first.Segment], q = a.Points[first.Segment + 1], r = b.Points[second.Segment], s = b.Points[second.Segment + 1];
        double room = a.Room + b.Room;
        return !IsApart(p, q, r, s, room) && !IsApart(r, s, p, q, room);

        static bool IsApart(Point p, Point q, Point r, Point s, double room)
        {
            Vector along = q - p;
            double wide = room * along.Length * (1 + 1e-9), first = Cross(along, r - p), second = Cross(along, s - p);
            return Math.Min(first, second) > wide || Math.Max(first, second) < -wide;
        }
    }

    // Ends that are the same point within the accuracy of the coordinates there.
    private void FindEnds()
    {
        double cell = 4 * curves.Max(curve => Math.Max(curve.Accuracy(curve.Points[0]), curve.Accuracy(curve.Points[^1])));
        var near = new Dictionary<(long, long), List<int>>();
        var rooms = new List<double>();
        Ends = [.. curves.Select(curve => (Find(curve, curve.Points[0]), Find(curve, curve.Points[^1])))];

        int Find(Curve curve, Point point)
        {
            // Wider than for touching a curve, so that nothing touches it just beside its end.
            double room = 4 * curve.Accuracy(point);
            var (x, y) = ((long)Math.Floor(point.X / cell), (long)Math.Floor(point.Y / cell));
            for (long i = x - 1; i <= x + 1; i++)
                for (long j = y - 1; j <= y + 1; j++)
                    foreach (int node in near.GetValueOrDefault((i, j)) ?? [])
                        if (Point.Distance(nodes[node], point) <= Math.Max(room, rooms[node])) return node;
            nodes.Add(point);
            rooms.Add(room);
            if (!near.TryGetValue((x, y), out var list)) near[(x, y)] = list = [];
            list.Add(nodes.Count - 1);
            return nodes.Count - 1;
        }
    }

    /// <summary>
    /// Joins the ends that meet nothing with the nearest end, or otherwise with the nearest curve. How far they can be apart
    /// depends on all that is connected there, so the number of elements in a contour does not matter. A line of any length can
    /// touch a contour, so the smaller contour always limits what is joined. The closest ones are joined first. What is
    /// connected grows with it, until nothing is left within reach.
    /// </summary>
    private void JoinFreeEnds(List<(int Curve, int Segment)> segments, CancellationToken token)
    {
        // What is connected end to end is one contour. What only touches it is connected as well, but no part of it.
        Parts contours = new(curves), connected = new(curves);
        var endingAt = new List<int>[nodes.Count];
        for (int node = 0; node < endingAt.Length; node++) endingAt[node] = [];
        for (int c = 0; c < curves.Length; c++)
        {
            endingAt[Ends[c].Start].Add(c);
            endingAt[Ends[c].End].Add(c);
        }
        foreach (var ending in endingAt)
            foreach (int other in ending.Skip(1)) Join(ending[0], other);
        var free = Enumerable.Range(0, endingAt.Length).Where(node => endingAt[node].Count == 1).ToHashSet();
        var near = new List<int>();
        for (bool joined = true; joined && free.Count > 0;)
        {
            token.ThrowIfCancellationRequested();
            var own = Enumerable.Range(0, curves.Length).Select(curve => Rounding * contours.Extent(curve)).ToArray();
            var reach = Enumerable.Range(0, curves.Length).Select(curve => Rounding * connected.Extent(curve)).ToArray();
            var tree = Tree(segments, curve => curves[curve].Room + Share * own[curve]);
            var found = free.Select(node => Nearest(node, own, reach, tree)).OfType<(int Node, double Distance, int Curve, int End, double At)>().OrderBy(x => x.Distance).ThenBy(x => x.Node).ToArray();
            joined = false;
            foreach (var (node, _, curve, end, at) in found)
            {
                // Its partner may have joined it already.
                if (!free.Contains(node)) continue;
                int curveThere = endingAt[node][0];
                if (end < 0)
                {
                    cuts[curve].Add((at, node, 0));
                    connected.Join(curveThere, curve);
                }
                else
                {
                    int target = at == 0 ? Ends[curve].Start : Ends[curve].End;
                    // Both ends of an element at one place would make it disappear.
                    if (target == node || curveThere != curve && (target == Ends[curveThere].Start || target == Ends[curveThere].End) || Folds(curveThere, node, target)) continue;
                    Ends[curveThere] = (Ends[curveThere].Start == node ? target : Ends[curveThere].Start, Ends[curveThere].End == node ? target : Ends[curveThere].End);
                    endingAt[target].Add(curveThere);
                    endingAt[node].Clear();
                    free.Remove(target);
                    Join(curveThere, curve);
                }
                free.Remove(node);
                joined = true;
            }
        }

        (int Node, double Distance, int Curve, int End, double At)? Nearest(int node, double[] contour, double[] reach, CadSegmentTree tree)
        {
            int own = endingAt[node][0];
            var point = nodes[node];
            (double Distance, int Curve, int End, double At) end = (double.PositiveInfinity, -1, -1, 0), beside = end;
            tree.Near(point, point, curves[own].Room, near);
            foreach (int i in near)
            {
                var (c, segment) = segments[i];
                var curve = curves[c];
                // A line of any length can pass here, but beside a small contour it is still not the same place.
                double most = Share * Math.Min(contour[own], contour[c]);
                foreach (var (at, target, position) in new[] { (0, Ends[c].Start, 0d), (curve.Points.Length - 2, Ends[c].End, curve.Points.Length - 1d) })
                    // A contour of one element closes itself, but no element shrinks to a point.
                    if (segment == at && target != node && Point.Distance(nodes[target], point) is var distance && distance <= most && distance < end.Distance
                        && (c != own || curve.Length > 8 * distance)) end = (distance, c, 0, position);
                if (c == own) continue;
                double nearest = curve.Nearest(point, segment), away = Point.Distance(curve.At(nearest), point);
                if (away <= Math.Min(most, Math.Max(reach[own], reach[c])) + curve.Accuracy() + curve.Slack && away < beside.Distance) beside = (away, c, -1, nearest);
            }
            var best = beside.Curve >= 0 && (end.Curve < 0 || beside.Distance <= curves[beside.Curve].Accuracy()) ? beside : end;
            return best.Curve < 0 ? null : (node, best.Distance, best.Curve, best.End, best.At);
        }

        // Two lines between the same ends lie on each other. That is a void that narrows to nothing, and it has to stay one.
        bool Folds(int own, int node, int target)
        {
            int other = Ends[own].Start == node ? Ends[own].End : Ends[own].Start;
            return curves[own].Points.Length == 2 && endingAt[target].Exists(c => curves[c].Points.Length == 2 && (Ends[c].Start == other || Ends[c].End == other));
        }

        void Join(int first, int second)
        {
            contours.Join(first, second);
            connected.Join(first, second);
        }
    }

    /// <summary>Which curves belong together, and the extent of all of them.</summary>
    private sealed class Parts(Curve[] curves)
    {
        private readonly int[] root = [.. Enumerable.Range(0, curves.Length)];
        private readonly (double MinX, double MinY, double MaxX, double MaxY)[] bounds = [.. curves.Select(curve => curve.Bounds)];

        internal double Extent(int curve) => bounds[Root(curve)] is var (minX, minY, maxX, maxY) ? Math.Max(maxX - minX, maxY - minY) : 0;

        internal void Join(int first, int second)
        {
            var (a, b) = (Root(first), Root(second));
            if (a == b) return;
            root[b] = a;
            bounds[a] = (Math.Min(bounds[a].MinX, bounds[b].MinX), Math.Min(bounds[a].MinY, bounds[b].MinY), Math.Max(bounds[a].MaxX, bounds[b].MaxX), Math.Max(bounds[a].MaxY, bounds[b].MaxY));
        }

        private int Root(int curve)
        {
            while (root[curve] != curve) curve = root[curve] = root[root[curve]];
            return curve;
        }
    }

    // An end that lies on another curve cuts it there.
    private void TouchEnds((int Curve, int Segment) at, (int Curve, int Segment) other, double[] shortest)
    {
        var (curve, on) = (curves[at.Curve], curves[other.Curve]);
        if (at.Segment == 0) Touch(curve.Points[0], Ends[at.Curve].Start);
        if (at.Segment == curve.Points.Length - 2) Touch(curve.Points[^1], Ends[at.Curve].End);

        void Touch(Point end, int node)
        {
            if (node == Ends[other.Curve].Start || node == Ends[other.Curve].End) return;
            double position = on.Nearest(end, other.Segment), away = Point.Distance(on.At(position), end);
            // Where the curve is only known roughly, an element there that is as short as the distance shows that they are apart.
            if (away <= on.Accuracy() + curve.Accuracy() || away <= on.Slack && 2 * away <= shortest[node])
                if (!cuts[other.Curve].Exists(cut => cut.Node == node && Math.Abs(cut.At - position) <= 1)) cuts[other.Curve].Add((position, node, 0));
        }
    }

    private void Cross((int Curve, int Segment) first, (int Curve, int Segment) second)
    {
        var (a, b) = (curves[first.Curve], curves[second.Curve]);
        var (i, j) = (first.Segment, second.Segment);
        Vector d = a.Points[i + 1] - a.Points[i], e = b.Points[j + 1] - b.Points[j], between = b.Points[j] - a.Points[i];
        double cross = Cross(d, e);
        if (Math.Abs(cross) <= 1e-12 * d.Length * e.Length) return;
        double s = Cross(between, e) / cross, u = Cross(between, d) / cross;
        if (s is < 0 or > 1 || u is < 0 or > 1) return;
        if (Refine(a, i + s, b, j + u) is not var (onFirst, onSecond)) return;
        if (IsContact(first.Curve, onFirst, second.Curve, onSecond)) return;
        double room = Rounding * Math.Min(a.Length, b.Length) + a.Accuracy() + b.Accuracy();
        nodes.Add(a.At(onFirst));
        cuts[first.Curve].Add((onFirst, nodes.Count - 1, room));
        cuts[second.Curve].Add((onSecond, nodes.Count - 1, room));
    }

    /// <summary>
    /// Whether two curves have met already just beside a crossing and stay together up to there. An end that reaches a little
    /// beyond the other curve crosses it, and so do rounded tangents at a fillet.
    /// </summary>
    private bool IsContact(int first, double onFirst, int second, double onSecond)
    {
        var (a, b) = (curves[first], curves[second]);
        foreach (int node in new[] { Ends[first].Start, Ends[first].End, Ends[second].Start, Ends[second].End })
            foreach (double from in Places(first, node))
                foreach (double to in Places(second, node))
                {
                    double apart = Point.Distance(a.At(from), b.At(to));
                    var middle = a.At((from + onFirst) / 2);
                    double beside = b.Nearest(middle, Math.Clamp((int)((to + onSecond) / 2), 0, b.Points.Length - 2));
                    if (Point.Distance(b.At(beside), middle) <= apart + 4 * (a.Accuracy() + b.Accuracy())) return true;
                }
        return false;

        IEnumerable<double> Places(int curve, int node)
        {
            if (Ends[curve].Start == node) yield return 0;
            if (Ends[curve].End == node) yield return curves[curve].Points.Length - 1;
            foreach (var cut in cuts[curve])
                if (cut.Node == node) yield return cut.At;
        }
    }

    // Several curves through one point cross in pairs, and each crossing is calculated on its own. Nothing else is moved.
    private void JoinCrossings()
    {
        var same = Enumerable.Range(0, nodes.Count).ToArray();
        // An end is where the drawing puts it, and two ends stay two.
        var isEnd = new bool[nodes.Count];
        foreach (var (start, end) in Ends) isEnd[start] = isEnd[end] = true;
        for (int c = 0; c < curves.Length; c++)
        {
            cuts[c].Add((0, Ends[c].Start, 0));
            cuts[c].Add((curves[c].Points.Length - 1, Ends[c].End, 0));
            cuts[c].Sort((x, y) => x.At.CompareTo(y.At));
            for (int i = 1; i < cuts[c].Count; i++)
            {
                var (before, after) = (cuts[c][i - 1], cuts[c][i]);
                double room = isEnd[before.Node] ? after.Room : isEnd[after.Node] ? before.Room : Math.Min(before.Room, after.Room);
                if (Point.Distance(nodes[before.Node], nodes[after.Node]) > room) continue;
                var (first, second) = (Root(before.Node), Root(after.Node));
                if (first == second || isEnd[first] && isEnd[second]) continue;
                if (isEnd[second]) same[first] = second;
                else same[second] = first;
            }
        }
        foreach (var list in cuts)
            for (int i = 0; i < list.Count; i++) list[i] = list[i] with { Node = Root(list[i].Node) };

        int Root(int node)
        {
            while (same[node] != node) node = same[node] = same[same[node]];
            return node;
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
        double small = Rounding * curve.Length + curve.Accuracy();
        var from = cuts[index][0];
        foreach (var to in cuts[index].Skip(1))
        {
            var points = new List<Point> { nodes[from.Node] };
            for (int i = (int)Math.Floor(from.At) + 1; i < to.At; i++) points.Add(curve.Points[i]);
            points.Add(nodes[to.Node]);
            double length = Enumerable.Range(1, points.Count - 1).Sum(i => Point.Distance(points[i - 1], points[i]));
            // Two cuts at the same node are one. Only a loop that really leads away and back is a piece.
            if (from.Node == to.Node && length <= 8 * small) continue;
            var key = (Math.Min(from.Node, to.Node), Math.Max(from.Node, to.Node));
            if (!known.TryGetValue(key, out var same)) known[key] = same = [];
            var middle = curve.At((from.At + to.At) / 2);
            var twin = same.FirstOrDefault(piece =>
            {
                var other = curves[piece.Range.Curve];
                // As far apart as their ends, they lie on each other as well as the drawing can tell.
                double ends = Math.Max(Beside(curve.At(from.At), piece), Beside(curve.At(to.At), piece));
                double room = 4 * (ends + curve.Accuracy() + other.Accuracy() + curve.Slack + other.Slack);
                return Math.Abs(piece.Length - length) <= room + length * 1e-3 && Beside(middle, piece) <= room;
            });
            if (twin is not null) { if (!twin.Curves.Contains(index)) twin.Curves.Add(index); }
            else
            {
                var piece = new Piece(from.Node, to.Node, [.. points], length, [index]) { Range = (index, from.At, to.At) };
                same.Add(piece);
                Pieces.Add(piece);
            }
            from = to;
        }

        double Beside(Point point, Piece piece)
        {
            var other = curves[piece.Range.Curve];
            int first = Math.Clamp((int)piece.Range.Start, 0, other.Points.Length - 2), last = Math.Clamp((int)Math.Ceiling(piece.Range.End) - 1, first, other.Points.Length - 2);
            int segment = Enumerable.Range(first, last - first + 1).MinBy(i => CadPreviewCanvas.Distance(point, other.Points[i], other.Points[i + 1]));
            return Point.Distance(other.At(other.Nearest(point, segment)), point);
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
            walks.Add(([.. steps], Area(Outline(steps))));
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

    // Calculated from one of its points, so that a position far from the origin costs no accuracy.
    private static double Area(Point[] outline)
    {
        double sum = 0;
        for (int i = 1; i + 1 < outline.Length; i++) sum += Cross(outline[i] - outline[0], outline[i + 1] - outline[0]) / 2;
        return sum;
    }

    /// <summary>Whether a walk encloses a point. The exact curves decide, not the points they are drawn with.</summary>
    internal bool Contains(int[] steps, Point[] outline, Point point)
    {
        bool inside = false;
        for (int i = 0, last = outline.Length - 1; i < outline.Length; last = i++)
        {
            var (a, b) = (outline[i], outline[last]);
            if (a.Y > point.Y != b.Y > point.Y && point.X < (b.X - a.X) * (point.Y - a.Y) / (b.Y - a.Y) + a.X) inside = !inside;
        }
        foreach (int step in steps)
            if (Conic(Pieces[step >> 1]) is { } conic && conic.IsNearEdge(point))
                foreach (var (from, to) in Chords(Pieces[step >> 1]))
                    if (conic.IsBeyond(from, to, point)) inside = !inside;
        return inside;
    }

    /// <summary>How far a piece can lie beside its points.</summary>
    internal double Deviation(int piece) => Conic(Pieces[piece])?.Deviation ?? 0;

    private Curve? Conic(Piece piece) => !piece.IsGap && curves[piece.Range.Curve] is { IsConic: true } conic ? conic : null;

    private static IEnumerable<(double From, double To)> Chords(Piece piece)
    {
        double from = piece.Range.Start;
        for (double next = Math.Floor(from) + 1; next < piece.Range.End; next++)
        {
            yield return (from, next);
            from = next;
        }
        yield return (from, piece.Range.End);
    }

    /// <summary>The position halfway along a piece.</summary>
    internal Point Middle(Piece piece) => piece.IsGap ? piece.Points[0] + (piece.Points[1] - piece.Points[0]) / 2
        : curves[piece.Range.Curve].At((piece.Range.Start + piece.Range.End) / 2);

    /// <summary>
    /// The largest distance between two elements that follow each other on a closed walk, whether it was closed as a gap or the
    /// ends were joined.
    /// </summary>
    internal double LargestGap(int[] steps)
    {
        double largest = 0;
        for (int i = 0; i < steps.Length; i++)
        {
            var (piece, next) = (steps[i], steps[(i + 1) % steps.Length]);
            largest = Math.Max(largest, Pieces[piece >> 1].IsGap ? Pieces[piece >> 1].Length : Pieces[next >> 1].IsGap ? 0 : Point.Distance(End(piece, false), End(next, true)));
        }
        return largest;

        Point End(int step, bool first)
        {
            var (curve, start, end) = Pieces[step >> 1].Range;
            return curves[curve].At(first == ((step & 1) == 0) ? start : end);
        }
    }

    /// <summary>The accuracy of a position on a curve, and the largest distance from it that comes from rounded coordinates.</summary>
    internal double RoundingOf(int curve) => curves[curve].Accuracy() + Rounding * curves[curve].Length;

    private static double Cross(Vector a, Vector b) => a.X * b.Y - a.Y * b.X;

    /// <summary>A curve of the drawing. A position on it counts its points, so 2.5 lies halfway between the third and the fourth.</summary>
    private sealed class Curve
    {
        private readonly Point center;
        private readonly Vector u, v;
        private readonly double start, step, largest, accuracy;

        internal Curve(CadPreviewCanvas.Stroke stroke)
        {
            Points = stroke.Points;
            // The points of an approximated curve lie on it only within the accuracy of the preview.
            Slack = stroke.Conic is null && !stroke.IsStraight && Points.Length > 2 ? .01 : 0;
            if (stroke.Conic is { } conic)
            {
                IsConic = true;
                center = new(conic.Center.X, conic.Center.Y);
                (u, v) = (new(conic.U.X, conic.U.Y), new(conic.V.X, conic.V.Y));
                (start, step) = (conic.StartParameter, conic.Sweep / (Points.Length - 1));
                Deviation = Math.Max(u.Length, v.Length) * 2 * (1 - Math.Cos(Math.Abs(step) / 2));
                largest = Math.Max(Math.Abs(center.X), Math.Abs(center.Y)) + Math.Max(u.Length, v.Length);
            }
            Bounds = (Points.Min(p => p.X), Points.Min(p => p.Y), Points.Max(p => p.X), Points.Max(p => p.Y));
            Length = Enumerable.Range(1, Points.Length - 1).Sum(i => Point.Distance(Points[i - 1], Points[i]));
            accuracy = Spacing(new[] { largest, -Bounds.MinX, Bounds.MaxX, -Bounds.MinY, Bounds.MaxY }.Max());
        }

        internal Point[] Points { get; }
        internal bool IsConic { get; }
        /// <summary>How far the exact curve can lie beside the line through its points.</summary>
        internal double Deviation { get; }
        internal double Slack { get; }
        internal double Length { get; }
        internal (double MinX, double MinY, double MaxX, double MaxY) Bounds { get; }
        /// <summary>How far from its points something can touch the curve.</summary>
        internal double Room => Deviation + Slack + accuracy;

        /// <summary>The accuracy of a calculated position on the curve.</summary>
        internal double Accuracy() => accuracy;

        /// <summary>The accuracy of one of its ends, which a line has from the drawing itself.</summary>
        internal double Accuracy(Point end) => Spacing(Math.Max(largest, Math.Max(Math.Abs(end.X), Math.Abs(end.Y))));

        // A few steps between neighbouring numbers of this size.
        private static double Spacing(double value) => (Math.BitIncrement(value) - value) * 16;

        // Where the conic is the unit circle.
        private Vector Local(Point point)
        {
            var at = point - center;
            double size = Cross(u, v);
            return new(Cross(at, v) / size, Cross(u, at) / size);
        }

        /// <summary>Whether a point can lie between the curve and the line through its points.</summary>
        internal bool IsNearEdge(Point point) => Local(point).Length is <= 1 and var away && away >= Math.Cos(step / 2) * (1 - 1e-12);

        /// <summary>Whether a point lies between the curve and the straight line from one position to another.</summary>
        internal bool IsBeyond(double from, double to, Point point)
        {
            var (sine, cosine) = Math.SinCos(start + step * (from + to) / 2);
            var at = Local(point);
            return at.Length <= 1 && at.X * cosine + at.Y * sine > Math.Cos(step * (to - from) / 2);
        }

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
