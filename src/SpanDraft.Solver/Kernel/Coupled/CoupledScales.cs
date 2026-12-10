using static SpanDraft.Solver.Kernel.Directed;

namespace SpanDraft.Solver.Kernel;

/// <summary>
/// The lower reference scales of one bending direction of the coupled solver (docs/NUMERICS.md#output-scales-and-continuous-verification),
/// in normalized units and the component order [w, psi, m, v]. The arithmetic is the legacy scalar lower scale, with the
/// stiffest section in place of the largest EI: the rotation and deflection scales divide by an upper bound of the
/// largest principal stiffness of all sections, never by the smallest. Each direction has its own scales.
/// </summary>
internal static class CoupledScales
{
    internal static double[] Lower(double lowW, double lowPsi, double lowM, double excitationLower,
        double lengthLower, double lengthUpper, double stiffnessUpper)
    {
        double sm = Math.Max(lowM, Multiply(excitationLower, lengthLower, false));
        double sv = Math.Max(Divide(sm, lengthUpper, false), excitationLower);
        double st = Math.Max(lowPsi, Divide(Multiply(sm, lengthLower, false), stiffnessUpper, false));
        double sw = Math.Max(Math.Max(lowW, Divide(Multiply(Multiply(sm, lengthLower, false), lengthLower, false),
            stiffnessUpper, false)), Multiply(st, lengthLower, false));
        return [Math.Max(sw, 0), Math.Max(st, 0), Math.Max(sm, 0), Math.Max(sv, 0)];
    }

    /// <summary>
    /// The upper enclosure of the same scales (decision D5), directed upward with a lower bound of the largest principal
    /// stiffness. It serves only the SI range check of the reference scales [2^-969, 2^1000], never as a field bound.
    /// </summary>
    internal static double[] Upper(double highW, double highPsi, double highM, double excitationUpper, double length,
        double stiffnessLower)
    {
        double hm = Math.Max(highM, Multiply(excitationUpper, length, true));
        double hv = Math.Max(Divide(hm, length, true), excitationUpper);
        double ht = Math.Max(highPsi, Divide(Multiply(hm, length, true), stiffnessLower, true));
        double hw = Math.Max(Math.Max(highW, Divide(Multiply(Multiply(hm, length, true), length, true),
            stiffnessLower, true)), Multiply(ht, length, true));
        return [hw, ht, hm, hv];
    }
}
