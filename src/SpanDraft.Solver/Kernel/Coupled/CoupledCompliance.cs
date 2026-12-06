using System.Numerics;
using static SpanDraft.Solver.Kernel.Binary64;

namespace SpanDraft.Solver.Kernel;

/// <summary>
/// Exact compliance numerators of one section in units of 2^-1074 (docs/COUPLED_SOLVER_DESIGN.md, section 6.1):
/// with e = E, a = I1, b = I2, y = dy, z = dz and n = y^2 + z^2, H_jk = N_jk / D * 2^2148 for
/// N_yy = a y^2 + b z^2, N_yz = (a - b) y z, N_zz = a z^2 + b y^2 and D = e a b n &gt; 0.
/// </summary>
internal sealed record SectionCompliance(BigInteger Nyy, BigInteger Nyz, BigInteger Nzz, BigInteger D)
{
    internal BigInteger N(int j, int k) => (j, k) switch
    {
        (0, 0) => Nyy,
        (0, 1) or (1, 0) => Nyz,
        (1, 1) => Nzz,
        _ => throw new ArgumentOutOfRangeException(nameof(j))
    };
}

/// <summary>Rounded coefficients of one mechanical interval: t and t^p H_jk / p! for p = 1, 2, 3.</summary>
internal sealed record IntervalCoefficients(RoundCounted T, RoundCounted[,] C1, RoundCounted[,] C2, RoundCounted[,] C3);

/// <summary>
/// The normalized compliance and transfer coefficients of the coupled solver, each rounded once from its exact rational
/// value. An exact zero numerator (y = 0, z = 0 or a = b) is a structural zero without data error. Every other value
/// must pass <see cref="ExactRange"/> and carries one rounding (count 1), even when it happens to be exact.
/// </summary>
internal static class CoupledCompliance
{
    // Unit exponents: products of two stored values carry 2^-2148, the compliance 2^2148, a distance 2^-1074 each.
    private const long Units = -UnitExponent;

    internal static SectionCompliance Exact(InstalledSection section)
    {
        BigInteger e = ExactUnits(section.E), a = ExactUnits(section.I1), b = ExactUnits(section.I2);
        BigInteger y = ExactUnits(section.DirectionY), z = ExactUnits(section.DirectionZ);
        BigInteger yy = y * y, zz = z * z, n = yy + zz;
        BigInteger d = e * a * b * n;
        if (d.Sign <= 0)
            throw new KernelFailureException(KernelFailureCause.InternalInconsistency,
                "The exact compliance denominator must be positive.");
        return new(a * yy + b * zz, (a - b) * y * z, a * zz + b * yy, d);
    }

    /// <summary>The normalized compliance K* H_jk with K* = 2^k.</summary>
    internal static RoundCounted Compliance(SectionCompliance section, int j, int k, int stiffnessExponent) =>
        Coefficient(section.N(j, k), section.D, stiffnessExponent + 2 * Units, "normalized compliance");

    /// <summary>
    /// The coefficients of an interval with exact length T in units of 2^-1074 for the length exponent l and the stiffness
    /// exponent k: t = T 2^(-1074-l), C1 = t H, C2 = t^2 H / 2 and C3 = t^3 H / 6, all normalized.
    /// </summary>
    internal static IntervalCoefficients Interval(SectionCompliance section, BigInteger length, int lengthExponent,
        int stiffnessExponent)
    {
        if (length.Sign <= 0)
            throw new KernelFailureException(KernelFailureCause.InternalInconsistency, "An interval must have a positive length.");
        long l = lengthExponent, k = stiffnessExponent;
        RoundCounted t = Coefficient(length, BigInteger.One, -Units - l, "interval length");
        var c1 = new RoundCounted[2, 2];
        var c2 = new RoundCounted[2, 2];
        var c3 = new RoundCounted[2, 2];
        BigInteger square = length * length, cube = square * length;
        for (int j = 0; j < 2; j++)
            for (int m = 0; m < 2; m++)
            {
                BigInteger n = section.N(j, m);
                c1[j, m] = Coefficient(length * n, section.D, k + 2 * Units - Units - l, "transfer coefficient");
                c2[j, m] = Coefficient(square * n, 2 * section.D, k - 2 * l, "transfer coefficient");
                c3[j, m] = Coefficient(cube * n, 6 * section.D, k + 2 * Units - 3 * Units - 3 * l, "transfer coefficient");
            }
        return new(t, c1, c2, c3);
    }

    /// <summary>A structural zero (count 0) or the once-rounded normal value with count 1.</summary>
    internal static RoundCounted Coefficient(BigInteger numerator, BigInteger denominator, long exponent, string what) =>
        numerator.IsZero ? new RoundCounted(0) : new RoundCounted(ExactRange.RoundInRange(numerator, denominator, exponent, what), 1);
}
