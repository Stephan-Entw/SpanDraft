using System.Collections.Immutable;
using SpanDraft.Import.Placement;

namespace SpanDraft.Import;

/// <summary>
/// A verified section whose runs of short lines are replaced by single lines and arcs. Its summary includes the proved
/// deviation. See docs/CAD_IMPORT.md#simplifying-divided-contours.
/// </summary>
public sealed record CadContourSimplification(CadSectionSnapshot Snapshot, int ElementsBefore, int ElementsAfter)
{
    /// <summary>The largest distance between the two contours. It never exceeds what the contour tolerance leaves.</summary>
    public const double MaximumDeviationMeters = 1e-6;

    // A line does not keep the area of what it replaces, so it only stands for what is straight already.
    private const double LineShare = 1.0 / 20;
    private const double CornerRadians = 8 * Math.PI / 180;
    // The side beside a divided fillet is longer than the parts of the fillet and must not become part of its arc.
    private const double LengthJump = 3;
    // The contact distance of the Core grows with the radius. A flatter arc would coarsen it for the whole section.
    private const double LargestRadiusPerExtent = 1000;

    public double BoundMeters => Snapshot.Summary.SimplificationBoundMeters;

    /// <summary>The simplified section, or null if there is nothing to replace or no tolerance left.</summary>
    /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
    public static CadContourSimplification? Create(CadSectionSnapshot source, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        double limit = Math.Min(MaximumDeviationMeters,
            Math.BitDecrement(source.Summary.ContourToleranceMeters - source.Summary.TotalBoundMeters));
        if (!(limit > 0) || source.Points.IsEmpty)
            return null;
        double extent = Math.Max(source.Points.Max(p => p.X) - source.Points.Min(p => p.X),
            source.Points.Max(p => p.Y) - source.Points.Min(p => p.Y));
        var run = new Run(source.Points, limit, LargestRadiusPerExtent * extent, cancellationToken);
        var outer = run.Ring(source.Outer);
        ImmutableArray<CadMeterRing> holes = [.. source.Holes.Select(run.Ring)];
        int before = Count(source.Outer, source.Holes), after = Count(outer, holes);
        if (after == before)
            return null;
        double total = Bounded.Add(source.Summary.TotalBoundMeters, run.Bound);
        if (total > source.Summary.ContourToleranceMeters)
            return null;
        return new(new(run.Points, outer, holes, source.Summary with { TotalBoundMeters = total, SimplificationBoundMeters = run.Bound }),
            before, after);

        static int Count(CadMeterRing outer, ImmutableArray<CadMeterRing> holes) =>
            outer.Segments.Length + holes.Sum(hole => hole.Segments.Length);
    }

    private readonly record struct Fit(double Deviation, CadMeterArc? Arc);

    private sealed class Run(ImmutableArray<CadMeterPoint> source, double limit, double largestRadius, CancellationToken token)
    {
        private readonly ImmutableArray<CadMeterPoint>.Builder points = ImmutableArray.CreateBuilder<CadMeterPoint>();
        private readonly Dictionary<CadMeterPointId, CadMeterPointId> ids = [];

        internal double Bound { get; private set; }
        internal ImmutableArray<CadMeterPoint> Points => points.ToImmutable();

        internal CadMeterRing Ring(CadMeterRing ring)
        {
            var segments = ring.Segments;
            var result = ImmutableArray.CreateBuilder<CadMeterSegment>();
            int count = segments.Length, first = 0;
            while (first < count && !IsFixed(segments, first)) first++;
            if (first == count)
            {
                CadMeterPoint[] corners = [.. segments.Select(segment => source[segment.Start.Value])];
                if (Circle(corners) is { } circle)
                    return circle;
                first = Farthest(corners, Centroid(corners).Center);
            }
            for (int i = 0; i < count;)
            {
                token.ThrowIfCancellationRequested();
                var segment = segments[(first + i) % count];
                if (IsKept(segment))
                {
                    result.Add(Copy(segment));
                    i++;
                    continue;
                }
                int next = i + 1;
                while (next < count && !IsFixed(segments, (first + next) % count)) next++;
                CadMeterSegment[] run = [.. Enumerable.Range(i, next - i).Select(k => segments[(first + k) % count])];
                CadMeterPoint[] p = [source[run[0].Start.Value], .. run.Select(part => source[part.End.Value])];
                Replace(run, p, result);
                i = next;
            }
            return new(result.ToImmutable());
        }

        private static bool IsKept(CadMeterSegment segment) => segment.Arc is not null || segment.Gap is not null;

        /// <summary>Whether the joint before this segment stays: beside an arc or a closed gap, at a corner and where the lengths change.</summary>
        private bool IsFixed(ImmutableArray<CadMeterSegment> segments, int index)
        {
            var before = segments[(index + segments.Length - 1) % segments.Length];
            var after = segments[index];
            if (IsKept(before) || IsKept(after))
                return true;
            CadMeterPoint u = Vector(before), v = Vector(after);
            double a = Length(u), b = Length(v);
            return a > LengthJump * b || b > LengthJump * a || !(Math.Abs(Math.Atan2(Cross(u, v), Dot(u, v))) <= CornerRadians);
        }

