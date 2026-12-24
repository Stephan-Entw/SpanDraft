namespace SpanDraft.Core.Sections.Geometry;

/// <summary>
/// A piece of a contour for the integration, in exactly translated coordinates of a <see cref="GeometryFrame"/>: a line
/// or a circular path with the moments of its circular segment. Consecutive arcs on one circle form one path, so the
/// points that divide a circle have no influence on its properties.
/// </summary>
internal sealed class BoundaryPath
{
    private BoundaryPath(SectionPoint start, SectionPoint end, GeometryFrame frame)
    {
        (StartY, StartZ) = frame.Exact(start);
        (EndY, EndZ) = frame.Exact(end);
    }

    internal Extended StartY { get; }
    internal Extended StartZ { get; }
    internal Extended EndY { get; }
    internal Extended EndZ { get; }

    /// <summary>The circular segment between the chord and the arc, or null for a line.</summary>
    internal CircularSegment? Segment { get; private init; }

    /// <summary>1 for a counterclockwise circular path, whose segment adds to the chord polygon, and -1 for a clockwise one.</summary>
    internal double Turn { get; private init; }

    internal static BoundaryPath[] Resolve(SectionContour contour, GeometryFrame frame)
    {
        var segments = contour.Segments;
        // A chain may run across the first stored element, so begin where one starts. A circle has no such place.
        int first = 0;
        while (first < segments.Count && Continues(segments[(first + segments.Count - 1) % segments.Count], segments[first]))
            first++;
        first %= segments.Count;
        var paths = new List<BoundaryPath>(segments.Count);
        for (int i = 0; i < segments.Count;)
        {
            var start = segments[(first + i) % segments.Count];
            i++;
            if (start is not SectionArc arc)
            {
                paths.Add(new(start.Start, start.End, frame));
                continue;
            }
            var chain = new List<SectionArc> { arc };
            while (i < segments.Count && Continues(chain[^1], segments[(first + i) % segments.Count]))
                chain.Add((SectionArc)segments[(first + i++) % segments.Count]);
            if (OnOneCircle(chain))
                paths.Add(Circular(chain, frame));
            else
                paths.AddRange(chain.Select(single => Circular([single], frame)));
        }
        return paths.ToArray();
    }

    private static BoundaryPath Circular(IReadOnlyList<SectionArc> arcs, GeometryFrame frame)
    {
        SectionArc first = arcs[0], last = arcs[^1];
        // A closed path is a full circle, which its centre and radius describe without any of its points.
        bool closed = first.Start == last.End;
        return new(closed ? first.Center : first.Start, closed ? first.Center : last.End, frame)
        {
            Segment = CircularSegment.Create(arcs, closed, frame),
            Turn = first.Direction == ArcDirection.Counterclockwise ? 1 : -1
        };
    }

    /// <summary>Whether two neighbours can lie on one circle: arcs around the same stored centre in the same direction.</summary>
    private static bool Continues(SectionSegment previous, SectionSegment next) => previous is SectionArc a &&
        next is SectionArc b && a.Center == b.Center && a.Direction == b.Direction;

    /// <summary>
    /// Whether all points of a chain lie on one circle, by the condition for the two endpoints of a single arc. The chain
    /// is judged as a whole: agreement within a budget is not transitive, so comparing its arcs one after the other would
    /// let the first stored element decide, or let the radius drift.
    /// </summary>
    private static bool OnOneCircle(IReadOnlyList<SectionArc> chain)
    {
        var center = chain[0].Center;
        double smallest = double.PositiveInfinity, largest = 0, coordinate = GeometryMath.Magnitude(center);
        Include(chain[0].Start);
        foreach (var arc in chain)
            Include(arc.End);
        return GeometryMath.SameRadius(smallest, largest, coordinate);

        void Include(SectionPoint point)
        {
            double radius = GeometryMath.Hypot(point.Y.Meters - center.Y.Meters, point.Z.Meters - center.Z.Meters);
            smallest = Math.Min(smallest, radius);
            largest = Math.Max(largest, radius);
            coordinate = Math.Max(coordinate, GeometryMath.Magnitude(point));
        }
    }
}

