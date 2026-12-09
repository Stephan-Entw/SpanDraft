using SpanDraft.Core.Units;
using SpanDraft.Solver;
using SpanDraft.Solver.Kernel;

namespace SpanDraft.Engineering;

/// <summary>
/// The certified maximum of the resultant displacement of an installed beam. [<see cref="LowerBound"/>,
/// <see cref="UpperBound"/>] contains the exact maximum of the reference model. <see cref="Value"/> is the norm of the
/// stored displacements at the witness; it need not lie in that interval, and a zero Value does not prove a zero
/// response. The witness is a near-maximizing position, not a claim about the exact location of the maximum.
/// </summary>
public sealed class CertifiedResultantDisplacement
{
    internal CertifiedResultantDisplacement(ResultantMaximum maximum)
    {
        Position = Length.FromMeters(maximum.Position);
        Side = InstalledBendingAssessment.Side(maximum.Side);
        Value = Displacement.FromMeters(maximum.Value);
        LowerBound = Displacement.FromMeters(maximum.LowerBound);
        UpperBound = Displacement.FromMeters(maximum.UpperBound);
        AbsoluteErrorBound = Displacement.FromMeters(maximum.AbsoluteErrorBound);
    }

    public Length Position { get; }
    /// <summary>The one-sided limit along the beam; null at an interior position.</summary>
    public EvaluationSide? Side { get; }
    public Displacement Value { get; }
    public Displacement LowerBound { get; }
    public Displacement UpperBound { get; }
    /// <summary>Bounds the distance of Value from the exact maximum and from the exact norm at the witness.</summary>
    public Displacement AbsoluteErrorBound { get; }
}

/// <summary>A certified resultant maximum, with its unit-typed witness value and bounds.</summary>
public sealed class CertifiedResultantMaximum<T>
{
    internal CertifiedResultantMaximum(ResultantMaximum maximum, Func<double, T> fromSi)
    {
        Position = Length.FromMeters(maximum.Position);
        Side = InstalledBendingAssessment.Side(maximum.Side);
        Value = fromSi(maximum.Value);
        LowerBound = fromSi(maximum.LowerBound);
        UpperBound = fromSi(maximum.UpperBound);
        AbsoluteErrorBound = fromSi(maximum.AbsoluteErrorBound);
    }

    public Length Position { get; }
    public EvaluationSide? Side { get; }
    public T Value { get; }
    public T LowerBound { get; }
    public T UpperBound { get; }
    public T AbsoluteErrorBound { get; }
}

/// <summary>The three continuous resultant maxima of the same installed solution.</summary>
public sealed class CertifiedResultantMaxima
{
    internal CertifiedResultantMaxima(ResultantMaxima maxima)
    {
        Displacement = new(maxima.Displacement);
        ShearForce = new(maxima.ShearForce, Force.FromNewtons);
        BendingMoment = new(maxima.BendingMoment, Moment.FromNewtonMeters);
    }

    public CertifiedResultantDisplacement Displacement { get; }
    public CertifiedResultantMaximum<Force> ShearForce { get; }
    public CertifiedResultantMaximum<Moment> BendingMoment { get; }
}

/// <summary>The outer-contour fibre of a stress witness. The exact descriptor is kept; no rounded point is formed.</summary>
public sealed class BendingStressFiber
{
    internal BendingStressFiber(StressFiber descriptor) => Descriptor = descriptor;

    internal StressFiber Descriptor { get; }

    /// <summary>Zero-based index of the element of the section's outer contour.</summary>
    public int ElementIndex => Descriptor.Element;

    /// <summary>True for a fibre inside an arc, false for a stored contour point.</summary>
    public bool IsRadial => Descriptor.IsRadial;
}

/// <summary>The transverse side of a manual section: +z or -z.</summary>
public enum BendingStressSide { Positive, Negative }

