static class Report
{
    record End(Shape Shape, bool Start, P Point)
    {
        public string Id => $"{Shape.Path}/{Shape.Handle}#{Shape.Segment}:{(Start ? "A" : "B")}";
    }

    public static List<Gap> Gaps(List<Shape> shapes)
    {
        var records = new List<Gap>();
        foreach (var grouping in shapes.GroupBy(s => s.Scope))
        {
            var ends = grouping.Where(s => !s.Closed && s.Kind is "LINE" or "ARC")
                .SelectMany(s => new[] {new End(s, true, s.A), new End(s, false, s.B)}).ToArray();
            foreach (var end in ends)
            {
                var candidates = new Dictionary<string, (End Other, double Distance, int Ties)>();
                foreach (var other in ends)
                {
                    if (ReferenceEquals(end.Shape, other.Shape)) continue;
                    if (end.Shape.Path == other.Shape.Path && end.Shape.Handle == other.Shape.Handle) continue;
                    var kind = other.Shape.Kind;
                    double d = (end.Point - other.Point).Length();
                    if (!candidates.TryGetValue(kind, out var cur) || d < cur.Distance)
                        candidates[kind] = (other, d, 1);
                    else if (d == cur.Distance)
                        candidates[kind] = (cur.Other, d, cur.Ties + 1);
                }
                foreach (var (other, distance, ties) in candidates.Values)
                {
                    var a = end.Id;
                    var b = other.Id;
                    var delta = end.Point - other.Point;
                    records.Add(new(grouping.Key, Pair(end.Shape, other.Shape), "nearest-per-target-type", a, b, ties,
                        distance, double.Hypot(delta.X, delta.Y)));
                }
            }
            foreach (var group in grouping.GroupBy(s => (s.Path, s.Handle)).Where(g => g.Count() > 1))
            {
                var list = group.OrderBy(s => s.Segment).ToArray();
                for (int i = 1; i < list.Length; i++) Ordered(list[i-1], list[i]);
                if (list[0].PolylineClosed) Ordered(list[^1],list[0]);
            }
            void Ordered(Shape first, Shape second)
            {
                var a = new End(first, false, first.B);
                var b = new End(second, true, second.A);
                var d = a.Point - b.Point;
                records.Add(new(grouping.Key, Pair(first, second), "polyline-sequence", a.Id, b.Id, 1, d.Length(), double.Hypot(d.X,d.Y)));
            }
        }
        return records;
    }

    static string Pair(Shape a, Shape b) => a.Kind == b.Kind ? a.Kind+"–"+b.Kind : "LINE–ARC";
}
