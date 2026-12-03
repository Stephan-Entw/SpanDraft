using System.Numerics;

namespace SpanDraft.Tests;

// Independent high-precision reference in BigInteger fixed point. It shares no code with placement.
internal static class CadPlacementReference
{
    internal const int Precision = 400;

    private static readonly BigInteger One = BigInteger.One << Precision;

    // Machin: pi/2 = 8 atan(1/5) - 2 atan(1/239).
    internal static BigInteger QuarterTurn { get; } = 8 * ArcTangentOfReciprocal(5) - 2 * ArcTangentOfReciprocal(239);

    internal static BigInteger Fixed(double value)
    {
        if (value == 0)
            return BigInteger.Zero;
        long bits = BitConverter.DoubleToInt64Bits(value);
        int biased = (int)((bits >> 52) & 0x7FF);
        long mantissa = bits & 0xF_FFFF_FFFF_FFFFL;
        if (biased != 0)
            mantissa |= 1L << 52;
        int shift = Math.Max(biased, 1) - 1075 + Precision;
        BigInteger result = shift >= 0 ? (BigInteger)mantissa << shift : (BigInteger)mantissa >> -shift;
        return value < 0 ? -result : result;
    }

    internal static (BigInteger Sine, BigInteger Cosine) SinCos(BigInteger angle)
    {
        var turns = (angle + (angle.Sign < 0 ? -QuarterTurn : QuarterTurn) / 2) / QuarterTurn;
        var reduced = angle - turns * QuarterTurn;
        BigInteger sine = 0, cosine = 0, term = One;
        for (int n = 0; !term.IsZero; n++)
        {
            switch (n % 4)
            {
                case 0: cosine += term; break;
                case 1: sine += term; break;
                case 2: cosine -= term; break;
                default: sine -= term; break;
            }
            term = term * reduced / One / (n + 1);
        }
        return ((int)((turns % 4 + 4) % 4)) switch
        {
            0 => (sine, cosine),
            1 => (cosine, -sine),
            2 => (-sine, -cosine),
            _ => (-cosine, sine),
        };
    }

    internal static BigInteger Multiply(BigInteger a, BigInteger b) => a * b / One;

    private static BigInteger ArcTangentOfReciprocal(int denominator)
    {
        BigInteger power = One / denominator, sum = 0;
        for (int n = 0; !power.IsZero; n++)
        {
            sum += (n % 2 == 0 ? power : -power) / (2 * n + 1);
            power /= denominator * denominator;
        }
        return sum;
    }
}
