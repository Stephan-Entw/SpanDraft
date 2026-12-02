using System.Numerics;

namespace SpanDraft.Core.Sections.Geometry;

internal static class GeometryAngles
{
    private static readonly Lazy<GeometryBounds> Pi128 = new(() => ComputePi(128));
    private static readonly Lazy<GeometryBounds> Pi256 = new(() => ComputePi(256));
    private static readonly Lazy<Cap[]> Coefficients128 = new(() => Coefficients(128));
    private static readonly Lazy<Cap[]> Coefficients256 = new(() => Coefficients(256));

    internal static GeometryBounds Pi(int precision) => precision == 128 ? Pi128.Value : Pi256.Value;

    private static GeometryBounds ComputePi(int p)
    {
        var one = GeometryBounds.Exact(1, p);
        return AtanSeries(one / GeometryBounds.Exact(5, p)).ScaleB(4) -
            AtanSeries(one / GeometryBounds.Exact(239, p)).ScaleB(2);
    }

    internal static GeometryBounds Atan(GeometryBounds argument) =>
        argument.IsExact ? AtanEndpoint(argument.Lower, argument.Precision) :
            GeometryBounds.Hull(AtanEndpoint(argument.Lower, argument.Precision),
                AtanEndpoint(argument.Upper, argument.Precision));

    private static GeometryBounds AtanEndpoint(GeometryDyadic x, int p)
    {
        if (x.Sign < 0)
            return -AtanEndpoint(-x, p);
        var argument = GeometryBounds.Exact(x, p);
        var one = GeometryBounds.Exact(1, p);
        if (x.CompareTo(one.Lower) > 0)
            return Pi(p).ScaleB(-1) - Atan(one / argument);
        if (x.CompareTo(one.ScaleB(-1).Lower) > 0)
            return Pi(p).ScaleB(-2) + AtanSeries((argument - one) / (argument + one));
        return AtanSeries(argument);
    }

    private static GeometryBounds AtanSeries(GeometryBounds x)
    {
        var term = x;
        var sum = x;
        var square = -x.Square();
        var target = x.Abs().Upper;
        target = new(target.Mantissa, target.Exponent - x.Precision - 4);
        for (var k = 1; ; k++)
        {
            term *= square;
            var addend = term / GeometryBounds.Exact(2 * k + 1, x.Precision);
            var magnitude = addend.Abs().Upper;
            if (magnitude.CompareTo(target) <= 0)
                return sum.WithError(magnitude);
            sum += addend;
        }
    }

    internal static GeometryBounds HalfAngle(GeometryBounds cross, GeometryBounds dot)
    {
        var p = cross.Precision;
        if (cross.Sign == 0)
            return dot.Sign == -1 ? Pi(p).ScaleB(-1) : GeometryBounds.Exact(0, p);
        var determinant = cross.Abs();
        var product = dot.Abs();
        var acute = (product - determinant).Lower.Sign >= 0
            ? Atan(determinant / product)
            : Pi(p).ScaleB(-1) - Atan(product / determinant);
        if (dot.Sign is { } sign)
            return (sign < 0 ? Pi(p) - acute : acute).ScaleB(-1);
        // Here the angle is close to pi/2. Work directly with the signed ratio.
        return Pi(p).ScaleB(-2) - Atan(dot / determinant).ScaleB(-1);
    }

    internal static Cap QuarterOrHalfDisk(GeometryBounds radius, bool semicircle)
    {
        var p = radius.Precision;
        var squared = radius.Square();
        var cubed = squared * radius;
        var fourth = squared.Square();
        var pi = Pi(p);
        var one = GeometryBounds.Exact(1, p);
        var twoThirds = GeometryBounds.Exact(2, p) / GeometryBounds.Exact(3, p);
        if (semicircle)
            return new(squared * pi.ScaleB(-1), cubed * twoThirds,
                fourth * pi.ScaleB(-3), fourth * pi.ScaleB(-3));

        var half = pi.ScaleB(-2);
        var area = half - one.ScaleB(-1);
        var sine = one.ScaleB(-1).Sqrt();
        var first = sine * (twoThirds.ScaleB(-1) - area);
        var uu = half * GeometryBounds.Exact(0.75, p) - GeometryBounds.Exact(7, p) / GeometryBounds.Exact(12, p);
        var vv = half.ScaleB(-2) - one / GeometryBounds.Exact(6, p);
        return new(squared * area, cubed * first, fourth * uu, fourth * vv);
    }

