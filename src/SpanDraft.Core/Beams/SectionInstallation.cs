using SpanDraft.Core.Sections;

namespace SpanDraft.Core.Beams;

/// <summary>
/// The mechanical rotation of a section about global x, from +y towards +z, in radians. Values are finite and
/// canonical in (-pi, pi], without negative zero. The Binary64 values 0, +-Math.PI/2 and Math.PI denote the exact
/// cardinal turns 0, +-pi/2 and pi; every other value denotes exactly its own Binary64 value. The stored section
/// geometry is never rotated.
/// </summary>
public readonly record struct SectionInstallation
{
    private SectionInstallation(double radians) => Radians = radians;

    /// <summary>The canonical angle in (-pi, pi]; <see cref="Math.PI"/> represents the half turn.</summary>
    public double Radians { get; }

    public static SectionInstallation Zero => default;
    public static SectionInstallation QuarterTurn => new(Math.PI / 2);
    public static SectionInstallation HalfTurn => new(Math.PI);

    /// <summary>
    /// Normalizes a finite angle to (-pi, pi]. Angles already in range keep their bits, except that negative zero
    /// becomes zero. Others use the deterministic Binary64 remainder by <see cref="Math.Tau"/>, which is not an exact
    /// mathematical modulo for large angles.
    /// </summary>
    public static SectionInstallation FromRadians(double radians)
    {
        DomainGuard.Finite(radians, nameof(radians));
        double angle = radians > -Math.PI && radians <= Math.PI ? radians : Math.IEEERemainder(radians, Math.Tau);
        // The remainder by Tau = 2 Math.PI lies in [-Math.PI, Math.PI]; its lower end is the half turn.
        if (angle == -Math.PI)
            angle = Math.PI;
        // Remove negative zero from the canonical value.
        if (angle == 0)
            angle = 0;
        return new(angle);
    }

    /// <summary>
    /// The installation that maps the positive transverse side of a planar axis to global +z: Y gives 0, Z gives
    /// +pi/2, U gives -phi and V gives pi/2 - phi, where phi is the principal axis angle of the geometry. Y, Z and U
    /// are exact. V is exact only for a cardinal phi; otherwise pi/2 - phi has no exact Binary64 meaning and the result
    /// is the canonical installation whose exact meaning lies nearest to it, so V conversion does not guarantee
    /// mechanical equivalence to the planar V state. This is the explicit conversion rule for switching a geometric
    /// planar segment to installed mechanics; loading historical projects never applies it.
    /// </summary>
    public static SectionInstallation FromPlanarAxis(IGeometricSectionDefinition section, SectionAxisDesignation axis)
    {
        ArgumentNullException.ThrowIfNull(section);
        if (!Enum.IsDefined(axis))
            throw new ArgumentOutOfRangeException(nameof(axis), axis, "Unknown bending axis.");
        try
        {
            section.GetAxis(axis);
        }
        catch (KeyNotFoundException exception)
        {
            throw new ArgumentException($"The section does not provide bending axis {axis}.", nameof(axis), exception);
        }

        double phi = section.GeometryProperties.PrincipalAxisAngleRadians;
        return axis switch
        {
            SectionAxisDesignation.Y => Zero,
            SectionAxisDesignation.Z => QuarterTurn,
            SectionAxisDesignation.U => FromRadians(-phi),
            _ => FromRadians((InstallationAngle.Cardinal(1) + -InstallationAngle.FromRadians(phi)).NearestCanonicalRadians())
        };
    }
}
