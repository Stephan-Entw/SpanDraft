using System.Collections.Immutable;
using Avalonia;
using SpanDraft.Import;

namespace SpanDraft.Desktop;

/// <summary>One area of the drawing that contours enclose: a profile, a part of it where lines divide it, or a void.</summary>
/// <param name="Id">Its number in <see cref="CadProfileAreas"/>.</param>
/// <param name="Outline">The closed line around it, in drawing coordinates.</param>
/// <param name="Voids">The closed lines around its voids.</param>
/// <param name="IsOpen">Whether a contour is not exactly closed: a part of it is missing, an element reaches beyond it, or lines
/// inside belong to no closed contour.</param>
internal sealed record CadProfileArea(int Id, Point[] Outline, ImmutableArray<Point[]> Voids, bool IsOpen);

/// <summary>
/// The areas a click can fill, found once for a drawing space. A profile is what one closed contour encloses, without its
/// voids, and each void is an area as well. Lines that only run through it, such as extension, dimension and centre lines, do not divide it, and the sheet of
/// the drawing is no profile. The result only names elements of the drawing. Whether they form a section is decided by the
/// preparation alone.
/// </summary>
internal sealed class CadProfileAreas
{
    /// <summary>At most this part of a contour can be missing.</summary>
    private const double MissingShare = 1d / 3;
    /// <summary>Compared with the largest profile, anything smaller is a symbol and no choice of its own.</summary>
    private const double SymbolShare = 1d / 20;
    /// <summary>Compared with the largest profile, an open area smaller than this is no choice of its own either.</summary>
    private const double StripShare = 1d / 10;
    /// <summary>Compared with the element that ends there, a distance below this is a gap in its contour and no missing side.</summary>
    private const double GapShare = 1d / 100;
    /// <summary>What fills at least this part of its extent is a rectangle, as a sheet is.</summary>
    private const double SheetShare = .98;

    private sealed class Face
    {
        internal required int Id { get; init; }
        internal required int[] Steps { get; init; }
        internal required CadCurveGraph Graph { get; init; }
        internal required Point[] Outline { get; init; }
        internal required double Size { get; init; }
        internal required int Group { get; init; }
        /// <summary>The connected contours that lie directly in it.</summary>
        internal List<int> Inside { get; } = [];
        internal HashSet<int> Lines { get; } = [];
        internal bool IsMaterial { get; set; }
        /// <summary>Lines ran from edge to edge in it, as in a side view or a hatched area.</summary>
        internal bool WasDivided { get; set; }
        internal CadProfileArea? Described { get; set; }
        internal double MinX, MinY, MaxX, MaxY;
        internal double Extent => Math.Max(MaxX - MinX, MaxY - MinY);
        internal bool Contains(Point point) => point.X >= MinX && point.X <= MaxX && point.Y >= MinY && point.Y <= MaxY && Graph.Contains(Steps, Outline, point);
    }

    /// <summary>What is connected: the walk around it, its faces, and the face it lies in.</summary>
    private sealed class Group
    {
        internal int[] Around { get; set; } = [];
        internal List<Face> Faces { get; } = [];
        internal Face? Parent { get; set; }
        internal bool IsSheet { get; set; }
    }

    private readonly CadCurveGraph graph;
    private readonly IReadOnlyList<CadPreviewCanvas.Stroke> strokes;
    private readonly List<Face> faces = [];
    private readonly List<Group> groups = [];
    private readonly Dictionary<int, Face> left = [];
    private readonly Dictionary<ImportEntityId, int> curveOf = [];
    // For each curve the first one of its course, and what is known about a course at that index.
    private readonly int[] course;
    private readonly (int Start, int End)[] courseEnds;
    private readonly double[] courseLength;
    private readonly HashSet<int> joints = [];
    // The pieces around the areas, and the curves of open chains.
    private readonly HashSet<int> borders;
    private readonly HashSet<int> chained = [];
    private readonly IReadOnlyList<Point> labels;

    /// <param name="drawn">The elements of the drawing space.</param>
    /// <param name="token">Cancels the search.</param>
    /// <param name="labels">Where its texts and dimensions are, in drawing coordinates.</param>
    internal static CadProfileAreas? Find(IEnumerable<CadPreviewCanvas.Stroke> drawn, CancellationToken token, IReadOnlyList<Point>? labels = null)
    {
        var strokes = drawn.Where(stroke => stroke.Points.Length > 1).ToArray();
        return CadCurveGraph.Create(strokes, token) is { } graph ? new(graph, strokes, labels ?? [], token) : null;
    }

