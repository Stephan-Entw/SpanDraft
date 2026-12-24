namespace SpanDraft.Core.Sections.Geometry;

internal static class GeometryMath
{
    internal const double Epsilon = 2.2204460492503131e-16;
    // A rounding budget, never a physical length or area tolerance.
    internal const double Roundoff = 64 * Epsilon;
    // The coarsest radius an arc may have: coordinates that resolve it worse lie too far from the origin for its size.
    private const double RadiusResolution = 1.0 / (1 << 30);

    internal static double Hypot(double y, double z)
    {
        var scale = Math.Max(Math.Abs(y), Math.Abs(z));
        return scale == 0 ? 0 : scale * Math.Sqrt((y / scale) * (y / scale) + (z / scale) * (z / scale));
    }

    /// <summary>
    /// Whether two radii differ by no more than the rounding of the coordinates they come from. That rounding scales
    /// with the coordinates, not with the radius, so a small fillet far from the origin has the larger budget.
    /// </summary>
    internal static bool SameRadius(double a, double b, double coordinate) => Math.Abs(a - b) <=
        Math.Min(Roundoff * Math.Max(coordinate, Math.Max(a, b)), RadiusResolution * Math.Min(a, b));

    internal static double Magnitude(SectionPoint point) => Math.Max(Math.Abs(point.Y.Meters), Math.Abs(point.Z.Meters));

    internal static double ArcParameter(SectionArc arc, double yDirection, double zDirection)
    {
        var angle = Math.Atan2(arc.StartYDirection * zDirection - arc.StartZDirection * yDirection,
            arc.StartYDirection * yDirection + arc.StartZDirection * zDirection);
        if (arc.Direction == ArcDirection.Clockwise)
            angle = -angle;
        return angle < 0 ? angle + Math.Tau : angle;
    }

    internal static bool OnArc(SectionArc arc, double parameter, bool strictlyInside = false)
    {
        var sweep = Math.Abs(arc.SweepRadians);
        if (strictlyInside)
            return parameter > Roundoff && parameter < sweep - Roundoff;
        return parameter <= sweep + Roundoff || Math.Tau - parameter <= Roundoff;
    }

    internal static Extended Cross(Point2 a, Point2 b) =>
        Extended.Product(a.Y, b.Z) - Extended.Product(a.Z, b.Y);

    internal static Extended Dot(Point2 a, Point2 b) =>
        Extended.Product(a.Y, b.Y) + Extended.Product(a.Z, b.Z);
}

internal readonly record struct Point2(double Y, double Z)
{
    public static Point2 operator +(Point2 a, Point2 b) => new(a.Y + b.Y, a.Z + b.Z);
    public static Point2 operator -(Point2 a, Point2 b) => new(a.Y - b.Y, a.Z - b.Z);
    public static Point2 operator *(Point2 a, double factor) => new(a.Y * factor, a.Z * factor);
}

