using System.Globalization;
using SpanDraft.Core.Sections;
using SpanDraft.Desktop.Presentation;
using SpanDraft.Desktop.Resources;
using SpanDraft.Reporting.Notation;

namespace SpanDraft.Desktop.Sections;

/// <summary>One table row. A spanning row (Iyz, α) carries one value that sits under the last column.</summary>
public sealed record PropertyRowView(TechnicalText Label, IReadOnlyList<string> Cells, bool Spans, string Unit);

/// <summary>A block of the table: reference or principal axes, or the only block of a section.</summary>
public sealed record PropertyBlockView(string? Caption, IReadOnlyList<TechnicalText> Headers, IReadOnlyList<PropertyRowView> Rows);

/// <summary>Area above the line, then the axis blocks. Formatted for one unit profile; the SI model stays untouched.</summary>
public sealed record SectionPropertiesView(TechnicalText AreaLabel, string Area, string AreaUnit, IReadOnlyList<PropertyBlockView> Blocks);

/// <summary>Summary rules of the section value table (reference §4.2), each axis block evaluated on its own.</summary>
public static class SectionPropertyPresenter
{
    public static SectionPropertiesView Present(SectionPropertyModel model, ResultPresentationOptions options)
    {
        string Number(double value, QuantityKind kind) => model.IsGiven
            ? QuantityFormatter.FormatInputNumber(value, options.Profile[kind], options)
            : QuantityFormatter.FormatResultNumber(value, kind, options);
        string Unit(QuantityKind kind) => options.Profile[kind].Symbol;
        var blocks = new List<PropertyBlockView>();
        if (model.Reference is { } reference)
            blocks.Add(Block(reference, model.IsAngle ? Strings.ReferenceAxes : null, Number, Unit));
        if (model.Principal is { } principal)
            blocks.Add(Block(principal, model.IsAngle ? Strings.PrincipalAxes : null, Number, Unit));
        return new(Strings.SectionDefinitionArea + " " + TechnicalSymbols.Area, Number(model.Area, QuantityKind.Area),
            Unit(QuantityKind.Area), blocks);
    }

    private static PropertyBlockView Block(AxisBlock block, string? caption, Func<double, QuantityKind, string> number,
        Func<QuantityKind, string> unit)
    {
        var axes = block.Axes;
        bool combined = axes.Count == 2 && SectionPropertyModel.SameForDisplay(axes[0].Inertia, axes[1].Inertia)
            && SectionPropertyModel.SameForDisplay(axes[0].ModulusPositive, axes[1].ModulusPositive)
            && SectionPropertyModel.SameForDisplay(axes[0].ModulusNegative, axes[1].ModulusNegative);
        var columns = combined ? axes.Take(1).ToArray() : axes.ToArray();
        TechnicalText Header(AxisValues axis) => TechnicalSymbols.Axis(axis.Letter);
        var headers = combined
            ? [Header(axes[0]) + " " + Strings.AxisAnd + " " + Header(axes[1])]
            : columns.Select(Header).ToArray();
        string Inertia(AxisValues a) => number(a.Inertia, QuantityKind.SecondMomentOfArea);
        string Modulus(double value) => number(value, QuantityKind.SectionModulus);
        var rows = new List<PropertyRowView>
        {
            new(Strings.SectionValuesInertia + " " + TechnicalSymbols.Inertia(), columns.Select(Inertia).ToArray(), false,
                unit(QuantityKind.SecondMomentOfArea))
        };
        if (block.ProductInertia is { } product)
            rows.Add(new(Strings.SectionDefinitionProductInertia + " " + TechnicalSymbols.Inertia()
                + new TechnicalText(new TechnicalRun("yz", TechnicalPosition.Subscript, TechnicalRole.Variable)),
                [number(product, QuantityKind.SecondMomentOfArea)], true, unit(QuantityKind.SecondMomentOfArea)));
        bool symmetric = axes.All(a => SectionPropertyModel.SameForDisplay(a.ModulusPositive, a.ModulusNegative));
        if (symmetric)
            rows.Add(new(Strings.SectionDefinitionModulus + " " + TechnicalSymbols.Modulus(),
                columns.Select(a => Modulus(a.ModulusPositive)).ToArray(), false, unit(QuantityKind.SectionModulus)));
        else
        {
            rows.Add(new(Strings.SectionDefinitionModulus + " " + TechnicalSymbols.Modulus(null, 1),
                columns.Select(a => Modulus(a.ModulusPositive)).ToArray(), false, unit(QuantityKind.SectionModulus)));
            rows.Add(new(Strings.SectionDefinitionModulus + " " + TechnicalSymbols.Modulus(null, -1),
                columns.Select(a => Modulus(a.ModulusNegative)).ToArray(), false, unit(QuantityKind.SectionModulus)));
        }
        if (block.AngleRadians is { } angle)
            rows.Add(new(Strings.PrincipalAxisAngle, [Degrees(angle)], true, ""));
        return new(caption, headers, rows);
    }

    /// <summary>Degrees with one decimal; the sign is the sign of the drawn angle from +y towards +u.</summary>
    public static string Degrees(double radians)
    {
        var value = Math.Round(radians * 180 / Math.PI, 1);
        if (value == 0) value = 0;
        return value.ToString("0.0", CultureInfo.CurrentCulture).Replace('-', '−') + "°";
    }
}