    private CadProfileAreas(CadCurveGraph graph, IReadOnlyList<CadPreviewCanvas.Stroke> strokes, IReadOnlyList<Point> labels, CancellationToken token)
    {
        (this.graph, this.strokes, this.labels) = (graph, strokes, labels);
        for (int i = 0; i < strokes.Count; i++) curveOf.TryAdd(strokes[i].Curve, i);
        (course, courseEnds, courseLength) = FindCourses();
        // What is left out on the way is remembered, so that nothing that can be a void disappears unnoticed.
        var original = graph.Pieces.Select(piece => piece.Curves.ToArray()).ToArray();
        var through = LinesThrough();
        foreach (var piece in graph.Pieces) piece.Curves.RemoveAll(through.Contains);
        var drawn = Enumerable.Range(0, graph.Pieces.Count).Where(i => graph.Pieces[i].Curves.Count > 0).ToHashSet();
        var closed = CloseGaps(drawn, token);
        var alive = Enclose(drawn, closed, token);
        if (CloseChains(drawn, closed, alive, token)) alive = Enclose(drawn, closed, token);
        // The fields of a title block are left as they are: they tell the sheet from a profile.
        var sheets = groups.Where(group => group.Parent is null && IsSheet(group)).SelectMany(group => group.Faces).SelectMany(face => face.Steps).Select(step => step >> 1).ToHashSet();
        var divided = new List<Point>();
        while (DividingLines(alive, sheets) is { Count: > 0 } lines)
        {
            divided.AddRange(alive.Where(i => graph.Pieces[i].Curves.All(lines.Contains) && !graph.Pieces[i].IsGap).Select(i => graph.Middle(graph.Pieces[i])));
            foreach (int i in drawn.ToArray())
            {
                graph.Pieces[i].Curves.RemoveAll(lines.Contains);
                if (graph.Pieces[i].Curves.Count == 0) drawn.Remove(i);
            }
            alive = Enclose(drawn, closed, token);
        }
        foreach (var at in divided)
            if (Innermost(at) is { } face) face.WasDivided = true;
        borders = alive;
        AssignLines(original, drawn, alive);
        Interpret();
    }

    // Finding -----------------------------------------------------------------------------------------------------

    /// <summary>Finds the faces between the given pieces. Pieces that enclose nothing are left out, and doubtful gaps are open again.</summary>
    private HashSet<int> Enclose(HashSet<int> drawn, HashSet<int> closed, CancellationToken token)
    {
        while (true)
        {
            token.ThrowIfCancellationRequested();
            HashSet<int> alive = [.. drawn, .. closed];
            RemoveEnds(alive);
            var walks = graph.Walks(alive);
            // A line with the same area on both sides, such as one from the outer contour to a hole, divides nothing.
            var within = walks.SelectMany((walk, i) => walk.Steps.Select(step => (Piece: step >> 1, Walk: i))).GroupBy(x => x.Piece)
                .Where(sides => sides.Select(side => side.Walk).Distinct().Count() == 1).Select(sides => sides.Key).ToArray();
            if (within.Length > 0)
            {
                drawn.ExceptWith(within);
                closed.ExceptWith(within);
                continue;
            }
            var doubtful = walks.Where(walk => walk.Area > 0 && Missing(walk.Steps)).SelectMany(walk => walk.Steps).Select(step => step >> 1).Where(closed.Contains).ToArray();
            closed.ExceptWith(doubtful);
            if (doubtful.Length > 0) continue;
            Arrange(alive, walks, token);
            return alive;
        }

        bool Missing(int[] steps)
        {
            double gaps = steps.Where(step => graph.Pieces[step >> 1].IsGap).Sum(step => graph.Pieces[step >> 1].Length);
            return gaps > 0 && gaps > MissingShare * steps.Sum(step => graph.Pieces[step >> 1].Length);
        }
    }

    /// <summary>
    /// An element that was drawn in several parts is one course: straight parts that go on in the same direction, or round ones,
    /// joined where nothing else meets them. So the division does not decide what runs through a contour or where it goes on.
    /// </summary>
    private (int[] Course, (int, int)[] Ends, double[] Length) FindCourses()
    {
        int[] meeting = Degrees(Enumerable.Range(0, graph.Pieces.Count));
        var ending = Enumerable.Range(0, strokes.Count).SelectMany(curve => new[] { (Node: graph.Ends[curve].Start, Curve: curve), (Node: graph.Ends[curve].End, Curve: curve) }).ToLookup(x => x.Node, x => x.Curve);
        var root = Enumerable.Range(0, strokes.Count).ToArray();
        foreach (var node in ending)
            if (meeting[node.Key] == 2 && node.ToArray() is [var first, var second] && first != second && GoesOn(node.Key, first, second))
            {
                joints.Add(node.Key);
                var (a, b) = (Root(first), Root(second));
                root[Math.Max(a, b)] = Math.Min(a, b);
            }
        for (int curve = 0; curve < root.Length; curve++) root[curve] = Root(curve);
        var (ends, length) = (graph.Ends.ToArray(), new double[root.Length]);
        foreach (var parts in Enumerable.Range(0, root.Length).GroupBy(curve => root[curve]))
        {
            length[parts.Key] = parts.Sum(LengthOf);
            if (parts.Skip(1).Any())
                ends[parts.Key] = parts.SelectMany(curve => new[] { graph.Ends[curve].Start, graph.Ends[curve].End }).Where(node => !joints.Contains(node)).ToArray() is [var start, var end]
                    ? (start, end) : (graph.Ends[parts.Key].Start, graph.Ends[parts.Key].Start);
        }
        return (root, ends, length);

        bool GoesOn(int node, int first, int second)
        {
            if (strokes[first].IsStraight != strokes[second].IsStraight) return false;
            if (!strokes[first].IsStraight) return true;
            Point at = graph.Nodes[node], from = graph.Nodes[Other(first)], to = graph.Nodes[Other(second)];
            double whole = Point.Distance(from, to);
            return CadPreviewCanvas.Distance(at, from, to) <= 4 * (CadCurveGraph.Rounding * whole + graph.RoundingOf(first)) && whole > Math.Max(Point.Distance(from, at), Point.Distance(at, to));

            int Other(int curve) => graph.Ends[curve].Start == node ? graph.Ends[curve].End : graph.Ends[curve].Start;
        }

        int Root(int curve)
        {
            while (root[curve] != curve) curve = root[curve] = root[root[curve]];
            return curve;
        }
    }

