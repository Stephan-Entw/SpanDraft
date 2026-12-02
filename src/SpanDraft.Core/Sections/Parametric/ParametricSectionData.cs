using SpanDraft.Core.Sections.Geometry;

namespace SpanDraft.Core.Sections.Parametric;

internal sealed class ParametricSectionData
{
    private readonly SectionAxes axes;

    internal ParametricSectionData(SectionGeometry geometry, SectionShapeKind shapeKind)
    {
        Geometry = geometry;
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

    internal SectionGeometry Geometry { get; }
    internal SectionGeometryProperties GeometryProperties { get; }
    internal IReadOnlyList<SectionAxisProperties> Axes => axes.Values;
    internal SectionAxisProperties GetAxis(SectionAxisDesignation axisDesignation) => axes.GetAxis(axisDesignation);
}
