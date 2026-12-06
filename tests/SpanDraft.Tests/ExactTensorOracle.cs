using System.Numerics;
using Xunit;

namespace SpanDraft.Tests;

/// <summary>
/// Test-only exact reference for installed section tensors. It uses no production numerics: exact rationals built
/// from Binary64 bits, pi from Machin's formula, sine and cosine as Taylor series in fixed point far beyond Binary64
/// precision, and its own reading of the cardinal angle constants. A residual angle that needs no pi stays exact.
/// </summary>
internal static class ExactTensorOracle
{
    private const int PiBits = 2048;
    private static readonly Q HalfPi = new(MachinPi(PiBits + 16), BigInteger.One << (PiBits + 17));

    /// <summary>The exact rational value of a finite Binary64 number.</summary>
    public static Q Exact(double value)
    {
        Assert.True(double.IsFinite(value));
        long bits = BitConverter.DoubleToInt64Bits(value);
        int biased = (int)((bits >> 52) & 0x7FF);
        BigInteger mantissa = bits & 0xF_FFFF_FFFF_FFFFL;
        if (biased != 0) mantissa |= BigInteger.One << 52;
        int exponent = (biased == 0 ? 1 : biased) - 1075;
        if (bits < 0) mantissa = -mantissa;
        return exponent >= 0 ? new(mantissa << exponent, 1) : new(mantissa, BigInteger.One << -exponent);
    }

    public static Q Pow2(int exponent) =>
        exponent >= 0 ? new(BigInteger.One << exponent, 1) : new(1, BigInteger.One << -exponent);

    public static Q OraclePiOver2 => HalfPi;

    /// <summary>The cardinal reading of the contract: 0, +-Math.PI/2 and Math.PI are exact quarter turns.</summary>
    public static (int QuarterTurns, Q Offset) Symbolic(double radians)
    {
        if (radians == 0) return (0, Q.Zero);
        long bits = BitConverter.DoubleToInt64Bits(radians);
        if (bits == BitConverter.DoubleToInt64Bits(1.5707963267948966)) return (1, Q.Zero);
        if (bits == BitConverter.DoubleToInt64Bits(-1.5707963267948966)) return (-1, Q.Zero);
        if (bits == BitConverter.DoubleToInt64Bits(3.141592653589793)) return (2, Q.Zero);
        return (0, Exact(radians));
    }

    /// <summary>cos and sin of k pi/2 + offset, the residual from the nearest quarter turn and that quarter turn.</summary>
    public static (Q Cos, Q Sin, Q Residual) Trig(int quarterTurns, Q offset)
    {
        Q residual = offset;
        int j = 0;
        if (!offset.IsZero)
        {
            j = (int)Q.RoundToInteger(offset / HalfPi);
            if (j != 0) residual = offset - new Q(j, 1) * HalfPi;
        }
        var (cos, sin) = Taylor(residual);
        int quadrant = (((quarterTurns + j) % 4) + 4) % 4;
        for (int i = 0; i < quadrant; i++)
            (cos, sin) = (-sin, cos);
        return (cos, sin, residual);
    }

    public static (Q Cos, Q Sin, Q Residual) Installed(double phi, double installation)
    {
        var (ka, da) = Symbolic(installation);
        var (kp, dp) = Symbolic(phi);
        return Trig(ka + kp, da + dp);
    }

    /// <summary>The mathematical tensor (Iz, Iy, Iyz) = R diag(i2, i1) R^T with principal axis 1 at (cos, sin).</summary>
    public static (Q Iz, Q Iy, Q Iyz) Tensor(double i1, double i2, Q cos, Q sin)
    {
        Q major = Exact(i1), minor = Exact(i2);
        return (minor * cos * cos + major * sin * sin, minor * sin * sin + major * cos * cos, -(cos * sin) * (major - minor));
    }

    /// <summary>The tensor a representation (i1, i2, d) denotes exactly, with d normalized in exact arithmetic.</summary>
    public static (Q Iz, Q Iy, Q Iyz) Represented(double i1, double i2, double dy, double dz)
    {
        Q y = Exact(dy), z = Exact(dz), length = y * y + z * z;
        Q major = Exact(i1), minor = Exact(i2);
        return ((minor * y * y + major * z * z) / length, (minor * z * z + major * y * y) / length,
            -(y * z) * (major - minor) / length);
    }

    /// <summary>The frozen criterion |Iyz| &lt;= 2^-46 sqrt(Iy Iz), squared, on exact values.</summary>
    public static bool IsRoundoffCoupling((Q Iz, Q Iy, Q Iyz) tensor) =>
        (tensor.Iyz * tensor.Iyz).CompareTo(Pow2(-92) * tensor.Iz * tensor.Iy) <= 0;

    /// <summary>
    /// Asserts the documented relative bound |actual - expected| &lt;= units * u * |expected| + absolute with
    /// u = 2^-53, the unit roundoff of Binary64.
    /// </summary>
    public static void Within(double actual, Q expected, int units, Q absolute, string what)
    {
        Q error = (Exact(actual) - expected).Abs();
        Q bound = new Q(units, 1) * Pow2(-53) * expected.Abs() + absolute;
        Assert.True(error.CompareTo(bound) <= 0,
            $"{what}: actual {actual:R}, expected {Nearest(expected):R}, error {error.ToDouble():R}, bound {bound.ToDouble():R}");
    }