/// <summary>
/// One signed extreme of the elastic bending stress of a segment, positive in tension. [<see cref="LowerBound"/>,
/// <see cref="UpperBound"/>] contains the exact extreme of the reference model. <see cref="Value"/> is the stress of the
/// stored moments at the witness position and fibre; it need not lie in that interval. The witness fibre is either a
/// contour fibre of a geometric section (<see cref="Fiber"/>) or a side of a manual one (<see cref="ManualSide"/>).
/// </summary>
public sealed class CertifiedBendingStressExtremum
{
    internal CertifiedBendingStressExtremum(BendingStressExtremum extremum)
    {
        Position = Length.FromMeters(extremum.Position);
        Side = InstalledBendingAssessment.Side(extremum.Side);
        Value = Pressure.FromPascals(extremum.Value);
        LowerBound = Pressure.FromPascals(extremum.LowerBound);
        UpperBound = Pressure.FromPascals(extremum.UpperBound);
        AbsoluteErrorBound = Pressure.FromPascals(extremum.AbsoluteErrorBound);
        if (extremum.Witness is StressWitness.Manual manual)
            ManualSide = manual.Side == ManualStressSide.Positive ? BendingStressSide.Positive : BendingStressSide.Negative;
        else
            Fiber = new BendingStressFiber(extremum.Fiber);
    }

    public Length Position { get; }
    /// <summary>The one-sided limit along the beam; null at an interior position.</summary>
    public EvaluationSide? Side { get; }
    public Pressure Value { get; }
    public Pressure LowerBound { get; }
    public Pressure UpperBound { get; }
    /// <summary>Bounds the distance of Value from the exact extreme and from the exact stress at the witness.</summary>
    public Pressure AbsoluteErrorBound { get; }
    /// <summary>The contour fibre of a geometric segment; null for a manual one.</summary>
    public BendingStressFiber? Fiber { get; }
    /// <summary>The side of a manual segment; null for a geometric one.</summary>
    public BendingStressSide? ManualSide { get; }
}

public enum BendingStressSense { Tensile, Compressive }

/// <summary>
/// Both certified signed extremes of one segment of a global bending beam and the enclosure of its largest stress
/// magnitude. Engineering acceptance limits its uncertainty relative to the global stress and utilization scales.
/// </summary>
public sealed class InstalledSegmentStress
{
    internal InstalledSegmentStress(CertifiedBendingStressExtremum tension, CertifiedBendingStressExtremum compression)
    {
        MaximumTensileStress = tension;
        MinimumCompressiveStress = compression;
        var (lower, upper) = InstalledBendingAssessment.Magnitude(tension.LowerBound.Pascals, tension.UpperBound.Pascals,
            compression.LowerBound.Pascals, compression.UpperBound.Pascals);
        MagnitudeLowerBound = Pressure.FromPascals(lower);
        MagnitudeUpperBound = Pressure.FromPascals(upper);
        GoverningSense = InstalledBendingAssessment.Sense(tension, compression);
    }

    public CertifiedBendingStressExtremum MaximumTensileStress { get; }
    public CertifiedBendingStressExtremum MinimumCompressiveStress { get; }
    public Pressure MagnitudeLowerBound { get; }
    /// <summary>The conservative magnitude that the safety factor of the segment uses.</summary>
    public Pressure MagnitudeUpperBound { get; }
    /// <summary>The extreme whose proved lower magnitude is greater; ties use position, side and then tension.</summary>
    public BendingStressSense GoverningSense { get; }
    /// <summary>
    /// The selected signed witness. It neither attains <see cref="MagnitudeUpperBound"/> necessarily nor claims
    /// the exact governing fibre.
    /// </summary>
    public CertifiedBendingStressExtremum GoverningWitness => GoverningSense == BendingStressSense.Tensile
        ? MaximumTensileStress : MinimumCompressiveStress;
    /// <summary>True exactly when the certificates prove that the segment carries no bending stress.</summary>
    public bool IsZeroStressProven => Binary64.IsZero(MagnitudeUpperBound.Pascals);
    /// <summary>True exactly when the certificates prove a nonzero bending stress.</summary>
    public bool IsNonzeroStressProven => ExactOrder.Greater(MagnitudeLowerBound.Pascals, 0);
}