/// <summary>
/// Two-component arithmetic retains low product/sum bits during contour cancellation.
/// It uses only BCL doubles and FMA, not an external numerical package.
/// </summary>
internal readonly struct Extended
{
    private readonly double high;
    private readonly double low;

    private Extended(double high, double low)
    {
        var sum = high + low;
        var carry = sum - high;
        this.low = (high - (sum - carry)) + (low - carry);
        this.high = sum;
    }

    internal static Extended Pi { get; } = new(Math.PI, 1.2246467991473532e-16);

    public double Value => high + low;
    internal double High => high;
    internal double Low => low;
    public static implicit operator Extended(double value) => new(value, 0);

    internal static Extended Product(double a, double b)
    {
        var product = a * b;
        return new(product, Math.FusedMultiplyAdd(a, b, -product));
    }

    /// <summary>The exact difference of two coordinates.</summary>
    internal static Extended Difference(double a, double b)
    {
        var difference = a - b;
        var carry = difference - a;
        return new(difference, (a - (difference - carry)) - (b + carry));
    }

    /// <summary>The value times a power of two.</summary>
    internal Extended Scale(int exponent) => new(Math.ScaleB(high, exponent), Math.ScaleB(low, exponent));

    internal static Extended Sqrt(Extended value)
    {
        if (value.high <= 0)
            return 0;
        var root = Math.Sqrt(value.high);
        return root + (value - Product(root, root)) / (2 * root);
    }

    /// <summary>
    /// Sine and cosine of an angle in [0, 2 pi]: the Taylor series of the angle divided by 64, doubled six times. The
    /// absolute error stays below 2^-90.
    /// </summary>
    internal static (Extended Sine, Extended Cosine) SinCos(double angle)
    {
        Extended reduced = angle / 64;
        var square = reduced * reduced;
        // With |x| below 0.1 the last terms are x^19 / 19! and x^18 / 18!. The sum 1 - cos keeps its relative accuracy.
        Extended sine = 0, versine = 0;
        for (var k = 9; k >= 1; k--)
        {
            sine = -square * (1 + sine) / (2.0 * k * (2.0 * k + 1));
            versine = -square * (1 + versine) / ((2.0 * k + 1) * (2.0 * k + 2));
        }
        sine = reduced * (1 + sine);
        versine = square / 2 * (1 + versine);
        for (var i = 0; i < 6; i++)
            (sine, versine) = (2 * sine * (1 - versine), 2 * versine * (2 - versine));
        return (sine, 1 - versine);
    }

    public static Extended operator +(Extended a, Extended b)
    {
        var sum = a.high + b.high;
        var carry = sum - a.high;
        var error = (a.high - (sum - carry)) + (b.high - carry);
        return new(sum, error + a.low + b.low);
    }

    public static Extended operator -(Extended a) => new(-a.high, -a.low);
    public static Extended operator -(Extended a, Extended b) => a + -b;

    public static Extended operator *(Extended a, Extended b)
    {
        var product = a.high * b.high;
        var error = Math.FusedMultiplyAdd(a.high, b.high, -product) +
            a.high * b.low + a.low * b.high + a.low * b.low;
        return new(product, error);
    }

    public static Extended operator /(Extended a, Extended b)
    {
        var quotient = a.high / b.high;
        var remainder = a - b * quotient;
        return new(quotient, remainder.Value / b.high);
    }
}

/// <summary>
/// The distance below which the stored coordinates do not separate two boundary elements, and the depth below which they
/// do not separate two elements that leave a common joint. The latter excludes the radii: near the joint the rounding of
/// a distant centre only turns a curve about the joint, so it says nothing about the distance of the curves there.
/// </summary>
internal readonly record struct ContactDistance(double Distance, double Joint);

/// <summary>One translated frame with an exact power-of-two scale for all contours.</summary>
internal sealed class GeometryFrame
{
    private GeometryFrame(SectionPoint origin, int exponent)
    {
        Origin = origin;
        Exponent = exponent;
    }

    internal SectionPoint Origin { get; }
    internal int Exponent { get; }

    /// <summary>The stored coordinates themselves, for contours that are compared exactly.</summary>
    internal static GeometryFrame Stored { get; } = new(SectionPoint.FromMeters(0, 0), 0);

    internal static GeometryFrame Create(IEnumerable<SectionContour> contours)
    {
        var copy = contours.ToArray();
        // The leftmost, then lowest joint: the frame and its scale must not depend on the first stored element.
        var origin = copy[0].Segments.Select(segment => segment.Start).MinBy(point => (point.Y.Meters, point.Z.Meters));
        var unscaled = new GeometryFrame(origin, 0);
        var size = 0.0;
        foreach (var contour in copy)
        foreach (var segment in contour.Segments)
        {
            Include(unscaled.Point(segment.Start));
            Include(unscaled.Point(segment.End));
            if (segment is SectionArc arc)
            {
                foreach (var direction in new[] { new Point2(1, 0), new Point2(-1, 0), new Point2(0, 1), new Point2(0, -1) })
                {
                    var parameter = GeometryMath.ArcParameter(arc, direction.Y, direction.Z);
                    if (GeometryMath.OnArc(arc, parameter))
                        Include(unscaled.ArcPoint(arc, parameter));
                }
            }
        }
        DomainGuard.Positive(size, nameof(contours));
        return new(origin, Math.ILogB(size));

        void Include(Point2 point)
        {
            DomainGuard.Finite(point.Y, nameof(contours));
            DomainGuard.Finite(point.Z, nameof(contours));
            size = Math.Max(size, Math.Max(Math.Abs(point.Y), Math.Abs(point.Z)));
        }
    }

