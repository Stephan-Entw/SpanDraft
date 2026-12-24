using SpanDraft.Core.Sections.Geometry;
using SpanDraft.Core.Units;

namespace SpanDraft.Core.Sections;

/// <summary>
/// A section given by its boundary of lines and circular arcs. Every property, including the bending coupling, follows
/// from this stored geometry alone; the definition deliberately knows no origin, tolerance or deviation of its data.
/// It offers Y and Z when the product moment is roundoff and the principal axes U and V otherwise.
/// </summary>
public sealed class ContourSectionDefinition : IGeometricSectionDefinition
{
    private readonly SectionAxes axes;

    /// <exception cref="ArgumentOutOfRangeException">A section property is not representable.</exception>
    public ContourSectionDefinition(SectionGeometry geometry)
    {
        ArgumentNullException.ThrowIfNull(geometry);
        Geometry = geometry;
        GeometryProperties = GeometryIntegration.Calculate(geometry, out var moduli, out bool uncoupled);
        axes = uncoupled ? SectionAxes.Coordinate(GeometryProperties, moduli) : SectionAxes.Principal(GeometryProperties);
    }

    public SectionGeometry Geometry { get; }
    public SectionGeometryProperties GeometryProperties { get; }
    public Area Area => GeometryProperties.Area;
    public IReadOnlyList<SectionAxisProperties> Axes => axes.Values;
    public SectionAxisProperties GetAxis(SectionAxisDesignation axisDesignation) => axes.GetAxis(axisDesignation);
}