        /// <summary>
        /// One element for the whole run if it is close enough, otherwise the same for its halves. They meet in the middle of
        /// the length. A middle between two points leaves the element there as it is, so that a run and its mirror image are
        /// divided alike and a symmetric section stays symmetric.
        /// </summary>
        private void Replace(CadMeterSegment[] run, CadMeterPoint[] p, ImmutableArray<CadMeterSegment>.Builder result)
        {
            var length = new double[p.Length];
            for (int i = 1; i < p.Length; i++)
                length[i] = length[i - 1] + Length(Minus(p[i], p[i - 1]));
            var open = new Stack<(int From, int To)>();
            open.Push((0, run.Length));
            while (open.TryPop(out var part))
            {
                token.ThrowIfCancellationRequested();
                (int a, int b) = part;
                if (b == a + 1)
                {
                    result.Add(Copy(run[a]));
                    continue;
                }
                if (Element(p, a, b) is { } fit)
                {
                    Bound = Math.Max(Bound, fit.Deviation);
                    result.Add(new(Map(run[a].Start), Map(run[b - 1].End), fit.Arc, null, null));
                    continue;
                }
                double middle = (length[a] + length[b]) / 2;
                int right = a + 1;
                while (right < b - 1 && length[right] < middle) right++;
                int left = Math.Max(a + 1, right - 1);
                double after = Math.Abs(length[right] - middle), before = Math.Abs(length[left] - middle);
                if (left != right && Math.Abs(after - before) <= 1e-3 * (length[right] - length[left]))
                {
                    open.Push((right, b));
                    open.Push((left, right));
                    open.Push((a, left));
                }
                else
                {
                    int at = after <= before ? right : left;
                    open.Push((at, b));
                    open.Push((a, at));
                }
            }
        }

        private Fit? Element(CadMeterPoint[] p, int a, int b)
        {
            if (Line(p, a, b) is { } line)
                return new(line, null);
            if (EqualAreaCenter(p, a, b) is not { } center)
                return null;
            double radius = Length(Minus(p[a], center));
            // The Core takes the radius from the start point and requires the end point on the same circle up to rounding.
            double magnitude = new[] { center.X, center.Y, p[a].X, p[a].Y, p[b].X, p[b].Y }.Max(Math.Abs);
            if (!(radius <= largestRadius) || Math.Abs(Length(Minus(p[b], center)) - radius) > 32 * Bounded.UnitRoundoff * magnitude)
                return null;
            return Turn(p, a, b, center, p[a]) is { } turn && Math.Abs(turn.Angle) <= Math.PI * (1 + 1e-9)
                ? new(turn.Deviation, new(center, radius, turn.Angle > 0, false)) : null;
        }

        /// <summary>An upper bound of the distance between the run and its chord, if the run advances along the chord throughout.</summary>
        private double? Line(CadMeterPoint[] p, int a, int b)
        {
            var (x, y) = Difference(p[b], p[a]);
            var length = Bounded.Sqrt(x * x + y * y);
            if (length.MayBeZero)
                return null;
            double deviation = 0;
            for (int i = a; i < b; i++)
            {
                var (dx, dy) = Difference(p[i + 1], p[i]);
                if (!IsPositive(dx * x + dy * y))
                    return null;
                var (px, py) = Difference(p[i], p[a]);
                deviation = Math.Max(deviation, Up((x * py - y * px) / length));
                if (!(deviation <= limit * LineShare))
                    return null;
            }
            return deviation;
        }

        /// <summary>
        /// The centre of the arc of at most half a turn between the ends of the run that encloses the same area with their
        /// chord. An arc through the points would lie outside of all the lines and make the section systematically larger.
        /// </summary>
        private static CadMeterPoint? EqualAreaCenter(CadMeterPoint[] p, int a, int b)
        {
            var chord = Minus(p[b], p[a]);
            double length = Length(chord), half = length / 2, area = 0;
            if (!(length > 0))
                return null;
            for (int i = a; i < b; i++)
                area += Cross(Minus(p[i], p[a]), Minus(p[i + 1], p[a])) / 2;
            double ratio = Math.Abs(area) / (half * half);
            if (!(ratio > 0) || ratio > Math.PI / 2)
                return null;
            double low = 0, high = Math.PI / 2;
            for (int i = 0; i < 60; i++)
            {
                double angle = (low + high) / 2;
                if (SegmentArea(angle) < ratio) low = angle; else high = angle;
            }
            double distance = half / Math.Tan(Math.CopySign((low + high) / 2, area));
            CadMeterPoint center = new(p[a].X + chord.X / 2 - chord.Y / length * distance, p[a].Y + chord.Y / 2 + chord.X / length * distance);
            return double.IsFinite(center.X) && double.IsFinite(center.Y) ? center : null;

            // The area between an arc with this half angle and its chord, divided by the square of half the chord.
            static double SegmentArea(double angle)
            {
                if (angle < 0.02)
                    return 2 * angle / 3 * (1 + 2 * angle * angle / 15 * (1 + angle * angle / 7));
                var (sine, cosine) = Math.SinCos(angle);
                return (angle - sine * cosine) / (sine * sine);
            }
        }