    private IEnumerable<int> CoursesOf(CadCurveGraph.Piece piece) => piece.Curves.Select(curve => course[curve]).Distinct();

    private HashSet<int> CurvesOf(HashSet<int> courses) => [.. Enumerable.Range(0, strokes.Count).Where(curve => courses.Contains(course[curve]))];

    /// <summary>
    /// The straight lines that end in the middle of another element, which continues on both sides. They cannot belong to a
    /// contour, because that element would have to end there. Examples are hatch lines, axes and the edges of a side view. Where
    /// two elements end together they form a corner, and the line through it is the foreign one.
    /// </summary>
    private HashSet<int> DividingLines(HashSet<int> alive, HashSet<int> sheets)
    {
        var at = alive.SelectMany(i => new[] { (Node: graph.Pieces[i].From, Piece: i), (Node: graph.Pieces[i].To, Piece: i) }).ToLookup(x => x.Node, x => x.Piece);
        var lines = new HashSet<int>();
        var ending = course.Distinct().SelectMany(curve => new[] { (Node: courseEnds[curve].Start, Curve: curve), (Node: courseEnds[curve].End, Curve: curve) }).ToLookup(x => x.Node, x => x.Curve);
        foreach (int i in alive)
        {
            if (sheets.Contains(i)) continue;
            var piece = graph.Pieces[i];
            foreach (int curve in CoursesOf(piece))
            {
                if (!strokes[curve].IsStraight || lines.Contains(curve)) continue;
                var (start, end) = courseEnds[curve];
                foreach (int node in new[] { piece.From, piece.To })
                    if ((node == start || node == end) && !Corner(node, piece) && at[node].Where(other => other != i).SelectMany(other => CoursesOf(graph.Pieces[other]))
                        .Where(other => !CoursesOf(piece).Contains(other)).GroupBy(other => other).Any(other => other.Count() > 1)) lines.Add(curve);
            }
        }
        return CurvesOf(lines);

        bool Corner(int node, CadCurveGraph.Piece piece) => at[node].Any(other => graph.Pieces[other] != piece
            && (graph.Pieces[other].IsGap || CoursesOf(graph.Pieces[other]).Any(curve => !CoursesOf(piece).Contains(curve) && ending[node].Contains(curve))));
    }

    /// <summary>
    /// The lines that belong to no contour: they end freely and cross or touch contours on their way, and no contour needs them to
    /// be closed. An element of a contour can end freely at a gap or stick out at a corner, but then its neighbor depends on it.
    /// </summary>
    private HashSet<int> LinesThrough()
    {
        int[] meeting = Degrees(Enumerable.Range(0, graph.Pieces.Count));
        var nodesOf = Enumerable.Range(0, strokes.Count).Select(_ => new HashSet<int>()).ToArray();
        var at = new List<CadCurveGraph.Piece>[graph.Nodes.Count];
        for (int node = 0; node < at.Length; node++) at[node] = [];
        foreach (var piece in graph.Pieces)
        {
            at[piece.From].Add(piece);
            at[piece.To].Add(piece);
            foreach (int curve in CoursesOf(piece)) nodesOf[curve].UnionWith(new[] { piece.From, piece.To }.Where(node => !joints.Contains(node)));
        }
        var through = new HashSet<int>();
        foreach (int curve in course.Distinct())
        {
            var (start, end) = courseEnds[curve];
            if (start != end && nodesOf[curve].Count > 2 && (IsFree(start, curve) || IsFree(end, curve))) through.Add(curve);
        }
        // Lines that only meet each other are no reason to leave any of them out.
        through = [.. through.Where(curve => nodesOf[curve].Any(node => at[node].Any(piece => CoursesOf(piece).Any(other => !through.Contains(other)))))];
        // What ends at the open end continues the contour rather than what only passes it.
        while ((through.FirstOrDefault(curve => IsNeeded(curve, [courseEnds[curve].Start, courseEnds[curve].End]), -1) is >= 0 and var needed ? needed
            : through.FirstOrDefault(curve => IsNeeded(curve, nodesOf[curve]), -1)) is >= 0 and var next) through.Remove(next);
        return CurvesOf(through);

        // A round contour with a gap ends freely as well, but not far from where it goes on.
        bool IsFree(int node, int curve) => meeting[node] == 1 && (strokes[curve].IsStraight || !GoesOn(node, GapShare * courseLength[curve]));

        bool GoesOn(int node, double near) => graph.Ends.Any(other => IsBeside(node, other.Start, near) || IsBeside(node, other.End, near));

        bool IsBeside(int node, int other, double near) => other != node && Point.Distance(graph.Nodes[node], graph.Nodes[other]) <= near;

        bool IsNeeded(int curve, IEnumerable<int> nodes) => nodes.Any(node => Others(node) is [var alone] && Others(alone.From == node ? alone.To : alone.From).Length > 1 && !IsAtGap(node, alone));

        // Where the contour goes on just beside its end, it only has a gap there, and an axis can run through it.
        bool IsAtGap(int node, CadCurveGraph.Piece alone)
        {
            double near = GapShare * CoursesOf(alone).Where(curve => !through.Contains(curve)).Max(curve => courseLength[curve]);
            return Enumerable.Range(0, at.Length).Any(other => IsBeside(node, other, near) && Others(other).Length == 1);
        }

        CadCurveGraph.Piece[] Others(int node) => [.. at[node].Where(piece => !CoursesOf(piece).All(through.Contains))];
    }

