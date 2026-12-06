using System.Numerics;
using static SpanDraft.Solver.Kernel.Binary64;

namespace SpanDraft.Solver.Kernel;

/// <summary>
/// The section part of the shared installed range check (DEV-96 plan, section 5.3), run for both installed paths before
/// dispatch: positive finite E, I1 and I2 and a finite nonzero direction read from their bits; both exact principal
/// stiffnesses K = E I within [lambda, MaxDouble]; both normalized stiffnesses K / K* inside the normal range before and
/// after rounding, with K* = 2^k and k = floor(log2 Kmax) over all sections. Returns k.
/// </summary>
internal static class InstalledRange
{
    private const long ProductExponent = 2L * UnitExponent;

    internal static int CheckSections(IReadOnlyList<InstalledSection> sections)
    {
        if (sections.Count == 0)
            throw new KernelFailureException(KernelFailureCause.InternalInconsistency, "An installed beam needs sections.");
        BigInteger lower = ExactUnits(Lambda) << -UnitExponent, upper = ExactUnits(double.MaxValue) << -UnitExponent;
        BigInteger largest = BigInteger.Zero;
        foreach (InstalledSection section in sections)
        {
            foreach (double value in new[] { section.E, section.I1, section.I2 })
                if (!IsPositive(value) || !IsFinite(value))
                    throw new NumericalRangeException("E and the principal moments must be positive finite values.");
            if (!IsFinite(section.DirectionY) || !IsFinite(section.DirectionZ) ||
                IsZero(section.DirectionY) && IsZero(section.DirectionZ))
                throw new NumericalRangeException("The principal direction must be finite and nonzero.");
            foreach (BigInteger stiffness in Stiffnesses(section))
            {
                if (stiffness < lower || stiffness > upper)
                    throw new NumericalRangeException("An exact principal stiffness is outside the normal range.");
                if (stiffness > largest)
                    largest = stiffness;
            }
        }
        int k = checked(ExactExponent(largest, BigInteger.One) + (int)ProductExponent);
        foreach (InstalledSection section in sections)
            foreach (BigInteger stiffness in Stiffnesses(section))
                ExactRange.RoundInRange(stiffness, BigInteger.One, ProductExponent - k, "normalized principal stiffness");
        return k;
    }

    /// <summary>The normalized principal stiffness K / K*, rounded once.</summary>
    internal static double Normalized(double e, double i, int stiffnessExponent) =>
        ExactRange.RoundInRange(ExactUnits(e) * ExactUnits(i), BigInteger.One, ProductExponent - stiffnessExponent,
            "normalized principal stiffness");

    private static BigInteger[] Stiffnesses(InstalledSection section) =>
        [ExactUnits(section.E) * ExactUnits(section.I1), ExactUnits(section.E) * ExactUnits(section.I2)];
}