    /// <summary>The weight of one unit in the last place of the Binary64 number nearest to a value.</summary>
    public static Q Ulp(Q value)
    {
        double nearest = Math.Abs(Nearest(value));
        if (nearest == 0) return Pow2(-1074);
        int exponent = double.IsInfinity(nearest) ? 1023 : Math.ILogB(nearest);
        return Pow2(Math.Max(exponent - 52, -1074));
    }

    /// <summary>The Binary64 number nearest to an exact value, ties to even, including subnormal results.</summary>
    public static double Nearest(Q value)
    {
        if (value.IsZero) return 0;
        Q magnitude = value.Abs();
        int exponent = (int)(magnitude.Numerator.GetBitLength() - magnitude.Denominator.GetBitLength());
        if (magnitude.CompareTo(Pow2(exponent)) < 0) exponent--;
        int last = Math.Max(exponent - 52, -1074);
        Q scaled = magnitude / Pow2(last);
        BigInteger whole = BigInteger.Divide(scaled.Numerator, scaled.Denominator);
        int half = (scaled - new Q(whole, 1)).CompareTo(new Q(1, 2));
        if (half > 0 || (half == 0 && !whole.IsEven)) whole += 1;
        double result = last > 971 || (last == 971 && whole.GetBitLength() > 53)
            ? double.PositiveInfinity
            : Math.ScaleB((double)whole, last);
        return value.Sign < 0 ? -result : result;
    }

    private static (Q Cos, Q Sin) Taylor(Q residual)
    {
        if (residual.IsZero) return (new Q(1, 1), Q.Zero);
        // Fixed point with at least 900 bits below the leading bit of the residual.
        int scale = 900 + Math.Max(0, (int)(residual.Denominator.GetBitLength() - residual.Numerator.GetBitLength()));
        BigInteger one = BigInteger.One << scale;
        BigInteger x = Q.RoundToInteger(residual * new Q(one, 1));
        BigInteger term = one, cos = BigInteger.Zero, sin = BigInteger.Zero;
        for (int i = 0; !term.IsZero; i++)
        {
            switch (i % 4)
            {
                case 0: cos += term; break;
                case 1: sin += term; break;
                case 2: cos -= term; break;
                default: sin -= term; break;
            }
            term = term * x / (one * (i + 1));
        }
        return (new Q(cos, one), new Q(sin, one));
    }

    private static BigInteger MachinPi(int bits)
    {
        static BigInteger ArcCotangent(int x, int bits)
        {
            BigInteger power = (BigInteger.One << bits) / x, sum = power, square = x * x;
            for (int n = 3, sign = -1; !power.IsZero; n += 2, sign = -sign)
            {
                power /= square;
                sum += sign * (power / n);
            }
            return sum;
        }
        return 16 * ArcCotangent(5, bits) - 4 * ArcCotangent(239, bits);
    }
}

/// <summary>An exact rational with positive denominator in lowest terms (test-only).</summary>
internal readonly struct Q : IComparable<Q>
{
    public Q(BigInteger numerator, BigInteger denominator)
    {
        Assert.False(denominator.IsZero);
        if (denominator.Sign < 0) (numerator, denominator) = (-numerator, -denominator);
        BigInteger divisor = BigInteger.GreatestCommonDivisor(numerator, denominator);
        if (divisor.IsZero) divisor = BigInteger.One;
        Numerator = numerator / divisor;
        _denominator = denominator / divisor;
    }

    private readonly BigInteger _denominator;

    public BigInteger Numerator { get; }
    // default(Q) is zero with an unset denominator.
    public BigInteger Denominator => _denominator.IsZero ? BigInteger.One : _denominator;

    public static Q Zero => new(0, 1);
    public bool IsZero => Numerator.IsZero;
    public int Sign => Numerator.Sign;

    public static Q operator +(Q a, Q b) => new(a.Numerator * b.Denominator + b.Numerator * a.Denominator, a.Denominator * b.Denominator);
    public static Q operator -(Q a, Q b) => a + -b;
    public static Q operator -(Q a) => new(-a.Numerator, a.Denominator);
    public static Q operator *(Q a, Q b) => new(a.Numerator * b.Numerator, a.Denominator * b.Denominator);
    public static Q operator /(Q a, Q b) => new(a.Numerator * b.Denominator, a.Denominator * b.Numerator);

    public Q Abs() => Sign < 0 ? -this : this;
    public int CompareTo(Q other) => (Numerator * other.Denominator).CompareTo(other.Numerator * Denominator);
    public double ToDouble() => ExactTensorOracle.Nearest(this);

    /// <summary>The nearest integer; exact halves round away from zero (only used where ties cannot matter).</summary>
    public static BigInteger RoundToInteger(Q value)
    {
        BigInteger twice = 2 * value.Numerator + (value.Sign < 0 ? -value.Denominator : value.Denominator);
        return BigInteger.Divide(twice, 2 * value.Denominator);
    }
}