    internal readonly record struct Cap(GeometryBounds Area, GeometryBounds First, GeometryBounds Uu, GeometryBounds Vv);

    internal static Cap CircularSegment(GeometryBounds radius, GeometryBounds half)
    {
        var p = half.Precision;
        var coefficients = p == 128 ? Coefficients128.Value : Coefficients256.Value;
        var h2 = half.Square();
        var term = GeometryBounds.Exact(1, p);
        var (area, first, uu, vv) = coefficients[0];
        for (var k = 1; k < coefficients.Length; k++)
        {
            term *= h2;
            var coefficient = coefficients[k];
            var a = coefficient.Area * term;
            var b = coefficient.First * term;
            var u = coefficient.Uu * term;
            var v = coefficient.Vv * term;
            // Each factored series is alternating with decreasing magnitude
            // from k=8 on at h <= pi/2. The first omitted term bounds its tail.
            if (k >= 8 && (k == coefficients.Length - 1 ||
                MaxMagnitude(a, b, u, v).CompareTo(new(BigInteger.One, -p - 8)) <= 0))
            {
                area = area.WithError(a.Abs().Upper);
                first = first.WithError(b.Abs().Upper);
                uu = uu.WithError(u.Abs().Upper);
                vv = vv.WithError(v.Abs().Upper);
                break;
            }
            area += a;
            first += b;
            uu += u;
            vv += v;
        }
        var t = radius * half;
        var t2 = t.Square();
        var t3 = t2 * t;
        var t4 = t2.Square();
        return new(t2 * half * area, t3 * h2 * first, t4 * h2 * half * uu, t4 * half * vv);
    }

    private static GeometryDyadic MaxMagnitude(GeometryBounds a, GeometryBounds b,
        GeometryBounds c, GeometryBounds d) =>
        GeometryBounds.Max(GeometryBounds.Max(a.Abs(), b.Abs()), GeometryBounds.Max(c.Abs(), d.Abs())).Upper;

    private static Cap[] Coefficients(int p)
    {
        var coefficients = new Cap[p == 128 ? 40 : 64];
        BigInteger factorial = 1, power9 = 1;
        for (var k = 0; k < coefficients.Length + 3; k++)
        {
            var sign = k % 2 == 0 ? 1 : -1;
            var power4 = BigInteger.One << (2 * k);
            var power16 = BigInteger.One << (4 * k);
            if (k >= 1 && k - 1 < coefficients.Length)
                coefficients[k - 1] = coefficients[k - 1] with { Area = Ratio(-sign * power4, factorial) };
            if (k >= 2 && k - 2 < coefficients.Length)
                coefficients[k - 2] = coefficients[k - 2] with
                {
                    First = Ratio(sign * (power9 - 8 * k - 1), 4 * factorial),
                    Vv = Ratio(sign * (power16 - 4 * power4), 12 * factorial)
                };
            if (k >= 3)
                coefficients[k - 3] = coefficients[k - 3] with
                {
                    Uu = Ratio(sign * ((12 * k - 8) * power4 - power16), 12 * factorial)
                };
            factorial *= (2 * k + 2) * (2 * k + 3);
            power9 *= 9;
        }
        return coefficients;

        GeometryBounds Ratio(BigInteger numerator, BigInteger denominator)
        {
            var a = new GeometryDyadic(numerator, 0);
            var b = new GeometryDyadic(denominator, 0);
            return new(GeometryDyadic.Divide(a, b, p, false), GeometryDyadic.Divide(a, b, p, true), p);
        }
    }
}
