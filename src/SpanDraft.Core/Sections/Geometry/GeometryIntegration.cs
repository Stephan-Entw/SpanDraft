using SpanDraft.Core.Units;

namespace SpanDraft.Core.Sections.Geometry;

internal static class GeometryIntegration
{
    internal static SectionGeometryProperties Calculate(SectionGeometry geometry) =>
        Calculate(geometry, out _, out _, out _, coordinateAxes: false);

    internal static SectionGeometryProperties Calculate(SectionGeometry geometry, out CoordinateAxisModuli moduli) =>
        Calculate(geometry, out moduli, out _, out _, coordinateAxes: true);

    internal static SectionGeometryProperties CalculateForContour(SectionGeometry geometry, out CoordinateAxisModuli moduli,
        out bool usesCoordinateAxes, out GeometryMeasure measure) =>
        Calculate(geometry, out moduli, out usesCoordinateAxes, out measure, coordinateAxes: true, selectAxes: true);

    internal static GeometryBounds Area(SectionContour contour)
    {
        return Decide(p =>
        {
            var (polygon, cap, disks, _) = contour.Moments(p);
            var area = (polygon.Area + cap.Area + disks.Area * GeometryAngles.Pi(p)).Abs();
            CertifyPositive(area);
            return area.ScaleB(2 * contour.Frame.Exponent);
        });
    }

    private static SectionGeometryProperties Calculate(SectionGeometry geometry, out CoordinateAxisModuli moduli,
        out bool usesCoordinateAxes, out GeometryMeasure measure, bool coordinateAxes, bool selectAxes = false)
    {
        var contours = new[] { geometry.OuterContour }.Concat(geometry.Holes).ToArray();
        var frame = GeometryFrame.Create(contours);
        var polygon = contours.All(contour => contour.CompleteCircle is null &&
            contour.Boundary.All(segment => segment.Arc is null));
        var (properties, coordinateModuli, uses, comparison) = Decide(p => Evaluate(p));
        moduli = coordinateModuli;
        usesCoordinateAxes = uses;
        measure = comparison;
        return properties;

        (SectionGeometryProperties, CoordinateAxisModuli, bool, GeometryMeasure) Evaluate(int p)
        {
            var origin = GeometryVector.Point(frame.Origin, p);
            var zero = ZeroVector(p);
            var one = Exact(1, p);
            GeometryBounds area, iy, iz, iyz;
            GeometryVector centroid;
            PolygonTensor? exactTensor = null;
            if (polygon)
            {
                (area, centroid, iy, iz, iyz, exactTensor) = Polygon(contours, frame, p);
            }
            else
            {
                var first = Sum(contours, frame, zero);
                area = first.Area;
                centroid = new(first.FirstY / area, first.FirstZ / area);
                // Reintegrating keeps the origin subtraction small for local arc moments.
                var centered = Sum(contours, frame, centroid);
                iy = centered.Iy - centered.FirstZ.Square() / centered.Area;
                iz = centered.Iz - centered.FirstY.Square() / centered.Area;
                iyz = centered.Iyz - centered.FirstY * centered.FirstZ / centered.Area;
                if (iyz.Sign is null && (iy - iz).Upper.Sign < 0 && GeometrySymmetry.IsAxisSymmetric(contours))
                    iyz = Exact(0, p);
            }

            var difference = iy - iz;
            var twiceProduct = -iyz.ScaleB(1);
            var gapSquared = difference.Square() + twiceProduct.Square();
            var gap = gapSquared.Sqrt();
            var isotropic = exactTensor?.Isotropic ??
                !Above(gapSquared - GeometryBounds.Max(iy, iz).ScaleB(-46).Square());
            var i1 = (iy + iz + gap).ScaleB(-1);
            var i2 = GeometryBounds.Min(i1, (iy * iz - iyz.Square()) / i1);

            var (rotation, e1) = Axis(difference, twiceProduct, gap, isotropic, p);
            var horizontal = GeometryProjection.Extrema(contours[0], frame, centroid, new(one, zero.Z));
            var vertical = GeometryProjection.Extrema(contours[0], frame, centroid, new(zero.Y, one));
            var (distances1, distances2) = e1.Z.Sign == 0 ? (vertical, horizontal) :
                e1.Y.Sign == 0 ? (horizontal, (Positive: vertical.Negative, Negative: vertical.Positive)) :
                (GeometryProjection.Extrema(contours[0], frame, centroid, e1.Perpendicular),
                 GeometryProjection.Extrema(contours[0], frame, centroid, e1));
            var uses = coordinateAxes && (!selectAxes ||
                (exactTensor?.Uncoupled ?? !Above(iyz.Square() - iy.ScaleB(-46) * iz.ScaleB(-46))));

            var exponent = frame.Exponent;
            // Contours also need coordinate moduli when a recorded source deviation selects Y/Z afterwards.
            var axes = coordinateAxes ? new CoordinateAxisModuli(
                Modulus(iy, vertical.Positive), Modulus(iy, vertical.Negative),
                Modulus(iz, horizontal.Positive), Modulus(iz, horizontal.Negative)) : default;
            var output = new SectionGeometryProperties(
                Units.Area.FromSquareMeters(Positive(area, 2 * exponent)),
                SectionPoint.FromMeters(
                    Signed(centroid.Y, horizontal.Positive + horizontal.Negative, exponent, origin.Y),
                    Signed(centroid.Z, vertical.Positive + vertical.Negative, exponent, origin.Z)),
                SecondMomentOfArea.FromMetersToTheFourth(Positive(iy, 4 * exponent)),
                SecondMomentOfArea.FromMetersToTheFourth(Positive(iz, 4 * exponent)),
                ProductMomentOfArea.FromMetersToTheFourth(Signed(iyz, iy.Sqrt() * iz.Sqrt(), 4 * exponent)),
                SecondMomentOfArea.FromMetersToTheFourth(Positive(i1, 4 * exponent)),
                SecondMomentOfArea.FromMetersToTheFourth(Positive(i2, 4 * exponent)),
                rotation,
                Length.FromMeters(Positive(distances1.Positive, exponent)),
                Length.FromMeters(Positive(distances1.Negative, exponent)),
                Length.FromMeters(Positive(distances2.Positive, exponent)),
                Length.FromMeters(Positive(distances2.Negative, exponent)),
                Modulus(i1, distances1.Positive), Modulus(i1, distances1.Negative),
                Modulus(i2, distances2.Positive), Modulus(i2, distances2.Negative));
            return (output, axes, uses, new(frame, centroid, area, iy, iz, iyz, i1, i2, e1,
                horizontal.Positive + horizontal.Negative + vertical.Positive + vertical.Negative,
                distances1.Positive, distances1.Negative, distances2.Positive, distances2.Negative));

            SectionModulus Modulus(GeometryBounds moment, GeometryBounds distance) =>
                SectionModulus.FromCubicMeters(Positive(moment / distance, 3 * exponent));
        }
    }