    private int[] Degrees(IEnumerable<int> alive)
    {
        var degrees = new int[graph.Nodes.Count];
        foreach (int i in alive)
        {
            degrees[graph.Pieces[i].From]++;
            degrees[graph.Pieces[i].To]++;
        }
        return degrees;
    }

    // What ends freely encloses nothing.
    private void RemoveEnds(HashSet<int> alive)
    {
        int[] degrees = Degrees(alive);
        var at = alive.SelectMany(i => new[] { (Node: graph.Pieces[i].From, Piece: i), (Node: graph.Pieces[i].To, Piece: i) }).ToLookup(x => x.Node, x => x.Piece);
        var free = new Stack<int>(Enumerable.Range(0, degrees.Length).Where(node => degrees[node] == 1));
        while (free.TryPop(out int node))
            foreach (int i in at[node])
            {
                if (!alive.Remove(i)) continue;
                foreach (int end in new[] { graph.Pieces[i].From, graph.Pieces[i].To })
                    if (--degrees[end] == 1) free.Push(end);
            }
    }

    /// <summary>
    /// Two free ends that are each other's nearest one are taken as the two sides of a gap, so that a click also finds a profile
    /// whose contour is not closed. The gap stays open: the preparation shows it to the user.
    /// </summary>
    private HashSet<int> CloseGaps(HashSet<int> drawn, CancellationToken token)
    {
        int[] degrees = Degrees(drawn);
        var free = Enumerable.Range(0, degrees.Length).Where(node => degrees[node] == 1).ToArray();
        if (free.Length is < 2 or > 5000) return [];
        var pieces = drawn.Select(i => graph.Pieces[i]).ToArray();
        // The two ends of a chain that hardly bends, such as a single line, have nothing to close. How many elements it has does not matter.
        var alone = Chains(drawn, degrees).Where(chain => LacksTooMuch(chain.First, chain.Last, chain.Pieces)).Select(chain => (Math.Min(chain.First, chain.Last), Math.Max(chain.First, chain.Last))).ToHashSet();
        var nearest = new Dictionary<int, int>();
        foreach (int node in free)
        {
            token.ThrowIfCancellationRequested();
            double least = double.PositiveInfinity;
            foreach (int other in free)
                if (other != node && !alone.Contains((Math.Min(node, other), Math.Max(node, other))) && Point.Distance(graph.Nodes[node], graph.Nodes[other]) is var distance && distance < least)
                    (least, nearest[node]) = (distance, other);
        }
        var closed = new HashSet<int>();
        foreach (var (node, other) in nearest.Where(pair => pair.Key < pair.Value && nearest.GetValueOrDefault(pair.Value, -1) == pair.Key))
            if (Close(node, other, pieces, token) is { } gap) closed.Add(gap);
        return closed;
    }

    /// <summary>
    /// Closes the chains that enclose nothing yet from one end to the other. Marks beside a gap can be closer to its ends than
    /// they are to each other.
    /// </summary>
    private bool CloseChains(HashSet<int> drawn, HashSet<int> closed, HashSet<int> alive, CancellationToken token)
    {
        int[] degrees = Degrees(drawn);
        var used = alive.SelectMany(i => new[] { graph.Pieces[i].From, graph.Pieces[i].To }).ToHashSet();
        var pieces = drawn.Select(i => graph.Pieces[i]).ToArray();
        bool found = false;
        foreach (var (first, last, chain) in Chains(drawn, degrees))
        {
            if (chain.Any(piece => used.Contains(piece.From) || used.Contains(piece.To)) || LacksTooMuch(first, last, chain)) continue;
            if (Close(first, last, pieces, token) is not { } gap) continue;
            // What was assumed there before led nowhere.
            closed.RemoveWhere(i => !alive.Contains(i) && (graph.Pieces[i].From == first || graph.Pieces[i].To == first || graph.Pieces[i].From == last || graph.Pieces[i].To == last));
            closed.Add(gap);
            found = true;
        }
        return found;
    }

    /// <summary>What is connected and has exactly two free ends.</summary>
    private IEnumerable<(int First, int Last, CadCurveGraph.Piece[] Pieces)> Chains(HashSet<int> drawn, int[] degrees)
    {
        int[] root = Connect(drawn);
        foreach (var chain in drawn.Select(i => graph.Pieces[i]).GroupBy(piece => root[piece.From]))
            if (chain.SelectMany(piece => new[] { piece.From, piece.To }).Distinct().Where(node => degrees[node] == 1).ToArray() is [var first, var last])
                yield return (first, last, [.. chain]);
    }

    private bool LacksTooMuch(int first, int last, CadCurveGraph.Piece[] chain) =>
        Point.Distance(graph.Nodes[first], graph.Nodes[last]) is var gap && gap > MissingShare * (gap + chain.Sum(piece => piece.Length));

    private int? Close(int node, int other, CadCurveGraph.Piece[] pieces, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        Point a = graph.Nodes[node], b = graph.Nodes[other];
        // Nothing lies between the two sides of a gap.
        if (pieces.Any(piece => Crosses(piece, node, other, a, b))) return null;
        graph.Close(node, other);
        return graph.Pieces.Count - 1;
    }

    /// <summary>For each node the same number as for all nodes it is connected with.</summary>
    private int[] Connect(IEnumerable<int> pieces)
    {
        var root = Enumerable.Range(0, graph.Nodes.Count).ToArray();
        foreach (int i in pieces) root[Root(graph.Pieces[i].From)] = Root(graph.Pieces[i].To);
        for (int node = 0; node < root.Length; node++) root[node] = Root(node);
        return root;

        int Root(int node)
        {
            while (root[node] != node) node = root[node] = root[root[node]];
            return node;
        }
    }

