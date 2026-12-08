using SpanDraft.Core.Sections;

namespace SpanDraft.Core.Beams;

/// <summary>A rotation about global x, represented as exact quarter turns plus a dyadic radian offset.</summary>
public readonly record struct SectionInstallation
{
    private readonly long _offsetBits;

    private SectionInstallation(int quarterTurns, long offsetBits)
    {
        QuarterTurns = quarterTurns;
        _offsetBits = offsetBits;
    }

    public int QuarterTurns { get; }
    public double OffsetRadians => BitConverter.Int64BitsToDouble(_offsetBits);
    internal InstallationAngle ExactAngle => InstallationAngle.FromParts(QuarterTurns, OffsetRadians);

    /// <summary>The conventional representative in (-pi, pi] for display.</summary>
    public double Radians
    {
        get
        {
            if (QuarterTurns == 0) return OffsetRadians;
            var (quadrant, exactResidual) = ExactAngle.Reduce();
            double residual = exactResidual.ToDouble();
            double cardinal = quadrant switch
            {
                0 => 0,
                1 => Math.PI / 2,
                2 => exactResidual.Sign > 0 ? -Math.PI : Math.PI,
                _ => -Math.PI / 2
            };
            return Normalize(cardinal + residual);
        }
    }

    public static SectionInstallation Zero => default;
    public static SectionInstallation QuarterTurn => new(1, 0);
    public static SectionInstallation HalfTurn => new(2, 0);

    public static SectionInstallation FromParts(int quarterTurns, double offsetRadians)
    {
        if (quarterTurns is < 0 or > 3)
            throw new ArgumentOutOfRangeException(nameof(quarterTurns));
        long bits = BitConverter.DoubleToInt64Bits(offsetRadians);
        if (!(offsetRadians > -Math.PI && offsetRadians < Math.PI) || bits == long.MinValue)
            throw new ArgumentOutOfRangeException(nameof(offsetRadians));
        return new(quarterTurns, bits);
    }

    public SectionInstallation Negated() =>
        new((-QuarterTurns) & 3, _offsetBits == 0 ? 0 : _offsetBits ^ long.MinValue);

    public SectionInstallation AddQuarterTurns(int quarterTurns) =>
        new((QuarterTurns + (quarterTurns & 3)) & 3, _offsetBits);

    public (double Cos, double Sin) Direction() => ExactAngle.Direction();

    /// <summary>
    /// Normalizes a finite angle to (-pi, pi]. Angles already in range keep their bits, except that negative zero
    /// becomes zero. Others use the deterministic Binary64 remainder by <see cref="Math.Tau"/>, which is not an exact
    /// mathematical modulo for large angles.
    /// </summary>
    public static SectionInstallation FromRadians(double radians)
    {
        DomainGuard.Finite(radians, nameof(radians));
        return Normalize(radians) switch
        {
            Math.PI / 2 => QuarterTurn,
            -Math.PI / 2 => new(3, 0),
            Math.PI => HalfTurn,
            var angle => new(0, BitConverter.DoubleToInt64Bits(angle))
        };
    }

    private static double Normalize(double radians)
    {
        double angle = radians > -Math.PI && radians <= Math.PI ? radians : Math.IEEERemainder(radians, Math.Tau);
        if (angle == -Math.PI)
            return Math.PI;
        return BitConverter.DoubleToInt64Bits(angle) == long.MinValue ? 0 : angle;
    }

    /// <summary>Maps the positive transverse side of the chosen planar axis to global +z exactly.</summary>
    public static SectionInstallation FromPlanarAxis(IGeometricSectionDefinition section, SectionAxisDesignation axis)
    {
        ArgumentNullException.ThrowIfNull(section);
        if (!Enum.IsDefined(axis))
            throw new ArgumentOutOfRangeException(nameof(axis), axis, "Unknown bending axis.");
        try
        {
            section.GetAxis(axis);
        }
        catch (KeyNotFoundException exception)
        {
            throw new ArgumentException($"The section does not provide bending axis {axis}.", nameof(axis), exception);
        }

        double phi = section.GeometryProperties.PrincipalAxisAngleRadians;
        return axis switch
        {
            SectionAxisDesignation.Y => Zero,
            SectionAxisDesignation.Z => QuarterTurn,
            SectionAxisDesignation.U => FromRadians(phi).Negated(),
            _ => FromRadians(phi).Negated().AddQuarterTurns(1)
        };
    }
}
