using SpanDraft.Core.Sections.Geometry;

namespace SpanDraft.Core.Sections.Parametric;

internal sealed class ParametricSectionData
{
    private readonly SectionAxes axes;
    private readonly Lazy<SectionReferenceAxes> referenceAxes;

    internal ParametricSectionData(SectionGeometry geometry, SectionShapeKind shapeKind)
    {
        Geometry = geometry;
        referenceAxes = new(() =>
        {
            var properties = GeometryIntegration.Calculate(geometry, out var moduli);
            return new SectionReferenceAxes(properties.Iy, properties.Iz, properties.Iyz,
                moduli.WyPositive, moduli.WyNegative, moduli.WzPositive, moduli.WzNegative);
        });
        if (shapeKind == SectionShapeKind.Angle)
        {
            GeometryProperties = geometry.CalculateProperties();
            axes = SectionAxes.Principal(GeometryProperties);
        }
        else
        {
            GeometryProperties = GeometryIntegration.Calculate(geometry, out var moduli);
            axes = SectionAxes.Coordinate(GeometryProperties, moduli);
        }
    }

    /// <summary>Evaluated on first use, once per immutable definition.</summary>
    internal SectionReferenceAxes ReferenceAxes => referenceAxes.Value;
    internal SectionGeometry Geometry { get; }
    internal SectionGeometryProperties GeometryProperties { get; }
    internal IReadOnlyList<SectionAxisProperties> Axes => axes.Values;
    internal SectionAxisProperties GetAxis(SectionAxisDesignation axisDesignation) => axes.GetAxis(axisDesignation);
}
