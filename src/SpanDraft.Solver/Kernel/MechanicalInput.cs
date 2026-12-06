using System.Collections.Immutable;
using static System.BitConverter;

namespace SpanDraft.Solver.Kernel;

/// <summary>Immutable snapshot of mechanical primitives in SI units.</summary>
internal sealed class MechanicalInput
{
    /// <summary>A beam of constant bending stiffness over its whole length.</summary>
    internal MechanicalInput(double length, double ei, IEnumerable<RigidRestraint> restraints,
        IEnumerable<TransversePointForce> pointForces, IEnumerable<AppliedPointMoment> pointMoments,
        IEnumerable<TransverseLineLoad> lineLoads, IEnumerable<ElasticRestraint>? elasticRestraints = null,
        IEnumerable<InternalMomentRelease>? momentReleases = null)
        : this(length, [new StiffnessSection(0, length, ei)], restraints, pointForces, pointMoments, lineLoads,
            elasticRestraints, momentReleases)
    {
    }

    /// <summary>
    /// A beam of piecewise constant bending stiffness. The sections are kept in the given order; the station
    /// model requires them to tile the beam exactly.
    /// </summary>
    internal MechanicalInput(double length, IEnumerable<StiffnessSection> sections, IEnumerable<RigidRestraint> restraints,
        IEnumerable<TransversePointForce> pointForces, IEnumerable<AppliedPointMoment> pointMoments,
        IEnumerable<TransverseLineLoad> lineLoads, IEnumerable<ElasticRestraint>? elasticRestraints = null,
        IEnumerable<InternalMomentRelease>? momentReleases = null)
        : this(length, sections, new MechanicalPrimitives(restraints, pointForces, pointMoments, lineLoads,
            elasticRestraints, momentReleases))
    {
    }

    internal MechanicalInput(double length, IEnumerable<StiffnessSection> sections, MechanicalPrimitives primitives)
    {
        Length = length;
        Sections = sections.ToImmutableArray();
        Primitives = primitives;
    }

    internal double Length { get; }
    internal ImmutableArray<StiffnessSection> Sections { get; }

    /// <summary>The supports, releases and loads, shared with the installed solver.</summary>
    internal MechanicalPrimitives Primitives { get; }

    /// <summary>The bending stiffness of an input with exactly one section.</summary>
    internal double EI => Sections.Length == 1 ? Sections[0].EI :
        throw new InvalidOperationException("The input has several stiffness sections.");
    internal ImmutableArray<RigidRestraint> Restraints => Primitives.Restraints;
    internal ImmutableArray<ElasticRestraint> ElasticRestraints => Primitives.ElasticRestraints;

    /// <summary>Internal moment releases: positions where M is zero and the rotation may jump.</summary>
    internal ImmutableArray<InternalMomentRelease> MomentReleases => Primitives.MomentReleases;
    internal ImmutableArray<TransversePointForce> PointForces => Primitives.PointForces;
    internal ImmutableArray<AppliedPointMoment> PointMoments => Primitives.PointMoments;
    internal ImmutableArray<TransverseLineLoad> LineLoads => Primitives.LineLoads;
}

