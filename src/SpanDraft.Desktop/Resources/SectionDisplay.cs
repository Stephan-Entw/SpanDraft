using System.Globalization;
using SpanDraft.Core.Sections;
using SpanDraft.Core.Sections.Parametric;
using SpanDraft.Desktop.State;
using SpanDraft.Desktop.Presentation;
using SpanDraft.Desktop.Sections;

namespace SpanDraft.Desktop.Resources;

/// <summary>Names actual loaded geometry instead of assuming the initial square-tube template.</summary>
public static class SectionDisplay
{
    /// <summary>
    /// The two lines of the section picker: I and W (smaller modulus) of one axis, so that both values always belong together.
    /// The axis is y, otherwise the first existing of z, u, v; its letter and the unit are always shown.
    /// </summary>
    internal static string PickerValues(ISectionDefinition section, ResultPresentationOptions presentation)
    {
        var model = Sections.SectionPropertyModel.Of(section);
        if (model.PickerAxis is not { } axis) return "";
        string Number(double value, QuantityKind kind) => model.IsGiven
            ? QuantityFormatter.FormatInputNumber(value, presentation.Profile[kind], presentation)
            : QuantityFormatter.FormatResultNumber(value, kind, presentation);
        string letter = axis.Letter;
        return $"I{letter}  {Number(axis.Inertia, QuantityKind.SecondMomentOfArea)} {presentation.Profile[QuantityKind.SecondMomentOfArea].Symbol}\n"
            + $"W{letter}  {Number(axis.ModulusMin, QuantityKind.SectionModulus)} {presentation.Profile[QuantityKind.SectionModulus].Symbol}";
    }

    /// <summary>
    /// Display form of a name: no break between a number and its unit or inside a bracketed suffix such as "(r = 5 mm)".
    /// Stored names and library keys keep their plain spaces; only the presentation changes.
    /// </summary>
    public static string NonBreaking(string text)
    {
        var builder = new System.Text.StringBuilder(text.Length);
        int depth = 0;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c == '(') depth++;
            else if (c == ')' && depth > 0) depth--;
            bool unitGap = c == ' ' && i > 0 && char.IsDigit(text[i - 1]) && IsUnitAt(text, i + 1);
            builder.Append(c == ' ' && (depth > 0 || unitGap) ? NoBreakSpace : c.ToString());
        }
        return builder.ToString();
    }

    /// <summary>A unit follows: one to three letters (or ° / µ / Ø-free symbols) ending at a space, bracket or the end.</summary>
    private static bool IsUnitAt(string text, int start)
    {
        int end = start;
        while (end < text.Length && (char.IsLetter(text[end]) || text[end] is '°' or 'µ' or '²' or '³' or '⁴')) end++;
        return end > start && end - start <= 4 && (end == text.Length || text[end] is ' ' or ')' or ',');
    }

    internal const string NoBreakSpace = "\u00A0";

    public static string Name(ISectionDefinition section, ResultPresentationOptions? options = null)
    {
        options ??= ResultPresentationOptions.Default;
        var unit = options.Profile[QuantityKind.SectionDimension];
        string Caption(string shape, double radius, bool diameter, params double[] values)
        {
            var name = shape + " " + (diameter ? "Ø" : "") + Dimensions(values, unit, options);
            return radius > 0 ? name + RadiusSuffix(radius, unit, options) : name;
        }
        return SectionDefinitionCompatibility.Normalize(section) switch
        {
            RectangleSectionGeometry s => Caption(Strings.ShapeRectangle, 0, false, s.Width.Meters, s.Height.Meters),
            RectangularHollowSectionGeometry s => Caption(Strings.ShapeRectangularHollow, s.OuterRadius.Meters,
                false, s.Width.Meters, s.Height.Meters, s.WallThickness.Meters),
            CircleSectionGeometry s => Caption(Strings.ShapeCircle, 0, true, s.Diameter.Meters),
            CircularHollowSectionGeometry s => Caption(Strings.ShapeCircularHollow, 0, true,
                s.OuterDiameter.Meters, s.WallThickness.Meters),
            ISectionGeometry s => Caption(Strings.SectionDefinitionShapeI, s.Radius.Meters,
                false, s.Height.Meters, s.Width.Meters, s.WebThickness.Meters, s.FlangeThickness.Meters),
            USectionGeometry s => Caption(Strings.ShapeU, s.Radius.Meters,
                false, s.Height.Meters, s.Width.Meters, s.WebThickness.Meters, s.FlangeThickness.Meters),
            TSectionGeometry s => Caption(Strings.ShapeT, s.Radius.Meters,
                false, s.Height.Meters, s.Width.Meters, s.WebThickness.Meters, s.FlangeThickness.Meters),
            AngleSectionGeometry s => Caption(Strings.ShapeAngle, s.InnerRadius.Meters,
                false, s.Width.Meters, s.Height.Meters, s.Thickness.Meters),
            ContourSectionDefinition s => Strings.ShapeContour + " " + Extent(s, options),
            ManualSectionDefinition => Strings.SectionDefinitionCustomName,
            _ => throw new ArgumentException("Unknown section type.", nameof(section))
        };
    }

    /// <summary>
    /// Area, second moment and section modulus are given values when the section stores them
    /// (manual and legacy custom sections) and results when they are derived from geometry.
    /// </summary>
    public static string Property(ISectionDefinition section, double siValue, QuantityKind kind, ResultPresentationOptions options) =>
        Property(SectionDefinitionCompatibility.Normalize(section) is ManualSectionDefinition, siValue, kind, options);

    internal static string Property(bool isGiven, double siValue, QuantityKind kind, ResultPresentationOptions options) => isGiven
        ? QuantityFormatter.FormatInput(siValue, options.Profile[kind], options)
        : QuantityFormatter.FormatResult(siValue, kind, options);

    /// <summary>Dimensions are given values: " × "-joined numbers, each marked when rounded, followed by the unit.</summary>
    internal static string Dimensions(IEnumerable<double> meters, UnitDefinition unit, ResultPresentationOptions options) =>
        string.Join(" × ", meters.Select(v => QuantityFormatter.FormatInputNumber(v, unit, options))) + " " + unit.Symbol;

    /// <summary>The outer dimensions of a contour. They are measured from its geometry, so they are results without a rounding mark.</summary>
    internal static string Extent(ContourSectionDefinition section, ResultPresentationOptions options)
    {
        var (min, max) = SectionPreviewGeometryResolver.Extent(section.Geometry.OuterContour);
        return Extent(max.X - min.X, max.Y - min.Y, options);
    }

    internal static string Extent(double width, double height, ResultPresentationOptions options) =>
        QuantityFormatter.FormatResultNumber(width, QuantityKind.SectionDimension, options) + " × "
        + QuantityFormatter.FormatResultNumber(height, QuantityKind.SectionDimension, options) + " " + options.Profile[QuantityKind.SectionDimension].Symbol;

    internal static string RadiusSuffix(double meters, UnitDefinition unit, ResultPresentationOptions options) =>
        string.Format(CultureInfo.CurrentUICulture, Strings.SectionDefinitionRadiusSuffix,
            QuantityFormatter.FormatInputNumber(meters, unit, options), unit.Symbol);
}
