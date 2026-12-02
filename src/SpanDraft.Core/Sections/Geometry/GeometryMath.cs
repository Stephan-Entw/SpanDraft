namespace SpanDraft.Core.Sections.Geometry;

internal static class GeometryMath
{
    internal const double Epsilon = 2.2204460492503131e-16;
    // A rounding budget, never a physical length or area tolerance.
    internal const double Roundoff = 64 * Epsilon;

    internal static double Hypot(double y, double z)
    {
        var scale = Math.Max(Math.Abs(y), Math.Abs(z));
        return scale == 0 ? 0 : scale * Math.Sqrt((y / scale) * (y / scale) + (z / scale) * (z / scale));
    }

    internal static int ScaleExponent(double y, double z)
    {
        var max = Math.Max(Math.Abs(y), Math.Abs(z));
        return max == 0 ? 0 : Math.ILogB(max);
    }

}

internal readonly record struct Point2(double Y, double Z);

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

    public double Value => high + low;
    public static implicit operator Extended(double value) => new(value, 0);

    internal static Extended Product(double a, double b)
    {
        var product = a * b;
        return new(product, Math.FusedMultiplyAdd(a, b, -product));
    }

    internal Extended ScaleB(int exponent) =>
        new(Math.ScaleB(high, exponent), Math.ScaleB(low, exponent));

    internal static Extended Sqrt(Extended squared)
    {
        var root = Math.Sqrt(squared.Value);
        return (Extended)root + (squared - Product(root, root)) / (2 * root);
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

    internal static GeometryFrame Create(IEnumerable<SectionContour> contours)
    {
        var copy = contours.ToArray();
        var origin = copy[0].CompleteCircle?.Center ?? copy[0].Segments
            .Select(segment => segment.Start).MinBy(point => (point.Y.Meters, point.Z.Meters));
        var size = 0d;
        foreach (var contour in copy)
        foreach (var segment in contour.Segments)
        {
            Include(segment.Start);
            if (segment is SectionArc arc)
                size = Math.Max(size, arc.Radius.Meters);
        }
        return new(origin, Math.ILogB(DomainGuard.Positive(size, nameof(contours))));

        void Include(SectionPoint point)
        {
            var y = DomainGuard.Finite(point.Y.Meters - origin.Y.Meters, nameof(contours));
            var z = DomainGuard.Finite(point.Z.Meters - origin.Z.Meters, nameof(contours));
            size = Math.Max(size, Math.Max(Math.Abs(y), Math.Abs(z)));
        }
    }
}
