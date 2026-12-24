using SpanDraft.Core.Sections.Geometry;
using SpanDraft.Core.Units;

namespace SpanDraft.Core.Sections;

internal sealed class SectionAxes
{
    internal SectionAxes(params SectionAxisProperties[] axes) =>
        Values = Array.AsReadOnly(axes.OrderBy(axis => axis.AxisDesignation).ToArray());

    internal static SectionAxes Coordinate(SectionGeometryProperties properties, CoordinateAxisModuli moduli) => new(
        new(SectionAxisDesignation.Y, properties.Iy, moduli.WyPositive, moduli.WyNegative),
        new(SectionAxisDesignation.Z, properties.Iz, moduli.WzPositive, moduli.WzNegative));

    /// <summary>The coordinate axes with the second moments bending uses; the extreme fibres stay those of the geometry.</summary>
    internal static SectionAxes Coordinate(SectionGeometryProperties properties, CoordinateAxisModuli moduli,
        SecondMomentOfArea iy, SecondMomentOfArea iz)
    {
        double y = iy.MetersToTheFourth / properties.Iy.MetersToTheFourth, z = iz.MetersToTheFourth / properties.Iz.MetersToTheFourth;
        return new(
            new(SectionAxisDesignation.Y, iy, Scaled(moduli.WyPositive, y), Scaled(moduli.WyNegative, y)),
            new(SectionAxisDesignation.Z, iz, Scaled(moduli.WzPositive, z), Scaled(moduli.WzNegative, z)));

        static SectionModulus Scaled(SectionModulus modulus, double factor) =>
            SectionModulus.FromCubicMeters(modulus.CubicMeters * factor);
    }

    internal static SectionAxes Principal(SectionGeometryProperties properties) => new(
        new(SectionAxisDesignation.U, properties.I1, properties.W1Positive, properties.W1Negative),
        new(SectionAxisDesignation.V, properties.I2, properties.W2Positive, properties.W2Negative));

    internal IReadOnlyList<SectionAxisProperties> Values { get; }

    internal SectionAxisProperties GetAxis(SectionAxisDesignation axisDesignation)
    {
        ValidateDesignation(axisDesignation);
        return Values.FirstOrDefault(axis => axis.AxisDesignation == axisDesignation)
            ?? throw new KeyNotFoundException($"The section does not provide axis {axisDesignation}.");
    }

    internal static void ValidateDesignation(SectionAxisDesignation axisDesignation)
    {
        if (!Enum.IsDefined(axisDesignation))
            throw new ArgumentOutOfRangeException(nameof(axisDesignation), axisDesignation, "Unknown section axis.");
    }
}
