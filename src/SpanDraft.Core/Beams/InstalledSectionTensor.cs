using SpanDraft.Core.Sections;
using SpanDraft.Core.Sections.Geometry;
using SpanDraft.Core.Units;

namespace SpanDraft.Core.Beams;

/// <summary>
/// The installed centroidal section tensor J = [[Iz, Iyz], [Iyz, Iy]] in global y/z, J = I2 e e^T + I1 f f^T with the
/// unit direction e of principal axis 1 and f perpendicular to it. The authoritative representation is the pair of
/// principal moments and the direction (<see cref="Axis1Y"/>, <see cref="Axis1Z"/>): it is positive definite by
/// construction and keeps the small principal moment exactly. <see cref="Projection"/> rounds J to three global
/// Binary64 components, which may be singular or indefinite for strong anisotropy and must never be inverted.
/// Coupling that the frozen criterion |Iyz| &lt;= 64 * 2^-52 * sqrt(Iy Iz) classifies as roundoff is removed in the
/// authoritative representation itself; the solver applies no tolerance of its own. See docs/COUPLED_BENDING.md.
/// A contour section is additionally idealized within <see cref="NegligibleDeviation"/>.
/// </summary>
public sealed record InstalledSectionTensor
{
    // The squared criterion Iyz^2 <= 2^-92 Iy Iz with Iy Iz = I1 I2 + Iyz^2 reads Iyz^2 (2^92 - 1) <= I1 I2.
    private static readonly Dyadic CriterionFactor = Dyadic.Create((System.Numerics.BigInteger.One << 92) - 1, 0);

    /// <summary>
    /// The relative deviation from isotropy or decoupling that the model neglects for a contour, whose coordinates are
    /// data and not exact dimensions. A model assumption, not a numerical tolerance: see
    /// docs/DOMAIN.md#idealization-of-contour-sections.
    /// </summary>
    internal const double NegligibleDeviation = 1e-8;

    private InstalledSectionTensor(double i1, double i2, double axis1Y, double axis1Z)
    {
        I1 = SecondMomentOfArea.FromMetersToTheFourth(i1);
        I2 = SecondMomentOfArea.FromMetersToTheFourth(i2);
        Axis1Y = axis1Y;
        Axis1Z = axis1Z;
        Projection = Project(i1, i2, axis1Y, axis1Z);
    }

    /// <summary>The larger principal moment, about principal axis 1 (the eigenvalue of the direction perpendicular to it).</summary>
    public SecondMomentOfArea I1 { get; }

    /// <summary>The smaller principal moment, about principal axis 2 (the eigenvalue of the direction of principal axis 1).</summary>
    public SecondMomentOfArea I2 { get; }

    /// <summary>
    /// The y component of the installed direction of principal axis 1. The direction (Axis1Y, Axis1Z) is not
    /// normalized; its length lies within a few ulps of one, and a cardinal direction is exactly a unit vector. The
    /// opposite direction describes the same tensor, so record equality is structural, not tensor equality.
    /// </summary>
    public double Axis1Y { get; }

    /// <summary>The z component of the installed direction of principal axis 1; see <see cref="Axis1Y"/>.</summary>
    public double Axis1Z { get; }

    /// <summary>
    /// True when principal axis 1 lies exactly along y or z, so that the tensor is mechanically decoupled. This is the
    /// decoupling state for analysis; a projected Iyz of zero alone does not imply it. The decision reads the stored
    /// bits (+0 or -0), so a subnormal component counts as nonzero even where DAZ makes a native comparison read zero.
    /// </summary>
    public bool IsDecoupled => IsZeroBits(Axis1Y) || IsZeroBits(Axis1Z);

    /// <summary>
    /// The principal moment of the vertical (z) bending of a decoupled section: I1 when principal axis 1 lies along y,
    /// otherwise I2. Never a projected component; undefined for a coupled section.
    /// </summary>
    public SecondMomentOfArea VerticalSecondMoment => !IsDecoupled
        ? throw new InvalidOperationException("A coupled section has no separate vertical second moment.")
        : IsZeroBits(Axis1Z) ? I1 : I2;

    private static bool IsZeroBits(double value) => (BitConverter.DoubleToUInt64Bits(value) << 1) == 0;

