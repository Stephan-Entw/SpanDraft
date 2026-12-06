using SpanDraft.Core.Sections.Geometry;

namespace SpanDraft.Core.Sections;

/// <summary>A section whose properties are derived from a complete geometric boundary.</summary>
public interface IGeometricSectionDefinition : ISectionDefinition
{
    SectionGeometry Geometry { get; }
    SectionGeometryProperties GeometryProperties { get; }
}
