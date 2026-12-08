using System.Collections.Immutable;
using SpanDraft.Core.Beams;
using SpanDraft.Core.Loads;
using SpanDraft.Core.Sections;
using SpanDraft.Core.Sections.Geometry;
using SpanDraft.Core.Supports;
using SpanDraft.Solver.Kernel;

namespace SpanDraft.Solver;

internal static class BeamModelAdapter
{
    internal static MechanicalInput Adapt(BeamModel beam)
    {
        // Unchanged order: loads, then the stiffness sections, then supports and releases.
        Loads loads = AdaptLoads(beam);
        IEnumerable<StiffnessSection> sections = StiffnessSections(beam);
        return new MechanicalInput(beam.Length.Meters, sections, Primitives(beam, loads));
    }

    /// <summary>The supports, releases and loads of a beam in SI units, shared by the planar and the installed adapter.</summary>
    internal static MechanicalPrimitives AdaptPrimitives(BeamModel beam) => Primitives(beam, AdaptLoads(beam));

    private static MechanicalPrimitives Primitives(BeamModel beam, Loads loads)
    {
        (IEnumerable<RigidRestraint> rigid, IEnumerable<ElasticRestraint> elastic) = AdaptRestraints(beam);
        return new MechanicalPrimitives(rigid, loads.Forces, loads.Moments, loads.Lines, elastic, AdaptReleases(beam));
    }

    private sealed record Loads(List<TransversePointForce> Forces, List<AppliedPointMoment> Moments,
        List<TransverseLineLoad> Lines);

    private static Loads AdaptLoads(BeamModel beam)
    {
        var pointForces = new List<TransversePointForce>();
        var pointMoments = new List<AppliedPointMoment>();
        var lineLoads = new List<TransverseLineLoad>();

        foreach (BeamLoad load in beam.Loads)
        {
            switch (load)
            {
                case PointForce force:
                    pointForces.Add(new(force.Position.Meters, force.Force.Newtons));
                    break;
                case PointMoment moment:
                    pointMoments.Add(new(moment.Position.Meters, moment.Moment.NewtonMeters));
                    break;
                case DistributedLoad distributed:
                    lineLoads.Add(new(distributed.StartPosition.Meters, distributed.EndPosition.Meters,
                        distributed.StartIntensity.NewtonsPerMeter, distributed.EndIntensity.NewtonsPerMeter));
                    break;
                default:
                    throw new NotSupportedException($"Unsupported beam load {load.GetType().Name}.");
            }
        }

        return new Loads(pointForces, pointMoments, lineLoads);
    }

    /// <summary>The moment releases, in the stored order; positions are never merged or moved.</summary>
    internal static IEnumerable<InternalMomentRelease> AdaptReleases(BeamModel beam) =>
        beam.MomentReleases.Select(release => new InternalMomentRelease(release.Position.Meters));

    /// <summary>The restraints alone (see <see cref="AdaptReleases"/> for the releases), for the mechanism check of a beam whose EI is not representable.</summary>
    internal static (IEnumerable<RigidRestraint> Rigid, IEnumerable<ElasticRestraint> Elastic) AdaptRestraints(
        BeamModel beam) =>
        (beam.Supports.Where(s => s.Type != SupportType.Spring).Select(AdaptRigid),
            beam.Supports.Where(s => s.Type == SupportType.Spring).Select(AdaptSpring));

    private static RigidRestraint AdaptRigid(Support support) =>
        new(support.Position.Meters, support.Type switch
        {
            SupportType.Fixed => RestrainedDirections.U | RestrainedDirections.W | RestrainedDirections.Theta,
            SupportType.Pinned => RestrainedDirections.U | RestrainedDirections.W,
            SupportType.Roller => RestrainedDirections.W,
            _ => throw new ArgumentOutOfRangeException(nameof(support), support.Type, "Unknown support type.")
        });

    private static ElasticRestraint AdaptSpring(Support support) =>
        new(support.Position.Meters, support.TranslationalSpring?.NewtonsPerMeter ?? 0,
            support.RotationalSpring?.NewtonMetersPerRadian ?? 0, support.RigidTranslation);