    private bool Crosses(CadCurveGraph.Piece piece, int node, int other, Point a, Point b)
    {
        for (int i = 1; i < piece.Points.Length; i++)
        {
            Point p = piece.Points[i - 1], q = piece.Points[i];
            if (Math.Max(p.X, q.X) < Math.Min(a.X, b.X) || Math.Min(p.X, q.X) > Math.Max(a.X, b.X)
                || Math.Max(p.Y, q.Y) < Math.Min(a.Y, b.Y) || Math.Min(p.Y, q.Y) > Math.Max(a.Y, b.Y)) continue;
            // The elements that end at the gap touch it there.
            bool first = i == 1 && (piece.From == node || piece.From == other), last = i == piece.Points.Length - 1 && (piece.To == node || piece.To == other);
            if (first || last) continue;
            if (Side(a, b, p) * Side(a, b, q) <= 0 && Side(p, q, a) * Side(p, q, b) <= 0) return true;
        }
        return false;

        static double Side(Point from, Point to, Point at) => (to.X - from.X) * (at.Y - from.Y) - (to.Y - from.Y) * (at.X - from.X);
    }

    private void Arrange(HashSet<int> alive, List<(int[] Steps, double Area)> walks, CancellationToken token)
    {
        faces.Clear();
        groups.Clear();
        left.Clear();
        int[] root = Connect(alive);
        var number = new Dictionary<int, int>();
        foreach (var (steps, area) in walks)
        {
            int at = root[graph.Pieces[steps[0] >> 1].From];
            if (!number.TryGetValue(at, out int index))
            {
                number[at] = index = groups.Count;
                groups.Add(new());
            }
            if (area <= 0) { groups[index].Around = steps; continue; }
            var outline = graph.Outline(steps);
            double beside = steps.Max(step => graph.Deviation(step >> 1));
            var face = new Face
            {
                Id = faces.Count, Graph = graph, Steps = steps, Outline = outline, Size = area, Group = index,
                MinX = outline.Min(p => p.X) - beside, MinY = outline.Min(p => p.Y) - beside, MaxX = outline.Max(p => p.X) + beside, MaxY = outline.Max(p => p.Y) + beside,
            };
            faces.Add(face);
            groups[index].Faces.Add(face);
            foreach (int step in steps) left[step] = face;
        }
        // For a few groups a scan costs less than building an index. Otherwise index the same
        // padded bounds that Face.Contains checks, using their diagonals as segments.
        var bounds = groups.Count < 128 ? null : new CadSegmentTree(faces.Select(face =>
            (new Point(face.MinX, face.MinY), new Point(face.MaxX, face.MaxY), 0d)).ToArray());
        var nearby = new List<int>();
        for (int i = 0; i < groups.Count; i++)
        {
            token.ThrowIfCancellationRequested();
            if (groups[i].Around.Length == 0) continue;
            var point = graph.Pieces[groups[i].Around[0] >> 1].Points[0];
            bounds?.Near(point, point, 0, nearby);
            groups[i].Parent = Innermost(point, i, bounds is null ? null : nearby.Select(id => faces[id]));
            groups[i].Parent?.Inside.Add(i);
        }
    }

    // The index visits faces in spatial order. Equal areas still favour the first face in the drawing.
    private Face? Innermost(Point point, int without = -1, IEnumerable<Face>? candidates = null) =>
        (candidates ?? faces).Where(face => face.Group != without && face.Contains(point)).MinBy(face => (face.Size, face.Id));

    /// <summary>
    /// Lines in the material that enclose nothing can be a hole that is not closed, or a notch on an edge that goes on. They are
    /// selected as well, so that the preparation asks about them instead of leaving out a void unnoticed. Only the course of the
    /// lines counts, not the number of elements: what is straight has no width and is an axis, a hatch or a dimension line.
    /// </summary>
    /// <param name="original">The curves of each piece before any were left out.</param>
    private void AssignLines(int[][] original, HashSet<int> drawn, HashSet<int> alive)
    {
        // An element of a contour that reaches beyond it is selected with the contour.
        var known = alive.Where(i => i < original.Length).SelectMany(i => original[i]).ToHashSet();
        var on = alive.SelectMany(i => new[] { graph.Pieces[i].From, graph.Pieces[i].To }).ToHashSet();
        foreach (var chain in Connected(Enumerable.Range(0, original.Length).Where(i => !alive.Contains(i) && !original[i].All(known.Contains))))
        {
            foreach (var within in chain.GroupBy(i => Innermost(graph.Middle(graph.Pieces[i]))))
                foreach (var part in Connected(within).Where(Bends))
                {
                    if (within.Key is null && !part.All(drawn.Contains)) continue;
                    var lines = part.SelectMany(i => original[i]).Where(curve => !known.Contains(curve)).ToArray();
                    chained.UnionWith(lines);
                    within.Key?.Lines.UnionWith(lines);
                }
        }

        IEnumerable<List<int>> Connected(IEnumerable<int> pieces)
        {
            var all = pieces.ToArray();
            var at = all.SelectMany(i => new[] { (Node: graph.Pieces[i].From, Piece: i), (Node: graph.Pieces[i].To, Piece: i) }).ToLookup(x => x.Node, x => x.Piece);
            var seen = new HashSet<int>();
            foreach (int start in all)
            {
                if (!seen.Add(start)) continue;
                var chain = new List<int> { start };
                for (int i = 0; i < chain.Count; i++)
                    foreach (int node in new[] { graph.Pieces[chain[i]].From, graph.Pieces[chain[i]].To })
                        foreach (int other in at[node])
                            if (!seen.Contains(other) && Continues(chain[i], other, node)) { seen.Add(other); chain.Add(other); }
                yield return chain;
            }
        }

        // Lines that were left out only pass each other where they cross. They belong together where they end together.
        bool Continues(int piece, int other, int node) => drawn.Contains(piece) && drawn.Contains(other)
            || !on.Contains(node) && (original[piece].Any(original[other].Contains) || Ends(piece, node) && Ends(other, node));

        bool Ends(int piece, int node) => original[piece].Any(curve => graph.Ends[curve].Start == node || graph.Ends[curve].End == node);
    }