    private static (double Angle, GeometryVector Direction) Axis(GeometryBounds x, GeometryBounds y, GeometryBounds gap,
        bool isotropic, int p)
    {
        var zero = Exact(0, p);
        var one = Exact(1, p);
        if (isotropic)
            return (0, new(one, zero));
        if (y.Sign == 0)
            return x.Sign == -1 ? (-Math.PI / 2, new(zero, -one)) : (0, new(one, zero));

        GeometryBounds cosine, sine, angle;
        if (x.Lower.Sign >= 0 || x.Upper.Sign >= 0 && y.Sign is null)
        {
            cosine = ((gap + x) / gap.ScaleB(1)).Sqrt();
            sine = y / (gap * cosine).ScaleB(1);
            angle = GeometryAngles.Atan(sine / cosine);
        }
        else
        {
            var side = GeometryBoundary.Sign(y);
            var magnitude = ((gap - x) / gap.ScaleB(1)).Sqrt();
            cosine = y.Abs() / (gap * magnitude).ScaleB(1);
            sine = side > 0 ? magnitude : -magnitude;
            angle = GeometryAngles.Pi(p).ScaleB(-1) - GeometryAngles.Atan(cosine / magnitude);
            if (side < 0)
                angle = -angle;
        }
        var result = Signed(angle, one, 0);
        if (result >= Math.PI / 2)
            result = Math.BitDecrement(Math.PI / 2);
        return (result, new(cosine, sine));
    }

