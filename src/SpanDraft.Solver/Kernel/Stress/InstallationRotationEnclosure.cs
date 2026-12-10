using SpanDraft.Core.Beams;
using System.Numerics;

namespace SpanDraft.Solver.Kernel;

/// <summary>
/// Rational enclosures of the dyadic offset using Taylor polynomials with Lagrange remainders, followed by
/// the exact quarter-turn permutation (docs/NUMERICS.md#represented-geometry-and-support).
/// </summary>
internal static class InstallationRotationEnclosure
{
    private const int Terms = 40;
    private const int GridBits = 128;

    internal static (ExactInterval Cos, ExactInterval Sin) Enclose(double radians)
    {
        KernelFailureException.RequireFinite(radians);
        var installation = SectionInstallation.FromRadians(radians);
        return Enclose(installation.QuarterTurns, installation.OffsetRadians);
    }

    internal static (ExactInterval Cos, ExactInterval Sin) Enclose(int quarterTurns, double offsetRadians)
    {
        var (cos, sin) = EncloseOffset(offsetRadians);
        return quarterTurns switch
        {
            0 => (cos, sin),
            1 => (Negate(sin), cos),
            2 => (Negate(cos), Negate(sin)),
            _ => (sin, Negate(cos))
        };
    }

    private static ExactInterval Negate(ExactInterval interval) => new(-interval.High, -interval.Low);

    private static (ExactInterval Cos, ExactInterval Sin) EncloseOffset(double radians)
    {
        if (Binary64.IsZero(radians))
            return (ExactInterval.Point(CandidateFraction.Units(1, 0)), ExactInterval.Zero);

        CandidateFraction a = CandidateFraction.From(radians), u = a.Abs(), unit = CandidateFraction.Units(1, 0);
        KernelFailureException.Require(CandidateFraction.Compare(u, CandidateFraction.Units(1, 2)) <= 0);
        CandidateFraction square = a * a;
        ExactInterval cos, sin;
        if (CandidateFraction.Compare(u, CandidateFraction.Units(1, -64)) <= 0)
        {
            cos = new(unit - square / 2, unit);
            sin = new(u - u * square / 6, u);
            if (a.Sign < 0)
                sin = new(-sin.High, -sin.Low);
        }
        else
        {
            CandidateFraction cosTerm = unit, sinTerm = a, cosSum = cosTerm, sinSum = sinTerm;
            for (int k = 1; k < Terms; k++)
            {
                cosTerm = -(cosTerm * square) / ((2 * k - 1) * (2 * k));
                sinTerm = -(sinTerm * square) / (2 * k * (2 * k + 1));
                cosSum += cosTerm;
                sinSum += sinTerm;
            }
            // u^79 / 79! and u^80 / 80! bound the remainders of the polynomials of degree 78 and 79.
            CandidateFraction remainder = unit;
            for (int k = 1; k <= 79; k++)
                remainder = remainder * u / k;
            cos = new(cosSum - remainder, cosSum + remainder);
            CandidateFraction next = remainder * u / 80;
            sin = new(sinSum - next, sinSum + next);
        }
        return (OutwardGrid(cos), OutwardGrid(sin));
    }

    /// <summary>Rounds outwards on the grid 2^(floor(log2(largest magnitude)) - 128), which bounds the denominators.</summary>
    private static ExactInterval OutwardGrid(ExactInterval value)
    {
        CandidateFraction largest = value.Largest();
        if (largest.IsZero)
            return value;
        long step = AlgebraicBracket.FloorLog2(largest) - GridBits;
        return new(CandidateFraction.Units(Floor(value.Low, step), step),
            CandidateFraction.Units(-Floor(-value.High, step), step));
    }

    /// <summary>floor(value / 2^exponent), also for negative values.</summary>
    private static BigInteger Floor(CandidateFraction value, long exponent)
    {
        long shift = checked(value.Exponent - exponent);
        BigInteger numerator = shift >= 0 ? value.Numerator << checked((int)shift) : value.Numerator;
        BigInteger denominator = shift >= 0 ? value.Denominator : value.Denominator << checked((int)-shift);
        BigInteger quotient = BigInteger.DivRem(numerator, denominator, out BigInteger rest);
        return rest.Sign < 0 ? quotient - 1 : quotient;
    }
}
