using static SpanDraft.Solver.Kernel.Directed;

namespace SpanDraft.Solver.Kernel;

/// <summary>
/// The lower reference scales of one bending direction of the coupled solver (docs/COUPLED_SOLVER_DESIGN.md, section 8.1),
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
}
