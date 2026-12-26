using SpanDraft.Core.Materials;
using SpanDraft.Core.Sections;
using SpanDraft.Core.Sections.Geometry;
using SpanDraft.Core.Sections.Parametric;

namespace SpanDraft.Desktop.State;

/// <summary>The complete immutable, persistent project. Interaction and analysis are deliberately absent.</summary>
public sealed record ProjectState(EditorDocument Document, EditorPresentationState Presentation, ProjectInfo? Info = null)
{
    private ProjectInfo? _info = ProjectInfo.Normalize(Info);
    public ProjectInfo? Info { get => _info; init => _info = ProjectInfo.Normalize(value); }

    public bool ContentEquals(ProjectState other) => DocumentContentEquals(Document, other.Document)
        && Presentation.ContentEquals(other.Presentation) && Info == other.Info;

    public static bool DocumentContentEquals(EditorDocument a, EditorDocument b) => a.Mechanics == b.Mechanics && a.Length == b.Length
        && a.SegmentBoundaries.SequenceEqual(b.SegmentBoundaries) && a.Segments.Count == b.Segments.Count
        && a.Segments.Zip(b.Segments).All(pair => pair.First.Id == pair.Second.Id && pair.First.Bending == pair.Second.Bending
            && pair.First.SectionDisplayName == pair.Second.SectionDisplayName
            && MaterialContentEquals(pair.First.Material, pair.Second.Material)
            && SectionContentEquals(pair.First.Section, pair.Second.Section))
        && a.Supports.SequenceEqual(b.Supports) && a.Loads.SequenceEqual(b.Loads)
        && a.DistributedLoads.SequenceEqual(b.DistributedLoads) && a.MomentReleases.SequenceEqual(b.MomentReleases) && a.NamingState == b.NamingState && a.SelfWeight == b.SelfWeight;

    internal static bool MaterialContentEquals(Material a, Material b) => a.Name == b.Name
        && a.YoungsModulus == b.YoungsModulus && a.YieldStrength == b.YieldStrength && a.StrengthType == b.StrengthType
        && a.Density == b.Density && a.PoissonRatio == b.PoissonRatio
        && object.Equals(a.Note, b.Note) && a.Category == b.Category && a.MaterialNumber == b.MaterialNumber && a.OtherStandards.SequenceEqual(b.OtherStandards);

    internal static bool SectionContentEquals(ISectionDefinition a, ISectionDefinition b)
    {
        if (ReferenceEquals(a, b)) return true;
        return (SectionDefinitionCompatibility.Normalize(a), SectionDefinitionCompatibility.Normalize(b)) switch
        {
            (RectangleSectionGeometry x, RectangleSectionGeometry y) => x.Width == y.Width && x.Height == y.Height,
            (RectangularHollowSectionGeometry x, RectangularHollowSectionGeometry y) => x.Width == y.Width
                && x.Height == y.Height && x.WallThickness == y.WallThickness && x.OuterRadius == y.OuterRadius,
            (CircleSectionGeometry x, CircleSectionGeometry y) => x.Diameter == y.Diameter,
            (CircularHollowSectionGeometry x, CircularHollowSectionGeometry y) => x.OuterDiameter == y.OuterDiameter
                && x.WallThickness == y.WallThickness,
            (ISectionGeometry x, ISectionGeometry y) => x.Height == y.Height && x.Width == y.Width
                && x.WebThickness == y.WebThickness && x.FlangeThickness == y.FlangeThickness && x.Radius == y.Radius,
            (USectionGeometry x, USectionGeometry y) => x.Height == y.Height && x.Width == y.Width
                && x.WebThickness == y.WebThickness && x.FlangeThickness == y.FlangeThickness && x.Radius == y.Radius,
            (TSectionGeometry x, TSectionGeometry y) => x.Height == y.Height && x.Width == y.Width
                && x.WebThickness == y.WebThickness && x.FlangeThickness == y.FlangeThickness && x.Radius == y.Radius,
            (AngleSectionGeometry x, AngleSectionGeometry y) => x.Width == y.Width && x.Height == y.Height
                && x.Thickness == y.Thickness && x.InnerRadius == y.InnerRadius,
            (ContourSectionDefinition x, ContourSectionDefinition y) => ContourContentEquals(x.Geometry.OuterContour, y.Geometry.OuterContour)
                && x.Geometry.Holes.Count == y.Geometry.Holes.Count && x.Geometry.Holes.Zip(y.Geometry.Holes).All(pair => ContourContentEquals(pair.First, pair.Second)),
            (ManualSectionDefinition x, ManualSectionDefinition y) => x.Area == y.Area && x.Axes.SequenceEqual(y.Axes),
            _ => false
        };
    }

    // Identity of the stored definition, not similarity of shapes: the same elements in the same order and place. The point that
    // fixes the radius belongs to an arc like its ends, because it can be either of them.
    private static bool ContourContentEquals(SectionContour a, SectionContour b) => a.Segments.Count == b.Segments.Count
        && a.Segments.Zip(b.Segments).All(pair => pair.First.Start == pair.Second.Start && pair.First.End == pair.Second.End
            && (pair.First, pair.Second) switch
            {
                (SectionLine, SectionLine) => true,
                (SectionArc x, SectionArc y) => x.Center == y.Center && x.Direction == y.Direction && x.RadiusAnchor == y.RadiusAnchor,
                _ => false
            });
}