    /// <summary>
    /// Whether the lines have a width, measured by their own length. Lines that lead back beside themselves have one as well,
    /// however narrow it is.
    /// </summary>
    private bool Bends(List<int> chain)
    {
        var points = chain.SelectMany(i => graph.Pieces[i].Points.Append(graph.Middle(graph.Pieces[i]))).ToArray();
        var first = points.MaxBy(point => Point.Distance(point, points[0]));
        var last = points.MaxBy(point => Point.Distance(point, first));
        double length = Point.Distance(first, last);
        return points.Any(point => CadPreviewCanvas.Distance(point, first, last) > 4 * CadCurveGraph.Rounding * length) || chain.Sum(i => graph.Pieces[i].Length) > 1.01 * length;
    }

    // Material and voids alternate from the outside to the inside.
    private void Interpret()
    {
        var waiting = new Queue<(Group Group, bool Material)>(groups.Where(group => group.Parent is null).Select(group => (group, true)));
        while (waiting.TryDequeue(out var next))
        {
            var (group, material) = next;
            group.IsSheet = material && IsSheet(group);
            foreach (var face in group.Faces)
            {
                face.IsMaterial = material && !group.IsSheet;
                // What a sheet or a frame encloses is drawn on it and not cut out of it.
                bool holds = group.IsSheet || material && IsFrame(face);
                foreach (int inner in face.Inside) waiting.Enqueue((groups[inner], holds || !material));
            }
        }
    }

    /// <summary>A sheet is a rectangle that is mostly empty and shares lines with several fields, those of its title block.</summary>
    private bool IsSheet(Group group)
    {
        if (group.Faces.Count < 4 || group.Faces.MaxBy(face => face.Size) is not { Inside.Count: > 0 } paper) return false;
        // Marks for folding or centring can stand outside.
        double room = (paper.MaxX - paper.MinX) * (paper.MaxY - paper.MinY);
        double whole = group.Faces.Where(face => face.MinX >= paper.MinX && face.MaxX <= paper.MaxX && face.MinY >= paper.MinY && face.MaxY <= paper.MaxY).Sum(face => face.Size);
        return whole >= SheetShare * room && paper.Size >= .5 * room && Neighbours(paper).Count() >= 3;
    }

    private IEnumerable<Face> Neighbours(Face face) => face.Steps.Select(step => left.GetValueOrDefault(step ^ 1)).OfType<Face>().Where(other => other != face).Distinct();

    // A void with material in it would make two sections. So the contours in it are profiles, and this one is the frame around them.
    private bool IsFrame(Face face) => face.Inside.Any(inner => groups[inner].Faces.Any(within => within.Inside.Any(i => !IsOpen(groups[i].Around, within))));

    /// <summary>
    /// Whether what looks like a profile with a void can as well be a frame around a profile. Then only the user can tell. The
    /// contours in the void have areas in them, which is a frame around a frame, or a text or a dimension is written on the
    /// material of a rectangle, which is a sheet.
    /// </summary>
    private bool CanBeFrame(Face face) => face.Inside.Any(inner => groups[inner].Faces.Any(within => within.Inside.Count > 0))
        || face.Inside.Count > 0 && face.Size >= SheetShare * (face.MaxX - face.MinX) * (face.MaxY - face.MinY) && labels.Any(at => Innermost(at) == face);

    // Compared with the profile, what is not more than a rounding is no gap, in its voids as well as around it.
    private bool IsOpen(int[] around, Face face) =>
        graph.LargestGap(around) > CadCurveGraph.Rounding * Math.Max(face.Extent, groups[face.Group].Parent?.Extent ?? 0);

    // Asking ------------------------------------------------------------------------------------------------------

    /// <summary>The area at a position of the drawing, and whether it is a void as the drawing shows it.</summary>
    internal (CadProfileArea Area, bool InVoid)? At(Point drawing) =>
        Innermost(drawing) is { } face && !groups[face.Group].IsSheet ? (Describe(face), !face.IsMaterial) : null;

    /// <summary>
    /// The area a pointer means: the one below it, or just outside of all areas the one beside the line within reach. Exactly on a
    /// line it is the smaller one of both sides, so that the direction and position of the drawing have no influence.
    /// </summary>
    internal CadProfileArea? Meant(Point drawing, ImportEntityId? line) => line is not { } curve ? At(drawing)?.Area
        : IsOn(curve, drawing) ? Beside(curve, drawing) ?? At(drawing)?.Area : At(drawing)?.Area ?? Beside(curve, drawing);

