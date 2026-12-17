using SpanDraft.Core.Units;
using SpanDraft.Solver;

namespace SpanDraft.Engineering;

/// <summary>
/// Immutable elastic bending indicators, without a normative safety claim. For an installed beam the
/// signed critical displacement and moment remain vertical indicators (wz and My), while their magnitudes are
/// resultant maxima. The certified quantities are <see cref="ResultantDisplacement"/> and <see cref="BeamSegmentAssessment.InstalledStress"/>.
/// </summary>
public sealed class BeamEngineeringResult
{
    internal BeamEngineeringResult(BeamExtremum<Displacement> displacement,
        BeamExtremum<Moment> moment, IReadOnlyList<BeamSegmentAssessment> segments, int governingSegmentIndex,
        CertifiedResultantMaxima? resultants = null, int? maximumStressIndex = null,
        InstalledEngineeringExtrema.DirectionalZeroFields zeroFields = default)
    {
        Resultants = resultants;
        ZeroFields = zeroFields;
        CriticalTransverseDisplacement = displacement;
        TransverseDisplacementMagnitude = resultants?.Displacement.Value ?? Displacement.FromMeters(Math.Abs(displacement.Value.Meters));
        CriticalBendingMoment = moment;
        BendingMomentMagnitude = resultants?.BendingMoment.Value ?? Moment.FromNewtonMeters(Math.Abs(moment.Value.NewtonMeters));
        // A copy behind a read-only wrapper: neither the caller's array nor a cast of this list can change the result.
        SegmentAssessments = Array.AsReadOnly(segments.ToArray());
        GoverningSegmentIndex = governingSegmentIndex;
        MaximumStressSegmentIndex = maximumStressIndex ?? governingSegmentIndex;
    }

    /// <summary>The certified resultant displacement of an installed beam; null for a planar beam.</summary>
    public CertifiedResultantDisplacement? ResultantDisplacement => Resultants?.Displacement;
    /// <summary>The three continuous norm maxima; null for a planar reference result.</summary>
    public CertifiedResultantMaxima? Resultants { get; }
    private InstalledEngineeringExtrema.DirectionalZeroFields ZeroFields { get; }
    public bool IsDisplacementYZeroProven => ZeroFields.DisplacementY;
    public bool IsShearYZeroProven => ZeroFields.ShearY;
    public bool IsShearZZeroProven => ZeroFields.ShearZ;
    public bool IsMomentYZeroProven => ZeroFields.MomentY;
    public bool IsMomentZZeroProven => ZeroFields.MomentZ;
    /// <summary>Original signed extremum; Side is null at an interior analytical extremum.</summary>
    public BeamExtremum<Displacement> CriticalTransverseDisplacement { get; }
    public Displacement TransverseDisplacementMagnitude { get; }
    /// <summary>Original signed extremum; positive means sagging, negative means hogging.</summary>
    public BeamExtremum<Moment> CriticalBendingMoment { get; }
    public Moment BendingMomentMagnitude { get; }
    /// <summary>The assessment of every beam segment, in segment order.</summary>
    public IReadOnlyList<BeamSegmentAssessment> SegmentAssessments { get; }
    /// <summary>
    /// The segment with the smallest conservative safety factor. For an installed beam
    /// it governs the conservative assessment, not necessarily the physical response or the largest stress.
    /// </summary>
    public int GoverningSegmentIndex { get; }
    public BeamSegmentAssessment GoverningSegment => SegmentAssessments[GoverningSegmentIndex];
    /// <summary>
    /// Non-negative stress magnitude: |M|/W of the governing planar segment, or the largest actual selected
    /// nominal witness magnitude for an installed beam. Its segment can differ from the safety-governing segment.
    /// </summary>
    public Pressure MaximumBendingStress => MaximumStressSegment.MaximumBendingStress;
    public int MaximumStressSegmentIndex { get; }
    public BeamSegmentAssessment MaximumStressSegment => SegmentAssessments[MaximumStressSegmentIndex];
    /// <summary>The critical moment's position; for an installed beam that of the maximum-stress segment's selected witness.</summary>
    public Length BendingStressPosition => MaximumStressSegment.InstalledStress is { } stress
        ? stress.GoverningWitness.Position : MaximumStressSegment.CriticalBendingMoment.Position;
    public EvaluationSide? BendingStressSide => MaximumStressSegment.InstalledStress is { } stress
        ? stress.GoverningWitness.Side : MaximumStressSegment.CriticalBendingMoment.Side;
    /// <summary>
    /// Dimensionless material strength/σ of the governing segment. Positive infinity denotes zero bending stress
    /// (for a planar beam also floating-point overflow). For an installed beam it is a finite lower bound unless a zero
    /// stress is proved.
    /// </summary>
    public double SafetyFactor => GoverningSegment.SafetyFactor;
}
