using SpanDraft.Core.Units;

namespace SpanDraft.Core.Sections.Geometry;

internal static class GeometryIntegration
{
    internal static SectionGeometryProperties Calculate(SectionGeometry geometry) => Calculate(geometry, false, out _, out _);

    internal static SectionGeometryProperties Calculate(SectionGeometry geometry, out CoordinateAxisModuli moduli) =>
        Calculate(geometry, true, out moduli, out _);

    /// <summary>
    /// Also decides whether the product moment is roundoff, |Iyz| &lt;= 64 * 2^-52 * sqrt(Iy Iz). The decision uses the
    /// scaled frame, so an underflow of Iyz in SI units cannot hide a coupling.
    /// </summary>
    internal static SectionGeometryProperties Calculate(SectionGeometry geometry, out CoordinateAxisModuli moduli,
        out bool uncoupled) => Calculate(geometry, true, out moduli, out uncoupled);

    private static SectionGeometryProperties Calculate(SectionGeometry geometry, bool coordinateAxes,
        out CoordinateAxisModuli moduli, out bool uncoupled)
    {
        var contours = new[] { geometry.OuterContour }.Concat(geometry.Holes).ToArray();
        var frame = GeometryFrame.Create(contours);
        var paths = Array.ConvertAll(contours, contour => BoundaryPath.Resolve(contour, frame));
        var first = Sum(paths, 0, 0);
        var area = DomainGuard.Positive(first.Area.Value, nameof(geometry));
        var cy = first.FirstY / first.Area;
        var cz = first.FirstZ / first.Area;

        // Reintegrating about the centroid is the parallel-axis transformation evaluated
        // without subtracting large, nearly equal origin moments.
        var centered = Sum(paths, cy, cz);
        var iy = centered.Iy - centered.FirstZ * centered.FirstZ / centered.Area;
        var iz = centered.Iz - centered.FirstY * centered.FirstY / centered.Area;
        var iyz = centered.Iyz - centered.FirstY * centered.FirstZ / centered.Area;
        DomainGuard.Positive(iy.Value, nameof(geometry));
        DomainGuard.Positive(iz.Value, nameof(geometry));
        DomainGuard.Finite(iyz.Value, nameof(geometry));
        uncoupled = Math.Abs(iyz.Value) <= GeometryMath.Roundoff * Math.Sqrt(iy.Value) * Math.Sqrt(iz.Value);

        var scale = Math.Max(iy.Value, iz.Value);
        var difference = (iy - iz).Value / scale;
        var product = iyz.Value / scale;
        var gap = GeometryMath.Hypot(difference, 2 * product);
        // A product moment within roundoff must not turn the axes: around a vertical axis 1 its sign alone would decide
        // between the two ends of the angle range, and with it which side is positive.
        var angle = gap <= GeometryMath.Roundoff ? 0
            : uncoupled ? difference < 0 ? -Math.PI / 2 : 0
            : Math.Atan2(-2 * product, difference) / 2;
        if (angle >= Math.PI / 2)
            angle -= Math.PI;
        // Remove negative zero from the deterministic orientation contract.
        if (angle == 0)
            angle = 0;
        var i1 = ((iy + iz) / 2).Value + scale * gap / 2;
        // det/I1 avoids cancellation of mean-radius for a very small second eigenvalue.
        var i2 = ((iy * iz - iyz * iyz) / i1).Value;
        DomainGuard.Positive(i1, nameof(geometry));
        DomainGuard.Positive(i2, nameof(geometry));
        i2 = Math.Min(i1, i2);

        var (sine, cosine) = Math.SinCos(angle);
        var distances1 = GeometryProjection.Extrema(contours, frame, cy, cz, -sine, cosine);
        var distances2 = GeometryProjection.Extrema(contours, frame, cy, cz, cosine, sine);
        moduli = default;
        if (coordinateAxes)
        {
            var yDistances = GeometryProjection.Extrema(contours, frame, cy, cz, 0, 1);
            var zDistances = GeometryProjection.Extrema(contours, frame, cy, cz, 1, 0);
            moduli = new(
                SectionModulus.FromCubicMeters(Rescale(iy.Value / yDistances.Positive, 3)),
                SectionModulus.FromCubicMeters(Rescale(iy.Value / yDistances.Negative, 3)),
                SectionModulus.FromCubicMeters(Rescale(iz.Value / zDistances.Positive, 3)),
                SectionModulus.FromCubicMeters(Rescale(iz.Value / zDistances.Negative, 3)));
        }
        var centroid = SectionPoint.FromMeters(
            DomainGuard.Finite(frame.Origin.Y.Meters + Math.ScaleB(cy.Value, frame.Exponent), nameof(geometry)),
            DomainGuard.Finite(frame.Origin.Z.Meters + Math.ScaleB(cz.Value, frame.Exponent), nameof(geometry)));

        return new(
            Area.FromSquareMeters(Rescale(area, 2)),
            centroid,
            SecondMomentOfArea.FromMetersToTheFourth(Rescale(iy.Value, 4)),
            SecondMomentOfArea.FromMetersToTheFourth(Rescale(iz.Value, 4)),
            ProductMomentOfArea.FromMetersToTheFourth(DomainGuard.Finite(Math.ScaleB(iyz.Value, 4 * frame.Exponent), nameof(geometry))),
            SecondMomentOfArea.FromMetersToTheFourth(Rescale(i1, 4)),
            SecondMomentOfArea.FromMetersToTheFourth(Rescale(i2, 4)),
            angle,
            Length.FromMeters(Rescale(distances1.Positive, 1)),
            Length.FromMeters(Rescale(distances1.Negative, 1)),
            Length.FromMeters(Rescale(distances2.Positive, 1)),
            Length.FromMeters(Rescale(distances2.Negative, 1)),
            SectionModulus.FromCubicMeters(Rescale(i1 / distances1.Positive, 3)),
            SectionModulus.FromCubicMeters(Rescale(i1 / distances1.Negative, 3)),
            SectionModulus.FromCubicMeters(Rescale(i2 / distances2.Positive, 3)),
            SectionModulus.FromCubicMeters(Rescale(i2 / distances2.Negative, 3)))
        {
            CentroidFrame = new(frame.Origin, frame.Exponent, cy.High, cy.Low, cz.High, cz.Low)
        };

        double Rescale(double value, int power) =>
            DomainGuard.Positive(Math.ScaleB(value, power * frame.Exponent), nameof(geometry));
    }

