using System.Numerics;

namespace SpanDraft.Import.Placement;

// An exact binary rational. Geometric predicates use it so that their own evaluation adds no error.
internal readonly struct Dyadic
{
    private readonly BigInteger mantissa;
    private readonly int exponent;

    private Dyadic(BigInteger mantissa, int exponent)
    {
        this.mantissa = mantissa;
        this.exponent = mantissa.IsZero ? 0 : exponent;
    }

    internal int Sign => mantissa.Sign;

    // floor(log2(|value|)) for a non-zero value.
    internal int Order => exponent + (int)BigInteger.Abs(mantissa).GetBitLength() - 1;

    public static implicit operator Dyadic(double value)
    {
        if (!double.IsFinite(value))
            throw new ArgumentOutOfRangeException(nameof(value), value, "Only finite values are exact.");
        long bits = BitConverter.DoubleToInt64Bits(value);
        int biased = (int)((bits >> 52) & 0x7FF);
        long fraction = bits & 0xF_FFFF_FFFF_FFFFL;
        if (biased != 0)
            fraction |= 1L << 52;
        return new(bits < 0 ? -fraction : fraction, Math.Max(biased, 1) - 1075);
    }

    public static Dyadic operator +(Dyadic a, Dyadic b)
    {
        if (a.mantissa.IsZero)
            return b;
        if (b.mantissa.IsZero)
            return a;
        int common = Math.Min(a.exponent, b.exponent);
        return new((a.mantissa << (a.exponent - common)) + (b.mantissa << (b.exponent - common)), common);
    }

    public static Dyadic operator -(Dyadic a) => new(-a.mantissa, a.exponent);
    public static Dyadic operator -(Dyadic a, Dyadic b) => a + -b;
    public static Dyadic operator *(Dyadic a, Dyadic b) => new(a.mantissa * b.mantissa, a.exponent + b.exponent);

    internal Dyadic Abs() => new(BigInteger.Abs(mantissa), exponent);

    internal bool Exceeds(Dyadic other) => (this - other).Sign > 0;

    // The value times 2^scale as binary64, within one unit in the last place.
    internal double ToDouble(int scale = 0)
    {
        var value = BigInteger.Abs(mantissa);
        int power = exponent + scale;
        long excess = value.GetBitLength() - 62;
        if (excess > 0)
        {
            value >>= (int)excess;
            power += (int)excess;
        }
        double magnitude = Math.ScaleB((double)(long)value, power);
        return mantissa.Sign < 0 ? -magnitude : magnitude;
    }

    internal Bounded ToBounded(int scale, Dyadic error)
    {
        var scaled = new Dyadic(mantissa, exponent + scale);
        double value = scaled.ToDouble() + 0;
        if (!double.IsFinite(value))
            return new(value, double.PositiveInfinity);
        var totalError = (scaled - value).Abs() + new Dyadic(error.mantissa, error.exponent + scale);
        double bound = totalError.ToDouble();
        if (double.IsFinite(bound) && totalError.Exceeds(bound))
            bound = Math.BitIncrement(bound);
        return new(value, bound);
    }
}

// Exact vector arithmetic on computed values and on their error bounds.
internal readonly record struct DyadicVector(Dyadic X, Dyadic Y, Dyadic Z)
{
    internal static DyadicVector Values(BoundedVector v) => new(v.X.Value, v.Y.Value, v.Z.Value);
    internal static DyadicVector Errors(BoundedVector v) => new(v.X.Error, v.Y.Error, v.Z.Error);

    public static DyadicVector operator +(DyadicVector a, DyadicVector b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
    public static DyadicVector operator -(DyadicVector a, DyadicVector b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);

    // The largest absolute component.
    internal Dyadic Magnitude
    {
        get
        {
            Dyadic x = X.Abs(), y = Y.Abs(), z = Z.Abs();
            var largest = y.Exceeds(x) ? y : x;
            return z.Exceeds(largest) ? z : largest;
        }
    }

    internal DyadicVector Abs() => new(X.Abs(), Y.Abs(), Z.Abs());
    internal Dyadic Dot(DyadicVector b) => X * b.X + Y * b.Y + Z * b.Z;
    internal DyadicVector Cross(DyadicVector b) => new(Y * b.Z - Z * b.Y, Z * b.X - X * b.Z, X * b.Y - Y * b.X);

    // The cross product with every term added, for non-negative vectors.
    internal DyadicVector Permanent(DyadicVector b) => new(Y * b.Z + Z * b.Y, Z * b.X + X * b.Z, X * b.Y + Y * b.X);

    // With this = |a|: bounds the change of a . b for errors da of a and db of b.
    internal Dyadic DotBound(DyadicVector da, DyadicVector absoluteB, DyadicVector db) =>
        Dot(db) + da.Dot(absoluteB) + da.Dot(db);

    // With this = |a|: bounds the change of each component of a x b.
    internal DyadicVector CrossBound(DyadicVector da, DyadicVector absoluteB, DyadicVector db) =>
        Permanent(db) + da.Permanent(absoluteB) + da.Permanent(db);
}
