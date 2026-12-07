using System.Numerics;
using static SpanDraft.Tests.SolverResultantReference;
using Polynomial = SpanDraft.Tests.SolverExactRootOracle.Polynomial;
using Rational = SpanDraft.Tests.SolverExactRootOracle.Rational;

namespace SpanDraft.Tests;

/// <summary>
/// Independent exact arithmetic of the bending stress references: polynomial maxima by Sturm isolation, a bitwise square
/// root bracket and cos/sin by argument halving in fixed point. It shares no step with the product primitives.
/// </summary>
internal static class SolverStressReference
{
    internal static (Rational Low, Rational High) Maximum(Rational[] coefficients) =>
        SolverResultantReference.Maximum(new Polynomial(coefficients).Trim());

    /// <summary>[k, k + 1] / 2^bits around sqrt(value), built bit by bit.</summary>
    internal static (Rational Low, Rational High) Root(Rational value, int bits = 400)
    {
        BigInteger scaled = (value.Numerator << (2 * bits)) / value.Denominator, k = 0;
        for (int bit = (int)(scaled.GetBitLength() / 2) + 1; bit >= 0; bit--)
        {
            BigInteger next = k | (BigInteger.One << bit);
            if (next * next <= scaled)
                k = next;
        }
        Rational step = Rational.PowerOfTwo(-bits);
        return (new Rational(k) * step, new Rational(k + 1) * step);
    }

    private const int Fixed = 400;

    /// <summary>
    /// cos and sin of the exact stored angle with an absolute error below 2^-300; cardinal values are exact. Valid for
    /// angles whose bits fit the fixed point grid.
    /// </summary>
    internal static (Rational Cos, Rational Sin, Rational Error) Trig(double angle)
    {
        Rational zero = Rational.Zero, one = Rational.One;
        if (angle == 0) return (one, zero, zero);
        if (angle == Math.PI / 2) return (zero, one, zero);
        if (angle == -Math.PI / 2) return (zero, -one, zero);
        if (angle == Math.PI) return (-one, zero, zero);

        const int halvings = 24;
        Rational exact = R(angle);
        BigInteger unit = BigInteger.One << Fixed;
        BigInteger x = (exact.Numerator << (Fixed - halvings)) / exact.Denominator, square = x * x >> Fixed;
        BigInteger cos = unit, sin = x, cosTerm = unit, sinTerm = x;
        for (int k = 1; k <= 16; k++)
        {
            cosTerm = -(cosTerm * square >> Fixed) / ((2 * k - 1) * (2 * k));
            sinTerm = -(sinTerm * square >> Fixed) / (2 * k * (2 * k + 1));
            cos += cosTerm;
            sin += sinTerm;
        }
        for (int i = 0; i < halvings; i++)
            (cos, sin) = (unit - (2 * sin * sin >> Fixed), 2 * sin * cos >> Fixed);
        return (new(cos, unit), new(sin, unit), Rational.PowerOfTwo(-300));
    }

    internal static Rational Abs(Rational value) => value.Sign < 0 ? -value : value;
}