/// <summary>
/// The circular segment of a path: the area, the first moment along its axis, the second moments along (Uu) and across
/// (Vv) this axis, all about the midpoint of the chord, and the unit axis from the chord towards the arc. The segment
/// of a closed path is the disc about its centre.
/// </summary>
/// <remarks>
/// A thin ring is the small difference of two discs, so a relative error of 2^-53 in either one appears enlarged by the
/// ratio of radius and wall thickness. The angle, its functions and the axis therefore keep two-component accuracy.
/// </remarks>
internal readonly record struct CircularSegment(Extended Area, Extended First, Extended Uu, Extended Vv,
    Extended AxisY, Extended AxisZ)
{
    // Below this half angle the closed formulas cancel, and twelve terms of the series exceed the needed accuracy.
    private const double SeriesLimit = 0.125;

    internal static CircularSegment Create(IReadOnlyList<SectionArc> arcs, bool closed, GeometryFrame frame)
    {
        double sweep = 0;
        Extended square = 0;
        foreach (var arc in arcs)
        {
            sweep += Math.Abs(arc.SweepRadians);
            var (y, z) = frame.Exact(arc.RadiusAnchor, arc.Center);
            square += y * y + z * z;
        }
        square /= arcs.Count;
        if (closed)
        {
            var disc = square * Extended.Pi;
            var moment = square * disc / 4;
            return new(disc, 0, moment, moment, 1, 0);
        }

        SectionArc first = arcs[0], last = arcs[^1];
        var (startY, startZ) = frame.Exact(first.Start, first.Center);
        var (endY, endZ) = frame.Exact(last.End, first.Center);
        double sign = first.Direction == ArcDirection.Counterclockwise ? 1 : -1;

        // The rounded half angle and its remainder, which follows from the stored rays.
        double half = sweep / 2;
        var (sine, cosine) = Extended.SinCos(half);
        var cross = sign * (startY * endZ - startZ * endY);
        var dot = startY * endY + startZ * endZ;
        var remainder = (cross * (1 - 2 * sine * sine) - dot * (2 * sine * cosine)) /
            Extended.Sqrt((startY * startY + startZ * startZ) * (endY * endY + endZ * endZ)) / 2;
        var h = half + remainder;
        var reduction = 1 - remainder * remainder / 2;
        (sine, cosine) = (sine * reduction + cosine * remainder, cosine * reduction - sine * remainder);

        // The segment stands on its stored chord. Only an almost closed path has no usable chord direction.
        Extended axisY, axisZ;
        if (cosine.Value < 0 && sine.Value < 0.5)
            (axisY, axisZ) = (startY * cosine - sign * startZ * sine, startZ * cosine + sign * startY * sine);
        else
            (axisY, axisZ) = (sign * (endZ - startZ), sign * (startY - endY));
        var length = Extended.Sqrt(axisY * axisY + axisZ * axisZ);

        var (area, axial, uu, vv) = Unit(h, sine, cosine);
        return new(square * area, square * Extended.Sqrt(square) * axial, square * square * uu, square * square * vv,
            axisY / length, axisZ / length);
    }

    /// <summary>The moments for the radius one: h - s c, 2 s^3 / 3 - c a and the two second moments.</summary>
    private static (Extended Area, Extended First, Extended Uu, Extended Vv) Unit(Extended h, Extended s, Extended c)
    {
        if (h.Value < SeriesLimit)
        {
            // Taylor expansions of the closed formulas; their leading powers are h^3, h^5, h^7 and h^5.
            Extended area = 0, first = 0, uu = 0, vv = 0;
            Extended square = h * h, power = h;
            for (var k = 1; k <= 12; k++)
            {
                power *= square / ((2.0 * k) * (2.0 * k + 1));
                double sign = k % 2 == 0 ? 1 : -1, four = Math.ScaleB(1, 2 * k), sixteen = Math.ScaleB(1, 4 * k);
                area -= sign * four * power;
                first += sign * (Math.Pow(9, k) - 8 * k - 1) / 4 * power;
                uu += sign * ((12 * k - 8) * four - sixteen) * power;
                vv += sign * (sixteen - 4 * four) * power;
            }
            return (area, first, uu / 12, vv / 12);
        }
        var segment = h - s * c;
        var doubleSine = 2 * s * c;
        var doubleCosine = 1 - 2 * s * s;
        var fourfoldSine = 2 * doubleSine * doubleCosine;
        return (segment, 2 * s * s * s / 3 - c * segment,
            h * (0.75 + doubleCosine / 2) - 7 * doubleSine / 12 - fourfoldSine / 48,
            h / 4 - doubleSine / 6 + fourfoldSine / 48);
    }
}