    /// <summary>The global Binary64 components, each accurate to a few ulps, but not a valid tensor as a whole.</summary>
    public InstalledSectionProjection Projection { get; }

    /// <summary>
    /// The installed tensor of a geometric section. A contour is idealized in its installed position. A parametric
    /// section exposing Y and Z as its canonical axes has classified its product moment as zero, so its principal axes
    /// are y and z with the second moments of these axes. Other sections use their principal moments and principal axis
    /// angle, never rotated coordinate moments.
    /// </summary>
    public static InstalledSectionTensor For(IGeometricSectionDefinition section, SectionInstallation installation)
    {
        ArgumentNullException.ThrowIfNull(section);
        if (section is ContourSectionDefinition)
            return Idealized(section.GeometryProperties, installation);
        if (section.Axes.Any(axis => axis.AxisDesignation == SectionAxisDesignation.Y) &&
            section.Axes.Any(axis => axis.AxisDesignation == SectionAxisDesignation.Z))
        {
            double iz = section.GetAxis(SectionAxisDesignation.Z).SecondMomentOfArea.MetersToTheFourth;
            double iy = section.GetAxis(SectionAxisDesignation.Y).SecondMomentOfArea.MetersToTheFourth;
            // Iz = integral of y^2 belongs to the direction +y: with Iz <= Iy, principal axis 1 lies along +y,
            // otherwise along +z.
            return iz <= iy
                ? Install(iy, iz, InstallationAngle.Cardinal(0), installation)
                : Install(iz, iy, InstallationAngle.Cardinal(1), installation);
        }

        SectionGeometryProperties properties = section.GeometryProperties;
        return FromPrincipal(properties.I1, properties.I2, properties.PrincipalAxisAngleRadians, installation);
    }

    /// <summary>
    /// The installed tensor of a contour. With (I1 - I2) / (I1 + I2) &lt;= <see cref="NegligibleDeviation"/> it is
    /// isotropic with the mean moment. Otherwise |Iyz| &lt;= <see cref="NegligibleDeviation"/> * I2 in the installed
    /// position turns the principal axes onto y and z and keeps both principal moments. The decision reads the total angle
    /// of the drawn principal axes and the installation, so it does not depend on how a position is divided between them.
    /// </summary>
    internal static InstalledSectionTensor Idealized(SectionGeometryProperties properties, SectionInstallation installation)
    {
        double i1 = properties.I1.MetersToTheFourth, i2 = properties.I2.MetersToTheFourth;
        Dyadic limit = Dyadic.FromDouble(NegligibleDeviation), major = Dyadic.FromDouble(i1), minor = Dyadic.FromDouble(i2);
        if ((major - minor).CompareTo(limit * (major + minor)) <= 0)
        {
            double mean = i2 + (i1 - i2) / 2;
            return Install(mean, mean, InstallationAngle.Cardinal(0), installation);
        }

        InstalledSectionTensor tensor = Install(i1, i2, InstallationAngle.FromRadians(properties.PrincipalAxisAngleRadians), installation);
        // |Iyz| = |dy dz| (I1 - I2) / |d|^2, decided in exact arithmetic.
        Dyadic y = Dyadic.FromDouble(tensor.Axis1Y).Abs(), z = Dyadic.FromDouble(tensor.Axis1Z).Abs();
        if ((y * z * (major - minor)).CompareTo(limit * minor * (y * y + z * z)) > 0)
            return tensor;
        return y.CompareTo(z) >= 0 ? new(i1, i2, 1, 0) : new(i1, i2, 0, 1);
    }