    private static (GeometryBounds, GeometryVector, GeometryBounds, GeometryBounds, GeometryBounds, PolygonTensor) Polygon(
        SectionContour[] contours, GeometryFrame frame, int p)
    {
        // Keep integer-weighted Green sums exact until centralization. The
        // formulas use common denominators and retain exact zero products.
        var total = new PolygonSums();
        foreach (var contour in contours)
        {
            var sums = new PolygonSums();
            foreach (var segment in contour.Boundary)
            {
                var (ay, az) = GeometryBoundary.Difference(segment.Start.Stored, frame.Origin);
                var (by, bz) = GeometryBoundary.Difference(segment.End.Stored, frame.Origin);
                var cross = ay * bz - by * az;
                sums.A2 += cross;
                sums.Y6 += cross * (ay + by);
                sums.Z6 += cross * (az + bz);
                sums.Iy12 += cross * (az * az + az * bz + bz * bz);
                sums.Iz12 += cross * (ay * ay + ay * by + by * by);
                sums.P24 += cross * ((ay * az + by * bz) * new GeometryDyadic(2, 0) + ay * bz + by * az);
            }
            var sign = new GeometryDyadic(sums.A2.Sign * (contour == contours[0] ? 1 : -1), 0);
            total.A2 += sign * sums.A2;
            total.Y6 += sign * sums.Y6;
            total.Z6 += sign * sums.Z6;
            total.Iy12 += sign * sums.Iy12;
            total.Iz12 += sign * sums.Iz12;
            total.P24 += sign * sums.P24;
        }
        var three = new GeometryDyadic(3, 0);
        var two = new GeometryDyadic(2, 0);
        var centerY = Divide(total.Y6, three * total.A2, 1);
        var centerZ = Divide(total.Z6, three * total.A2, 1);
        var denominator = new GeometryDyadic(72, 0) * total.A2;
        var tensor = new PolygonTensor(
            two * (three * total.A2 * total.Iy12 - two * total.Z6 * total.Z6),
            two * (three * total.A2 * total.Iz12 - two * total.Y6 * total.Y6),
            three * total.A2 * total.P24 - new GeometryDyadic(4, 0) * total.Y6 * total.Z6);
        return (Divide(total.A2, two, 2), new(centerY, centerZ), Divide(tensor.Y, denominator, 4),
            Divide(tensor.Z, denominator, 4), Divide(tensor.Product, denominator, 4), tensor);

        GeometryBounds Divide(GeometryDyadic numerator, GeometryDyadic denominator, int order) =>
            new GeometryBounds(GeometryDyadic.Divide(numerator, denominator, p, false),
                GeometryDyadic.Divide(numerator, denominator, p, true), p).ScaleB(-order * frame.Exponent);
    }

    private readonly record struct PolygonTensor(GeometryDyadic Y, GeometryDyadic Z, GeometryDyadic Product)
    {
        private static readonly GeometryDyadic ThresholdSquared = new(1, -92);
        internal bool Uncoupled => (Product * Product - ThresholdSquared * Y * Z).Sign <= 0;

        internal bool Isotropic
        {
            get
            {
                var difference = Y - Z;
                var largest = difference.Sign >= 0 ? Y : Z;
                return (difference * difference + new GeometryDyadic(4, 0) * Product * Product -
                    ThresholdSquared * largest * largest).Sign <= 0;
            }
        }
    }

    private struct PolygonSums
    {
        internal GeometryDyadic A2, Y6, Z6, Iy12, Iz12, P24;
    }

    private static Moments Sum(SectionContour[] contours, GeometryFrame frame, GeometryVector reference)
    {
        var p = reference.Y.Precision;
        var result = new Moments(p);
        var corrections = new Moments(p);
        var diskMoments = new Moments(p);
        foreach (var contour in contours)
        {
            var (polygon, caps, disks, orientation) = contour.Moments(p);
            var material = orientation * (contour == contours[0] ? 1 : -1);
            var shift = (GeometryVector.Point(contour.Frame.Origin, p) - GeometryVector.Point(frame.Origin, p))
                .ScaleB(-frame.Exponent) - reference;
            var exponent = contour.Frame.Exponent - frame.Exponent;
            Add(ref result, polygon);
            Add(ref corrections, caps);
            Add(ref diskMoments, disks);

            void Add(ref Moments total, Moments part)
            {
                if (part.Area.Sign != 0 || part.FirstY.Sign != 0 || part.FirstZ.Sign != 0 ||
                    part.Iy.Sign != 0 || part.Iz.Sign != 0 || part.Iyz.Sign != 0)
                    total.Add(part.ScaleLength(exponent).Shifted(shift), material);
            }
        }
        result.Add(diskMoments.Scale(GeometryAngles.Pi(p)));
        result.Add(corrections);
        return result;
    }

