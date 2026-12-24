using SpanDraft.Core.Units;

namespace SpanDraft.Core.Sections.Geometry;

/// <summary>
/// A circular arc specified by centre, endpoints and direction. Equal endpoints mean one full turn.
/// Endpoint radii must agree within the rounding of the stored coordinates; endpoints are never snapped.
/// </summary>
public sealed class SectionArc : SectionSegment
{
    public SectionArc(SectionPoint center, SectionPoint start, SectionPoint end, ArcDirection direction)
        : base(start, end)
    {
        if (!Enum.IsDefined(direction))
            throw new ArgumentOutOfRangeException(nameof(direction));
        Center = center;
        RadiusAnchor = start;
        Direction = direction;
        var dy = DomainGuard.Finite(start.Y.Meters - center.Y.Meters, nameof(start));
        var dz = DomainGuard.Finite(start.Z.Meters - center.Z.Meters, nameof(start));
        var radius = DomainGuard.Positive(GeometryMath.Hypot(dy, dz), nameof(start));
        var endRadius = DomainGuard.Positive(GeometryMath.Hypot(
            DomainGuard.Finite(end.Y.Meters - center.Y.Meters, nameof(end)),
            DomainGuard.Finite(end.Z.Meters - center.Z.Meters, nameof(end))), nameof(end));
        var magnitude = Math.Max(GeometryMath.Magnitude(center), Math.Max(GeometryMath.Magnitude(start), GeometryMath.Magnitude(end)));
        if (!GeometryMath.SameRadius(radius, endRadius, magnitude))
            throw new ArgumentException("The endpoints must lie on the same circle.", nameof(end));

        Radius = Length.FromMeters(radius);
        StartYDirection = dy / radius;
        StartZDirection = dz / radius;
        var endY = (end.Y.Meters - center.Y.Meters) / endRadius;
        var endZ = (end.Z.Meters - center.Z.Meters) / endRadius;
        EndYDirection = endY;
        EndZDirection = endZ;
        var angle = Math.Atan2(StartYDirection * endZ - StartZDirection * endY,
            StartYDirection * endY + StartZDirection * endZ);
        // Two rounded directions fix a small angle only to an absolute accuracy, while the area of the circular segment
        // depends on its cube. The chord is almost normal to the radius there and gives the angle its relative accuracy.
        var chordY = (end.Y.Meters - start.Y.Meters) / radius;
        var chordZ = (end.Z.Meters - start.Z.Meters) / radius;
        var shallow = start != end && Math.Abs(angle) < 1;
        if (shallow)
            angle = Math.Atan2(StartYDirection * chordZ - StartZDirection * chordY,
                1 + StartYDirection * chordY + StartZDirection * chordZ);
        if (start != end && angle == 0)
            throw new ArgumentException("Distinct endpoints must define a non-zero representable angle.", nameof(end));
        var sign = direction == ArcDirection.Counterclockwise ? 1 : -1;
        var sweep = sign * angle;
        if (start == end)
            sweep = Math.Tau;
        else if (sweep <= 0)
            sweep += Math.Tau;
        if (sweep <= 0 || sweep > Math.Tau)
            throw new ArgumentException("The arc sweep must be representable and non-zero.", nameof(end));
        SweepRadians = sign * sweep;
        var (sine, cosine) = Math.SinCos(SweepRadians / 2);
        MidYDirection = StartYDirection * cosine - StartZDirection * sine;
        MidZDirection = StartZDirection * cosine + StartYDirection * sine;
        if (shallow && sweep < 1)
        {
            // The circular segment stands on its stored chord, so its axis is the chord normal.
            var chord = sign * GeometryMath.Hypot(chordY, chordZ);
            MidYDirection = chordZ / chord;
            MidZDirection = -chordY / chord;
        }
    }

    private SectionArc(SectionArc source) : base(source.End, source.Start)
    {
        Center = source.Center;
        RadiusAnchor = source.RadiusAnchor;
        Direction = source.Direction == ArcDirection.Counterclockwise ? ArcDirection.Clockwise : ArcDirection.Counterclockwise;
        Radius = source.Radius;
        SweepRadians = -source.SweepRadians;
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

    // The start point the arc was defined with, kept unchanged by reversal. Its exact distance from the centre is the
    // radius of the represented circle for support calculations; Radius is its rounded value.
    internal SectionPoint RadiusAnchor { get; }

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