    /// <summary>
    /// Installs a tensor given by its principal moments i1 &gt;= i2 &gt; 0 and the angle phi of principal axis 1 from
    /// +y towards +z in [-pi/2, pi/2): principal axis 1 lies at beta = a + phi after installation. The Binary64 values
    /// 0, +-Math.PI/2 and Math.PI of a and phi denote the exact cardinal angles; the sum is formed exactly.
    /// </summary>
    public static InstalledSectionTensor FromPrincipal(SecondMomentOfArea i1, SecondMomentOfArea i2,
        double principalAxisAngleRadians, SectionInstallation installation)
    {
        double major = DomainGuard.Positive(i1.MetersToTheFourth, nameof(i1));
        double minor = DomainGuard.Positive(i2.MetersToTheFourth, nameof(i2));
        if (minor > major)
            throw new ArgumentOutOfRangeException(nameof(i2), minor, "The second principal moment must not exceed the first.");
        double phi = DomainGuard.Finite(principalAxisAngleRadians, nameof(principalAxisAngleRadians));
        if (phi < -Math.PI / 2 || phi >= Math.PI / 2)
            throw new ArgumentOutOfRangeException(nameof(principalAxisAngleRadians), phi, "The principal axis angle must lie in [-pi/2, pi/2).");
        return Install(major, minor, InstallationAngle.FromRadians(phi), installation);
    }

    private static InstalledSectionTensor Install(double major, double minor, InstallationAngle axis,
        SectionInstallation installation)
    {
        InstallationAngle beta = installation.ExactAngle + axis;
        var (cos, sin) = beta.Direction();
        if (IsRoundoffCoupling(major, minor, cos, sin))
            (cos, sin) = InstallationAngle.CardinalDirection(beta.Reduce().Quadrant);
        return new(major, minor, cos, sin);
    }

    /// <summary>
    /// The frozen criterion on the exactly represented tensor of (i1, i2, d), decided in exact arithmetic:
    /// Iyz = -dy dz (i1 - i2) / |d|^2 and Iy Iz = i1 i2 + Iyz^2, so |Iyz| &lt;= 2^-46 sqrt(Iy Iz) is equivalent to
    /// dy^2 dz^2 (i1 - i2)^2 (2^92 - 1) &lt;= |d|^4 i1 i2. Canonicalizing to the nearest cardinal direction then removes
    /// a coupling of at most 64 * 2^-52 normalized and changes each diagonal entry by at most 2^-45 relative.
    /// </summary>
    internal static bool IsRoundoffCoupling(double i1, double i2, double dy, double dz)
    {
        Dyadic y = Dyadic.FromDouble(dy), z = Dyadic.FromDouble(dz);
        Dyadic difference = Dyadic.FromDouble(i1) - Dyadic.FromDouble(i2);
        Dyadic product = y * z * difference;
        Dyadic squaredLength = y * y + z * z;
        return (product * product * CriterionFactor).CompareTo(
            squaredLength * squaredLength * Dyadic.FromDouble(i1) * Dyadic.FromDouble(i2)) <= 0;
    }

    /// <summary>
    /// Rounds J = (i2 d d^T + i1 d_perp d_perp^T) / |d|^2 to global components. Each diagonal entry adds the smaller
    /// weight to its nearer principal moment, so nothing cancels and every entry stays within [i2, i1]; the products
    /// are grouped by component magnitude, so swapping or negating components gives bitwise mirrored results.
    /// </summary>
    private static InstalledSectionProjection Project(double major, double minor, double dy, double dz)
    {
        double difference = major - minor;
        double ay = Math.Abs(dy), az = Math.Abs(dz);
        double large = Math.Max(ay, az), small = Math.Min(ay, az);
        double squaredLength = large * large + small * small;
        double iz = az <= ay ? minor + az * (az * difference) / squaredLength : major - ay * (ay * difference) / squaredLength;
        double iy = ay <= az ? minor + ay * (ay * difference) / squaredLength : major - az * (az * difference) / squaredLength;
        double magnitude = large * (small * difference) / squaredLength;
        double iyz = magnitude == 0 ? 0 : (dy > 0) == (dz > 0) ? -magnitude : magnitude;
        return new(SecondMomentOfArea.FromMetersToTheFourth(iz), ProductMomentOfArea.FromMetersToTheFourth(iyz),
            SecondMomentOfArea.FromMetersToTheFourth(iy));
    }
}

/// <summary>
/// The installed tensor rounded to global Binary64 components. Each component is accurate to a few ulps of the
/// authoritative tensor, but determinant and inverse of the three rounded values can be wrong in sign for strong
/// anisotropy; compliance must come from the principal representation.
/// </summary>
public readonly record struct InstalledSectionProjection(SecondMomentOfArea Iz, ProductMomentOfArea Iyz, SecondMomentOfArea Iy);
