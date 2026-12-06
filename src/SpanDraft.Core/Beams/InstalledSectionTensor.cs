using SpanDraft.Core.Sections;
using SpanDraft.Core.Sections.Geometry;
using SpanDraft.Core.Units;

namespace SpanDraft.Core.Beams;

/// <summary>
/// The positive-definite centroidal section tensor J = [[Iz, Iyz], [Iyz, Iy]] in global y/z after installation
/// about x, J(a) = R(a) J0 R(a)^T. A product moment that is roundoff-indistinguishable from zero relative to the
/// geometric mean of Iy and Iz is exactly zero; the solver applies no tolerance of its own.
/// </summary>
public sealed record InstalledSectionTensor
{
    private InstalledSectionTensor(SecondMomentOfArea iz, ProductMomentOfArea iyz, SecondMomentOfArea iy)
    {
        Iz = iz;
        Iyz = iyz;
        Iy = iy;
    }

    /// <summary>Resists bending with curvature in y (first diagonal entry).</summary>
    public SecondMomentOfArea Iz { get; }

    public ProductMomentOfArea Iyz { get; }

    /// <summary>Resists bending with curvature in z (second diagonal entry).</summary>
    public SecondMomentOfArea Iy { get; }

    /// <summary>
    /// The installed tensor of a geometric section. A section exposing Y and Z as its canonical axes has classified
    /// its product moment as zero, so J0 is diagonal with those axes' second moments. Other sections are built from
    /// their principal moments and principal axis angle, never from rotated coordinate moments.
    /// </summary>
    public static InstalledSectionTensor For(IGeometricSectionDefinition section, SectionInstallation installation)
    {
        ArgumentNullException.ThrowIfNull(section);
        if (section.Axes.Any(axis => axis.AxisDesignation == SectionAxisDesignation.Y) &&
            section.Axes.Any(axis => axis.AxisDesignation == SectionAxisDesignation.Z))
        {
            var (z, y, p) = RotateDiagonal(
                section.GetAxis(SectionAxisDesignation.Z).SecondMomentOfArea.MetersToTheFourth,
                section.GetAxis(SectionAxisDesignation.Y).SecondMomentOfArea.MetersToTheFourth,
                installation.Radians);
            return Create(z, y, p);
        }

        SectionGeometryProperties properties = section.GeometryProperties;
        return FromPrincipal(properties.I1, properties.I2, properties.PrincipalAxisAngleRadians, installation);
    }

    /// <summary>
    /// Installs a tensor given by its principal moments i1 &gt;= i2 &gt; 0 and the angle phi of principal axis 1 from
    /// +y towards +z in [-pi/2, pi/2): J(a) = R(a + phi) diag(i2, i1) R(a + phi)^T. The diagonal entries are sums of
    /// positive terms, so the smaller principal moment never cancels. Installation turns of 0, pi and +-pi/2 are
    /// exact, and so are installations aligning a principal axis with y or z (the planar U/V conversions and their
    /// half turns).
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

        double angle = installation.Radians;
        if (angle == 0 || angle == Math.PI || angle == Math.PI / 2 || angle == -Math.PI / 2)
        {
            // The exact installation branches of the contract: J(0) = J(pi) = J0 and J(+-pi/2) mirrors J0.
            var (z0, y0, p0) = RotateDiagonal(minor, major, PrincipalOffset(0, phi));
            return angle == 0 || angle == Math.PI ? Create(z0, y0, p0) : Create(y0, z0, -p0);
        }

        var (z, y, p) = RotateDiagonal(minor, major, PrincipalOffset(angle, phi));
        return Create(z, y, p);
    }

    /// <summary>
    /// A validated tensor from its global components without rotation: positive diagonal entries and a positive
    /// definite tensor after canonicalizing a roundoff-small product moment.
    /// </summary>
    internal static InstalledSectionTensor FromComponents(SecondMomentOfArea iz, SecondMomentOfArea iy,
        ProductMomentOfArea iyz) => Create(iz.MetersToTheFourth, iy.MetersToTheFourth, iyz.MetersToTheFourth);

    /// <summary>
    /// The angle beta = a + phi of principal axis 1 after installation. An installation that aligns a principal
    /// axis with y or z, as the planar U/V conversions and their half turns do, gives the exact quarter turn, so
    /// the rounded sum cannot create artificial coupling.
    /// </summary>
    private static double PrincipalOffset(double installation, double phi)
    {
        foreach (double turn in (ReadOnlySpan<double>)[0, Math.PI / 2, Math.PI, -Math.PI / 2])
        {
            if (installation == SectionInstallation.FromRadians(turn - phi).Radians)
                return turn;
        }
        return installation + phi;
    }

    /// <summary>R(angle) diag(dz, dy) R(angle)^T, with exact half and quarter turns.</summary>
    private static (double Z, double Y, double P) RotateDiagonal(double dz, double dy, double angle)
    {
        if (angle == 0 || angle == Math.PI || angle == -Math.PI)
            return (dz, dy, 0);
        if (angle == Math.PI / 2 || angle == -Math.PI / 2)
            return (dy, dz, 0);
        var (s, c) = Math.SinCos(angle);
        return (c * c * dz + s * s * dy, s * s * dz + c * c * dy, c * s * (dz - dy));
    }

    private static InstalledSectionTensor Create(double z, double y, double p)
    {
        DomainGuard.Positive(z, "iz");
        DomainGuard.Positive(y, "iy");
        DomainGuard.Finite(p, "iyz");
        // Dimensionless coupling |Iyz| / sqrt(Iy Iz); the product of roots cannot overflow or underflow.
        double mean = Math.Sqrt(y) * Math.Sqrt(z);
        if (Math.Abs(p) <= GeometryMath.Roundoff * mean)
            p = 0;
        // Positive definiteness in the same normalized form. A tensor whose global Binary64 components are only
        // semidefinite is not representable, even if its principal moments are valid.
        if (Math.Abs(p) >= mean)
            throw new ArgumentOutOfRangeException("iyz", p, "The section tensor must be positive definite.");
        return new(SecondMomentOfArea.FromMetersToTheFourth(z), ProductMomentOfArea.FromMetersToTheFourth(p),
            SecondMomentOfArea.FromMetersToTheFourth(y));
    }
}
