using SpanDraft.Core.Materials;
using SpanDraft.Core.Sections;
using SpanDraft.Core.Sections.Parametric;
using SpanDraft.Core.Sections.Geometry;

namespace SpanDraft.Desktop.State;

/// <summary>The complete immutable, persistent project. Interaction and analysis are deliberately absent.</summary>
public sealed record ProjectState(EditorDocument Document, EditorPresentationState Presentation, ProjectInfo? Info = null)
{
    public bool ContentEquals(ProjectState other) => DocumentContentEquals(Document, other.Document)
        && Presentation.ContentEquals(other.Presentation) && Info == other.Info;

    public static bool DocumentContentEquals(EditorDocument a, EditorDocument b) => a.Length == b.Length
        && a.SegmentBoundaries.SequenceEqual(b.SegmentBoundaries) && a.Segments.Count == b.Segments.Count
        && a.Segments.Zip(b.Segments).All(pair => pair.First.Id == pair.Second.Id && pair.First.BendingAxis == pair.Second.BendingAxis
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
            (ContourSectionDefinition x, ContourSectionDefinition y) => x.ImportTolerance == y.ImportTolerance
                && x.ImportDeviation == y.ImportDeviation
                && LoopEquals(x.Geometry.OuterContour, y.Geometry.OuterContour)
                && x.Geometry.Holes.Count == y.Geometry.Holes.Count
                && x.Geometry.Holes.Zip(y.Geometry.Holes).All(pair => LoopEquals(pair.First, pair.Second)),
            (ManualSectionDefinition x, ManualSectionDefinition y) => x.Area == y.Area && x.Axes.SequenceEqual(y.Axes),
            _ => false
        };
    }

    private static bool LoopEquals(SectionContour left, SectionContour right) =>
        ReferenceEquals(left, right) || left.Segments.Count == right.Segments.Count
        && left.Segments.Zip(right.Segments).All(pair => SegmentEquals(pair.First, pair.Second));

    private static bool SegmentEquals(SectionSegment left, SectionSegment right) =>
        left.Start == right.Start && left.End == right.End && (left, right) switch
        {
            (SectionLine, SectionLine) => true,
            (SectionArc a, SectionArc b) => a.Center == b.Center && a.Radius == b.Radius && a.Direction == b.Direction,
            _ => false
        };

}