        /// <summary>
        /// The angle the run turns about the centre and an upper bound of its distance from the circle through the given
        /// point. The run has to turn in one direction throughout. Then the projection from the centre maps it onto the arc
        /// one to one, so the bound holds for both curves in both directions and no part of the run is left out.
        /// </summary>
        private (double Angle, double Deviation)? Turn(CadMeterPoint[] p, int a, int b, CadMeterPoint center, CadMeterPoint on)
        {
            var (rx, ry) = Difference(on, center);
            var radius = Bounded.Sqrt(rx * rx + ry * ry);
            double angle = 0, deviation = 0;
            for (int i = a; i < b; i++)
            {
                var (x, y) = Difference(p[i], center);
                var (u, v) = Difference(p[i + 1], center);
                var cross = x * v - y * u;
                if (cross.MayBeZero || angle != 0 && cross.Value > 0 != angle > 0)
                    return null;
                angle += Math.Atan2(cross.Value, (x * u + y * v).Value);
                // On a line the distance from the centre is largest at an end and nowhere below that of the infinite line.
                var (dx, dy) = Difference(p[i + 1], p[i]);
                var nearest = (cross.Value > 0 ? cross : -cross) / Bounded.Sqrt(dx * dx + dy * dy);
                var inside = radius - nearest;
                deviation = new[]
                {
                    deviation, Up(Bounded.Sqrt(x * x + y * y) - radius), Up(Bounded.Sqrt(u * u + v * v) - radius),
                    Bounded.Add(Math.Max(0, inside.Value), inside.Error),
                }.Max();
                if (!(deviation <= limit))
                    return null;
            }
            return (angle, deviation);
        }

        /// <summary>The full circle of the same area about the centroid of a closed contour without any corner.</summary>
        private CadMeterRing? Circle(CadMeterPoint[] p)
        {
            var (center, area) = Centroid(p);
            double radius = Math.Sqrt(Math.Abs(area) / Math.PI);
            CadMeterPoint start = new(center.X + radius, center.Y);
            if (!(radius > 0) || !double.IsFinite(start.X) ||
                Turn([.. p, p[0]], 0, p.Length, center, start) is not { } turn || Math.Abs(Math.Abs(turn.Angle) - Math.Tau) > 1)
                return null;
            Bound = Math.Max(Bound, turn.Deviation);
            var id = new CadMeterPointId(points.Count);
            points.Add(start);
            return new([new(id, id, new(center, start.X - center.X, turn.Angle > 0, true), null, null)]);
        }

        /// <summary>
        /// Where the division of a closed contour without corners starts. The point farthest from the centroid belongs to the
        /// form of the contour, while the first stored one says nothing about it.
        /// </summary>
        private int Farthest(CadMeterPoint[] p, CadMeterPoint center)
        {
            double[] distance = [.. p.Select(point => Length(Minus(point, center)))];
            double nearly = distance.Max() - limit / 1024;
            return Enumerable.Range(0, p.Length).Where(i => distance[i] >= nearly).MinBy(i => (p[i].X, p[i].Y));
        }

        private static (CadMeterPoint Center, double Area) Centroid(CadMeterPoint[] p)
        {
            double area = 0, x = 0, y = 0;
            for (int i = 0; i < p.Length; i++)
            {
                CadMeterPoint a = Minus(p[i], p[0]), b = Minus(p[(i + 1) % p.Length], p[0]);
                double cross = Cross(a, b);
                area += cross / 2;
                x += (a.X + b.X) * cross / 6;
                y += (a.Y + b.Y) * cross / 6;
            }
            return (new(p[0].X + x / area, p[0].Y + y / area), area);
        }

        private CadMeterSegment Copy(CadMeterSegment segment) => segment with { Start = Map(segment.Start), End = Map(segment.End) };

        private CadMeterPointId Map(CadMeterPointId id)
        {
            if (ids.TryGetValue(id, out var known))
                return known;
            CadMeterPointId next = new(points.Count);
            points.Add(source[id.Value]);
            ids.Add(id, next);
            return next;
        }

        private CadMeterPoint Vector(CadMeterSegment segment) => Minus(source[segment.End.Value], source[segment.Start.Value]);
        private static (Bounded X, Bounded Y) Difference(CadMeterPoint a, CadMeterPoint b) => ((Bounded)a.X - b.X, (Bounded)a.Y - b.Y);
        private static bool IsPositive(Bounded value) => value.Value > 0 && !value.MayBeZero;
        private static double Up(Bounded value) => Bounded.Add(Math.Abs(value.Value), value.Error);
        private static CadMeterPoint Minus(CadMeterPoint a, CadMeterPoint b) => new(a.X - b.X, a.Y - b.Y);
        private static double Cross(CadMeterPoint a, CadMeterPoint b) => a.X * b.Y - a.Y * b.X;
        private static double Dot(CadMeterPoint a, CadMeterPoint b) => a.X * b.X + a.Y * b.Y;
        private static double Length(CadMeterPoint a) => Math.Sqrt(a.X * a.X + a.Y * a.Y);
    }
}