    private static Moments Sum(BoundaryPath[][] contours, Extended cy, Extended cz)
    {
        var result = new Moments();
        for (var i = 0; i < contours.Length; i++)
        {
            var moments = Integrate(contours[i], cy, cz);
            var sign = Math.Sign(moments.Area.Value) * (i == 0 ? 1 : -1);
            if (sign == 0)
                throw new ArgumentException("A contour must enclose a non-zero area.", nameof(contours));
            result.Add(moments, sign);
        }
        return result;
    }

    internal static Moments Integrate(BoundaryPath[] contour, Extended cy, Extended cz)
    {
        var result = new Moments();
        foreach (var path in contour)
        {
            Extended ay = path.StartY - cy, az = path.StartZ - cz;
            Extended by = path.EndY - cy, bz = path.EndZ - cz;
            var cross = ay * bz - by * az;
            // Green's theorem on the straight chord (triangle with the integration origin).
            result.Area += cross / 2;
            result.FirstY += cross * (ay + by) / 6;
            result.FirstZ += cross * (az + bz) / 6;
            result.Iy += cross * (az * az + az * bz + bz * bz) / 12;
            result.Iz += cross * (ay * ay + ay * by + by * by) / 12;
            result.Iyz += cross * (2 * ay * az + ay * bz + by * az + 2 * by * bz) / 24;

            if (path.Segment is { } cap)
            {
                // Moments of the exact circular segment, referred to its chord midpoint.
                var (uy, uz) = (cap.AxisY, cap.AxisZ);
                var my = (ay + by) / 2;
                var mz = (az + bz) / 2;
                result.Add(new()
                {
                    Area = cap.Area,
                    FirstY = cap.Area * my + cap.First * uy,
                    FirstZ = cap.Area * mz + cap.First * uz,
                    Iy = cap.Area * mz * mz + 2 * cap.First * mz * uz + cap.Uu * uz * uz + cap.Vv * uy * uy,
                    Iz = cap.Area * my * my + 2 * cap.First * my * uy + cap.Uu * uy * uy + cap.Vv * uz * uz,
                    Iyz = cap.Area * my * mz + cap.First * (my * uz + mz * uy) + (cap.Uu - cap.Vv) * uy * uz
                }, path.Turn);
            }
        }
        return result;
    }

    internal struct Moments
    {
        internal Extended Area, FirstY, FirstZ, Iy, Iz, Iyz;

        internal void Add(Moments other, double sign)
        {
            Area += sign * other.Area;
            FirstY += sign * other.FirstY;
            FirstZ += sign * other.FirstZ;
            Iy += sign * other.Iy;
            Iz += sign * other.Iz;
            Iyz += sign * other.Iyz;
        }
    }
}