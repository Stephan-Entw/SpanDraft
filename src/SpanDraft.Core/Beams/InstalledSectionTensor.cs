using SpanDraft.Core.Sections;
using SpanDraft.Core.Sections.Geometry;
using SpanDraft.Core.Units;

namespace SpanDraft.Core.Beams;

/// <summary>
/// The centroidal section tensor J = [[Iz, Iyz], [Iyz, Iy]] in global y/z after installation about x,
/// J(a) = R(a) J0 R(a)^T. A product moment that is roundoff-indistinguishable from zero relative to the geometric
/// mean of Iy and Iz is exactly zero; the solver applies no tolerance of its own.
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
    /// The installed tensor of a geometric section. A section offering Y and Z as its canonical axes has no product
    /// moment by classification, so its J0 uses those axes and zero coupling. Other sections use their geometric
    /// Iy, Iz and Iyz unchanged.
    /// </summary>
    public static InstalledSectionTensor For(IGeometricSectionDefinition section, SectionInstallation installation)
    {
        ArgumentNullException.ThrowIfNull(section);
        if (section.Axes.Any(axis => axis.AxisDesignation == SectionAxisDesignation.Y) &&
            section.Axes.Any(axis => axis.AxisDesignation == SectionAxisDesignation.Z))
        {
            return Install(section.GetAxis(SectionAxisDesignation.Z).SecondMomentOfArea,
                section.GetAxis(SectionAxisDesignation.Y).SecondMomentOfArea, default, installation);
        }

        SectionGeometryProperties properties = section.GeometryProperties;
        return Install(properties.Iz, properties.Iy, properties.Iyz, installation);
    }

    /// <summary>
    /// Rotates the unrotated centroidal tensor J0 = [[iz, iyz], [iyz, iy]] by the installation. The canonical angles
    /// 0, pi and +-pi/2 use exact branches; other angles use Binary64 sine and cosine.
    /// </summary>
    public static InstalledSectionTensor Install(SecondMomentOfArea iz, SecondMomentOfArea iy, ProductMomentOfArea iyz,
        SectionInstallation installation)
    {
        double z0 = DomainGuard.Positive(iz.MetersToTheFourth, nameof(iz));
        double y0 = DomainGuard.Positive(iy.MetersToTheFourth, nameof(iy));
        double p0 = iyz.MetersToTheFourth;
        double angle = installation.Radians;

        double z, y, p;
        if (angle == 0 || angle == Math.PI)
        {
            (z, y, p) = (z0, y0, p0);
        }
        else if (angle == Math.PI / 2 || angle == -Math.PI / 2)
        {
            (z, y, p) = (y0, z0, -p0);
        }
        else
        {
            var (s, c) = Math.SinCos(angle);
            double cs = c * s;
            z = c * c * z0 - 2 * cs * p0 + s * s * y0;
            y = s * s * z0 + 2 * cs * p0 + c * c * y0;
            p = cs * (z0 - y0) + (c * c - s * s) * p0;
        }

        DomainGuard.Positive(z, nameof(iz));
        DomainGuard.Positive(y, nameof(iy));
        // Dimensionless coupling |Iyz| / sqrt(Iy Iz); the product of roots cannot overflow or underflow.
        if (Math.Abs(p) <= GeometryMath.Roundoff * (Math.Sqrt(y) * Math.Sqrt(z)))
            p = 0;
        return new(SecondMomentOfArea.FromMetersToTheFourth(z), ProductMomentOfArea.FromMetersToTheFourth(p),
            SecondMomentOfArea.FromMetersToTheFourth(y));
    }
}