    /// <summary>
    /// One stiffness section per beam segment, never merged: equal neighbours keep their boundary as a station.
    /// </summary>
    private static IEnumerable<StiffnessSection> StiffnessSections(BeamModel beam) =>
        beam.Segments.Select(segment => new StiffnessSection(segment.Start.Meters, segment.End.Meters,
            Binary64.StiffnessProduct(segment.Material.YoungsModulus.Pascals,
                segment.BendingAxisProperties.SecondMomentOfArea.MetersToTheFourth))).ToArray();
}

/// <summary>
/// The snapshots of a Core-valid global bending beam. The installed one (DEV-96 plan, section 4): per segment the stored E, the principal
/// moments I1 &gt;= I2 and the unnormalized direction of principal axis 1 of the authoritative installed tensor, never its
/// rounded projection, and the shared primitives. Only stored values are copied; no arithmetic precedes the stability check.
/// </summary>
internal static class InstalledBeamModelAdapter
{
    /// <summary>
    /// The represented geometry of every segment for the requested bending stress postprocessing, as plain stored values:
    /// outer contour with the original arc radius anchors, retained computed centroid and installation angle.
    /// </summary>
    internal static ImmutableArray<StressSectionGeometry?> AdaptStressGeometry(BeamModel beam) =>
        [.. beam.Segments.Select(segment =>
        {
            // A manual section has no geometry; its stress comes from its directed moduli.
            if (segment.Bending is SegmentBending.PlanarAxis)
                return null;
            var section = (IGeometricSectionDefinition)segment.Section;
            var installation = ((SegmentBending.InstalledGeometry)segment.Bending).Installation;
            SectionCentroidFrame centroid = section.GeometryProperties.CentroidFrame;
            return new StressSectionGeometry(
                [.. section.Geometry.OuterContour.Segments.Select(element => element is SectionArc arc
                    ? (StressElement)new StressArc(Point(arc.Start), Point(arc.End), Point(arc.Center),
                        Point(arc.RadiusAnchor), arc.Direction == ArcDirection.Counterclockwise)
                    : new StressLine(Point(element.Start), Point(element.End)))],
                new(Point(centroid.Origin), centroid.Exponent, centroid.YHigh, centroid.YLow, centroid.ZHigh, centroid.ZLow),
                installation.QuarterTurns, installation.OffsetRadians);
        })];

    /// <summary>
    /// The snapshot of a beam with at least one manual section: per segment either its decoupled installed section or its
    /// selected tabulated values. No planar beam model and no placeholder for lateral data.
    /// </summary>
    internal static ManualCompatibleInput AdaptManualCompatible(BeamModel beam)
    {
        MechanicalPrimitives primitives = BeamModelAdapter.AdaptPrimitives(beam);
        return new ManualCompatibleInput(beam.Length.Meters, beam.Segments.Select(segment =>
        {
            if (segment.Bending is SegmentBending.InstalledGeometry)
                return (CompatibleSection)new DecoupledGeometrySection(Installed(segment));
            SectionAxisProperties axis = segment.BendingAxisProperties;
            return new ManualSection(segment.Start.Meters, segment.End.Meters, segment.Material.YoungsModulus.Pascals,
                axis.SecondMomentOfArea.MetersToTheFourth, axis.PositiveSectionModulus.CubicMeters,
                axis.NegativeSectionModulus.CubicMeters);
        }).ToArray(), primitives);
    }

    private static InstalledSection Installed(BeamSegment segment)
    {
        InstalledSectionTensor tensor = segment.InstalledTensor;
        return new InstalledSection(segment.Start.Meters, segment.End.Meters, segment.Material.YoungsModulus.Pascals,
            tensor.I1.MetersToTheFourth, tensor.I2.MetersToTheFourth, tensor.Axis1Y, tensor.Axis1Z);
    }

    private static StressPoint Point(SectionPoint point) => new(point.Y.Meters, point.Z.Meters);

    internal static InstalledMechanicalInput Adapt(BeamModel beam)
    {
        MechanicalPrimitives primitives = BeamModelAdapter.AdaptPrimitives(beam);
        return new InstalledMechanicalInput(beam.Length.Meters, beam.Segments.Select(Installed).ToArray(), primitives);
    }
}
