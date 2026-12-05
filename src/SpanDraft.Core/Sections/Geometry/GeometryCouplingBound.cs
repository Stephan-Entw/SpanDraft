namespace SpanDraft.Core.Sections.Geometry;

/// <summary>
/// Upper bound on the change of the centroidal product moment when every boundary point may lie up to a given
/// distance from the true boundary, measured along a common boundary parameterization.
/// </summary>
/// <remarks>
/// Under such a displacement the symmetric difference of the true and the stored region lies in the tube of that
/// radius around the stored boundary. About the stored centroid c the product moment changes by at most
/// ∫tube |y − cy|·|z − cz| dA. Moving to the true centroid subtracts A·dy·dz, bounded by the tube's first absolute
/// moments divided by the smallest possible true area. Each boundary piece contributes its tube area weighted by
/// its largest coordinate distances; convex corners add the sector their outward normals do not cover.
/// </remarks>
internal static class GeometryCouplingBound
{
    // Relative allowance for the binary64 evaluation of this coarse bound.
    private const double EvaluationMargin = 1 + 9.5367431640625E-07; // 1 + 2^-20

    /// <summary>The bound in m⁴, or null when the tube is not small against the section area.</summary>
    internal static double? ProductMoment(SectionGeometry geometry, SectionPoint centroid, double area, double deviation)
    {
        double cy = centroid.Y.Meters, cz = centroid.Z.Meters, d = deviation;
        double tube = 0, firstY = 0, firstZ = 0, product = 0;
        foreach (var contour in new[] { geometry.OuterContour }.Concat(geometry.Holes))
        {
            var segments = contour.Segments;
            for (var index = 0; index < segments.Count; index++)
            {
                var segment = segments[index];
                double pieceArea, y, z;
                if (segment is SectionArc arc)
                {
                    double r = arc.Radius.Meters, sweep = Math.Abs(arc.SweepRadians);
                    double inner = Math.Max(r - d, 0);
                    pieceArea = sweep / 2 * ((r + d) * (r + d) - inner * inner);
                    y = Math.Abs(arc.Center.Y.Meters - cy) + r + d;
                    z = Math.Abs(arc.Center.Z.Meters - cz) + r + d;
                }
                else
                {
                    double ay = segment.Start.Y.Meters - cy, az = segment.Start.Z.Meters - cz;
                    double by = segment.End.Y.Meters - cy, bz = segment.End.Z.Meters - cz;
                    pieceArea = 2 * d * Math.Sqrt((by - ay) * (by - ay) + (bz - az) * (bz - az));
                    y = Math.Max(Math.Abs(ay), Math.Abs(by)) + d;
                    z = Math.Max(Math.Abs(az), Math.Abs(bz)) + d;
                }
                Add(pieceArea, y, z);

                // The corner at the start of this segment: the sector between the incoming and outgoing normals.
                var previous = segments[(index + segments.Count - 1) % segments.Count];
                var turn = Turn(EndTangent(previous), StartTangent(segment));
                if (turn > 0)
                    Add(turn * d * d, Math.Abs(segment.Start.Y.Meters - cy) + d, Math.Abs(segment.Start.Z.Meters - cz) + d);
            }
        }
        if (!(tube < area / 2))
            return null;
        var bound = (product + firstY * firstZ / (area - tube)) * EvaluationMargin;
        return double.IsFinite(bound) ? bound : null;

        void Add(double pieceArea, double y, double z)
        {
            tube += pieceArea;
            firstY += pieceArea * y;
            firstZ += pieceArea * z;
            product += pieceArea * y * z;
        }
    }

    private static (double Y, double Z) StartTangent(SectionSegment segment) => segment is SectionArc arc
        ? ArcTangent(arc, segment.Start)
        : Direction(segment.End.Y.Meters - segment.Start.Y.Meters, segment.End.Z.Meters - segment.Start.Z.Meters);

    private static (double Y, double Z) EndTangent(SectionSegment segment) => segment is SectionArc arc
        ? ArcTangent(arc, segment.End)
        : Direction(segment.End.Y.Meters - segment.Start.Y.Meters, segment.End.Z.Meters - segment.Start.Z.Meters);

    private static (double Y, double Z) ArcTangent(SectionArc arc, SectionPoint point)
    {
        double ry = point.Y.Meters - arc.Center.Y.Meters, rz = point.Z.Meters - arc.Center.Z.Meters;
        return arc.Direction == ArcDirection.Counterclockwise ? Direction(-rz, ry) : Direction(rz, -ry);
    }

    private static (double Y, double Z) Direction(double y, double z)
    {
        var length = Math.Sqrt(y * y + z * z);
        return length > 0 ? (y / length, z / length) : (0, 0);
    }

    // The angle between two unit tangents, with a small upward allowance; an undefined tangent counts as a half turn.
    private static double Turn((double Y, double Z) incoming, (double Y, double Z) outgoing)
    {
        if (incoming == (0, 0) || outgoing == (0, 0))
            return Math.PI;
        var cosine = Math.Clamp(incoming.Y * outgoing.Y + incoming.Z * outgoing.Z, -1, 1);
        var sine = Math.Abs(incoming.Y * outgoing.Z - incoming.Z * outgoing.Y);
        return Math.Min(Math.PI, Math.Atan2(sine, cosine) + 9.313225746154785E-10);
    }
}
