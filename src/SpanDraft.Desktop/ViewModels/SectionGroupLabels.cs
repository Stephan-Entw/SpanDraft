using System.Globalization;
using SpanDraft.Desktop.Libraries;
using SpanDraft.Desktop.Resources;

namespace SpanDraft.Desktop.ViewModels;

/// <summary>
/// The labels under which section groups are shown. An own group is shown by its name. Only when that name equals a
/// standard label the current UI shows in the same places (a shape group, favorites, the project group, the filter for
/// all groups or the automatic group choice) is it marked as an own group, so the two can never be confused. This is a
/// matter of display alone and independent of <see cref="SectionLibraryGroupNames"/>: a reserved name in another language is not
/// marked, and a stored name is never changed.
/// </summary>
internal static class SectionGroupLabels
{
    /// <summary>The label of the automatic group of a shape in the current UI language.</summary>
    internal static string Shape(SectionEditorType type) => type == SectionEditorType.Manual ? Strings.ShapeManual
        : SectionDefinitionViewModel.AvailableForms().First(f => f.Value == type).Label;

    /// <summary>The standard labels the current UI shows next to own groups.</summary>
    internal static IEnumerable<string> Standard() =>
        SectionDefinitionViewModel.AvailableForms().Select(f => f.Label)
            .Append(Strings.ShapeManual).Append(Strings.Favorites).Append(Strings.PickerProject)
            .Append(Strings.AllGroups).Append(Strings.GroupAutomaticByShape);

    /// <summary>Whether an own group of this name would look like a standard group in the current UI.</summary>
    internal static bool CollidesWithStandard(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        string shown = name.Trim();
        return Standard().Any(label => string.Equals(label.Trim(), shown, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>The label of an own group: its name, marked as an own group only when it collides with a standard label.</summary>
    internal static string Own(string name) =>
        CollidesWithStandard(name) ? string.Format(CultureInfo.CurrentCulture, Strings.OwnGroupMarked, name) : name;

    internal static string Own(SectionLibraryGroup group) => Own(group.Name);
}
