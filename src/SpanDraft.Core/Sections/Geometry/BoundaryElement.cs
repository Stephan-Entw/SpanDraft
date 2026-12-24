namespace SpanDraft.Core.Sections.Geometry;

/// <summary>An axis-parallel box in the coordinates of a <see cref="GeometryFrame"/>.</summary>
internal readonly record struct BoundaryBox(double MinY, double MaxY, double MinZ, double MaxZ)
{
    internal static BoundaryBox Union(BoundaryBox a, BoundaryBox b) => new(Math.Min(a.MinY, b.MinY),
        Math.Max(a.MaxY, b.MaxY), Math.Min(a.MinZ, b.MinZ), Math.Max(a.MaxZ, b.MaxZ));

    /// <summary>Whether the boxes are apart by more than twice the contact distance; the excess covers rounding.</summary>
    internal bool IsApart(BoundaryBox other, double contact) =>
        other.MinY - MaxY > 2 * contact || MinY - other.MaxY > 2 * contact ||
        other.MinZ - MaxZ > 2 * contact || MinZ - other.MaxZ > 2 * contact;
}

/// <summary>
/// One boundary element in the coordinates of a <see cref="GeometryFrame"/>, with the joints at its ends. An arc keeps its
/// stored endpoints; the one that defined it lies on its circle.
/// </summary>
internal sealed class BoundaryElement
{
    private readonly SectionArc? arc;
    private readonly GeometryFrame frame;

    private BoundaryElement(SectionSegment segment, GeometryFrame frame)
    {
        this.frame = frame;
        Start = frame.Point(segment.Start);
        End = frame.Point(segment.End);
        double margin = 0;
        if (segment is SectionArc value)
        {
            arc = value;
            Center = frame.Point(value.Center);
            Radius = frame.Radius(value);
            Anchor = frame.Point(value.RadiusAnchor);
            Sweep = Math.Abs(value.SweepRadians);
            // Up to a semicircle no point is farther from the chord than the sagitta.
            double sine = Math.Sin(Sweep / 4);
            margin = Sweep <= Math.PI ? 2 * Radius * sine * sine : 2 * Radius;
        }
        Bounds = new(Math.Min(Start.Y, End.Y) - margin, Math.Max(Start.Y, End.Y) + margin,
            Math.Min(Start.Z, End.Z) - margin, Math.Max(Start.Z, End.Z) + margin);
    }

    internal Point2 Start { get; }
    internal Point2 End { get; }
    internal Point2 Center { get; }
    internal double Radius { get; }
    private Point2 Anchor { get; }
    internal double Sweep { get; }
    internal BoundaryBox Bounds { get; }
    internal bool IsArc => arc is not null;
    internal bool IsCounterclockwise => arc!.Direction == ArcDirection.Counterclockwise;
    internal bool IsFullTurn => arc is not null && arc.Start == arc.End;

    // Joints are numbered along the contour; elements of different contours are never compared by them.
    internal int StartJoint { get; private set; }
    internal int EndJoint { get; private set; }

    private double Length => arc is null ? GeometryMath.Hypot(End.Y - Start.Y, End.Z - Start.Z) : Radius * Sweep;

    /// <summary>
    /// The elements of a contour that its coordinates resolve. A residual element within the contact distance, such as a
    /// rounding remainder between two tangent arcs, only widens the joint of its neighbours: they could not be
    /// told apart from elements that meet there. A longer run of such elements is not absorbed.
    /// </summary>
    internal static BoundaryElement[] Resolve(SectionContour contour, GeometryFrame frame, double contact)
    {
        var all = contour.Segments.Select(segment => new BoundaryElement(segment, frame)).ToArray();
        int first = Array.FindIndex(all, element => element.Length > contact);
        if (first < 0)
            throw new ArgumentException("The contour coordinates do not resolve its extent.", nameof(contour));
        var resolved = new List<BoundaryElement>(all.Length);
        int joint = 0;
        double run = 0;
        for (var i = 0; i < all.Length; i++)
        {
            var element = all[(first + i) % all.Length];
            run += element.Length;
            if (run <= contact)
                continue;
            run = element.Length <= contact ? element.Length : 0;
            element.StartJoint = joint;
            element.EndJoint = ++joint;
            resolved.Add(element);
        }
        resolved[^1].EndJoint = 0;
        return resolved.ToArray();
    }

    internal double ParameterOf(Point2 point)
    {
        var radial = point - Center;
        return GeometryMath.ArcParameter(arc!, radial.Y, radial.Z);
    }

    internal Point2 PointAt(double parameter) => frame.ArcPoint(arc!, parameter);

    /// <summary>Whether the direction from the centre to the point lies in the closed sweep of the arc.</summary>
    internal bool Covers(Point2 point) => GeometryMath.OnArc(arc!, ParameterOf(point));

    /// <summary>The height of the arc between one of its ends and a point it covers, above the chord of both.</summary>
    internal double HeightTo(Point2 point, bool fromStart)
    {
        double parameter = ParameterOf(point);
        // A covered point can lie beyond an end by the angular rounding budget.
        if (parameter > Sweep)
            parameter = parameter - Sweep <= Math.Tau - parameter ? Sweep : 0;
        double sine = Math.Sin((fromStart ? parameter : Sweep - parameter) / 4);
        return 2 * Radius * sine * sine;
    }

    /// <summary>
    /// The signed distance from the circle, positive outside. The difference of squares is referred to the point
    /// that defines the radius, so a large radius cancels nothing.
    /// </summary>
    internal double OffsetFromCircle(Point2 point)
    {
        var radial = point - Center;
        return GeometryMath.Dot(point - Anchor, radial + (Anchor - Center)).Value /
            (GeometryMath.Hypot(radial.Y, radial.Z) + Radius);
    }

    internal double DistanceTo(Point2 point)
    {
        if (arc is not null)
            return Covers(point) ? Math.Abs(OffsetFromCircle(point)) : Math.Min(Distance(point, Start), Distance(point, End));
        var direction = End - Start;
        // An axis-parallel line is its box, which makes its contacts exact.
        if (direction.Y == 0 || direction.Z == 0)
            return Distance(point, new(Math.Clamp(point.Y, Bounds.MinY, Bounds.MaxY), Math.Clamp(point.Z, Bounds.MinZ, Bounds.MaxZ)));
        double along = Math.Clamp(GeometryMath.Dot(point - Start, direction).Value /
            GeometryMath.Dot(direction, direction).Value, 0, 1);
        return Distance(point, Start + direction * along);

        static double Distance(Point2 a, Point2 b) => GeometryMath.Hypot(a.Y - b.Y, a.Z - b.Z);
    }
}
