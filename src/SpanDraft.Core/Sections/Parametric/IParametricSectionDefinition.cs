namespace SpanDraft.Core.Sections.Parametric;

/// <summary>A parameter-preserving section definition with complete geometric properties.</summary>
public interface IParametricSectionDefinition : IGeometricSectionDefinition
{
    SectionShapeKind ShapeKind { get; }
}
