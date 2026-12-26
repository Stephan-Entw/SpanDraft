using SpanDraft.Core.Sections;
using SpanDraft.Core.Sections.Parametric;
using SpanDraft.Desktop.Resources;
using SpanDraft.Desktop.State;

namespace SpanDraft.Desktop.ViewModels;

/// <summary>
/// The one classification of section definitions by form. A form is not always one that can be entered:
/// <see cref="SectionDefinitionViewModel.AvailableForms"/> are the shapes given by dimensions, while a contour is geometry
/// that comes finished, and a custom section has no geometry at all.
/// </summary>
internal static class SectionForms
{
    /// <summary>Every form in the order of the lists: the shapes given by dimensions, contours, custom sections.</summary>
    internal static IReadOnlyList<SectionEditorType> All { get; } =
        [.. SectionDefinitionViewModel.AvailableForms().Select(form => form.Value), SectionEditorType.Contour, SectionEditorType.Manual];

    /// <summary>The form of a definition; without one it is that of a custom section.</summary>
    /// <exception cref="ArgumentException">Geometry of an unknown kind, which must never pass for a custom section.</exception>
    internal static SectionEditorType Of(ISectionDefinition? section) =>
        (section is null ? null : SectionDefinitionCompatibility.Normalize(section)) switch
        {
            IParametricSectionDefinition parametric => Enum.Parse<SectionEditorType>(parametric.ShapeKind.ToString()),
            ContourSectionDefinition => SectionEditorType.Contour,
            IGeometricSectionDefinition => throw new ArgumentException("Unknown geometric section type.", nameof(section)),
            _ => SectionEditorType.Manual
        };

    /// <summary>The label of the group and filter of a form in the current UI language.</summary>
    internal static string GroupLabel(SectionEditorType type) => type switch
    {
        SectionEditorType.Contour => Strings.ShapeContourGroup,
        SectionEditorType.Manual => Strings.ShapeManual,
        _ => SectionDefinitionViewModel.AvailableForms().First(form => form.Value == type).Label
    };
}