    private bool IsOn(ImportEntityId curve, Point drawing) => curveOf.TryGetValue(curve, out int index)
        && Enumerable.Range(1, strokes[index].Points.Length - 1).Any(i => CadPreviewCanvas.Distance(drawing, strokes[index].Points[i - 1], strokes[index].Points[i]) <= graph.RoundingOf(index));

    /// <summary>The area beside a line that was hit near the given position.</summary>
    internal CadProfileArea? Beside(ImportEntityId curve, Point drawing)
    {
        if (!curveOf.TryGetValue(curve, out int index)) return null;
        var sides = left.Keys.Where(step => graph.Pieces[step >> 1].Curves.Contains(index)).Select(step => step >> 1).Distinct().ToArray();
        if (sides.Length == 0) return null;
        int nearest = sides.MinBy(i => Distance(graph.Pieces[i], drawing));
        return new[] { 2 * nearest, 2 * nearest + 1 }.Select(step => left.GetValueOrDefault(step)).OfType<Face>().Where(face => !groups[face.Group].IsSheet).MinBy(face => face.Size) is { } found
            ? Describe(found) : null;

        static double Distance(CadCurveGraph.Piece piece, Point at) =>
            Enumerable.Range(1, piece.Points.Length - 1).Min(i => CadPreviewCanvas.Distance(at, piece.Points[i - 1], piece.Points[i]));
    }

    /// <summary>Whether the line is part of several connected ones that enclose nothing, such as a contour that lacks a large part.</summary>
    internal bool IsOpenChain(ImportEntityId curve) => curveOf.TryGetValue(curve, out int index) && chained.Contains(index);

    /// <summary>The profile of a drawing with exactly one, if its contours are closed and it cannot be a frame. Symbols and other views do not count.</summary>
    internal CadProfileArea? Only()
    {
        // A divided area can as well be a side view.
        var profiles = faces.Where(face => face.IsMaterial && groups[face.Group].Faces.Count == 1 && !face.WasDivided && !IsFrame(face)).ToArray();
        if (profiles.Length == 0) return null;
        double longest = profiles.Max(face => face.Extent), largest = profiles.Max(face => face.Size);
        // The remains of a view that was cut off enclose narrow open strips. A profile that is not closed is larger.
        return profiles.Where(face => face.Extent >= SymbolShare * longest && (face.Size >= StripShare * largest || !Describe(face).IsOpen)).ToArray() is [var only]
            && !CanBeFrame(only) && Describe(only) is { IsOpen: false } area ? area : null;
    }

    /// <summary>Whether the area is one part of something that lines divide.</summary>
    internal bool IsPart(CadProfileArea area) => groups[faces[area.Id].Group].Faces.Count > 1;

    /// <summary>Whether the elements on the contours of the given areas together end with these contours.</summary>
    internal bool AreComplete(IEnumerable<CadProfileArea> areas) => IsExact([.. areas.Select(area => faces[area.Id])]);

    /// <summary>Whether the area shares a line with one of the given areas. A void does so with the material around it.</summary>
    internal bool Adjoins(CadProfileArea area, IEnumerable<CadProfileArea> others)
    {
        var near = Adjoining(faces[area.Id]).Select(face => face.Id).ToHashSet();
        return others.Any(other => near.Contains(other.Id));
    }

    /// <summary>Whether the given areas are one piece.</summary>
    internal bool AreConnected(IReadOnlyList<CadProfileArea> areas)
    {
        if (areas.Count < 2) return true;
        var apart = areas.Select(area => area.Id).ToHashSet();
        var next = new Stack<int>([areas[0].Id]);
        apart.Remove(areas[0].Id);
        while (next.TryPop(out int id))
            foreach (var face in Adjoining(faces[id]))
                if (apart.Remove(face.Id)) next.Push(face.Id);
        return apart.Count == 0;
    }

    private IEnumerable<Face> Adjoining(Face face)
    {
        var around = face.Steps.Select(step => left.GetValueOrDefault(step ^ 1) ?? groups[face.Group].Parent);
        var within = face.Inside.SelectMany(inner => groups[inner].Around).Select(step => left.GetValueOrDefault(step ^ 1));
        return around.Concat(within).OfType<Face>().Where(other => other != face && !groups[other.Group].IsSheet).Distinct();
    }

    /// <summary>
    /// The areas that exactly the contours in the given selection enclose, however it was made. Null if a contour is not closed:
    /// without it, a void in it would look like material.
    /// </summary>
    internal IReadOnlyList<CadProfileArea>? Enclosed(IReadOnlySet<ImportEntityId> selected)
    {
        var chosen = borders.Where(i => graph.Pieces[i].Curves.Any(curve => selected.Contains(strokes[curve].Entity))).ToHashSet();
        int[] ends = Degrees(chosen);
        // A gap belongs to the contour whose two ends it joins.
        foreach (int i in borders)
        {
            var piece = graph.Pieces[i];
            if (!piece.IsGap || ends[piece.From] % 2 == 0 || ends[piece.To] % 2 == 0) continue;
            chosen.Add(i);
            ends[piece.From]++;
            ends[piece.To]++;
        }
        // From the outside to the inside, each chosen line changes between material and nothing.
        var filled = new Dictionary<Face, bool>();
        var waiting = new Queue<(Group Group, bool Around)>(groups.Where(group => group.Parent is null).Select(group => (group, false)));
        while (waiting.TryDequeue(out var next))
        {
            var (group, around) = next;
            var open = new Queue<Face>();
            foreach (int step in group.Around)
                if (left.TryGetValue(step ^ 1, out var face) && !Reach(face, around ^ chosen.Contains(step >> 1), open)) return null;
            while (open.TryDequeue(out var face))
            {
                foreach (int step in face.Steps)
                    if (left.TryGetValue(step ^ 1, out var beyond) && !Reach(beyond, filled[face] ^ chosen.Contains(step >> 1), open)) return null;
                foreach (int inner in face.Inside) waiting.Enqueue((groups[inner], filled[face]));
            }
        }
        var areas = filled.Where(face => face.Value).Select(face => face.Key).OrderBy(face => face.Id).ToArray();
        // An open chain in the material is a question about this area. Anywhere else it can be the contour that is missing.
        if (chained.Any(curve => selected.Contains(strokes[curve].Entity) && !areas.Any(face => face.Lines.Contains(curve)))) return null;
        return areas.Any(face => groups[face.Group].IsSheet) ? null : [.. areas.Select(Describe)];

        bool Reach(Face face, bool material, Queue<Face> open)
        {
            if (filled.TryGetValue(face, out bool known)) return known == material;
            filled.Add(face, material);
            open.Enqueue(face);
            return true;
        }
    }

