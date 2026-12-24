using System.Collections.Immutable;

namespace SpanDraft.Import.Placement;

/// <summary>
/// Chooses the zero point for placing a selection. Drawings put sections far from their origin, and a placed point is a
/// binary64 value: a computed arc end or block point then keeps only the digits its distance leaves, although the stored
/// numbers describe the shape much more finely. Placing the selection near zero avoids that rounding. The subtraction of
/// the zero point is exact for points near it, and it is bounded like every other step, so the choice cannot falsify a
/// position. The rounding already contained in the file stays.
/// </summary>
internal static class LocalPlacement
{
    // Up to this ratio of distance and half extent at most three bits are lost, and the drawing coordinates stay as they are.
    private const double NearRatio = 8;

    internal static CadLocalOrigin? OriginOf(CadPlacementResult placement, ImmutableHashSet<ImportEntityId> selection)
    {
        RawBlockId? space = null;
        double[] low = [double.PositiveInfinity, double.PositiveInfinity, double.PositiveInfinity];
        double[] high = [double.NegativeInfinity, double.NegativeInfinity, double.NegativeInfinity];
        foreach (var entity in placement.Entities)
        {
            if (!selection.Contains(entity.Id))
                continue;
            // A selection across drawing spaces is refused later and needs no zero point.
            if (space is { } other && other != entity.Space)
                return null;
            space = entity.Space;
            foreach (var point in Points(entity.Source.Geometry))
            {
                var placed = entity.Placement.Point(point);
                if (!placed.IsFinite)
                    continue;
                ReadOnlySpan<double> values = [placed.X.Value, placed.Y.Value, placed.Z.Value];
                for (int i = 0; i < 3; i++)
                {
                    low[i] = Math.Min(low[i], values[i]);
                    high[i] = Math.Max(high[i], values[i]);
                }
            }
        }
        if (space is not { } drawn || !double.IsFinite(low[0]))
            return null;
        double half = Enumerable.Range(0, 3).Max(i => high[i] / 2 - low[i] / 2);
        var origin = new PlacedPoint(Zero(0), Zero(1), Zero(2));
        return origin == default ? null : new(drawn, origin);

        double Zero(int axis)
        {
            double middle = low[axis] / 2 + high[axis] / 2;
            if (!(half > 0) || !double.IsFinite(half) || Math.Abs(middle) <= NearRatio * half)
                return 0;
            // A multiple of the extent's power of two has no fine digits of its own.
            double grid = Math.ScaleB(1, Math.ILogB(half));
            double rounded = Math.Round(middle / grid) * grid;
            return double.IsFinite(rounded) ? rounded : 0;
        }
    }

    // Points that show where the geometry lies. A circle is represented by its box, everything else by its defining points.
    private static IEnumerable<BoundedVector> Points(RawGeometry? geometry)
    {
        switch (geometry)
        {
            case RawLine line:
                return [BoundedVector.Exact(line.Start), BoundedVector.Exact(line.End)];
            case RawArc arc:
                return Round(arc.Center, arc.Radius, arc.Normal);
            case RawCircle circle:
                return Round(circle.Center, circle.Radius, circle.Normal);
            case RawEllipse ellipse:
                var center = BoundedVector.Exact(ellipse.Center);
                var major = BoundedVector.Exact(ellipse.MajorAxis);
                return [center - major, center + major];
            case RawSpline spline:
                return (spline.ControlPoints.IsDefaultOrEmpty ? spline.FitPoints : spline.ControlPoints).Select(BoundedVector.Exact);
            case RawPolyline { Kind: RawPolylineKind.ThreeDimensional } polyline:
                return polyline.Vertices.Select(vertex => BoundedVector.Exact(vertex.Point));
            case RawPolyline { Normal: { HasValue: true } normal, Elevation: { HasValue: true } elevation } polyline
                when ObjectBasis.FromNormal(BoundedVector.Exact(normal.Value)) is { } basis:
                return polyline.Vertices.Select(vertex => basis.ToOwner(new(vertex.Point.X, vertex.Point.Y, elevation.Value)));
            default:
                return [];
        }

        static IEnumerable<BoundedVector> Round(RawPoint center, double radius, RawVector normal) =>
            ObjectBasis.FromNormal(BoundedVector.Exact(normal)) is not { } basis ? [] :
                [basis.ToOwner(BoundedVector.Exact(center) - new BoundedVector(radius, radius, 0)),
                    basis.ToOwner(BoundedVector.Exact(center) + new BoundedVector(radius, radius, 0))];
    }
}