/// <summary>
/// The supports, releases and loads of a beam in SI units, independent of its stiffness model. Every list is sorted by
/// its positions first, decided from the stored bits (<see cref="ExactOrder.Key"/>), then by its remaining fields; bit
/// keys make the storage order deterministic, including signed zeros. In gradual mode the order equals the native order
/// of the positions, so it is the same under every DAZ/FTZ state of the thread.
/// </summary>
internal sealed class MechanicalPrimitives
{
    internal MechanicalPrimitives(IEnumerable<RigidRestraint> restraints, IEnumerable<TransversePointForce> pointForces,
        IEnumerable<AppliedPointMoment> pointMoments, IEnumerable<TransverseLineLoad> lineLoads,
        IEnumerable<ElasticRestraint>? elasticRestraints = null, IEnumerable<InternalMomentRelease>? momentReleases = null)
    {
        Restraints = restraints.OrderBy(r => (Key(r.Position), r.Directions, DoubleToInt64Bits(r.Position)))
            .ToImmutableArray();

        ElasticRestraints = (elasticRestraints ?? []).OrderBy(r => (Key(r.Position), DoubleToInt64Bits(r.Position),
                DoubleToInt64Bits(r.TranslationalStiffness), DoubleToInt64Bits(r.RotationalStiffness), r.RigidTranslation))
            .ToImmutableArray();

        MomentReleases = (momentReleases ?? []).OrderBy(r => (Key(r.Position), DoubleToInt64Bits(r.Position)))
            .ToImmutableArray();

        PointForces = pointForces.OrderBy(f => (Key(f.Position), DoubleToInt64Bits(f.Position), DoubleToInt64Bits(f.Newtons)))
            .ToImmutableArray();
        PointMoments = pointMoments.OrderBy(m => (Key(m.Position), DoubleToInt64Bits(m.Position), DoubleToInt64Bits(m.NewtonMeters)))
            .ToImmutableArray();
        LineLoads = lineLoads.OrderBy(q => (Key(q.Start), Key(q.End), DoubleToInt64Bits(q.Start), DoubleToInt64Bits(q.End),
                DoubleToInt64Bits(q.StartNewtonsPerMeter), DoubleToInt64Bits(q.EndNewtonsPerMeter)))
            .ToImmutableArray();
    }

    internal ImmutableArray<RigidRestraint> Restraints { get; }
    internal ImmutableArray<ElasticRestraint> ElasticRestraints { get; }
    internal ImmutableArray<InternalMomentRelease> MomentReleases { get; }
    internal ImmutableArray<TransversePointForce> PointForces { get; }
    internal ImmutableArray<AppliedPointMoment> PointMoments { get; }
    internal ImmutableArray<TransverseLineLoad> LineLoads { get; }

    /// <summary>True when every load primitive is exactly zero (stored bits); zero-resultant loads are not unloaded.</summary>
    internal bool IsUnloaded =>
        PointForces.All(force => Binary64.IsZero(force.Newtons)) &&
        PointMoments.All(moment => Binary64.IsZero(moment.NewtonMeters)) &&
        LineLoads.All(load => Binary64.IsZero(load.StartNewtonsPerMeter) && Binary64.IsZero(load.EndNewtonsPerMeter));

    private static long Key(double position) => ExactOrder.Key(position);
}

/// <summary>The extent of one stiffness section along the beam (m).</summary>
internal readonly record struct SectionSpan(double Start, double End);

/// <summary>The bending stiffness EI (N·m²) of the beam between two exact positions (m).</summary>
internal readonly record struct StiffnessSection(double Start, double End, double EI);

[Flags]
internal enum RestrainedDirections
{
    None = 0,
    U = 1,
    W = 2,
    Theta = 4
}

internal readonly record struct RigidRestraint(double Position, RestrainedDirections Directions);

/// <summary>
/// A linear-elastic support in SI units: a transverse spring (N/m), a rotational spring (N·m/rad) or both; zero
/// means no spring in that direction. A support with a rotational spring may hold the translation rigidly
/// (partial restraint). It is always axially rigid.
/// </summary>
internal readonly record struct ElasticRestraint(double Position, double TranslationalStiffness,
    double RotationalStiffness, bool RigidTranslation);

/// <summary>
/// An internal moment release at a position strictly inside the beam: the bending moment is zero on both sides,
/// w, V and N stay continuous (up to applied loads and reactions) and the rotation may jump.
/// </summary>
internal readonly record struct InternalMomentRelease(double Position);
internal readonly record struct TransversePointForce(double Position, double Newtons);
internal readonly record struct AppliedPointMoment(double Position, double NewtonMeters);
/// <summary>
/// A transverse line load whose intensity varies linearly from the start to the end value (N/m).
/// Equal end values are a constant load and keep the constant-load evaluation path.
/// </summary>
internal readonly record struct TransverseLineLoad(double Start, double End, double StartNewtonsPerMeter,
    double EndNewtonsPerMeter)
{
    internal TransverseLineLoad(double start, double end, double newtonsPerMeter)
        : this(start, end, newtonsPerMeter, newtonsPerMeter)
    {
    }

    /// <summary>True when both end intensities are equal in value.</summary>
    internal bool IsConstant => ExactOrder.Equal(StartNewtonsPerMeter, EndNewtonsPerMeter);
}
