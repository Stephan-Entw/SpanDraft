using SpanDraft.Core.Units;

namespace SpanDraft.Core.Sections.Geometry;

/// <summary>
/// A circular arc specified by centre, radius, endpoints and direction. Equal endpoints mean one full turn.
/// Endpoint radii must agree within floating-point roundoff; endpoints are never snapped.
/// </summary>
public sealed class SectionArc : SectionSegment
{
    public SectionArc(SectionPoint center, SectionPoint start, SectionPoint end, ArcDirection direction)
        : this(center, start, end, direction, null)
    {
    }

    /// <summary>Reconstructs an arc with a specified analytic radius and validates both endpoints.</summary>
    public SectionArc(SectionPoint center, SectionPoint start, SectionPoint end, ArcDirection direction, Length radius)
        : this(center, start, end, direction, (Length?)radius)
    {
    }

    private SectionArc(SectionPoint center, SectionPoint start, SectionPoint end, ArcDirection direction,
        Length? radius)
        : base(start, end)
    {
        if (!Enum.IsDefined(direction))
            throw new ArgumentOutOfRangeException(nameof(direction));
        Center = center;
        Direction = direction;
        var dy = DomainGuard.Finite(start.Y.Meters - center.Y.Meters, nameof(start));
        var dz = DomainGuard.Finite(start.Z.Meters - center.Z.Meters, nameof(start));
        var startRadius = DomainGuard.Positive(GeometryMath.Hypot(dy, dz), nameof(start));
        var endRadius = DomainGuard.Positive(GeometryMath.Hypot(
            DomainGuard.Finite(end.Y.Meters - center.Y.Meters, nameof(end)),
            DomainGuard.Finite(end.Z.Meters - center.Z.Meters, nameof(end))), nameof(end));
        if (!SameRadius(startRadius, endRadius))
            throw new ArgumentException("The endpoints must lie on the same circle.", nameof(end));

        var analyticRadius = radius?.Meters ?? startRadius;
        DomainGuard.Positive(analyticRadius, nameof(radius));
        if (!SameRadius(analyticRadius, startRadius) || !SameRadius(analyticRadius, endRadius))
            throw new ArgumentException("The endpoints must agree with the specified radius.", nameof(radius));

        Radius = Length.FromMeters(analyticRadius);
        StartYDirection = dy / startRadius;
        StartZDirection = dz / startRadius;
        var endY = (end.Y.Meters - center.Y.Meters) / endRadius;
        var endZ = (end.Z.Meters - center.Z.Meters) / endRadius;
        EndYDirection = endY;
        EndZDirection = endZ;
        var sign = direction == ArcDirection.Counterclockwise ? 1 : -1;
        if (start == end)
        {
            SweepRadians = sign * Math.Tau;
        }
        else
        {
            // Scale each radial vector before forming the compensated determinant.
            // Dividing components by their lengths first can round away a small angle.
            var startExponent = Math.ILogB(startRadius);
            var endExponent = Math.ILogB(endRadius);
            var ay = ((Extended)start.Y.Meters - center.Y.Meters).ScaleB(-startExponent);
            var az = ((Extended)start.Z.Meters - center.Z.Meters).ScaleB(-startExponent);
            var by = ((Extended)end.Y.Meters - center.Y.Meters).ScaleB(-endExponent);
            var bz = ((Extended)end.Z.Meters - center.Z.Meters).ScaleB(-endExponent);
            DirectedEndpointAngle = sign * Math.Atan2((ay * bz - az * by).Value, (ay * by + az * bz).Value);
            if (DirectedEndpointAngle == 0)
                throw new ArgumentException("Distinct endpoints must define a non-zero representable angle.", nameof(end));
            SweepRadians = sign * (DirectedEndpointAngle > 0 ? DirectedEndpointAngle : Math.Tau + DirectedEndpointAngle);
        }
        var (sine, cosine) = Math.SinCos(SweepRadians / 2);
        MidYDirection = StartYDirection * cosine - StartZDirection * sine;
        MidZDirection = StartZDirection * cosine + StartYDirection * sine;
    }

    private static bool SameRadius(double a, double b) =>
        Math.Abs(a - b) / Math.Max(a, b) <= GeometryMath.Roundoff;

    private SectionArc(SectionArc source) : base(source.End, source.Start)
    {
        Center = source.Center;
        Direction = source.OppositeDirection;
        Radius = source.Radius;
        SweepRadians = -source.SweepRadians;
        DirectedEndpointAngle = source.DirectedEndpointAngle;
        StartYDirection = source.EndYDirection;
        StartZDirection = source.EndZDirection;
        EndYDirection = source.StartYDirection;
        EndZDirection = source.StartZDirection;
        MidYDirection = source.MidYDirection;
        MidZDirection = source.MidZDirection;
    }

    public SectionPoint Center { get; }
    public Length Radius { get; }
    public ArcDirection Direction { get; }
    public double SweepRadians { get; }

    // Directed principal angle. A negative angle retains the small omitted gap of a major arc.
    internal double DirectedEndpointAngle { get; }

    internal ArcDirection OppositeDirection =>
        Direction == ArcDirection.Counterclockwise ? ArcDirection.Clockwise : ArcDirection.Counterclockwise;

    internal bool ContinuesOnSameCircle(SectionArc next) =>
        Center == next.Center && Radius == next.Radius && Direction == next.Direction;

    internal double StartYDirection { get; }
    internal double StartZDirection { get; }

    private double EndYDirection { get; }
    private double EndZDirection { get; }
    internal double MidYDirection { get; }
    internal double MidZDirection { get; }

    // Preserve the same analytic circle and midpoint, rather than infer a new
    // radius/angle from endpoints whose coordinates can differ by rounding.
    public override SectionArc Reversed() => new(this);
}