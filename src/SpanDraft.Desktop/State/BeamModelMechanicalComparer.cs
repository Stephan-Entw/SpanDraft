using SpanDraft.Core.Beams;
using SpanDraft.Core.Loads;
using SpanDraft.Core.Supports;

namespace SpanDraft.Desktop.State;

/// <summary>
/// The single explicit definition of current solver/engineering input equivalence.
/// When Domain semantics grow, update this comparer and its behavioral tests together.
/// Planar section definitions are compared through their selected mechanical properties, installed ones by content.
/// Material metadata is not compared directly; density affects the derived self-weight load.
/// Unknown support/load variants are never considered equivalent, even by reference identity.
/// </summary>
public static class BeamModelMechanicalComparer
{
    public static bool AreEquivalent(BeamModel left, BeamModel right) =>
        left.Mechanics == right.Mechanics
        && left.Length == right.Length
        && left.Segments.Count == right.Segments.Count
        && left.Segments.Zip(right.Segments).All(pair => SegmentsEquivalent(pair.First, pair.Second))
        && left.Supports.Count == right.Supports.Count
        && left.Supports.Zip(right.Supports).All(pair => IsKnownSupportType(pair.First.Type)
            && pair.First.Type == pair.Second.Type && pair.First.Position == pair.Second.Position
            && pair.First.TranslationalSpring == pair.Second.TranslationalSpring
            && pair.First.RotationalSpring == pair.Second.RotationalSpring
            && pair.First.RigidTranslation == pair.Second.RigidTranslation)
        && left.Loads.Count == right.Loads.Count
        && left.Loads.Zip(right.Loads).All(pair => LoadsEquivalent(pair.First, pair.Second))
        && left.MomentReleases.Count == right.MomentReleases.Count
        && left.MomentReleases.Zip(right.MomentReleases).All(pair => pair.First.Position == pair.Second.Position);

    /// <summary>
    /// A segment is compared by its extent and the properties the analysis reads; names and metadata are not. Planar
    /// segments compare their selected axis and its I and W. Installed segments compare the installation and the
    /// complete section content, because coupled stiffness and contour stress depend on the whole geometry.
    /// </summary>
    public static bool SegmentsEquivalent(BeamSegment left, BeamSegment right) =>
        left.Start == right.Start && left.End == right.End
        && left.Material.YoungsModulus == right.Material.YoungsModulus
        && left.Material.YieldStrength == right.Material.YieldStrength
        && left.Section.Area == right.Section.Area
        && left.Bending == right.Bending
        && (left.Bending.Mode == BendingMode.InstalledGeometry
            ? ProjectState.SectionContentEquals(left.Section, right.Section)
            : left.BendingAxisProperties.SecondMomentOfArea == right.BendingAxisProperties.SecondMomentOfArea
                && left.BendingAxisProperties.PositiveSectionModulus == right.BendingAxisProperties.PositiveSectionModulus
                && left.BendingAxisProperties.NegativeSectionModulus == right.BendingAxisProperties.NegativeSectionModulus);

    public static bool IsKnownSupportType(SupportType type) => type is SupportType.Fixed or SupportType.Pinned or SupportType.Roller or SupportType.Spring;

    public static bool LoadsEquivalent(BeamLoad left, BeamLoad right) => (left, right) switch
    {
        (PointForce a, PointForce b) => a.Position == b.Position && a.Force == b.Force,
        (PointMoment a, PointMoment b) => a.Position == b.Position && a.Moment == b.Moment,
        (DistributedLoad a, DistributedLoad b) => a.StartPosition == b.StartPosition
            && a.EndPosition == b.EndPosition && a.StartIntensity == b.StartIntensity && a.EndIntensity == b.EndIntensity,
        _ => false
    };
}
