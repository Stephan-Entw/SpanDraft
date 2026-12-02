using SpanDraft.Core.Sections.Geometry;
using SpanDraft.Core.Units;
using static SpanDraft.Core.Sections.Parametric.ParametricGeometry;

namespace SpanDraft.Core.Sections.Parametric;

/// <summary>A rectangular tube with an outer corner radius; the inner radius is max(0, OuterRadius - WallThickness).</summary>
public sealed class RectangularHollowSectionGeometry : IParametricSectionDefinition
{
    private readonly ParametricSectionData data;

    public RectangularHollowSectionGeometry(Length width, Length height, Length wallThickness, Length outerRadius)
    {
        var b = Positive(width, nameof(width));
        var h = Positive(height, nameof(height));
        var t = Positive(wallThickness, nameof(wallThickness));
        var r = Radius(outerRadius, nameof(outerRadius));
        Require(t < Math.Min(b, h) / 2, nameof(wallThickness), "The inner width and height must be positive.");
        Require(r <= Math.Min(b, h) / 2, nameof(outerRadius), "The outer radius must fit within the outer dimensions.");
        var right = b - t;
        var top = h - t;
        Require(right < b && top < h && right > t && top > t, nameof(wallThickness),
            "Both walls and inner dimensions must remain representable.");
        var ri = Math.Max(0, r - t);
        // An edge consumed by the outside radius stays consumed after
        // applying the same inset to its radius and both sides of the edge.
        double? commonY = ri > 0 && r == b / 2 ? r : null;
        double? commonZ = ri > 0 && r == h / 2 ? r : null;
        Require(r == 0 || r - ri > 0, nameof(wallThickness), "The radial wall thickness must remain representable.");
        Width = width;
        Height = height;
        WallThickness = wallThickness;
        OuterRadius = outerRadius;
        InnerRadius = Length.FromMeters(ri);
        data = Validated(SectionShapeKind.RectangularHollow, () => new(Rectangle(0, 0, b, h, r), [Rectangle(t, t, right, top, ri, commonY, commonZ)]));
    }

    public Length Width { get; }
    public Length Height { get; }
    public Length WallThickness { get; }
    public Length OuterRadius { get; }
    public Length InnerRadius { get; }
    public SectionShapeKind ShapeKind => SectionShapeKind.RectangularHollow;
    public SectionGeometry Geometry => data.Geometry;
    public SectionGeometryProperties GeometryProperties => data.GeometryProperties;
    public Area Area => GeometryProperties.Area;
    public IReadOnlyList<SectionAxisProperties> Axes => data.Axes;
    public SectionAxisProperties GetAxis(SectionAxisDesignation axisDesignation) => data.GetAxis(axisDesignation);
}
