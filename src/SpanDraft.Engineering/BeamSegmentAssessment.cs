using SpanDraft.Core.Units;
using SpanDraft.Solver;

namespace SpanDraft.Engineering;

/// <summary>The elastic bending assessment of one beam segment with its own section and material.</summary>
public sealed class BeamSegmentAssessment
{
    internal BeamSegmentAssessment(int segmentIndex, BeamExtremum<Moment> moment, Pressure stress, double safetyFactor,
        InstalledSegmentStress? installedStress = null)
    {
        InstalledStress = installedStress;
        SegmentIndex = segmentIndex;
        CriticalBendingMoment = moment;
        MaximumBendingStress = stress;
        SafetyFactor = safetyFactor;
    }

    /// <summary>Zero-based index into the beam's segments.</summary>
    public int SegmentIndex { get; }

    /// <summary>
    /// The signed moment extremum of largest magnitude within the segment; a boundary uses the inner side. For an
    /// installed beam it is My alone and does not locate the stress.
    /// </summary>
    public BeamExtremum<Moment> CriticalBendingMoment { get; }

    /// <summary>
    /// Non-negative |M|/W of the segment in pascals, with the smaller of its two section moduli; for an installed beam
    /// the absolute nominal stress at the selected signed witness.
    /// </summary>
    public Pressure MaximumBendingStress { get; }

    /// <summary>
    /// For a planar beam, strength divided by the nominal stress; for an installed beam, strength divided by the
    /// certified upper magnitude bound, rounded downward. Infinity requires proved zero for installed beams.
    /// </summary>
    public double SafetyFactor { get; }

    /// <summary>The signed stress certificates of an installed segment; null for a planar beam.</summary>
    public InstalledSegmentStress? InstalledStress { get; }

    /// <summary>Whether the installed segment meets relative accuracy on its own stress scale.</summary>
    public bool HasLocalRelativeAccuracy => InstalledStress is { } stress &&
        Solver.Kernel.EngineeringAccuracy.RelativeMaximum(MaximumBendingStress.Pascals,
            stress.MagnitudeLowerBound.Pascals, stress.MagnitudeUpperBound.Pascals);
}
