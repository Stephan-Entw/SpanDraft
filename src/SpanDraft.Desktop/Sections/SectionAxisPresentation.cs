using SpanDraft.Core.Sections;
using SpanDraft.Desktop.Presentation;
using SpanDraft.Desktop.Resources;
using SpanDraft.Desktop.ViewModels;
using SpanDraft.Reporting.Notation;

namespace SpanDraft.Desktop.Sections;

/// <summary>Axis headings and property rows of one section axis, shared by every view that lists section axes.</summary>
internal static class SectionAxisPresentation
{
    /// <summary>"y-y", followed by "equivalent" or by "strong/weak axis" when the section has two different axes.</summary>
    internal static string Heading(SectionAxisDesignation axis, ISectionDefinition? section, bool equivalent)
    {
        string heading = new AxisChoice(axis).Label;
        if (equivalent) return heading + " · " + Strings.SectionDefinitionEquivalent;
        if (section?.Axes.Count != 2) return heading;
        double inertia = section.GetAxis(axis).SecondMomentOfArea.MetersToTheFourth;
        double other = section.Axes.Single(a => a.AxisDesignation != axis).SecondMomentOfArea.MetersToTheFourth;
        return SectionDefinitionViewModel.NearlyEqual(inertia, other) ? heading
            : heading + " · " + (inertia > other ? Strings.SectionDefinitionStrongAxis : Strings.SectionDefinitionWeakAxis);
    }

    internal static void Update(SectionDefinitionAxisValue block, string heading, string letter, SectionAxisProperties? properties,
        Func<double, QuantityKind, string> format, bool selected, bool selectable) =>
        block.Update(heading, Strings.SectionDefinitionInertia + " " + TechnicalSymbols.Inertia(letter),
            Strings.SectionDefinitionModulus + " " + TechnicalSymbols.Modulus(letter, 1),
            Strings.SectionDefinitionModulus + " " + TechnicalSymbols.Modulus(letter, -1),
            properties is null ? "—" : format(properties.SecondMomentOfArea.MetersToTheFourth, QuantityKind.SecondMomentOfArea),
            properties is null ? "—" : format(properties.PositiveSectionModulus.CubicMeters, QuantityKind.SectionModulus),
            properties is null ? "—" : format(properties.NegativeSectionModulus.CubicMeters, QuantityKind.SectionModulus),
            selected, selectable);
}