    internal readonly record struct ContourMoments(Moments Polygon, Moments Cap, Moments Disks, int Orientation);

    internal static ContourMoments Prepare(SectionContour contour, int p)
    {
        var frame = contour.Frame;
        var origin = GeometryVector.Point(frame.Origin, p);
        var polygon = new Moments(p);
        var caps = new Moments(p);
        var disks = new Moments(p);
        if (contour.CompleteCircle is { } circle)
        {
            disks = Disk(circle);
        }
        else
        {
            foreach (var segment in contour.IntegrationSegments)
            {
                var a = Local(segment.Start.Evaluate(p));
                var b = Local(segment.End.Evaluate(p));
                if (!contour.IntegrationSegments.Any(candidate =>
                    candidate.Start == segment.End && candidate.End == segment.Start))
                    polygon.Add(Chord(a, b));
                if (segment.Arc is not { } arc)
                    continue;

                var start = segment.Start.DirectionFrom(arc, p);
                var end = segment.End.DirectionFrom(arc, p);
                var cross = start.Cross(end);
                var dot = start.Dot(end);
                var sign = arc.Direction == ArcDirection.Counterclockwise ? 1 : -1;
                var major = GeometryBoundary.Sign(cross) * sign < 0;
                var cap = cross.Sign == 0 || dot.Sign == 0
                    ? GeometryAngles.QuarterOrHalfDisk(Radius(arc), semicircle: cross.Sign == 0)
                    : GeometryAngles.CircularSegment(Radius(arc), GeometryAngles.HalfAngle(cross, dot));
                var direction = dot.Lower.Sign >= 0
                    ? Unit(start) + Unit(end)
                    : (Unit(end) - Unit(start)).Perpendicular * Exact(major ? sign : -sign, p);
                direction = Unit(direction);
                var midpoint = (a + b).ScaleB(-1);
                caps.Add(new Moments(cap.Area, direction * cap.First,
                    cap.Uu * direction.Z.Square() + cap.Vv * direction.Y.Square(),
                    cap.Uu * direction.Y.Square() + cap.Vv * direction.Z.Square(),
                    (cap.Uu - cap.Vv) * direction.Y * direction.Z).Shifted(midpoint), major ? -sign : sign);
                if (major)
                    disks.Add(Disk(arc), sign);
            }
        }

        var orientation = GeometryBoundary.Sign(polygon.Area + caps.Area + disks.Area * GeometryAngles.Pi(p));
        if (orientation == 0)
            throw new ArgumentOutOfRangeException(nameof(contour), "A contour must enclose a positive area.");
        return new(polygon, caps, disks, orientation);

        GeometryVector Local(GeometryVector point) => (point - origin).ScaleB(-frame.Exponent);
        GeometryBounds Radius(SectionArc arc) => Exact(arc.Radius.Meters, p).ScaleB(-frame.Exponent);

        Moments Disk(SectionArc circle)
        {
            var squared = Radius(circle).Square();
            var inertia = squared.Square().ScaleB(-2);
            return new Moments(squared, ZeroVector(p), inertia, inertia, Exact(0, p))
                .Shifted(Local(GeometryVector.Point(circle.Center, p)));
        }

        static GeometryVector Unit(GeometryVector vector)
        {
            var one = Exact(1, vector.Y.Precision);
            return vector * (one / vector.Squared.Sqrt());
        }

        Moments Chord(GeometryVector a, GeometryVector b)
        {
            var cross = a.Cross(b);
            var two = Exact(2, p);
            var six = Exact(6, p);
            var twelve = Exact(12, p);
            var twentyFour = Exact(24, p);
            return new(cross.ScaleB(-1), (a + b) * (cross / six),
                cross * (a.Z.Square() + a.Z * b.Z + b.Z.Square()) / twelve,
                cross * (a.Y.Square() + a.Y * b.Y + b.Y.Square()) / twelve,
                cross * (two * (a.Y * a.Z + b.Y * b.Z) + a.Y * b.Z + b.Y * a.Z) / twentyFour);
        }
    }