    /// <summary>
    /// The frame and the contact distances in which the boundaries of the contours are compared. Contours of
    /// axis-parallel lines only are compared in their stored coordinates and without any distance: a translation could
    /// already round a difference away. All others have the rounding budget at the scale of the contours and of their
    /// distance from the coordinate origin, <see cref="ContactDistance.Joint"/>, and of their radii in addition.
    /// </summary>
    internal static (GeometryFrame Frame, ContactDistance Contact) ForContacts(SectionContour[] contours)
    {
        double points = 0, circles = 0;
        var exact = true;
        foreach (var contour in contours)
        foreach (var segment in contour.Segments)
        {
            exact &= segment is SectionLine && (segment.Start.Y == segment.End.Y || segment.Start.Z == segment.End.Z);
            points = Math.Max(points, GeometryMath.Magnitude(segment.Start));
            if (segment is SectionArc arc)
                circles = Math.Max(circles, Math.Max(GeometryMath.Magnitude(arc.Center), arc.Radius.Meters));
        }
        if (exact)
            return (Stored, default);
        var frame = Create(contours);
        return (frame, new(Budget(Math.Max(points, circles)), Budget(points)));

        double Budget(double magnitude) => GeometryMath.Roundoff * Math.Max(1, Math.ScaleB(magnitude, -frame.Exponent));
    }

    internal Point2 Point(SectionPoint point) => new(
        Math.ScaleB(DomainGuard.Finite(point.Y.Meters - Origin.Y.Meters, nameof(point)), -Exponent),
        Math.ScaleB(DomainGuard.Finite(point.Z.Meters - Origin.Z.Meters, nameof(point)), -Exponent));

    /// <summary>The coordinates of a point without the rounding of the translation.</summary>
    internal (Extended Y, Extended Z) Exact(SectionPoint point) => Exact(point, Origin);

    /// <summary>The exact scaled vector between two stored points.</summary>
    internal (Extended Y, Extended Z) Exact(SectionPoint point, SectionPoint origin) => (
        Extended.Difference(point.Y.Meters, origin.Y.Meters).Scale(-Exponent),
        Extended.Difference(point.Z.Meters, origin.Z.Meters).Scale(-Exponent));

    internal double Radius(SectionArc arc) => DomainGuard.Positive(
        Math.ScaleB(arc.Radius.Meters, -Exponent), nameof(arc));

    internal Point2 ArcPoint(SectionArc arc, double parameter)
    {
        if (parameter == 0)
            return Point(arc.Start);
        if (parameter == Math.Abs(arc.SweepRadians))
            return Point(arc.End);
        // The radius belongs to the point that defined the arc, which is the end of a reversed one.
        if (arc.Start != arc.RadiusAnchor)
            return ArcPoint(arc.Reversed(), Math.Abs(arc.SweepRadians) - parameter);
        // cos(a+d)-cos(a) and sin(a+d)-sin(a) without subtracting nearly equal cosines.
        var delta = arc.Direction == ArcDirection.Counterclockwise ? parameter : -parameter;
        var (sine, cosine) = Math.SinCos(delta / 2);
        var displacement = 2 * (Radius(arc) * sine);
        var start = Point(arc.Start);
        return new(start.Y + displacement * (-arc.StartYDirection * sine - arc.StartZDirection * cosine),
            start.Z + displacement * (-arc.StartZDirection * sine + arc.StartYDirection * cosine));
    }
}