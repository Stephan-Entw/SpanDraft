using SpanDraft.Core.Units;
using SpanDraft.Solver;

namespace SpanDraft.Engineering;

/// <summary>
/// Immutable elastic bending indicators, without a normative safety claim. For an installed beam the displacement and
/// moment members are the vertical indicators (wz and My), not resultants and not the location of the stress; the
/// certified quantities are <see cref="ResultantDisplacement"/> and <see cref="BeamSegmentAssessment.InstalledStress"/>.
/// </summary>
public sealed class BeamEngineeringResult
{
    internal BeamEngineeringResult(BeamExtremum<Displacement> displacement,
        BeamExtremum<Moment> moment, IReadOnlyList<BeamSegmentAssessment> segments, int governingSegmentIndex,
        CertifiedResultantMaxima? resultants = null)
    {
        Resultants = resultants;
        CriticalTransverseDisplacement = displacement;
        TransverseDisplacementMagnitude = Displacement.FromMeters(Math.Abs(displacement.Value.Meters));
        CriticalBendingMoment = moment;
        BendingMomentMagnitude = Moment.FromNewtonMeters(Math.Abs(moment.Value.NewtonMeters));
        // A copy behind a read-only wrapper: neither the caller's array nor a cast of this list can change the result.
        SegmentAssessments = Array.AsReadOnly(segments.ToArray());
        GoverningSegmentIndex = governingSegmentIndex;
    }

    /// <summary>The certified resultant displacement of an installed beam; null for a planar beam.</summary>
    public CertifiedResultantDisplacement? ResultantDisplacement => Resultants?.Displacement;
    /// <summary>The three continuous norm maxima; null for a planar reference result.</summary>
    public CertifiedResultantMaxima? Resultants { get; }
    /// <summary>Original signed extremum; Side is null at an interior analytical extremum.</summary>
    public BeamExtremum<Displacement> CriticalTransverseDisplacement { get; }
    public Displacement TransverseDisplacementMagnitude { get; }
    /// <summary>Original signed extremum; positive means sagging, negative means hogging.</summary>
    public BeamExtremum<Moment> CriticalBendingMoment { get; }
    public Moment BendingMomentMagnitude { get; }
    /// <summary>The assessment of every beam segment, in segment order.</summary>
    public IReadOnlyList<BeamSegmentAssessment> SegmentAssessments { get; }
    /// <summary>
    /// The segment with the smallest safety factor; its stress and safety factor are the beam's. For an installed beam
    /// it governs the conservative assessment, not necessarily the physical response or the largest stress.
    /// </summary>
    public int GoverningSegmentIndex { get; }
    public BeamSegmentAssessment GoverningSegment => SegmentAssessments[GoverningSegmentIndex];
    /// <summary>
    /// Non-negative stress magnitude of the governing segment: |M|/W for a planar beam, which identifies no tensile or
    /// compressive fiber; the certified upper bound of the magnitude for an installed beam.
    /// </summary>
    public Pressure MaximumBendingStress => GoverningSegment.MaximumBendingStress;
    /// <summary>The critical moment's position; for an installed beam that of the conservative stress witness.</summary>
    public Length BendingStressPosition => GoverningSegment.InstalledStress is { } stress
        ? stress.GoverningWitness.Position : GoverningSegment.CriticalBendingMoment.Position;
    public EvaluationSide? BendingStressSide => GoverningSegment.InstalledStress is { } stress
        ? stress.GoverningWitness.Side : GoverningSegment.CriticalBendingMoment.Side;
    /// <summary>
    /// Dimensionless material strength/σ of the governing segment. Positive infinity denotes zero bending stress
    /// (for a planar beam also floating-point overflow). For an installed beam it is a finite lower bound unless a zero
    /// stress is proved.
    /// </summary>
    public double SafetyFactor => GoverningSegment.SafetyFactor;
}