    internal struct Moments(GeometryBounds area, GeometryVector first,
        GeometryBounds iy, GeometryBounds iz, GeometryBounds iyz)
    {
        internal GeometryBounds Area = area, FirstY = first.Y, FirstZ = first.Z, Iy = iy, Iz = iz, Iyz = iyz;

        internal Moments(int p) : this(Exact(0, p), ZeroVector(p), Exact(0, p), Exact(0, p), Exact(0, p)) { }

        internal void Add(Moments other, int sign = 1)
        {
            var term = sign > 0 ? other : other.Scale(Exact(-1, Area.Precision));
            Area += term.Area;
            FirstY += term.FirstY;
            FirstZ += term.FirstZ;
            Iy += term.Iy;
            Iz += term.Iz;
            Iyz += term.Iyz;
        }

        internal Moments Scale(GeometryBounds factor) =>
            new(Area * factor, new(FirstY * factor, FirstZ * factor), Iy * factor, Iz * factor, Iyz * factor);

        internal Moments ScaleLength(int exponent) =>
            new(Area.ScaleB(2 * exponent), new(FirstY.ScaleB(3 * exponent), FirstZ.ScaleB(3 * exponent)),
                Iy.ScaleB(4 * exponent), Iz.ScaleB(4 * exponent), Iyz.ScaleB(4 * exponent));

        internal Moments Shifted(GeometryVector offset)
        {
            var (y, z) = offset;
            return new(Area, new(FirstY + Area * y, FirstZ + Area * z),
                Iy + (FirstZ * z).ScaleB(1) + Area * z.Square(),
                Iz + (FirstY * y).ScaleB(1) + Area * y.Square(),
                Iyz + FirstY * z + FirstZ * y + Area * y * z);
        }
    }

    private static GeometryBounds Exact(double value, int p) => GeometryBounds.Exact(value, p);
    private static GeometryVector ZeroVector(int p) => new(Exact(0, p), Exact(0, p));

    // The limit is inclusive. A strictly larger lower bound is the only
    // other determinate outcome.
    private static bool Above(GeometryBounds difference) =>
        difference.Upper.Sign <= 0 ? false : difference.Lower.Sign > 0 ? true : throw new GeometryIndeterminateException();

    private static double Positive(GeometryBounds value, int exponent)
    {
        CertifyPositive(value);
        var output = value.ScaleB(exponent);
        DomainGuard.Positive(output.Lower.RoundedDouble(), nameof(value));
        DomainGuard.Positive(output.Upper.RoundedDouble(), nameof(value));
        return output.Midpoint.RoundedDouble();
    }

    private static void CertifyPositive(GeometryBounds value)
    {
        if (value.Upper.Sign <= 0)
            throw new ArgumentOutOfRangeException(nameof(value), "The analytic section quantity must be positive.");
        if (value.Lower.Sign <= 0)
            throw new GeometryIndeterminateException();
        Certify(value, value);
    }

    private static GeometryDyadic Certify(GeometryBounds value, GeometryBounds reference)
    {
        var midpoint = value.Midpoint;
        var budget = reference.ScaleB(-44).Lower;
        if ((midpoint - value.Lower).CompareTo(budget) > 0 || (value.Upper - midpoint).CompareTo(budget) > 0)
            throw new GeometryIndeterminateException();
        return midpoint;
    }

    private static double Signed(GeometryBounds value, GeometryBounds reference, int exponent, GeometryBounds? translation = null)
    {
        var midpoint = Certify(value, reference);
        var scaled = new GeometryDyadic(midpoint.Mantissa, midpoint.Exponent + exponent);
        if (translation is { } origin)
            scaled += origin.Lower;
        return DomainGuard.Finite(scaled.RoundedDouble(), nameof(value));
    }

    private static T Decide<T>(Func<int, T> operation)
    {
        try
        {
            return operation(128);
        }
        catch (GeometryIndeterminateException)
        {
            try
            {
                return operation(256);
            }
            catch (GeometryIndeterminateException cause)
            {
                throw new ArgumentException("The section properties cannot be resolved within the numerical accuracy budget.", cause);
            }
        }
    }
}


internal readonly record struct GeometryMeasure(GeometryFrame Frame, GeometryVector Centroid,
    GeometryBounds Area, GeometryBounds Iy, GeometryBounds Iz, GeometryBounds Iyz, GeometryBounds I1, GeometryBounds I2,
    GeometryVector FirstAxis, GeometryBounds Span, GeometryBounds C1Positive, GeometryBounds C1Negative,
    GeometryBounds C2Positive, GeometryBounds C2Negative)
{
    internal int Exponent => Frame.Exponent;
    internal GeometryVector WorldCentroid =>
        GeometryVector.Point(Frame.Origin, Centroid.Y.Precision) + Centroid.ScaleB(Exponent);
}
