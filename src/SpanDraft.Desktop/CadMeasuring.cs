using Avalonia;
using SpanDraft.Import;
using Stroke = SpanDraft.Desktop.CadPreviewCanvas.Stroke;

namespace SpanDraft.Desktop;

/// <summary>What the drawing shows of a measurement, in drawing coordinates. It informs only and is no part of the drawing.</summary>
internal sealed record CadMeasure
{
    /// <summary>The points on the contour, or the centre of a radius.</summary>
    internal Point[] Points { get; init; } = [];
    /// <summary>The element that is measured to, or whose radius it is.</summary>
    internal Stroke? Element { get; init; }
    /// <summary>From the end of a straight line to the point beyond it where the perpendicular meets its extension.</summary>
    internal (Point From, Point To)? Extension { get; init; }
    /// <summary>What a click would take over, unless it is a point like any other on the contour.</summary>
    internal CadSnapKind Snap { get; init; }
    /// <summary>The distance or the radius in drawing units, or null while there is none yet.</summary>
    internal double? Length { get; init; }
    internal bool IsRadius { get; init; }
    /// <summary>Why there is no radius.</summary>
    internal string? Message { get; init; }
    /// <summary>Where the message was asked for.</summary>
    internal Point At { get; init; }

    /// <summary>As it stays after the click: what only helped to find it goes. The arc or circle of a radius remains marked.</summary>
    internal CadMeasure Finished => this with { Snap = CadSnapKind.None, Element = IsRadius ? Element : null };
}

/// <summary>
/// The dimension line of a measurement on the screen. Its arrows end at the two points of a distance, or the only one at the
/// arc of a radius. Where they do not fit between the points, they point there from outside, as usual in drawings.
/// </summary>
internal sealed record CadDimensionLine(Point[] Tips, Point[] Tails, bool IsOutside, bool IsRadius)
{
    internal const double ArrowLength = 18, ArrowHalfWidth = 3.5;
    // The arrow of a radius shows its direction only. The way to the centre would run across the drawing.
    private const double LongestRadius = 40, Outside = 32, Gap = 5;

    internal static CadDimensionLine? Of(Point first, Point second, bool isRadius)
    {
        Vector way = second - first;
        if (way.Length < 1e-9) return null;
        var direction = way / way.Length;
        bool outside = way.Length < (isRadius ? 1 : 2) * ArrowLength + 8;
        if (isRadius)
            return new([second], [outside ? second + direction * Outside : second - direction * Math.Min(way.Length, LongestRadius)], outside, true);
        return outside ? new([first, second], [first - direction * Outside, second + direction * Outside], true, false)
            : new([first, second], [second, first], false, false);
    }

    /// <summary>
    /// The places for a label that cover neither the line nor its arrows, the usual one first: beside the middle of a distance or
    /// beyond one of its ends, and beyond either end of the arrow of a radius.
    /// </summary>
    internal IEnumerable<Rect> Labels(Size size)
    {
        Vector along = Tails[0] - Tips[0];
        along /= along.Length;
        if (IsRadius)
        {
            yield return At(Tails[0], along, 0);
            yield return At(Tips[0], -along, 0);
            yield break;
        }
        var middle = Tips[0] + (Tips[1] - Tips[0]) / 2;
        // Upwards on the screen, and to the right of an upright line.
        var beside = along.X < 0 || along.X == 0 && along.Y < 0 ? new Vector(-along.Y, along.X) : new Vector(along.Y, -along.X);
        yield return At(middle, beside, ArrowHalfWidth);
        yield return At(middle, -beside, ArrowHalfWidth);
        for (int i = 1; i >= 0; i--)
        {
            Vector away = Tips[i] - Tips[1 - i];
            yield return At(IsOutside ? Tails[i] : Tips[i], away / away.Length, 0);
        }

        Rect At(Point from, Vector direction, double clear)
        {
            double reach = (Math.Abs(direction.X) * size.Width + Math.Abs(direction.Y) * size.Height) / 2 + clear + Gap;
            return new(from + direction * reach - new Vector(size.Width / 2, size.Height / 2), size);
        }
    }
}

