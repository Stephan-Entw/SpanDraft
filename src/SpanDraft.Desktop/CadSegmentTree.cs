using Avalonia;

namespace SpanDraft.Desktop;

/// <summary>
/// Finds the segments near another one. Neither the extent of a drawing nor a distant element slows it down, because it is
/// arranged by the segments themselves and not by a grid over all of them.
/// </summary>
internal sealed class CadSegmentTree
{
    private const int Width = 8;

    private readonly record struct Box(double MinX, double MinY, double MaxX, double MaxY)
    {
        internal double X => MinX / 2 + MaxX / 2;
        internal double Y => MinY / 2 + MaxY / 2;
        internal Box Union(Box other) => new(Math.Min(MinX, other.MinX), Math.Min(MinY, other.MinY), Math.Max(MaxX, other.MaxX), Math.Max(MaxY, other.MaxY));
    }

    private readonly int[] order;
    // From the boxes of the segments up to one box around all of them. Each box contains up to eight of the level below.
    private readonly List<Box[]> levels = [];
    private readonly Stack<(int Level, int Index)> open = [];

    /// <param name="segments">The segments, each with the room around it that belongs to it.</param>
    internal CadSegmentTree(IReadOnlyList<(Point From, Point To, double Room)> segments)
    {
        var boxes = segments.Select(segment => Around(segment.From, segment.To, segment.Room)).ToArray();
        order = [.. Enumerable.Range(0, boxes.Length)];
        Array.Sort(Array.ConvertAll(boxes, box => box.X), order);
        int slice = Width * (int)Math.Ceiling(Math.Sqrt((double)boxes.Length / Width));
        for (int from = 0; from < order.Length; from += slice)
        {
            var part = order.AsSpan(from, Math.Min(slice, order.Length - from));
            var keys = new double[part.Length];
            for (int i = 0; i < keys.Length; i++) keys[i] = boxes[part[i]].Y;
            keys.AsSpan().Sort(part);
        }
        levels.Add(Array.ConvertAll(order, i => boxes[i]));
        while (levels[^1].Length > 1) levels.Add([.. levels[^1].Chunk(Width).Select(chunk => chunk.Aggregate((a, b) => a.Union(b)))]);
    }

    /// <summary>Collects the segments whose room comes near the given segment.</summary>
    internal void Near(Point from, Point to, double room, List<int> found)
    {
        found.Clear();
        var around = Around(from, to, room);
        Vector along = to - from;
        double wide = room * along.Length;
        if (order.Length > 0) open.Push((levels.Count - 1, 0));
        while (open.TryPop(out var next))
        {
            var box = levels[next.Level][next.Index];
            if (box.MinX > around.MaxX || box.MaxX < around.MinX || box.MinY > around.MaxY || box.MaxY < around.MinY) continue;
            // A long slanted line passes only some of what its own box contains.
            double half = (box.MaxX - box.MinX) / 2 * Math.Abs(along.Y) + (box.MaxY - box.MinY) / 2 * Math.Abs(along.X);
            if (Math.Abs(along.X * (box.Y - from.Y) - along.Y * (box.X - from.X)) > (half + wide) * (1 + 1e-9)) continue;
            if (next.Level == 0) { found.Add(order[next.Index]); continue; }
            for (int i = next.Index * Width; i < Math.Min((next.Index + 1) * Width, levels[next.Level - 1].Length); i++) open.Push((next.Level - 1, i));
        }
    }

    private static Box Around(Point a, Point b, double room) =>
        new(Math.Min(a.X, b.X) - room, Math.Min(a.Y, b.Y) - room, Math.Max(a.X, b.X) + room, Math.Max(a.Y, b.Y) + room);
}
