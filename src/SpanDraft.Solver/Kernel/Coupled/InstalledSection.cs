using static System.BitConverter;

namespace SpanDraft.Solver.Kernel;

/// <summary>
/// One installed section of the coupled solver in its authoritative principal representation: E, the principal moments
/// I1 &gt;= I2 and the unnormalized direction (DirectionY, DirectionZ) of principal axis 1, all as stored Binary64 values.
/// The rounded global projection never enters the solver (docs/COUPLED_SOLVER_DESIGN.md, section 6).
/// </summary>
internal readonly record struct InstalledSection(double Start, double End, double E, double I1, double I2,
    double DirectionY, double DirectionZ);

/// <summary>
/// Bit classification of installed sections (docs/COUPLED_SOLVER_DESIGN.md, section 3.1). A direction component is a
/// structural zero only when its stored bits are +0 or -0; a native comparison would also read a subnormal component as
/// zero under DAZ.
/// </summary>
internal static class InstalledClassification
{
    internal static bool IsZeroComponent(double component) => (DoubleToUInt64Bits(component) << 1) == 0;

    internal static bool IsDecoupled(InstalledSection section) =>
        IsZeroComponent(section.DirectionY) || IsZeroComponent(section.DirectionZ);

    /// <summary>
    /// The principal moment of the vertical (z) bending of a decoupled section: I1 when principal axis 1 lies along y,
    /// since then H_zz = 1 / (E I1); otherwise I2.
    /// </summary>
    internal static double VerticalSecondMoment(InstalledSection section)
    {
        if (!IsDecoupled(section))
            throw new KernelFailureException(KernelFailureCause.InternalInconsistency,
                "A coupled section has no separate vertical second moment.");
        return IsZeroComponent(section.DirectionZ) ? section.I1 : section.I2;
    }
}
