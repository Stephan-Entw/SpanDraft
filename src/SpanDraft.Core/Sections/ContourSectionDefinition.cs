using SpanDraft.Core.Beams;
using SpanDraft.Core.Sections.Geometry;
using SpanDraft.Core.Units;

namespace SpanDraft.Core.Sections;

/// <summary>
/// A section given by its boundary of lines and circular arcs. Every property, including the bending coupling, follows
/// from this stored geometry alone; the definition deliberately knows no origin, tolerance or deviation of its data.
/// <see cref="GeometryProperties"/> are those of the contour as it is. <see cref="Axes"/> are the ones bending uses in the
/// drawn position: Y and Z when the <see cref="InstalledSectionTensor"/> is decoupled there, otherwise the principal
/// axes U and V.
/// </summary>
public sealed class ContourSectionDefinition : IGeometricSectionDefinition
{
    private readonly SectionAxes axes;

    /// <exception cref="ArgumentOutOfRangeException">A section property is not representable.</exception>
    public ContourSectionDefinition(SectionGeometry geometry)
    {
        ArgumentNullException.ThrowIfNull(geometry);
        Geometry = geometry;
        GeometryProperties = GeometryIntegration.Calculate(geometry, out var moduli);
        var drawn = InstalledSectionTensor.Idealized(GeometryProperties, SectionInstallation.Zero);
        axes = drawn.IsDecoupled
            ? SectionAxes.Coordinate(GeometryProperties, moduli, drawn.Projection.Iy, drawn.Projection.Iz)
            : SectionAxes.Principal(GeometryProperties);
    }

    public SectionGeometry Geometry { get; }
    public SectionGeometryProperties GeometryProperties { get; }
    public Area Area => GeometryProperties.Area;
    public IReadOnlyList<SectionAxisProperties> Axes => axes.Values;
    public SectionAxisProperties GetAxis(SectionAxisDesignation axisDesignation) => axes.GetAxis(axisDesignation);
}
