using System.Numerics;
using static SpanDraft.Solver.Kernel.Binary64;

namespace SpanDraft.Solver.Kernel;

/// <summary>
/// Native Binary64 addition, subtraction and multiplication with the result of gradual underflow under every DAZ/FTZ
/// state. When an operand or the result is subnormal, or the result is zero, the operation is repeated exactly and
/// rounded once to nearest even with gradual underflow, the IEEE 754 result in gradual mode. In gradual mode the native
/// result already is that value, so every result is bitwise the gradual one, including the sign of zero.
/// The mode independence holds for finite operands only: a non-finite operand takes the native path, so for example
/// Infinity * Epsilon is Infinity in gradual mode but NaN under DAZ. Callers pass finite values.
/// </summary>
internal static class GradualArithmetic
{
    internal static double Add(double left, double right)
    {
        double result = left + right;
        return NeedsExactRounding(left, right, result) ? ExactSum(left, right) : result;
    }

    // Native first: negating a NaN operand would change the propagated NaN bits.
    internal static double Subtract(double left, double right)
    {
        double result = left - right;
        return NeedsExactRounding(left, right, result) ? ExactSum(left, Negate(right)) : result;
    }

    internal static double Multiply(double left, double right)
    {
        double result = left * right;
        if (!NeedsExactRounding(left, right, result))
            return result;

        bool negative = IsNegative(left) != IsNegative(right);
        if (IsZero(left) || IsZero(right))
            return negative ? -0d : 0d;
        // RoundExact keeps the sign of a product that underflows to zero.
        return RoundExact(ExactUnits(left) * ExactUnits(right), BigInteger.One, 2L * UnitExponent);
    }

    private static double ExactSum(double left, double right)
    {
        BigInteger sum = ExactUnits(left) + ExactUnits(right);
        if (!sum.IsZero)
            return RoundExact(sum, BigInteger.One, UnitExponent);
        // An exact zero sum is +0 in round-to-nearest unless both operands are -0.
        return IsZero(left) && IsZero(right) && IsNegative(left) && IsNegative(right) ? -0d : 0d;
    }

    private static bool NeedsExactRounding(double left, double right, double result) =>
        IsFinite(left) && IsFinite(right) && IsFinite(result) &&
        (IsSubnormal(left) || IsSubnormal(right) || IsSubnormal(result) || IsZero(result));
}