/// <summary>Distances and radii at the elements of a drawing. Lines and conics are exact, other curves are taken as they are imported.</summary>
internal static class CadMeasuring
{
    /// <summary>The element nearest to a position and the nearest point on it, if it lies within the given distance.</summary>
    internal static (Stroke Stroke, Point Point)? Nearest(IEnumerable<Stroke> among, Point at, double reach)
    {
        Stroke? best = null;
        double least = reach;
        foreach (var stroke in among)
            for (int i = 1; i < stroke.Points.Length; i++)
                if (CadPreviewCanvas.Distance(at, stroke.Points[i - 1], stroke.Points[i]) is var distance && distance <= least)
                    (best, least) = (stroke, distance);
        return best is null ? null : (best, On(best, at));
    }

    /// <summary>The point of an element that is nearest to a position.</summary>
    internal static Point On(Stroke stroke, Point at)
    {
        var points = stroke.Points;
        int nearest = Enumerable.Range(1, points.Length - 1).MinBy(i => CadPreviewCanvas.Distance(at, points[i - 1], points[i]));
        if (stroke.Conic is not { } conic)
        {
            var from = points[nearest - 1];
            Vector along = points[nearest] - from;
            double square = Vector.Dot(along, along);
            return square == 0 ? from : from + along * Math.Clamp(Vector.Dot(at - from, along) / square, 0, 1);
        }
        // The chords only tell where to look. The point itself lies on the curve.
        double step = 1.0 / (points.Length - 1), low = Math.Max(0, (nearest - 2) * step), high = Math.Min(1, (nearest + 1) * step);
        for (int i = 0; i < 60; i++)
        {
            double third = (high - low) / 3;
            if (Point.Distance(at, Along(low + third)) <= Point.Distance(at, Along(high - third))) high -= third; else low += third;
        }
        return Along((low + high) / 2);

        Point Along(double part) => conic.PointAt(conic.StartParameter + conic.Sweep * part) is var point ? new(point.X, point.Y) : default;
    }

    /// <summary>The foot of the perpendicular from a point on a straight line or its extension, and the end the extension starts from.</summary>
    internal static (Point Foot, Point? End) Perpendicular(Point from, Stroke line)
    {
        Point start = line.Points[0], end = line.Points[^1];
        Vector along = end - start;
        double part = Vector.Dot(from - start, along) / Vector.Dot(along, along);
        return (start + along * part, part < 0 ? start : part > 1 ? end : null);
    }

    /// <summary>
    /// Whether a straight line is a piece of a curve that the drawing holds as many short lines: it goes on at one of its ends with
    /// another line of similar length and a slight bend. The limits are those of the simplification of divided contours.
    /// </summary>
    internal static bool IsPieceOfCurve(Stroke line, IEnumerable<Stroke> all)
    {
        // A straight side can be divided as well. Its pieces bend by no more than their coordinates are rounded.
        const double leastBend = 1e-3;
        Vector along = line.Points[^1] - line.Points[0];
        foreach (var other in all)
        {
            if (!other.IsStraight || ReferenceEquals(other, line)) continue;
            Vector way = other.Points[^1] - other.Points[0];
            if (Math.Max(way.Length, along.Length) > CadContourSimplification.LengthJump * Math.Min(way.Length, along.Length)) continue;
            foreach (var (joined, direction) in new[]
            {
                (Meet(line.Points[^1], other.Points[0]), way), (Meet(line.Points[^1], other.Points[^1]), -way),
                (Meet(line.Points[0], other.Points[^1]), way), (Meet(line.Points[0], other.Points[0]), -way),
            })
                if (joined && Math.Abs(Math.Atan2(along.X * direction.Y - along.Y * direction.X, Vector.Dot(along, direction)))
                    is > leastBend and <= CadContourSimplification.CornerRadians)
                    return true;
        }
        return false;

        bool Meet(Point a, Point b) => Point.Distance(a, b) <= along.Length * 1e-3;
    }
}