    /// <summary>The elements on the contours of the given areas together. A line between two of them is none.</summary>
    internal ImmutableHashSet<ImportEntityId> Elements(IEnumerable<CadProfileArea> areas) => [.. Curves([.. areas.Select(area => faces[area.Id])], out _).Select(curve => strokes[curve].Entity)];

    /// <summary>All elements that lie on these contours, also where several lie on each other.</summary>
    internal ImmutableHashSet<ImportEntityId> Bordering(IEnumerable<CadProfileArea> areas) =>
        [.. Boundary([.. areas.Select(area => faces[area.Id])]).SelectMany(piece => piece.Curves).Select(curve => strokes[curve].Entity)];

    private CadCurveGraph.Piece[] Boundary(HashSet<Face> chosen) =>
        [.. chosen.SelectMany(face => face.Steps.Where(step => (left.GetValueOrDefault(step ^ 1) ?? groups[face.Group].Parent) is not { } beyond || !chosen.Contains(beyond)))
            .Concat(chosen.SelectMany(face => face.Inside).SelectMany(inner => groups[inner].Around).Where(step => left.GetValueOrDefault(step ^ 1) is not { } within || !chosen.Contains(within)))
            .Select(step => graph.Pieces[step >> 1]).Where(piece => !piece.IsGap)];

    private HashSet<int> Curves(HashSet<Face> chosen, out CadCurveGraph.Piece[] boundary)
    {
        boundary = Boundary(chosen);
        var curves = chosen.SelectMany(face => face.Lines).Concat(boundary.Where(piece => piece.Curves.Count == 1).Select(piece => piece.Curves[0])).ToHashSet();
        // Of several elements on each other one is enough: one that is needed anyway, otherwise the one that reaches least beyond.
        foreach (var piece in boundary)
            if (!piece.Curves.Any(curves.Contains)) curves.Add(piece.Curves.MinBy(LengthOf));
        return curves;
    }

    private double LengthOf(int curve) => Enumerable.Range(1, strokes[curve].Points.Length - 1).Sum(i => Point.Distance(strokes[curve].Points[i - 1], strokes[curve].Points[i]));

    /// <summary>A position in the area itself, clear of its voids.</summary>
    internal Point Inside(CadProfileArea area)
    {
        var face = faces[area.Id];
        // Just beside its longest piece. A void or another contour can lie close, so the way is shortened until it is clear.
        foreach (int step in face.Steps.OrderByDescending(step => graph.Pieces[step >> 1].Length))
        {
            var points = graph.Pieces[step >> 1].Points;
            int i = points.Length / 2;
            Vector along = (step & 1) == 0 ? points[i] - points[i - 1] : points[i - 1] - points[i];
            var middle = points[i - 1] + (points[i] - points[i - 1]) / 2;
            var beside = new Vector(-along.Y, along.X) / Math.Max(along.Length, double.Epsilon);
            for (double way = face.Extent / 100; way > face.Extent * 1e-12; way /= 4)
                if (middle + beside * way is var at && Innermost(at) == face) return at;
        }
        return graph.Outline(face.Steps)[0];
    }

    /// <summary>The elements around the area, without those around its voids.</summary>
    internal ImmutableHashSet<ImportEntityId> Around(CadProfileArea area) =>
        [.. faces[area.Id].Steps.SelectMany(step => graph.Pieces[step >> 1].Curves).Select(curve => strokes[curve].Entity)];

    private CadProfileArea Describe(Face face) => face.Described ??= new(face.Id, face.Outline, [.. face.Inside.Select(inner => graph.Outline(groups[inner].Around))],
        IsOpen(face.Steps, face) || face.Inside.Any(inner => IsOpen(groups[inner].Around, face)) || groups[face.Group].Faces.Count == 1 && !IsExact([face]));

    private bool IsExact(HashSet<Face> chosen)
    {
        var curves = Curves(chosen, out var boundary);
        // A shared piece contributes its full length to each curve that follows it.
        var covered = new Dictionary<int, double>(curves.Count);
        foreach (var piece in boundary)
            foreach (int curve in piece.Curves)
                covered[curve] = covered.GetValueOrDefault(curve) + piece.Length;
        // An element that reaches beyond the contour, or a line that ends inside, needs a decision.
        return curves.All(curve => covered.GetValueOrDefault(curve) >= LengthOf(curve) * (1 - 1e-3));
    }
}
