using SpanDraft.Core.Sections.Geometry;

namespace SpanDraft.Core.Sections;

internal sealed class SectionAxes
{
    internal SectionAxes(params SectionAxisProperties[] axes) =>
        Values = Array.AsReadOnly(axes.OrderBy(axis => axis.AxisDesignation).ToArray());

    internal static SectionAxes Coordinate(SectionGeometryProperties properties, CoordinateAxisModuli moduli) =>
        new(
            new(SectionAxisDesignation.Y, properties.Iy, moduli.WyPositive, moduli.WyNegative),
            new(SectionAxisDesignation.Z, properties.Iz, moduli.WzPositive, moduli.WzNegative));

    internal static SectionAxes Principal(SectionGeometryProperties properties) =>
        new(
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
